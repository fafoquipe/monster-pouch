using System;
using System.Collections.Generic;
using UnityEngine.Pool;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    // PDF mechanics use the same authoritative 100ms clock and captured projectile targets.
    // Numeric choices omitted by the documents are listed in documented-combat-tuning.md.
    public sealed partial class CombatSimulation
    {
        private bool documentedCombat;
        private sealed class Burn { public ActorClock Source; public BattleUnit Target; public int Next, Remaining = 4; }
        private sealed class TileEffect
        {
            public ActorClock Source; public BoardCell Cell; public string Kind;
            public int Until = int.MaxValue; public BattleUnit Captured;
        }
        public sealed class CombatGroundEffect
        {
            public BoardCell Cell { get; internal set; }
            public string Kind { get; internal set; }
            public BoardSide Side { get; internal set; }
            public float RemainingSeconds { get; internal set; }
        }
        public IReadOnlyList<CombatGroundEffect> GroundEffects
        {
            get
            {
                int count = tiles.Count + veldorSeeds.Count + basicEffectGround.Count + ruleGround.Count;
                if (count == 0) return Array.Empty<CombatGroundEffect>();

                // Preserve snapshot semantics and the presentation order of all four sources.
                var effects = new List<CombatGroundEffect>(count);
                foreach (var tile in tiles)
                    effects.Add(new CombatGroundEffect
                    {
                        Cell = tile.Cell, Kind = tile.Kind, Side = tile.Source.Unit.Side,
                        RemainingSeconds = tile.Until == int.MaxValue ? float.PositiveInfinity :
                            Mathf.Max(0, (tile.Until - tick) * TickDuration)
                    });
                if (veldorSeeds.Count != 0) effects.AddRange(VeldorGroundEffects());
                if (basicEffectGround.Count != 0) effects.AddRange(BasicGroundEffects());
                foreach (var tile in ruleGround)
                    effects.Add(new CombatGroundEffect
                    {
                        Cell = tile.Cell, Kind = "burn", Side = tile.Source.Unit.Side,
                        RemainingSeconds = Mathf.Max(0, (tile.Until - tick) * TickDuration)
                    });
                return effects;
            }
        }

        private readonly List<Burn> burns = new List<Burn>();
        private readonly List<TileEffect> tiles = new List<TileEffect>();
        private sealed class RollingBoulder
        {
            public ActorClock Source; public List<BoardCell> Path; public int Index, NextTick, Damage, StepTicks;
            public readonly HashSet<BattleUnit> Hit = new HashSet<BattleUnit>();
        }
        private readonly List<RollingBoulder> boulders = new List<RollingBoulder>();
        public event Action<BattleUnit, string> AbilityUsed;
        // Cells are captured by combat at resolution, including empty tiles in the area.
        public event Action<BattleUnit, string, BoardCell[]> AreaEffect;
        public event Action<BattleUnit, BoardCell, BoardCell, float> BoulderRolled;
        // The two lane segments match the visible dash even when a board edge needs a lateral landing.
        public event Action<BattleUnit, BoardCell, BoardCell, BoardCell, float, float> DashStarted;
        public event Action<BattleUnit, BoardCell, float> FlowerCastStarted;
        public event Action<BattleUnit, BattleUnit, BattleUnit, float> ProjectileBounced;
        public event Action<BattleUnit, BattleUnit, float> ReflectedMoonLaunched;
        public event Action<BattleUnit, int> MoonkensProduced;
        public event Action<BattleUnit, int> PermanentDamageEarned;
        public event Action<BattleUnit, int> PermanentHealthEarned;
        internal event Action<BattleUnit, int, bool> PersistentHealthAwarded;
        void AwardPermanentHealth(BattleUnit target, int gain, bool fromOwnTrick)
        {
            PersistentHealthAwarded?.Invoke(target, gain, fromOwnTrick);
            PermanentHealthEarned?.Invoke(target, gain);
        }
        public event Action<BattleUnit> PositionMarked;
        public event Action<BoardSide, int> CurrencyEarned;
        public event Action<BoardSide, int> CurrencyStolen;

        private ActorClock Clock(BattleUnit unit)
        {
            for(int i=0;i<actors.Count;i++)if(actors[i].Unit==unit)return actors[i];
            return null;
        }
        private static float V(ActorClock actor,string effect,string key,float fallback) => actor?.Unit?.BaseStats.AbilityValue(effect,key,fallback) ?? fallback;
        private static int N(ActorClock actor,string effect,string key,int fallback) => Mathf.Max(1,Mathf.RoundToInt(V(actor,effect,key,fallback)));
        private static bool Has(ActorClock actor, string effect) => actor != null && actor.Unit != null && actor.Unit.BaseStats.HasEffect(effect);
        private static string Id(ActorClock actor) => actor.Unit.BaseStats.DefinitionId;
        private static int Forward(BattleUnit unit) => unit.Side == BoardSide.Blue ? -1 : 1;
        private static int Distance(BoardCell a, BoardCell b) => a == null || b == null ? 999 : Mathf.Max(Mathf.Abs(a.X - b.X), Mathf.Abs(a.Y - b.Y));
        private static int RingDistance(BoardCell a, BoardCell b) => a == null || b == null ? 999 : Mathf.Abs(a.X - b.X) + Mathf.Abs(a.Y - b.Y);
        private bool IsInvisible(BattleUnit unit) => unit.IsFlying || unit.IsUnderground || unit.IsProtectedDuringJump || Clock(unit)?.StealthUntil > tick;
        private int ControlImmunityUntil(ActorClock actor) => Mathf.Max(actor.RoseControlUntil,
            OpeningRobtronImmunityUntil(actor));
        private bool Immune(ActorClock actor) => actor != null && tick < ControlImmunityUntil(actor);
        private List<BattleUnit> Enemies(ActorClock actor, bool inRange = false)
        {
            var targets = new List<BattleUnit>();
            CollectEnemies(actor, targets, inRange);
            return targets;
        }

        private void CollectEnemies(ActorClock actor, List<BattleUnit> targets, bool inRange = false)
        {
            BoardCell origin = actor.Unit.CurrentCell;
            foreach (var other in actors)
            {
                var unit = other.Unit;
                if (unit == null || !unit.IsAlive || unit.IsReviving || !unit.isActiveAndEnabled ||
                    unit.Side == actor.Unit.Side || IsInvisibleActor(other) || unit.CurrentCell == null ||
                    (inRange && Distance(unit.CurrentCell, origin) > actor.Unit.BaseStats.AttackRange)) continue;

                // Insert into the small team in stable distance / ordinal ID order.
                int distance = CombatTargetSelector.DistanceSquared(unit.CurrentCell, origin);
                int index = targets.Count;
                while (index > 0)
                {
                    var previous = targets[index - 1];
                    int previousDistance = CombatTargetSelector.DistanceSquared(previous.CurrentCell, origin);
                    if (previousDistance < distance || (previousDistance == distance &&
                        string.CompareOrdinal(previous.UnitId, unit.UnitId) <= 0)) break;
                    index--;
                }
                targets.Insert(index, unit);
            }
        }

        private bool IsInvisibleActor(ActorClock actor) => actor.Unit.IsFlying || actor.Unit.IsUnderground ||
            actor.Unit.IsProtectedDuringJump || actor.StealthUntil > tick;

        private IEnumerable<ActorClock> Nearby(BoardCell center, BoardSide side, int radius = 1) =>
            actors.Where(a => a.Unit != null && a.Unit.IsAlive && !a.Unit.IsProtectedDuringJump && a.Unit.Side == side && Distance(center, a.Unit.CurrentCell) <= radius).ToList();
        private void ClearDocumentedCombat() { ClearOpeningFlashes(); ClearSeloraCombat(); ClearJazzyBarrels(); ClearEronyaCombat(); ClearMartioFlights(); ClearControlMotions(); ClearTsuGum(); foreach(var actor in actors) { if(actor.Unit!=null)actor.Unit.EndFlight(); ClearTaunt(actor, false); } documentedCombat = false; ClearPokrakBubbles(); ClearFishShields(); ClearHealingRoses(); burns.Clear(); tiles.Clear(); boulders.Clear(); flyingCones.Clear(); preparedBoulders.Clear(); }
        private void BeginDocumentedCombat()
        {
            pinnyContacts.Clear();
            documentedCombat = actors.Any(a => a.Unit.BaseStats.UsesDocumentedRules||a.Unit.BaseStats.BasicEffectsAuthored);
            if (!documentedCombat) return;
            BeginSeloraCombat();
            foreach (ActorClock actor in actors)
            {
                // Set all opening locks before any ally can grant energy.
                if (Has(actor, "tokoro-sleep"))
                {
                    actor.OpeningRecoveryUntil = EffectDurationTicks(V(actor, "tokoro-sleep", "duration", 3f));
                    actor.SleepStarted = actor.OpeningRecoveryUntil > 0;
                    actor.Unit.IsSleeping = actor.SleepStarted;
                    actor.Unit.IsOpeningEnergyBlocked = actor.SleepStarted && V(actor, "tokoro-sleep", "blockEnergy", 1f) > 0;
                    if (actor.SleepStarted) AbilityUsed?.Invoke(actor.Unit, "tokoro-sleep");
                }
                actor.NextIncome = ToTicks(Has(actor, "blotan-fast-income") ? V(actor, "blotan-fast-income", "interval", 10f) : V(actor, "blotan-income", "interval", 20f));
            }
            // All opening effects observe the deployed formation before any opening movement.
            foreach (ActorClock actor in actors.ToList())
            {
                BoardCell origin = actor.Unit.CurrentCell;
                if (Has(actor,"stein-energy-gift"))
                {
                    var recipients=Nearby(origin,actor.Unit.Side).Where(a=>a.Unit.CurrentCell.Y==origin.Y &&
                        Mathf.Abs(a.Unit.CurrentCell.X-origin.X)<=1).ToArray();
                    PrepareOpeningFlash(actor,"stein-energy-gift",() => {
                        foreach(var ally in recipients)if(ally.Unit!=null&&ally.Unit.IsAlive)
                            VisualGrantMana(ally,V(actor,"stein-energy-gift","energy",25));
                        AbilityUsed?.Invoke(actor.Unit,"stein-energy-gift");
                    });
                }
                if (Has(actor,"tauris-mark"))
                {
                    // The curse still selects from the deployed formation before opening travel.
                    var marked=Enemies(actor).Where(u=>TaurisMarkGeometry.Contains(origin,u.CurrentCell,
                        actor.Unit.Side,V(actor,"tauris-mark","range",TaurisMarkGeometry.DefaultRange)))
                        .Select(u=>(Unit:u,Version:u.CombatResetVersion)).ToArray();
                    PrepareOpeningFlash(actor,"tauris-mark",() => {
                        foreach(var enemy in marked)if(enemy.Unit!=null&&enemy.Unit.IsAlive&&
                            enemy.Unit.CombatResetVersion==enemy.Version) {
                            VisualGrantMana(actor,V(actor,"tauris-mark","energy",25));
                            PositionMarked?.Invoke(enemy.Unit);
                        }
                        AbilityUsed?.Invoke(actor.Unit,"tauris-mark");
                    });
                }
                if (Has(actor,"jazar-front-row"))
                    PrepareOpeningFlash(actor,"jazar-front-row",() => {
                        var contaminatedRow=new List<BoardCell>();
                        int targetRow=actor.Unit.Side==BoardSide.Blue?4:5;
                        for(int x=0;x<BoardManager.Width;x++) {
                            var cell=board.GetCell(x,targetRow);if(cell==null)continue;
                            tiles.Add(new TileEffect{Source=actor,Cell=cell,Kind="radiation",
                                Until=tick+EffectDurationTicks(V(actor,"jazar-front-row","duration",3))});
                            contaminatedRow.Add(cell);
                        }
                        if(contaminatedRow.Count>0)AreaEffect?.Invoke(actor.Unit,"jazar-front-row",contaminatedRow.ToArray());
                        AbilityUsed?.Invoke(actor.Unit,"jazar-front-row");
                    });
                if (Has(actor, "suki-opening-shield") && !Has(actor,"suka-opening-shield"))
                    PrepareOpeningFlash(actor,"suki-opening-shield",() => OpenFishShields(actor));
                if (Has(actor, "trimol-opening-boulder"))
                    PrepareOpeningFlash(actor,"trimol-opening-boulder",() => {
                        actor.Attacks = N(actor,"trimol-boulder","every",3)-1;
                        AbilityUsed?.Invoke(actor.Unit,"trimol-opening-boulder");
                    });
                if (Has(actor,"robtron-unshakable"))
                    PrepareOpeningFlash(actor,"robtron-unshakable",() => {
                        robtronOpeningImmunity[actor] = tick + EffectDurationTicks(V(actor,"robtron-unshakable","duration",15));
                        AbilityUsed?.Invoke(actor.Unit,"robtron-unshakable");
                    });
            }
            foreach (ActorClock actor in actors.ToList())
                if (Has(actor, "aky-opening-flight")) PrepareOpeningFlight(actor);
            BeginWhelpSupport();
            BeginWhelpFieldCore();
            ResolveTileEffects();
        }
        private void EndDocumentedCombat()
        {
            ClearOpeningFlashes();
            EndEronyaCombat();
            ClearPokrakBubbles();
            ClearFishShields();
            ClearHealingRoses();
            ClearControlMotions();
            foreach(var actor in actors)
            {
                if(actor.Unit!=null)
                {
                    actor.Unit.EndFlight();
                    actor.Unit.IsOpeningEnergyBlocked = actor.Unit.IsSleeping = false;
                }
                actor.SleepStarted = false;
                actor.StunRetargetPending = false;
                ClearTaunt(actor, false);
            }
            foreach (ActorClock actor in actors)
                if (actor.Unit != null && actor.Unit.IsAlive && Has(actor, "blotan-steal")) CurrencyStolen?.Invoke(actor.Unit.Side, N(actor, "blotan-steal", "coins", 2));
        }
        private void ExecuteDocumentedTick()
        {
            tick++;
            TickForcedPushes();
            SyncCombatResets();
            ExpireHymalFocus();
            TickOpeningFlashes();
            TickRuleEffects();
            TickAttackSlowExpiry();
            TickJazzySlowVisuals();
            TickEronyaCombat();
            CompleteMovementSteps();
            CompleteRevivals();
            // Expiry happens before periodic damage scheduled for this same tick.
            TickFishShields();
            ReleaseDefeatedTargets();
            TickStatuses();
            TickRoseHaste();
            TickPokrakBubbles();
            TickKazuruEffects();
            ResolveControlMotions();
            ResolveTileEffects();
            ResolveFlowerCasts();
            ResolveAbilityPreparations();
            ResolveHealingRoses();
            ResolveFishFlights();
            ResolveFlyingCones();
            TickWhelpFieldCore();
            TickMikoAttachments();
            TrackTargetRange();
            using var movesLease = ListPool<BoardMovementIntent>.Get(out var moves);
            using var movingLease = ListPool<ActorClock>.Get(out var moving);
            for(int actorIndex=0,actorCount=actors.Count;actorIndex<actorCount;actorIndex++)
            {
                ActorClock actor=actors[actorIndex];
                BattleUnit unit = actor.Unit;
                if(EronyaOwns(actor)){EronyaAct(actor,moves,moving);continue;}
                AdvanceStorm(actor);
                if(unit!=null&&unit.IsAlive&&!FinishEnergySuper(actor))continue;
                // Opening projectiles, shields, teleports and timed healing above keep advancing.
                // Only ordinary actions wait; a longer individual ability never extends this window.
                if (tick <= openingWindowTicks) continue;
                if (IsTravelling(actor) || OpeningFlashBusy(actor)) continue;
                if (unit == null || !unit.IsAlive || unit.IsPassiveTrainingTarget || unit.IsBeingPushed || unit.IsFlying || unit.IsBeingPulled || actor.DashUntilTick > tick || actor.PullUntilTick > tick || actor.StunUntil > tick || (actor.SleepStarted && V(actor, "tokoro-sleep", "blockActions", 1f) > 0) || (actor.SummonKind == "flower" || actor.SummonKind == BrolReworkDefinition.Tree) || actor.FlowerCastDueTick > 0 || actor.EnergyCastDue > 0 || actor.AbilityMotionUntil > tick || PreparingBoulder(actor)) continue;
                // Finish the two-ring release before a newly charged Super or another action.
                if (PreparingKazuruBurst(actor)) continue;
                // Decide the action from the energy available before that action starts.
                // A basic attack may fill the bar below, but it cannot turn itself into a Super.
                bool superReadyAtActionStart = IsEnergyAbilityReady(actor);
                // Flo retries charged summons every tick, independently of targets and cooldowns.
                if ((Id(actor) == "stein" || Id(actor) == "flo" || Id(actor) == "rosie" || Id(actor) == "suki" || Id(actor) == "pokrak" || Id(actor) == "kazuru") && tick>=actor.SuperRecoveryUntil && superReadyAtActionStart && TryEnergyAbility(actor, null)) continue;
                bool movementDeferred = IsMovementRetryDeferred(actor);
                if (tick < actor.NextAttack && tick < actor.NextMove && !movementDeferred) continue;
                using var targetsLease = ListPool<BattleUnit>.Get(out var targets);
                CollectEnemies(actor, targets);
                BattleUnit taunter = GetTauntTarget(actor);
                if (taunter != null) SetTarget(actor, taunter);
                CombatTargetSelection selection = movementDeferred ? CombatTargetSelection.NoTarget(unit) : FollowOrAcquireTarget(actor, targets);
                if (!movementDeferred && selection.Status == CombatTargetSelectionStatus.NoTarget) DeferMovementRetry(actor);
                // A ready boulder can acquire a target outside normal basic range.
                if (Id(actor) == "trimol" && (actor.Attacks + 1) % N(actor, "trimol-boulder", "every", 3) == 0 && tick >= actor.NextAttack)
                {
                    int reach = N(actor, "trimol-boulder", "range", 10);
                    var victim = taunter ?? targets.FirstOrDefault(t => Distance(unit.CurrentCell, t.CurrentCell) <= reach);
                    if (victim != null && Distance(unit.CurrentCell, victim.CurrentCell) <= reach)
                    {
                        QueueBasicAttack(actor, victim);
                        continue;
                    }
                }
                if (tick >= actor.NextAttack && superReadyAtActionStart && TryEnergyAbility(actor, selection.Target)) continue;
                if (selection.Status == CombatTargetSelectionStatus.WaitingForArrival)
                { ClearMovementRetry(actor); unit.SetState(UnitState.Idle); continue; }
                if (selection.Status == CombatTargetSelectionStatus.ReadyToAttack && tick >= actor.NextAttack)
                { if (!IsPinnyEscalation(actor)) QueueBasicAttack(actor, selection.Target); }
                else if (selection.Status == CombatTargetSelectionStatus.MoveRequested && tick >= actor.NextMove && actor.RootUntil <= tick && !FullMovementSlow(actor))
                {
                    actor.ResumeBuguiAttack=actor.ResumeCountedAttack=false;
                    unit.AttackWindupOverride=-1;
                    moves.Add(new BoardMovementIntent(unit, selection.AttackCell)); moving.Add(actor);
                }
                else unit.SetState(UnitState.Idle);
            }
            List<BoardMovementResult> results = BoardMovementResolver.ReserveMovement(board, moves);
            FilterIncomingMeleeMoves(moves, moving, results);
            for (int i = 0; i < results.Count; i++)
            {
                ActorClock actor = moving[i];
                if (results[i].Status != BoardMovementStatus.Reserved) { DeferMovementRetry(actor); continue; }
                ClearMovementRetry(actor);
                actor.NextMove = tick + (EronyaOwns(actor)?EronyaMoveTicks(actor):LegacyMoveTicks(actor));
                actor.NextAttack = Mathf.Max(actor.NextAttack, actor.NextMove);
                BeginMovementStep(actor);
            }
            ResolveTileEffects();
            ResolveBoulders();
            TickMartioFlights();
            ValidateAttackReleases();
            TickGumGifts();
            ResolveDocumentedImpacts();
            ResolveJazzyBarrels();
            EndTickEronyaCombat();
            ResolveSukaConsumptionEvents();
            ResolveDocumentedDeaths();
            EronyaFlushPackets();
            ResolveDocumentedDeaths();
            ResolveBrolDeathChains();
            if (EvaluateTeams()) return;
            if (tick >= TimeoutTickLimit) ResolveTimeout();
        }
        private void ClearTaunt(ActorClock actor, bool restoreTarget)
        {
            if (restoreTarget && actor.LockedTarget == actor.TauntTarget && actor.TauntTarget != null)
            {
                actor.LockedTarget = actor.TargetBeforeTaunt;
                if (actor.LockedTarget != null) actor.TargetResetVersion = actor.LockedTarget.CombatResetVersion;
            }
            actor.TauntTarget = actor.TargetBeforeTaunt = null;
            actor.TauntUntil = 0;
            if (actor.Unit != null) actor.Unit.IsTaunted = false;
        }
        private void UpdateTaunts()
        {
            foreach (ActorClock actor in actors)
            {
                if (!ReferenceEquals(actor.TauntTarget, null) && GetTauntTarget(actor) == null)
                    ClearTaunt(actor, true);
            }
        }
        private BattleUnit GetTauntTarget(ActorClock actor)
        {
            BattleUnit target = actor.TauntTarget;
            return actor.Unit != null && actor.Unit.IsAlive && tick < actor.TauntUntil && !RuleBlocks(actor,RuleEffectId.Taunt) &&
                target != null && target.IsAlive && !target.IsReviving && target.isActiveAndEnabled &&
                target.Side != actor.Unit.Side && !IsInvisible(target) &&
                target.CombatResetVersion == actor.TaunterResetVersion &&
                CombatTargetSelector.IsValidBoardPlacement(board, target) ? target : null;
        }
        private BattleUnit PrimaryAttackTarget(ActorClock actor, BattleUnit selected) => GetTauntTarget(actor) ?? selected;
        private void RedirectPreparingAttack(ActorClock actor, BattleUnit taunter, bool includeReleaseTick = false)
        {
            // Only uncommitted primary attacks restart. Released projectiles, bounces,
            // ongoing dashes, summoned flowers and timed buffs keep their own lifecycle.
            var preparing = pending.Where(impact => impact.Source == actor && !impact.Secondary &&
                (impact.ReleaseTick > tick || (includeReleaseTick && !impact.RangeValidated && impact.ReleaseTick == tick)) && impact.Target != taunter).ToList();
            if (preparing.Count == 0) return;
            bool retrySuper = preparing.Any(impact => impact.Super) && !actor.Unit.IsEnergyLocked;
            BoardCell flowerCell = actor.FlowerCastCell;
            int flowerDue = actor.FlowerCastDueTick;
            if (retrySuper) { actor.SuperRecoveryUntil = 0; actor.NextMove = tick + 1; }
            InterruptAttack(actor);
            // Flo may already be planting while an older basic is still preparing.
            // Cancel that basic without cancelling or delaying the independent summon.
            if (flowerDue > tick)
            {
                actor.FlowerCastCell = flowerCell;
                actor.FlowerCastDueTick = flowerDue;
                actor.NextMove = flowerDue + 1;
                actor.NextAttack = Mathf.Max(flowerDue + 1, actor.SuperRecoveryUntil);
                FlowerCastStarted?.Invoke(actor.Unit, flowerCell, (flowerDue - tick) * TickDuration);
            }
            // A cancelled targeted Super did not land or release. Retry it after moving
            // into legal range; AddEnergy clamps the refund to one full energy bar.
            if (retrySuper) actor.Unit.AddEnergy(actor.Unit.BaseStats.EnergyMax);
        }
        private BoardCell[] AreaCells(BoardCell center, float radius, bool cross = false)
        {
            if (center == null) return Array.Empty<BoardCell>();
            return board.GetAllCells().Where(cell => Distance(center, cell) <= radius &&
                (!cross || cell.X == center.X || cell.Y == center.Y)).ToArray();
        }
        private void PulseTaunt(ActorClock source)
        {
            if (!Has(source, "bugaloo-reflect")) return;
            BoardCell[] cells = ResolveAbilityArea(source,"bugaloo-reflect",source.Unit.CurrentCell,
                AreaCells(source.Unit.CurrentCell, V(source, "bugaloo-reflect", "radius", 2f)));
            float duration = V(source, "bugaloo-reflect", "tauntDuration", V(source, "bugaloo-reflect", "duration", 3f));
            if (duration > 0)
                foreach (BattleUnit enemy in Enemies(source).Where(unit => cells.Contains(unit.CurrentCell)))
                {
                    ActorClock victim = Clock(enemy);
                    if(EronyaOwns(victim))
                    {EronyaApplyStatus(source,victim,EronyaStatusKind.Taunt,"bugaloo-taunt",1,EffectDurationTicks(duration));continue;}
                    if (RuleBlocks(victim,RuleEffectId.Taunt)) continue;
                    int until = tick + FrenzyDuration(RuleEffectId.Taunt, EffectDurationTicks(duration));
                    if (until <= tick) continue;
                    if (victim.TauntUntil >= until && GetTauntTarget(victim) != null) continue;
                    if (victim.TauntTarget == null) victim.TargetBeforeTaunt = victim.LockedTarget;
                    victim.TauntTarget = source.Unit;
                    victim.TaunterResetVersion = source.Unit.CombatResetVersion;
                    victim.TauntUntil = until;
                    victim.Unit.IsTaunted = true;
                    SetTarget(victim, source.Unit);
                    RedirectPreparingAttack(victim, source.Unit);
                }
            if (!HasEditedArea(source,"bugaloo-reflect")) AreaEffect?.Invoke(source.Unit, "bugaloo-taunt", cells);
        }
        private static void SetTarget(ActorClock actor, BattleUnit target)
        { actor.LockedTarget = target; actor.TargetResetVersion = target.CombatResetVersion; actor.TargetReactionUntil=0;actor.TargetWasInRange=false; }
        private void QueueImpact(ActorClock actor, BattleUnit target, int damage, string effect = null, bool super = false, int delay = -1, bool critical = false, bool secondary = false)
            => ScheduleImpact(actor, target, damage, null, effect, super, delay, critical, secondary);

        private void ScheduleImpact(ActorClock actor, BattleUnit target, int damage, BasicEnergyCredit energy,
            string effect, bool super = false, int delay = -1, bool critical = false, bool secondary = false)
        {
            if (target == null) return;
            int preparation=super&&IsInstantRay(actor.Unit)?0:delay>=0?Mathf.Max(0,delay):AbilityTiming.Ticks(GetAttackWindup(actor.Unit));
            pending.Add(new PendingImpact { Source = actor, Target = target, Damage = damage, Effect = effect, Super = super, Critical = critical, Secondary = secondary, RequiresRange=true,
                PreciseDamage=EronyaOwns(actor)&&!super?(decimal?)EronyaRawBasicDamage(actor):null,
                SourceResetVersion=actor.Unit.CombatResetVersion,TargetResetVersion=target.CombatResetVersion,BasicSequence=actor.Attacks,BasicEnergy=energy,
                ReleaseTick=tick+preparation,Projectile=actor.Unit.BaseStats.AttackRange>1,
                DueTick=tick+preparation+AbilityTiming.Ticks(GetProjectileTravelTime(actor.Unit,target)) });
            PublishAttackPresentation(actor,target,effect,super);
        }
        private int BasicDamage(ActorClock actor)=>BasicDamageFrom(actor,actor.Unit.BaseStats.Attack);
        private int BasicDamageFrom(ActorClock actor,int baseDamage) => Mathf.Max(0,Mathf.RoundToInt((float)RuleDamage(actor,baseDamage,actor.DamageBonus+(actor.ExternalDamageUntil>tick?actor.ExternalDamageBonus:0),(decimal)(actor.DamageMultiplier+(actor.ExternalDamageUntil>tick?actor.ExternalDamageMultiplier-1:0)))));
        private void QueueBasicAttack(ActorClock actor, BattleUnit target)
        {
            if(EronyaState(actor).AttackBlocked.Active(tick))return;
            target = PrimaryAttackTarget(actor, target);
            CommitBasicAttackTarget(actor, target);
            bool resume = Id(actor) == "bugui" && actor.ResumeBuguiAttack;
            bool counted = resume && actor.ResumeCountedAttack;
            actor.ResumeBuguiAttack=actor.ResumeCountedAttack=false;
            actor.Unit.AttackWindupOverride=actor.PrepareFirstBasic?AbilityTiming.Ticks(actor.Unit.BaseStats.AttackWindup / FrenzyAttackRate)*TickDuration:resume?0:-1;
            actor.PrepareFirstBasic=false;actor.Unit.ActionAbilityEffect=null;
            actor.LastBasicTick = tick;
            if (!counted) actor.Attacks++;
            int nextBasicBonus=actor.NextBasicBonus;int damage = BasicDamage(actor) + nextBasicBonus; actor.NextBasicBonus = 0;
            string id = Id(actor), effect = id;
            actor.Unit.AttackPhaseSpeed = FrenzyAttackRate;
            if(id=="legionario"||Id(actor)=="jabalinero"||ProtectoraAttackSpeed(actor)>0)
            {
                actor.Unit.AttackPhaseSpeed=AttackSpeed(actor);
                actor.Unit.AttackWindupOverride=AbilityTiming.Ticks(actor.Unit.BaseStats.AttackWindup/actor.Unit.AttackPhaseSpeed)*TickDuration;
            }
            if(id=="popow" && Has(actor,"popow-sweep") && actor.Attacks % N(actor,"popow-sweep","every",3)==0){effect="popow-hook";damage=BasicDamageFrom(actor,N(actor,"popow-sweep","damage",5))+nextBasicBonus;}
            bool critical=id == "atong" && (Has(actor, "robtron-perfect-strike") || actor.Attacks % N(actor, "robtron-alternating-critical", "every", 2) == 0);
            if (critical)
                damage = Mathf.RoundToInt(damage * (Has(actor, "robtron-critical-force") ? V(actor, "robtron-critical-force", "damagePercent", 200f)/100f : V(actor, "robtron-alternating-critical", "damagePercent", 150f)/100f));
            string special=critical?"robtron-alternating-critical":id=="tsu"&&actor.Attacks%N(actor,"tsu-root","every",3)==0?"tsu-root":null;
            if(special!=null)
            {
                if(AbilityTiming.HasPhases(actor.Unit.BaseStats,special))
                {
                    actor.Unit.ActionAbilityEffect=special;
                    actor.Unit.AttackWindupOverride=AbilityTiming.Cast(actor.Unit.BaseStats,special);
                    ReserveAbilityMotion(actor,special);
                }
                damage=AbilityTiming.Damage(actor.Unit.BaseStats,critical&&Has(actor,"robtron-critical-force")?"robtron-critical-force":special,damage);
            }
            if(id=="aky"&&Has(actor,"akryn-draining-spin")&&actor.Attacks%N(actor,"akryn-draining-spin","every",3)==0){effect="akryn-draining-spin";damage=Mathf.Max(0,Mathf.RoundToInt(V(actor,effect,"damage",5)));AbilityUsed?.Invoke(actor.Unit,effect);}
            if (id == "trimol" && actor.Attacks % N(actor, "trimol-boulder", "every", 3) == 0) QueueBoulder(actor, target);
            else if (id == "sepora")
            {
                bool stormActive = id == "sepora" && actor.SuperUntil > tick;
                int count = SeloraBasicTargets(actor);
                if(stormActive)QueueSeloraStorm(actor,target);else QueueVolley(actor,target,count,damage,effect,false);
            }
            else if (id == "jabalinero") QueueZarekAttack(actor,target,damage);
            else if (id == "dagata" && EronyaVolkanarStateFor(actor).HiddenBladeReady)
            {
                EronyaVolkanarStateFor(actor).HiddenBladeReady=false;
                int count=Math.Max(1,EronyaVolkanarInt(actor,DagataOpeningEffect,"hitCount",3));
                int gap=Math.Max(1,AbilityTiming.Ticks(V(actor,DagataOpeningEffect,"burstInterval",.1f)));
                int windup=AbilityTiming.Ticks(GetAttackWindup(actor.Unit));
                for(int hit=0;hit<count;hit++)QueueImpact(actor,target,damage,effect,delay:windup+hit*gap);
            }
            else if(CurrentAlvora(actor))QueueAlvoraNote(actor,target,damage);
            else if (id == "martio") QueueMartioAttack(actor, target, damage);
            else if (id == "kazuru" && Has(actor, "kazuru-ring-throw")) QueueKazuruBurst(actor, target, damage);
            else ScheduleImpact(actor, target, damage, NewBasicEnergy(actor), id == "tsu" && actor.Attacks % N(actor, "tsu-root", "every", 3) == 0 ? "tsu-gum" : effect, critical:critical);
            if (id == "tsu" && actor.Attacks % N(actor, "tsu-root", "every", 3) == 0)
                AbilityUsed?.Invoke(actor.Unit, "tsu-root");
            float speed = AttackSpeed(actor);
            int normalWindup = resume ? ToTicks(actor.Unit.BaseStats.AttackWindup / FrenzyAttackRate) : ToTicks(GetAttackWindup(actor.Unit));
            int period = Mathf.Max(normalWindup + BasicAttackTiming.TailTicks(actor.Unit), ToTicks(actor.Unit.BaseStats.AttackInterval / speed));
            if(EronyaOwns(actor))
            {
                // Basic preparation/tails have their own cancellable lock. They must
                // never masquerade as an independently committed ability recovery.
                actor.EronyaBasicMoveReadyTick=actor.NextMove;
                actor.EronyaBasicMotionUntil=tick+normalWindup+BasicAttackTiming.TailTicks(actor.Unit);
            }
            // The resumed action releases now; the following full preparation fits
            // inside its normal period so successive releases retain the same cadence.
            int burst = id == "kazuru" ? KazuruBurstTicks(actor.Unit) : 0;
            actor.NextAttack = tick + burst + (resume ? period - normalWindup : period);
            actor.NextMove = Mathf.Max(actor.NextMove, tick + burst + (resume ? 0 : normalWindup) + BasicAttackTiming.TailTicks(actor.Unit));
            actor.NextAttack=Mathf.Max(actor.NextAttack,actor.AbilityMotionUntil,actor.EronyaBasicMotionUntil);
            actor.NextMove=Mathf.Max(actor.NextMove,actor.AbilityMotionUntil,actor.EronyaBasicMotionUntil);
            actor.Unit.SetState(UnitState.Attacking);
        }
        private void QueueVolley(ActorClock actor, BattleUnit primary, int count, int damage, string effect, bool super = false)
        {
            primary = PrimaryAttackTarget(actor, primary);
            List<BattleUnit> targets = Enemies(actor, true); targets.Remove(primary); targets.Insert(0, primary);
            if (Id(actor) == "sepora") count = Mathf.Min(count, targets.Count);
            var energy = super ? null : NewBasicEnergy(actor);
            for (int i = 0; i < count; i++) ScheduleImpact(actor, targets[i % targets.Count], damage, energy, effect, super, secondary: i > 0);
        }
        private static bool IsEnergyAbilityReady(ActorClock actor)
        {
            BattleUnit unit = actor?.Unit;
            return unit != null && !unit.IsEnergyLocked && unit.BaseStats.EnergyMax > 0 &&
                unit.Energy + .001f >= unit.BaseStats.EnergyMax;
        }
        // Storm pulses are Super effects: they do not count as basics, gain energy,
        // or consume the first-hit preparation reserved for after the Super.
        void AdvanceStorm(ActorClock actor)
        {
            if(Id(actor)!="sepora"||actor.Unit==null||!actor.Unit.IsAlive||actor.SuperUntil<=tick||
                actor.EnergyCastDue>0||actor.NextStormPulse>tick||actor.StunUntil>tick||actor.Unit.IsFlying||actor.Unit.IsBeingPulled)return;
            if(!QueueSeloraStorm(actor))return;
            actor.Unit.AttackWindupOverride=-1;
            actor.NextStormPulse=tick+StormPeriod(actor);
        }
        int StormPeriod(ActorClock actor)=>ToTicks(actor.Unit.BaseStats.AttackInterval/AttackSpeed(actor));
        private bool TryEnergyAbility(ActorClock actor, BattleUnit target, bool releasing = false)
        {
            BattleUnit unit = actor.Unit;
            if(actor.EnergySuperActive&&!releasing)return false;
            if (!IsEnergyAbilityReady(actor)) return false;
            target = PrimaryAttackTarget(actor, target);
            string id = Id(actor);
            if(id=="sepora"){var candidates=SeloraStormTargets(actor);if(candidates.Count==0)return false;if(!candidates.Contains(target))target=candidates[0];}
            string ability = AbilityTiming.Effect(id+"-super");
            if(id=="stein"&&StenkoTargets(actor).Length==0)return false;
            int cast = AbilityTiming.Ticks(AbilityTiming.Cast(unit.BaseStats,ability));
            if (!releasing && cast>0 && (id=="anuik"||id=="sepora"||id=="bugaloo"||id=="kayon"||id=="popow"||id=="rosie"||id=="suki"||id=="pokrak"||id=="kazuru"||id=="stein"||id=="jazar"))
            {
                if(id=="sepora"&&!SeloraStormTargets(actor).Contains(target))return false;
                if(id=="kayon"&&(WudoSummonCount(actor)==0||FindWudoDollCell(actor)==null))return false;
                if(id=="jazar"&&JazzyBarrelCells(actor).Length==0)return false;
                if(id=="anuik"&&!CanCreateAnikuClone(actor))return false;
                if(id=="popow"&&Enemies(actor).Count==0)return false;
                actor.EnergyCastDue=tick+cast;actor.EnergyCastTarget=target;
                actor.EnergyCastTargetVersion=target==null?0:target.CombatResetVersion;
                unit.ClearEnergy();unit.IsEnergyLocked=true;unit.SetState(UnitState.Attacking);
                ReserveAbilityMotion(actor,ability);ReserveSuperRecovery(actor);AbilityUsed?.Invoke(unit,id+"-super");
                return true;
            }
            if (id == "flo")
            {
                BoardCell front = FindFlowerCell(unit);
                if (front == null) return false;
                int castTicks = cast;
                actor.FlowerCastCell = front;
                actor.FlowerCastDueTick = tick + castTicks;
                actor.NextAttack = actor.NextMove = actor.FlowerCastDueTick + 1;
                unit.SetState(UnitState.Attacking);
                unit.ClearEnergy();
                ReserveSuperRecovery(actor);
                AbilityUsed?.Invoke(unit, "flo-super");
                FlowerCastStarted?.Invoke(unit, front, castTicks * TickDuration);
                ReserveAbilityMotion(actor,ability);
                if(castTicks==0)ResolveFlowerCasts();
                lastChangeTick = tick;
                return true;
            }
            else if (id == "anuik") {if(!CreateAnikuClone(actor))return false;}
            else if (id == "suki") LaunchFishShields(actor);
            else if (id == "pokrak") CastPokrakBubbles(actor);
            else if (id == "kazuru") CastKazuruRings(actor);
            else if (id == "rosie") {whelpEnergyTransactions.Add(actor);LaunchHealingRose(actor);}
            else if (id == "stein") {if(!CastStenkoLightning(actor))return false;}
            else if (id == "kayon")
            {
                int spawned = 0, count = WudoSummonCount(actor);
                for (int i = 0; i < count; i++) { BoardCell cell = FindWudoDollCell(actor); if (cell == null) break; Spawn(actor, cell, "dummy"); spawned++; }
                if (spawned == 0) return false;
            }
            else if (id == "bugaloo")
            {
                actor.SuperUntil = tick + EffectDurationTicks(V(actor, "bugaloo-reflect", "duration", 3f));
                actor.SuperDefenseUntil = FrenzyExpiry(RuleEffectId.ReductionShield, actor.SuperUntil);
                unit.IsEnergyLocked = true;
                unit.IsReflecting = Has(actor, "bugaloo-reflect");
                unit.IsProtected = Has(actor, "bugaloo-protection");
                CastBugrumTaunt(actor);
            }
            else if (id == "popow") {whelpEnergyTransactions.Add(actor);if (!Dash(actor)){whelpEnergyTransactions.Remove(actor);return false;} }
            else if (target == null || !target.IsAlive) return false;
            else if (id == "sepora")
            {
                if (id=="hymay"?!CanHymalReach(actor,target):Distance(unit.CurrentCell, target.CurrentCell)>unit.BaseStats.AttackRange) return false;
                actor.SuperUntil = tick + EffectDurationTicks(V(actor, "sepora-storm", "duration", 5f)); unit.IsEnergyLocked = true; actor.LastBasicTick = tick;
                actor.NextStormPulse=tick+StormPeriod(actor);
                StartSeloraStorm(actor);QueueSeloraStorm(actor,target);
            }
            else if(id=="jazar"){if(!SpawnJazzyBarrels(actor))return false;}
            else if (id == "tauris" || id == "tokoro" || id == "hymay" || id == "gochan" || id == "atori")
            {
                if (id=="hymay"?!CanHymalReach(actor,target):Distance(unit.CurrentCell, target.CurrentCell)>unit.BaseStats.AttackRange) return false;
                int castTicks = cast;
                unit.AttackWindupOverride=cast*TickDuration;
                QueueImpact(actor, target, id == "hymay"?N(actor,HymalReworkDefinition.Main,"damage",8):id == "atori"?Mathf.RoundToInt(V(actor,"baltrik-stunning-headbutt","damage",7)):id == "gochan" ? Mathf.RoundToInt(V(actor, GocharReworkDefinition.Main, "damage", 20f)) : AbilityTiming.Damage(unit.BaseStats,ability,BasicDamage(actor)), id + "-super", true, delay: castTicks);
                actor.NextAttack = actor.NextMove = tick + castTicks + 1;
            }
            else return false;
            if(id!="tauris"&&id!="tokoro"&&id!="hymay"&&id!="gochan"&&id!="atori")EmitCombatSound(unit,"superCast");
            unit.ClearEnergy(); FlushWhelpEnergy(actor); if(id=="jazar")CreditWhelpEnergy(actor,N(actor,JazzyReworkDefinition.Main,"recharge",2)); if(id=="pokrak")RefundPokrakEnergy(actor); if(id=="gochan")CreditWhelpEnergy(actor,Mathf.RoundToInt(V(actor,GocharReworkDefinition.Main,"recharge",2))); actor.NextAttack = Mathf.Max(actor.NextAttack, tick + ToTicks(GetAttackWindup(unit)) + 1);
            if (id == "sepora") actor.NextAttack = tick + StormPeriod(actor);
            ReserveSuperRecovery(actor);
            actor.NextMove = Mathf.Max(actor.NextMove, actor.NextAttack);
            if(!releasing) { ReserveAbilityMotion(actor,ability); AbilityUsed?.Invoke(unit, id+"-super"); }
            actor.NextMove=Mathf.Max(actor.NextMove,actor.AbilityMotionUntil);
            actor.NextAttack=Mathf.Max(actor.NextAttack,actor.AbilityMotionUntil);
            lastChangeTick = tick; return true;
        }
        private static bool Free(BoardCell cell) => cell != null && !cell.IsBlocked && cell.OccupiedBy == null && cell.ReservedBy == null;
        private BoardCell FindFlowerCell(BattleUnit unit)
        {
            if (unit?.CurrentCell == null) return null;
            BoardCell front = board.GetCell(unit.CurrentCell.X, unit.CurrentCell.Y + Forward(unit));
            return Free(front) ? front : board.GetAllCells().Where(Free)
                .OrderBy(c => RingDistance(unit.CurrentCell, c)).ThenBy(c => Distance(unit.CurrentCell, c))
                .ThenBy(c => c.Y * -Forward(unit)).ThenBy(c => c.X).FirstOrDefault();
        }
        private static void CancelFlowerCast(ActorClock actor)
        {
            actor.FlowerCastDueTick = 0;
            actor.FlowerCastCell = null;
        }
        private void ResolveFlowerCasts()
        {
            foreach (ActorClock actor in actors.ToList())
            {
                if (actor.FlowerCastDueTick == 0) continue;
                if (actor.Unit == null || !actor.Unit.IsAlive || !actor.Unit.isActiveAndEnabled || actor.StunUntil > tick)
                { CancelFlowerCast(actor); continue; }
                if (tick < actor.FlowerCastDueTick) continue;
                // Another unit may have stepped onto the planned cell during extraction.
                BoardCell destination = Free(actor.FlowerCastCell) ? actor.FlowerCastCell : FindFlowerCell(actor.Unit);
                if (destination == null) continue;
                CancelFlowerCast(actor);
                EmitCombatSound(actor.Unit,"superCast");
                Spawn(actor, destination, "flower");
                actor.NextMove = Mathf.Max(tick+1,actor.AbilityMotionUntil);actor.NextAttack = Mathf.Max(actor.NextMove,actor.SuperRecoveryUntil);
                actor.Unit.SetState(UnitState.Idle);
            }
        }
        private bool Reposition(ActorClock actor, BoardCell cell, bool forced = false)
        {
            if(forced&&EronyaOwns(actor)&&Id(actor)=="arboreo")return false;
            if (actor.Unit.CurrentCell == null || !Free(cell) || (forced && (actor.Unit.IsFlying || RuleBlocks(actor,RuleEffectId.Push) || actor.RootUntil > tick))) return false;
            BoardCell from = actor.Unit.CurrentCell;
            if (!board.TryRepositionUnit(actor.Unit, cell)) return false;
            actor.Unit.EndPush();
            CancelMovementStep(actor);
            if(forced)InterruptAttack(actor);
            actor.LastCell = cell; actor.NextAttack = Mathf.Max(actor.NextAttack, tick + 1);
            lastChangeTick = tick; Moved?.Invoke(actor.Unit, from, cell); return true;
        }
        private void MoveAlongColumn(ActorClock actor, int amount)
        {
            BoardCell origin = actor.Unit.CurrentCell;
            int end = Mathf.Clamp(origin.Y + amount, 0, BoardManager.Height - 1), direction = amount < 0 ? -1 : 1;
            for (int y = end; y != origin.Y; y -= direction)
                if (Reposition(actor, board.GetCell(origin.X, y))) break;
        }
        private List<BoardCell> Line(BoardCell from, BoardCell to, int maxDistance)
        {
            var result = new List<BoardCell>();
            int dx = to.X - from.X, dy = to.Y - from.Y, steps = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
            if (steps == 0) return result;
            for (int i = 1; i <= maxDistance; i++)
            {
                BoardCell cell = board.GetCell(from.X + Mathf.RoundToInt(dx * i / (float)steps), from.Y + Mathf.RoundToInt(dy * i / (float)steps));
                if (cell == null) break; if (!result.Contains(cell)) result.Add(cell);
            }
            return result;
        }
        private bool Dash(ActorClock actor)
        {
            BattleUnit farthest = GetTauntTarget(actor) ?? Enemies(actor).OrderByDescending(u => Distance(actor.Unit.CurrentCell, u.CurrentCell)).ThenBy(u => u.UnitId, StringComparer.Ordinal).FirstOrDefault();
            if (farthest == null) return false;
            BoardCell origin = actor.Unit.CurrentCell, target = farthest.CurrentCell;
            BoardCell landing = FindDashLanding(origin, target);
            float width = Mathf.Max(.1f, V(actor, "popow-dash", "width", 1f));
            int travelTicks = ToTicks(V(actor, "popow-dash", "travelDuration", .38f));
            actor.DashUntilTick = tick + travelTicks;
            var dash = new TravellingDash { Source = actor, From = origin.Coordinates, Through = target.Coordinates,
                To = landing.Coordinates, Start = tick, LastTick = tick, Duration = travelTicks,
                Version = actor.Unit.CombatResetVersion, Width = width };
            travellingDashes.Add(dash);
            DashStarted?.Invoke(actor.Unit, origin, target, landing, width, travelTicks * TickDuration);
            SweepDashContacts(dash, tick, tick);
            Reposition(actor, landing);
            // Match presentation: a later attack interruption also ends the moving aura.
            // Capture after the initial movement so departure cannot cancel its own dash.
            dash.AttackVersion = actor.Unit.AttackResetVersion;
            SetTarget(actor, farthest);
            actor.NextAttack = actor.NextMove = tick + travelTicks + 1;
            return true;
        }
        private BoardCell FindDashLanding(BoardCell origin, BoardCell target)
        {
            int dx = target.X - origin.X, dy = target.Y - origin.Y;
            int distance = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
            // Continue through the selected opponent, rather than stopping on its near side.
            for (int step = distance + 1; step <= distance + BoardManager.Height; step++)
            {
                BoardCell candidate = board.GetCell(origin.X + Mathf.RoundToInt(dx * step / (float)distance), origin.Y + Mathf.RoundToInt(dy * step / (float)distance));
                if (candidate == null) break;
                if (Free(candidate)) return candidate;
            }
            // At a board edge, prefer the closest cell on the far half-plane, then the side.
            // A full board safely returns to the vacated origin after crossing the target.
            return board.GetAllCells().Where(Free)
                .OrderBy(c => (c.X - target.X) * dx + (c.Y - target.Y) * dy < 0 ? 1 : 0)
                .ThenBy(c => RingDistance(c, target))
                .ThenBy(c => Mathf.Abs((c.X - target.X) * dy - (c.Y - target.Y) * dx))
                .ThenBy(c => c.Y).ThenBy(c => c.X).FirstOrDefault() ?? origin;
        }
        private static float DistanceToSegmentSquared(Vector2 point, Vector2 from, Vector2 to)
        {
            Vector2 delta = to - from;
            float t = delta.sqrMagnitude > .00001f ? Mathf.Clamp01(Vector2.Dot(point - from, delta) / delta.sqrMagnitude) : 0;
            return (point - (from + delta * t)).sqrMagnitude;
        }
        private void QueueBoulder(ActorClock actor, BattleUnit target, string timing="trimol-boulder", bool released=false)
        {
            if(!released)
            {
                ReserveAbilityMotion(actor,timing);AbilityUsed?.Invoke(actor.Unit,timing);
                int delay=AbilityTiming.Ticks(AbilityTiming.Cast(actor.Unit.BaseStats,timing));
                if(delay>0){preparedBoulders.Add(new PreparedBoulder{Source=actor,Target=target,Due=tick+delay,Reset=actor.Unit.AttackResetVersion,Timing=timing});return;}
            }
            BoardCell origin = actor.Unit.CurrentCell;
            BoardCell end = target?.CurrentCell ?? board.GetCell(origin.X, actor.Unit.Side == BoardSide.Blue ? 0 : 9);
            if (end == origin) return;
            List<BoardCell> path = Line(origin, end, N(actor, "trimol-boulder", "travelRange", 10));
            int stepTicks=ToTicks(1f/actor.Unit.BaseStats.ProjectileSpeed);
            if (path.Count > 0) {EmitCombatSound(actor.Unit,"basicLaunch");BoulderRolled?.Invoke(actor.Unit, origin, path[path.Count-1], path.Count * stepTicks * TickDuration);}
            boulders.Add(new RollingBoulder { Source = actor, Path = path, NextTick = tick + stepTicks, StepTicks=stepTicks,
                Damage = Mathf.Max(0, Mathf.RoundToInt(V(actor, "trimol-boulder", "damageOverride", 10)
                    + (Has(actor, "trimol-heavy-boulder") ? V(actor, "trimol-heavy-boulder", "bonusDamage", 10) : 0))) });
        }
        private void ResolveBoulders()
        {
            foreach (var rock in boulders.ToList())
            {
                if (tick < rock.NextTick) continue;
                if (rock.Index < rock.Path.Count)
                {
                    var enemy = rock.Path[rock.Index++].OccupiedBy as BattleUnit;
                    if (enemy != null && enemy.IsAlive && enemy.Side != rock.Source.Unit.Side && rock.Hit.Add(enemy))
                        pending.Add(new PendingImpact { Source = rock.Source, Target = enemy, Damage = rock.Damage, Effect = "boulder", DueTick = tick });
                }
                rock.NextTick+=rock.StepTicks;
                if (rock.Index >= rock.Path.Count) boulders.Remove(rock);
            }
        }
        public static IReadOnlyList<Vector2Int> SweepCells(Vector2Int source, Vector2Int target)=>SweepCellsForSides(source,target,2);
        public static IReadOnlyList<Vector2Int> SweepCellsForSides(Vector2Int source, Vector2Int target,int sideCells)
        {
            Vector2Int[] ring = { new Vector2Int(0,-1), new Vector2Int(1,-1), new Vector2Int(1,0), new Vector2Int(1,1), new Vector2Int(0,1), new Vector2Int(-1,1), new Vector2Int(-1,0), new Vector2Int(-1,-1) };
            var direction = new Vector2Int(Math.Sign(target.x-source.x), Math.Sign(target.y-source.y));
            int index = Array.IndexOf(ring, direction);
            if (index < 0) return Array.Empty<Vector2Int>();
            var result=new List<Vector2Int>{source+ring[index]};int extras=Mathf.Clamp(sideCells,0,7);for(int step=1;result.Count<=extras;step++){result.Add(source+ring[(index-step+8)%8]);if(result.Count<=extras)result.Add(source+ring[(index+step)%8]);}return result.Distinct().ToArray();
        }
        private BoardCell[] ImpactAreaCells(PendingImpact impact, out string kind)
        {
            ActorClock actor = impact.Source; BattleUnit target = impact.Target;
            if(impact.Effect=="gochan-super"){kind="gochan-square";return ResolveAbilityArea(actor,GocharAreaEffect(actor),GocharImpactCell(impact),AreaCells(GocharImpactCell(impact),1));}
            if(!impact.Super&&actor.Unit.BaseStats.BasicImpactArea?.IsEdited==true){kind="basic-area";var origin=actor.Unit.BaseStats.BasicImpactAtCaster?actor.Unit.CurrentCell:IsGocharLeaf(impact)?GocharImpactCell(impact):target.CurrentCell;return origin==null?Array.Empty<BoardCell>():AbilityAreaResolver.Resolve(actor.Unit.BaseStats.BasicImpactArea,origin.X,origin.Y,BoardManager.Width,BoardManager.Height).Select(c=>board.GetCell(c.X,c.Y)).ToArray();}
            bool square = impact.Effect == "gochan-super" || (impact.Effect == "gochan" && Has(actor, "gochan-expanded-seal"));
            bool cross = (impact.Effect == "gochan" && !square) || (impact.Effect == "jazar" && Has(actor, "jazar-cross"));
            if(impact.Effect=="akryn-draining-spin"){kind="akryn-draining-spin";return ResolveAbilityArea(actor,"akryn-draining-spin",actor.Unit.CurrentCell,AreaCells(actor.Unit.CurrentCell,Mathf.Max(0,(int)V(actor,"akryn-draining-spin","width",3)/2)));}
            bool sweep = (impact.Effect == "popow-hook") || (impact.Effect == "aky" && Has(actor, "aky-sweep"));
            kind = square ? "gochan-square" : cross ? (impact.Effect == "gochan" ? "gochan-cross" : "jazar-cross") :
                sweep ? (impact.Effect == "popow-hook" ? "popow-sweep" : impact.Effect + "-sweep") : null;
            if (square || cross)
            {
                string areaEffect = impact.Effect == "gochan-super" ? "gochan-seal-burst" :
                    impact.Effect == "jazar" ? "jazar-cross" : square ? "gochan-expanded-seal" : null;
                return ResolveAbilityArea(actor,areaEffect,target.CurrentCell,AreaCells(target.CurrentCell,1,cross));
            }
            if(impact.Effect=="popow-hook"&&actor.Unit.CurrentCell!=null&&target.CurrentCell!=null)return ResolveAbilityArea(actor,"popow-sweep",actor.Unit.CurrentCell,SweepCellsForSides(actor.Unit.CurrentCell.Coordinates,target.CurrentCell.Coordinates,N(actor,"popow-sweep","sideCells",2)).Select(c=>board.GetCell(c.x,c.y)).Where(c=>c!=null),emitEffect:false);
            if (sweep && actor.Unit.CurrentCell != null && target.CurrentCell != null)
                return SweepCells(actor.Unit.CurrentCell.Coordinates, target.CurrentCell.Coordinates)
                    .Select(position => board.GetCell(position.x, position.y)).Where(cell => cell != null)
                    .Concat(new[] { target.CurrentCell }).Distinct().ToArray();
            return Array.Empty<BoardCell>();
        }
        private List<BattleUnit> ImpactTargets(PendingImpact impact, BoardCell[] cells)
        {
            var result = new List<BattleUnit>();
            // The seal super is wholly an area. Basic upgrade splash retains the separate basic hit.
            if (impact.Target.IsAlive && !impact.Target.IsReviving && (impact.Effect!="akryn-draining-spin"||cells.Contains(impact.Target.CurrentCell)) && (impact.Effect != "gochan-super" || !HasEditedArea(impact.Source,GocharAreaEffect(impact.Source)) || cells.Contains(impact.Target.CurrentCell)))
                result.Add(impact.Target);
            foreach (ActorClock other in actors)
                if (other.Unit.IsAlive && other.Unit.Side != impact.Source.Unit.Side &&
                    cells.Contains(other.Unit.CurrentCell) && !result.Contains(other.Unit)) result.Add(other.Unit);
            return result;
        }
        private void ResolveDocumentedImpacts(bool pinnyOnly = false)
        {
            var damage = new Dictionary<BattleUnit, int>();
            var killers = new Dictionary<BattleUnit, ActorClock>();
            var events = new List<Tuple<PendingImpact, BattleUnit, int, bool>>();
            foreach (PendingImpact impact in pending.Where(p => pinnyOnly ? p.PinnyDue > 0 && p.PinnyDue <= pinnyClock : p.PinnyDue == 0 && p.DueTick <= tick).OrderBy(p => p.DueTick).ThenBy(p => p.Source.Unit.UnitId, StringComparer.Ordinal).ToList())
            {
                pending.Remove(impact);
                if (impact.Missed || impact.Target == null || ((!impact.Target.IsAlive || impact.Target.IsReviving)&&!IsGocharLeaf(impact)) || impact.Source.Unit == null) continue;
                if((impact.PinnyDue>0||impact.PreciseDamage.HasValue||IsGocharLeaf(impact))&&(impact.Source.Unit.CombatResetVersion!=impact.SourceResetVersion||
                    impact.Target.CombatResetVersion!=impact.TargetResetVersion))continue;
                BoardCell[] cells = ImpactAreaCells(impact, out string areaKind);
                bool edited = HasEditedArea(impact.Source, impact.Effect=="gochan-super"?GocharAreaEffect(impact.Source):
                    impact.Effect=="jazar"?"jazar-cross":impact.Effect=="gochan"&&Has(impact.Source,"gochan-expanded-seal")?"gochan-expanded-seal":null);
                if (!edited && areaKind != null && cells.Length > 0) AreaEffect?.Invoke(impact.Source.Unit, areaKind, cells);
                if(!impact.Super)WithPushOrigin(impact.PushOrigin,()=>ApplyAuthoredBasicEffects(impact.Source,Clock(impact.Target)));
                foreach (BattleUnit victim in ImpactTargets(impact, cells))
                {
                    ActorClock defender = Clock(victim);
                    if (defender == null || victim.IsFlying || victim.IsProtectedDuringJump || defender.InvulnerableUntil > tick) continue;
                    // Secondary contacts of a melee cleave also require a landed
                    // target. Ground effects, projectiles and spells keep their areas.
                    if(!impact.Super&&!impact.Projectile&&impact.RequiresRange&&victim!=impact.Target&&
                        impact.Source.Unit.BaseStats.AttackRange<=1&&MikoBetweenCells(victim))continue;
                    if((eronyaCombat||impact.PreciseDamage.HasValue)&&EronyaRouteLegacyImpact(impact,defender))continue;
                    bool lethal = impact.Effect == "tauris-super";
                    int raw = lethal ? victim.CurrentHealth : impact.Damage;
                    raw+=PinnyShieldDamage(impact,defender);
                    if (!lethal && impact.Effect != "bugaloo-reflected-moon")
                        raw = Mathf.RoundToInt((float)RuleWeakenedDamage(impact.Source, raw) * OffensiveFactor);
                    int amount = lethal ? victim.CurrentHealth + victim.Shield : impact.Effect == "bugaloo-reflected-moon" ? ReflectedIncoming(defender, raw) : Incoming(defender, raw);
                    damage.TryGetValue(victim, out int previous); damage[victim] = previous + amount; killers[victim] = impact.Source;
                    // Reflected projectiles cannot trigger another reflection.
                    if (impact.Effect != "bugaloo-reflected-moon") QueueReflectedMoon(defender, impact.Source, raw);
                    ApplyHitEffects(impact, defender);
                    events.Add(Tuple.Create(impact, victim, amount, lethal));
                }
                if (impact.Effect == "anuik" && Has(impact.Source, "anuik-bounce"))
                    QueueAnuikBounce(impact);
            }
            // Apply all simultaneous HP changes before callbacks and elimination resolution.
            foreach (var hit in damage)
            {
                ActorClock defender = Clock(hit.Key);
                int shieldBefore = hit.Key.Shield;
                int amount = AbsorbCombatShield(hit.Key, hit.Value);
                int applied = ApplyCombatDamage(defender, amount);
                if (applied > 0 || hit.Key.Shield < shieldBefore) { lastChangeTick = tick; defender.LastDamager = killers[hit.Key].Unit; }
                if (applied > 0 && Id(defender) != "suki" && Id(defender) != "pokrak") hit.Key.AddEnergy(hit.Key.BaseStats.EnergyOnDamage);
            }
            foreach (var hit in events)
            {
                if (hit.Item3 > 0)
                {
                    PinnyLandedBasic(hit.Item1);
                    if(hit.Item1.Effect=="tauris-super")CreditWhelpEnergy(hit.Item1.Source,V(hit.Item1.Source,"tauris-execute","recharge",10));
                    if (hit.Item2.BaseStats.DefinitionId == "suki" || hit.Item2.BaseStats.DefinitionId == "pokrak") hit.Item2.AddEnergy(hit.Item2.BaseStats.EnergyOnDamage);
                    ResolveBasicEnergy(hit.Item1.Source, hit.Item1.BasicEnergy, atRelease: false);
                }
                PublishImpactPresentation(hit.Item1.Source.Unit, hit.Item2, hit.Item3, hit.Item1.Effect, hit.Item1.Super);
                if(hit.Item1.Critical && hit.Item3>0)
                {
                    CriticalImpacted?.Invoke(hit.Item1.Source.Unit,hit.Item2);
                    AbilityUsed?.Invoke(hit.Item1.Source.Unit,"robtron-alternating-critical");
                }
                if (hit.Item4) LethalImpacted?.Invoke(hit.Item1.Source.Unit, hit.Item2);
            }
            TriggerLowHealthStealth();
        }

        private void QueueAnuikBounce(PendingImpact original)
        {
            BattleUnit first = original.Target;
            if (first == null || first.CurrentCell == null) return;
            float range = V(original.Source, "anuik-bounce", "bounceRange", 3f);
            BattleUnit next = Enemies(original.Source)
                .Where(candidate => candidate != first && candidate.CurrentCell != null && Distance(first.CurrentCell, candidate.CurrentCell) <= range)
                .OrderBy(candidate => CombatTargetSelector.DistanceSquared(first.CurrentCell, candidate.CurrentCell))
                .ThenBy(candidate => candidate.UnitId, StringComparer.Ordinal)
                .FirstOrDefault();
            if (next == null) return;

            float multiplier = Mathf.Max(0, V(original.Source, "anuik-bounce", "bounceDamageMultiplier", .8f));
            decimal exact = Math.Max(0m,(original.PreciseDamage??original.Damage)*(decimal)multiplier);
            int damage = Mathf.Max(0, Mathf.RoundToInt((float)exact));
            int distance = Mathf.Max(1, Distance(first.CurrentCell, next.CurrentCell));
            int travel = Mathf.Max(1, ToTicks(distance / Mathf.Max(.1f, original.Source.Unit.BaseStats.ProjectileSpeed)));
            // The distinct effect key is the recursion guard: a bounced heart can never spawn another bounce.
            // The heart leaves the first victim immediately; it does not start a second
            // Anuik windup and cannot be redirected by a later taunt or interruption.
            pending.Add(new PendingImpact { Source = original.Source, Target = next, Damage = damage,
                Effect = "anuik-bounce-hit", Secondary = true, Projectile = true, ReleaseTick = tick, DueTick = tick + travel,PreciseDamage=exact,
                SourceResetVersion=original.Source.Unit.CombatResetVersion,TargetResetVersion=next.CombatResetVersion });
            original.Source.Unit.AddEnergy(V(original.Source,"anuik-bounce","energy",1));
            ProjectileBounced?.Invoke(original.Source.Unit, first, next, travel * TickDuration);
        }
        private int Incoming(ActorClock defender, int amount) =>
            (int)IncomingWithDefense(defender, amount, ExternalReduction(defender));
        // Shared damage path: approved percentage reductions remain; armor is retired.
        private decimal IncomingWithDefense(ActorClock defender, decimal amount, float reduction)
        {
            if (amount <= 0) return 0;
            float multiplier = defender.WeakUntil > tick ? defender.Weakness : 1;
            multiplier *= 1f - reduction;
            if (Has(defender, "atori-hard-head") && tick < OpeningDefenseUntil(V(defender, "atori-hard-head", "duration", 5f))) multiplier *= Mathf.Clamp01(1 - V(defender, "atori-hard-head", "reduction", 20f) * DefensiveFactor / 100f);
            if (Has(defender, "bugaloo-protection") && BugrumDefenseUntil(defender) > tick) multiplier *= Mathf.Clamp01(1 - V(defender, "bugaloo-protection", "reduction", 50f) * DefensiveFactor / 100f);
            return Math.Max(1m, Mathf.RoundToInt((float)amount * multiplier));
        }
        private decimal IncomingWithDefenseExact(ActorClock defender, decimal amount, float reduction)
        {
            if (amount <= 0) return 0;
            float multiplier = defender.WeakUntil > tick ? defender.Weakness : 1;
            multiplier *= 1f - reduction;
            if (Has(defender, "atori-hard-head") && tick < OpeningDefenseUntil(V(defender, "atori-hard-head", "duration", 5f))) multiplier *= Mathf.Clamp01(1 - V(defender, "atori-hard-head", "reduction", 20f) * DefensiveFactor / 100f);
            if (Has(defender, "bugaloo-protection") && BugrumDefenseUntil(defender) > tick) multiplier *= Mathf.Clamp01(1 - V(defender, "bugaloo-protection", "reduction", 50f) * DefensiveFactor / 100f);
            return Math.Max(0m,amount*(decimal)multiplier);
        }
        private void DirectDamage(ActorClock source, ActorClock defender, int amount)
        {
            if(eronyaCombat&&EronyaRouteDirectDamage(source,defender,amount))return;
            if (source == null || defender == null || !defender.Unit.IsAlive || defender.Unit.IsFlying || defender.InvulnerableUntil > tick) return;
            int shieldBefore = defender.Unit.Shield;
            amount = Mathf.RoundToInt((float)RuleWeakenedDamage(source, amount) * OffensiveFactor);
            int applied = ApplyCombatDamage(defender, AbsorbCombatShield(defender.Unit, Incoming(defender, amount)));
            bool absorbed = defender.Unit.Shield < shieldBefore;
            if (applied > 0 || absorbed) { defender.LastDamager = source.Unit; lastChangeTick = tick; }
            if (applied > 0 || absorbed && (Id(defender) == "suki" || Id(defender) == "pokrak")) defender.Unit.AddEnergy(defender.Unit.BaseStats.EnergyOnDamage);
            PublishImpactPresentation(source.Unit, defender.Unit, applied, "legacy-direct", periodic:true);
            QueueReflectedMoon(defender, source, amount);
        }
        // Capture unreduced incoming damage at launch, then resolve it on the combat clock.
        // Travel has a readable minimum even when the attacker is in the adjacent cell.
        private void QueueReflectedMoon(ActorClock reflector, ActorClock attacker, decimal incoming)
        {
            if (!Has(reflector, "bugaloo-reflect") || reflector.SuperUntil <= tick || incoming <= 0 ||
                attacker?.Unit == null || !attacker.Unit.IsAlive) return;
            decimal reflected=incoming*(decimal)V(reflector,"bugaloo-reflect","reflectPercent",100)/100m*(decimal)reflector.Unit.TrainingEffectMultiplier;
            if(reflected<=0m)return;
            int travel = ToTicks(Mathf.Clamp(.35f + Distance(reflector.Unit.CurrentCell, attacker.Unit.CurrentCell) * .08f, .4f, .9f) / reflector.Unit.TrainingEffectMultiplier);
            pending.Add(new PendingImpact { Source = reflector, Target = attacker.Unit, Damage = EronyaMechanics.Display(reflected),PreciseDamage=reflected,
                Effect = "bugaloo-reflected-moon", Super=true,Secondary = true, Projectile = true,
                SourceResetVersion=reflector.Unit.CombatResetVersion,TargetResetVersion=attacker.Unit.CombatResetVersion,
                ReleaseTick = tick, DueTick = tick + travel });
            ReflectedMoonLaunched?.Invoke(reflector.Unit, attacker.Unit, travel * TickDuration);
        }
        private int ReflectedIncoming(ActorClock defender, int amount) =>
            ReflectedIncomingWithReduction(amount, ExternalReduction(defender));
        private int ReflectedIncomingWithReduction(int amount, float reduction) => amount <= 0 ? 0 :
            Mathf.Max(1, Mathf.RoundToInt(amount * (1f - reduction)));

        private void Heal(ActorClock actor, int amount)
        {
            if (actor == null || !actor.Unit.IsAlive || !SummonCombatRules.CanReceiveHealing(actor.Unit.Category,actor.Unit.IsCombatSummon)) return;
            float multiplier = Has(actor, "bugaloo-healing") ? 1 + V(actor, "bugaloo-healing", "bonusPercent", 50f)/100f : 1;
            if(eronyaCombat){EronyaHeal(actor,actor,Mathf.RoundToInt(amount*multiplier),"legacy-heal");return;}
            if (actor.AntiHealUntil > tick) multiplier *= actor.AntiHealMultiplier;
            int restored=actor.Unit.Heal(Mathf.RoundToInt(amount * multiplier * DefensiveFactor));
            if(restored>0){lastChangeTick=tick;Healed?.Invoke(actor.Unit,restored);AlveyrHealed(actor);}
        }
        private void ApplyHitEffects(PendingImpact impact, ActorClock defender)
        {
            ActorClock source = impact.Source;
            ApplyWhelpFieldHit(impact,defender);
            if(!eronyaCombat&&!impact.Super&&!IsPinnyEscalation(source))RuleTrigger(source,EffectTrigger.BasicHits);
            switch (impact.Effect)
            {
                case "stein-super":
                    ApplyStenkoStun(source,defender);
                    break;
                case "popow-hook": Stun(defender, EffectDurationTicks(V(source, "popow-sweep", "duration", 1f)), "popow"); break;
                case "boulder":
                    float stun = V(source, "trimol-boulder", "duration", 2);
                    if (Has(source, "trimol-stunning-boulder")) stun += V(source, "trimol-stunning-boulder", "extraDuration", 1.5f);
                    Stun(defender, EffectDurationTicks(stun));
                    break;
                case "jazar": if(impact.Super||!source.Unit.BaseStats.BasicEffectsAuthored)Radiation(source, defender); break;
                case "gochan":
                case "gochan-super":
                    ApplyGocharHitEffects(impact,defender);
                    break;
                case "aky":
                    if(Has(source,"akryn-draining-spin"))break;
                    float drained = -defender.Unit.AddEnergy(-V(source, "aky-energy-drain", "energy", 20f) * OffensiveFactor);
                    if (Has(source, "aky-drain-heal")) Heal(source, Mathf.RoundToInt(drained * V(source, "aky-drain-heal", "healPercent", 50f)/100f));
                    break;
                case "tsu-gum":
                    var center = defender.Unit.CurrentCell;
                    if (center == null || !Has(source, "tsu-gum-cross")) ApplyTsuRoot(source, defender);
                    else
                    {
                        var cross = ResolveAbilityArea(source, "tsu-gum-cross", center, board.GetAllCells().Where(c =>
                            Math.Abs(c.X - center.X) + Math.Abs(c.Y - center.Y) <= 1), emitEffect: false);
                        AreaEffect?.Invoke(source.Unit, "tsu-gum-cross", cross);
                        foreach (var cell in cross)
                            if (cell.OccupiedBy is BattleUnit victim && victim.Side != source.Unit.Side &&
                                victim.IsAlive && !victim.IsFlying && !victim.IsProtectedDuringJump)
                                ApplyTsuRoot(source, Clock(victim));
                    }
                    break;
                case "tokoro-super":
                    source.Unit.HeadbuttImpactVersion++;
                    int headbuttStun = EffectDurationTicks(V(source, "tokoro-headbutt", "duration", 2));
                    Stun(defender, headbuttStun);
                    Stun(source, headbuttStun);
                    source.Unit.AddEnergy(V(source, "tokoro-headbutt", "energyRefund", 2));
                    break;
                case "hymay-super": ApplyHymalSuperEffects(source, defender); break;
            }
        }
        private void ApplyTsuRoot(ActorClock source, ActorClock target)
        {
            if (target == null || RuleBlocks(target, RuleEffectId.RootGum)) return;
            float seconds = V(source, "tsu-root", "duration", 1.5f);
            if (Has(source, "tsu-death-trap")) seconds += V(source, "tsu-death-trap", "extraDuration", 2);
            int duration = EffectDurationTicks(seconds);
            if (duration <= 0) return;
            if (EronyaOwns(target))
            {
                if (!EronyaApplyStatus(source, target, EronyaStatusKind.Root, "tsu-root", 1, duration)) return;
            }
            else
            {
                int until = statusRules.Apply("root", tick, target.RootUntil, FrenzyDuration(RuleEffectId.RootGum, duration));
                if (until <= target.RootUntil) return;
                target.RootUntil = until;
                target.Unit.IsRooted = true;
                CancelMovementStep(target);
                board.CancelReservation(target.Unit);
            }
            MarkGumRoot(target, target.RootUntil);
            if (Has(source, "tsu-chocolate") && !RuleBlocks(target, RuleEffectId.GumExplosives))
            {
                if (target.ChocolateSource == null || target.ChocolateNext <= tick) target.ChocolateNext = tick + ToTicks(1);
                target.ChocolateSource = source.Unit;
            }
        }
        private void Stun(ActorClock actor, int duration, string visual = "impact")
        {
            if(EronyaOwns(actor)){EronyaApplyStatus(actor,actor,EronyaStatusKind.Stun,"legacy-stun",1,duration);return;}
            ApplyLegacyStun(actor, FrenzyDuration(RuleEffectId.Stun, duration), visual);
        }

        private void ApplyLegacyStun(ActorClock actor, int duration, string visual)
        {
            if (duration <= 0 || actor == null || !actor.Unit.IsAlive || actor.Unit.IsFlying || RuleBlocks(actor,RuleEffectId.Stun)) return;
            // A valid incoming stun still triggers Tokoro's existing on-hit reaction.
            // Its duration/visual need not replace a longer control already in progress.
            if (Has(actor, "tokoro-ice-cream")) SpawnCones(actor);
            bool starting = actor.StunUntil <= tick;
            int until = statusRules.Apply("stun",tick,actor.StunUntil,duration);
            if (until <= actor.StunUntil) return;
            actor.StunUntil = until;
            RecordOverheadOrigin(actor,RuleEffectId.Stun,until);
            actor.StunRetargetPending = true;
            actor.Unit.IsStunned = true;
            actor.PopowStunUntil=visual=="popow"?until:0;
            actor.ElectricStunUntil=visual=="electric"?until:0;
            actor.Unit.IsPopowStunned=actor.PopowStunUntil>tick;
            actor.Unit.IsElectrocuted=actor.ElectricStunUntil>tick;
            // Interrupted windups must start again; already released missiles keep flying.
            InterruptAttack(actor);
            actor.NextMove = Mathf.Max(actor.NextMove, actor.StunUntil);
            if (starting) actor.LastHealTick = tick;
        }
        private void Radiation(ActorClock source, ActorClock target)=>ApplyJazzySlow(source,target);
        private bool TryHymayRetreat(ActorClock source, int normalDistance)
        {
            BoardCell origin = source?.Unit?.CurrentCell;
            if (origin == null) return false;
            int backward = -Forward(source.Unit);

            // Preferred distance first, then every shorter distance.
            for (int distance = Mathf.Max(1, normalDistance); distance >= 1; distance--)
                if (TryHymayRetreatAtDistance(source, origin, backward, distance)) return true;

            return false;
        }
        private bool TryHymayRetreatAtDistance(ActorClock source, BoardCell origin, int backward, int distance)
        {
            int y = origin.Y + backward * distance;
            if (y < 0 || y >= BoardManager.Height) return false;
            // Centre has priority; the two immediately adjacent lateral cells follow.
            if (TryHymayBackflip(source, board.GetCell(origin.X, y))) return true;
            if (TryHymayBackflip(source, board.GetCell(origin.X - 1, y))) return true;
            return TryHymayBackflip(source, board.GetCell(origin.X + 1, y));
        }
        private void TickStatuses()
        {
            for(int actorIndex=0,actorCount=actors.Count;actorIndex<actorCount;actorIndex++)
            {
                ActorClock actor=actors[actorIndex];
                BattleUnit unit = actor.Unit;
                if (unit == null || !unit.IsAlive) continue;
                TickOpeningRecovery(actor);
                unit.AdvanceFlight(TickDuration);

                if (unit.IsEnergyLocked && actor.EnergyCastDue==0 && tick >= actor.SuperUntil)
                {
                    ClearTimedSuper(actor);
                    if (Id(actor) == "sepora"){FinishSeloraStorm(actor);
                        actor.NextAttack = Mathf.Max(tick, actor.LastBasicTick + ToTicks(unit.BaseStats.AttackInterval / AttackSpeed(actor)));}
                }
                else if(!EronyaOwns(actor))unit.AddEnergy(unit.BaseStats.EnergyPerSecond * TickDuration);
                if (unit.IsProtected && BugrumDefenseUntil(actor) <= tick) unit.IsProtected = false;
                unit.IsStunned = actor.StunUntil > tick;
                unit.IsPopowStunned=unit.IsStunned&&actor.PopowStunUntil>tick;
                unit.IsElectrocuted=unit.IsStunned&&actor.ElectricStunUntil>tick;
                unit.IsRooted = actor.RootUntil > tick; unit.IsInvisible = actor.StealthUntil > tick;
                if (actor.StunUntil > 0 && actor.StunUntil >= tick && tick - actor.LastHealTick >= ToTicks(1))
                {
                    if (Has(actor, "tokoro-stun-heal")) Heal(actor, Mathf.RoundToInt(V(actor, "tokoro-stun-heal", "heal", 15)));
                    if (Has(actor, "tokoro-stun-recharge")) unit.AddEnergy(V(actor, "tokoro-stun-recharge", "stunEnergy", 1));
                    actor.LastHealTick = tick;
                }
                if (Has(actor, "blotan-income") && tick >= actor.NextIncome)
                {
                    int earned = N(actor, "blotan-income", "coins", 1);
                    CurrencyEarned?.Invoke(unit.Side, earned);
                    MoonkensProduced?.Invoke(unit, earned);
                    actor.NextIncome = tick + ToTicks(Has(actor, "blotan-fast-income") ? V(actor, "blotan-fast-income", "interval", 10f) : V(actor, "blotan-income", "interval", 20f));
                    // Escape already interrupts the basic. Extraction without that
                    // Trick must also cancel preparation, preserving released projectiles.
                    if (Has(actor, "blotan-health")) BlotanEscape(actor);
                    else InterruptAttack(actor);
                    ReserveAbilityMotion(actor, "blotan-income");
                    ReserveSuperRecovery(actor);
                    actor.EnergySuperUntil = Mathf.Max(actor.EnergySuperUntil, actor.StealthUntil);
                    unit.SetState(UnitState.Attacking);
                    AbilityUsed?.Invoke(unit, "blotan-income");
                }
                if (actor.RootUntil < tick) actor.ChocolateSource = null;
                if (actor.ChocolateSource != null && actor.RootUntil >= tick && tick >= actor.ChocolateNext)
                {
                    // Emit the visual at the actual periodic hit, including a lethal tick.
                    if (!unit.IsProtectedDuringJump)
                    {
                        if (actor.Unit.CurrentCell != null)
                            AreaEffect?.Invoke(actor.ChocolateSource, "tsu-chocolate", new[] { actor.Unit.CurrentCell });
                        DirectDamage(Clock(actor.ChocolateSource), actor, Mathf.RoundToInt(V(Clock(actor.ChocolateSource), "tsu-chocolate", "damage", 5f)));
                    }
                    actor.ChocolateNext = tick + ToTicks(1f);
                }
            }
            foreach (Burn burn in burns.ToList())
            {
                if (burn.Target == null || !burn.Target.IsAlive) { burns.Remove(burn); continue; }
                if (tick < burn.Next) continue;
                DirectDamage(burn.Source, Clock(burn.Target), Mathf.RoundToInt(V(burn.Source, "gochan-burn", "damage", 2f))); burn.Next += 10;
                if (--burn.Remaining <= 0) burns.Remove(burn);
            }
            TriggerLowHealthStealth(); ResolveDocumentedDeaths();
        }
        private void TickOpeningRecovery(ActorClock actor)
        {
            if (actor.OpeningRecoveryUntil <= 0) return;
            // Accumulate fractional HP before rounding so editable rates do not lose healing per tick.
            int elapsedTicks = Mathf.Min(tick, actor.OpeningRecoveryUntil);
            int scheduled = Mathf.FloorToInt(elapsedTicks * TickDuration * V(actor, "tokoro-sleep", "heal", 60f) + .0001f);
            int amount = Mathf.Max(0, scheduled - actor.OpeningHealingScheduled);
            actor.OpeningHealingScheduled = scheduled;
            if (amount > 0) Heal(actor, amount);
            actor.SleepStarted = tick < actor.OpeningRecoveryUntil;
            actor.Unit.IsSleeping = actor.SleepStarted;
            actor.Unit.IsOpeningEnergyBlocked = actor.SleepStarted && V(actor, "tokoro-sleep", "blockEnergy", 1f) > 0;
        }
        private void BlotanEscape(ActorClock actor)
        {
            var unit = actor.Unit;
            // The old ID preserves already purchased second-slot upgrades.
            actor.StealthUntil = statusRules.Apply("stealth",tick,actor.StealthUntil,FrenzyDuration(RuleEffectId.Invisible, EffectDurationTicks(V(actor,"blotan-health","duration",.5f))));
            unit.IsInvisible = actor.StealthUntil>tick;
            InterruptAttack(actor);
            actor.NextMove = Mathf.Max(actor.NextMove,actor.StealthUntil);
            actor.NextAttack = Mathf.Max(actor.NextAttack,actor.StealthUntil);
            foreach (var enemy in actors)
                if (enemy.LockedTarget == unit) enemy.LockedTarget = null;
            var origin=unit.CurrentCell;
            if(origin==null)return;
            int radiusX=Mathf.Clamp(Mathf.RoundToInt(V(actor,"blotan-health","radiusX",2)),0,BoardManager.Width-1);
            int radiusY=Mathf.Clamp(Mathf.RoundToInt(V(actor,"blotan-health","radiusY",2)),0,BoardManager.Height-1);
            var choices = board.GetAllCells().Where(c => c != origin && Free(c) &&
                Mathf.Abs(c.X-origin.X)<=radiusX && Mathf.Abs(c.Y-origin.Y)<=radiusY).ToList();
            if (choices.Count == 0) return; // Still conceal and pay income on a full board.
            var from = unit.CurrentCell;
            var destination = choices[combatRandom.Next(choices.Count)];
            if (!board.TryRepositionUnit(unit, destination)) return;
            CancelMovementStep(actor);
            actor.LastCell = destination;
            lastChangeTick = tick;
            Teleported?.Invoke(unit, from, destination);
        }

        private void TriggerLowHealthStealth(){foreach(var actor in actors.ToArray())TriggerSeloraVeil(actor);}
        private void SpawnCones(ActorClock actor)
        {
            if (actor.Unit.CurrentCell == null) return;
            var origin=actor.Unit.CurrentCell;
            var cells=board.GetAllCells().Where(c=>c!=origin && !c.IsBlocked && Math.Abs(c.X-origin.X)+Math.Abs(c.Y-origin.Y)<=2).ToArray();
            cells = ResolveAbilityArea(actor,"tokoro-ice-cream",origin,cells,origin,c=>!c.IsBlocked,emitEffect:false);
            cells = cells.Where(c => !tiles.Any(t => t.Cell == c && t.Kind == "cone") &&
                !flyingCones.Any(f => Array.IndexOf(f.Cells, c) >= 0)).ToArray();
            if (cells.Length == 0) return;
            int travel=AbilityTiming.Ticks(V(actor,"tokoro-ice-cream","travelDuration",.4f));
            if(travel==0){LandCones(actor,cells);return;}
            flyingCones.Add(new FlyingCones{Source=actor,Cells=cells,Due=tick+travel});
            ConesLaunched?.Invoke(actor.Unit,origin,cells,travel*TickDuration);
        }

        private bool TryConsumeCone(TileEffect cone)
        {
            BattleUnit occupant = cone.Cell.OccupiedBy as BattleUnit;
            if (occupant == null || !occupant.IsAlive || occupant.IsFlying || occupant.IsProtectedDuringJump) return false;
            ActorClock actor = Clock(occupant);
            if (actor == null) return false;
            if (occupant.Side == cone.Source.Unit.Side)
                Heal(actor, Mathf.RoundToInt(V(cone.Source, "tokoro-ice-cream", "heal", 5f)));
            else
            {
                ApplyRulePayload(cone.Source, actor, new EffectPayload {
                    Effect = RuleEffectId.WeaknessPercent, Amount = V(cone.Source, "tokoro-ice-cream", "weaknessPercent", 10),
                    DurationSeconds = V(cone.Source, "tokoro-ice-cream", "duration", 3)
                }, "tokoro-ice-cream");
            }
            return true;
        }
        private void ResolveTileEffects()=>WithGroundEffect(ResolveTileEffectContents);
        private void ResolveTileEffectContents()
        {
            foreach (TileEffect tile in tiles.ToList())
            {
                if (tick >= tile.Until || (tile.Captured != null && !tile.Captured.IsAlive)) { tiles.Remove(tile); continue; }
                BattleUnit occupant = tile.Cell.OccupiedBy as BattleUnit;
                if (occupant == null || !occupant.IsAlive || occupant.IsFlying || occupant.IsProtectedDuringJump) continue;
                ActorClock actor = Clock(occupant);
                if (tile.Kind == "radiation" && occupant.Side != tile.Source.Unit.Side) Radiation(tile.Source, actor);
                else if (tile.Kind == "trap" && occupant.Side != tile.Source.Unit.Side && tile.Captured == null && !RuleBlocks(actor,RuleEffectId.RootVines))
                { tile.Captured = occupant; int duration = FrenzyDuration(RuleEffectId.RootVines, int.MaxValue); actor.RootUntil = duration == int.MaxValue ? duration : tick + duration; occupant.IsRooted = actor.RootUntil > tick; RecordOverheadOrigin(actor,RuleEffectId.RootVines,actor.RootUntil); }
                else if (tile.Kind == "cone" && TryConsumeCone(tile)) tiles.Remove(tile);
            }
        }
        private void Spawn(ActorClock source, BoardCell destination, string kind)
        {
            UnitDefinition definition = kind == "flower" ? new UnitDefinition { Id = "flower", DisplayName = "Flor de Auxilio", MaxHealth = Has(source, "flo-flower-invulnerability") ? N(source, "flo-flower-invulnerability", "health", 5) : N(source, FloruReworkDefinition.Main, "health", 25), Damage = 0, AttackRange = 1, AttackInterval = 100, MoveInterval = 100, UsesDocumentedRules = true } : ExpandedRoster.CreateSummonedDummy(source.Unit.BaseStats);
            if (kind == "dummy" && Has(source, "kayon-dummy-health")) definition.MaxHealth += Mathf.RoundToInt(V(source, "kayon-dummy-health", "health", 4f));
            string id = source.Unit.UnitId + "/" + kind + "-" + (++source.SummonSequence);
            var go = new GameObject(id); go.transform.SetParent(board.transform, false);
            BattleUnit unit = go.AddComponent<WhelpUnit>(); unit.Initialize(id, source.Unit.Side, UnitStats.FromDefinition(definition), true);
            if (!board.TryOccupyCell(unit, destination))
            { if (Application.isPlaying) UnityEngine.Object.Destroy(go); else UnityEngine.Object.DestroyImmediate(go); return; }
            var actor = new ActorClock { Unit = unit, LastCell = destination, Summoner = source.Unit, SummonKind = kind, UnitResetVersion = unit.CombatResetVersion,
                NextAttack = tick + 1, NextMove = tick + 1, NextSummon = int.MaxValue, InvulnerableUntil = kind == "flower" && Has(source, "flo-flower-invulnerability") ? tick + FrenzyDuration(RuleEffectId.Invulnerable, EffectDurationTicks(V(source, "flo-flower-invulnerability", "duration", 2f))) : 0 };
            actors.Add(actor); combatOnlyUnits.Add(unit); lastChangeTick = tick; Summoned?.Invoke(unit, definition);
        }
        private void ResolveDocumentedDeaths()
        {
            foreach (ActorClock actor in actors.ToList())
            {
                BattleUnit unit = actor.Unit;
                if (unit == null || unit.IsAlive || unit.IsReviving || actor.DeathHandled || unit.CurrentCell == null) continue;
                ClearTimedSuper(actor);
                CancelFlowerCast(actor);
                actor.LockedTarget = null; actor.LastCell = unit.CurrentCell;
                actor.StunRetargetPending = false;
                if(TryBeginRuleRevival(actor)){MikoHostDied(actor);GroundRevivingMiko(actor);continue;}
                int revives = AnikuReviveCount(actor);
                if (actor.RevivesUsed < revives)
                {
                    actor.RevivesUsed++; actor.ReviveDueTick = tick + ToTicks(unit.BaseStats.ReviveDelay);
                    unit.BeginReviving(); MikoHostDied(actor); GroundRevivingMiko(actor); board.CancelReservation(unit); lastChangeTick = tick;
                    Reviving?.Invoke(unit, ToTicks(unit.BaseStats.ReviveDelay) * TickDuration); continue;
                }
                actor.DeathTick = tick;
                actor.DeathHandled = true;
                AnikuDefeatBurst(actor);
                EronyaDied(actor);
                ActorClock owner = Clock(actor.Summoner);
                if(actor.SummonKind=="flower")ResolveFloruFlowerDeath(actor,owner);
                if(actor.SummonKind=="dummy")ResolveWudoDollDeath(actor,owner);
                OnKill(Clock(actor.LastDamager));
                board.ReleaseUnit(unit); MikoHostDied(actor); BrolAfterDeath(actor); Died?.Invoke(unit); lastChangeTick = tick;
            }
            ReleaseDefeatedTargets();
            UpdateTaunts();
        }
        private void OnKill(ActorClock killer)
        {
            if (killer == null) return;
            RuleTrigger(killer,EffectTrigger.Kills);
            bool rewarded=false;
            int healthBefore=killer.Unit.CurrentHealth;
            float speedBefore=killer.SpeedBonus,damageBefore=killer.DamageMultiplier;
            if (Has(killer, "bugui-kill-power")) { int bonus=Mathf.RoundToInt(V(killer, "bugui-kill-power", "damage", 1f));killer.DamageBonus+=bonus;rewarded|=bonus>0; }
            if (Has(killer, "atori-hunt-speed")) killer.SpeedBonus += V(killer, "atori-hunt-speed", "speedPercent", 50f)/100f;
            if (Has(killer, "atori-kill-heal")) Heal(killer, Mathf.RoundToInt(V(killer, "atori-kill-heal", "heal", 20f)));
            if(rewarded||killer.Unit.CurrentHealth>healthBefore||killer.SpeedBonus>speedBefore||killer.DamageMultiplier>damageBefore)
                AbilityUsed?.Invoke(killer.Unit,Id(killer)+"-kill");
        }
        private void OnDocumentedRevival(ActorClock actor)
        {
            ClearTimedSuper(actor);
            actor.StunUntil = actor.RootUntil = actor.StealthUntil = actor.PopowStunUntil = actor.ElectricStunUntil = 0;
            actor.Unit.IsPopowStunned=actor.Unit.IsElectrocuted=false;

        }
    }
}
