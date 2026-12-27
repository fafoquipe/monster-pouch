using System;
using System.Linq;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Gameplay.Match
{
    // Faction implementation for core contract 1.8. Shared settlement and status arbitration stay in core.
    public sealed partial class CombatSimulation
    {
        private enum MineraTunnelPhase { Surface, Entering, Underground, Exiting }
        private sealed class EronyaGeotharState
        {
            public int ResetVersion, StationarySince;
            public bool StationaryApplied, EmergencyUsed, FirstDamageSpent, InitialTunnelActive;
            public int BasicCount, TunnelTransitionEnd, InitialTunnelSteps;
            public MineraTunnelPhase TunnelPhase;
            public BoardCell TunnelCell, TunnelStepTo;
        }
        private readonly Dictionary<ActorClock, EronyaGeotharState> EronyaGeotharStates =
            new Dictionary<ActorClock, EronyaGeotharState>();
        private readonly HashSet<long> EronyaGeotharEndedShields = new HashSet<long>();
        private readonly Dictionary<long,float> ProtectoraShieldSpeed = new Dictionary<long,float>();

        private bool EronyaGeotharOwns(ActorClock actor)
        {
            if (actor?.Unit == null) return false;
            string id = Id(actor);
            return id == "korran" || id == "golem-tectonico" || id == "la-minera" || id == "protectora-del-mausoleo";
        }
        private bool EronyaGeotharAlive(ActorClock actor) => actor?.Unit != null &&
            actor.UnitResetVersion == actor.Unit.CombatResetVersion && EronyaHealth(actor) > 0m;
        private EronyaGeotharState EronyaGeotharStateFor(ActorClock actor)
        {
            if (!EronyaGeotharStates.TryGetValue(actor, out var state) || state.ResetVersion != actor.Unit.CombatResetVersion)
            {
                state = new EronyaGeotharState { ResetVersion = actor.Unit.CombatResetVersion, StationarySince = EronyaNowTick };
                EronyaGeotharStates[actor] = state;
            }
            return state;
        }
        private int EronyaGeotharInt(ActorClock actor, string effect, string key, int fallback) =>
            (int)Math.Round(V(actor, effect, key, fallback), MidpointRounding.AwayFromZero);
        private int EronyaGeotharTicks(ActorClock actor, string effect, string key, float seconds) =>
            FactionParameterTicks(key, V(actor, effect, key, seconds));
        private bool EronyaGeotharEnemy(ActorClock actor, ActorClock target, int range) =>
            EronyaGeotharAlive(target) && actor.Unit.Side != target.Unit.Side &&
            actor.Unit.CurrentCell != null && target.Unit.CurrentCell != null &&
            EronyaDistance(actor.Unit.CurrentCell, target.Unit.CurrentCell) <= range;
        // These Supers act on the basic target. A legal diagonal basic must not
        // strand a full energy bar behind a second, Manhattan-only range gate.
        // Keep the edited Super range and all area/ally radii independent.
        private bool EronyaGeotharMeleeSuperTarget(ActorClock actor, ActorClock target, int range) =>
            EronyaGeotharEnemy(actor, target, int.MaxValue) && !MikoBetweenCells(target.Unit) &&
            (CombatTargetSelector.IsInAttackRange(actor.Unit.CurrentCell, target.Unit.CurrentCell, range) ||
                (ReferenceEquals(target.Unit.MikoHost,actor.Unit)&&target.Unit.HasValidMikoAttachment(board))) &&
            EronyaCanReach(actor, target);
        private string EronyaGeotharStationaryEffect(ActorClock actor) => Id(actor) == "korran" ?
            "korran-juramento-de-permanencia" : "golem-tectonico-puerta-cerrada";

        private void EronyaGeotharBegin(ActorClock actor)
        {
            if (!EronyaGeotharOwns(actor)) return;
            EronyaGeotharStates[actor] = new EronyaGeotharState
            { ResetVersion = actor.Unit.CombatResetVersion, StationarySince = EronyaNowTick };
            if(Id(actor)=="la-minera")
            {
                var state=EronyaGeotharStateFor(actor);
                int steps=Math.Max(0,EronyaGeotharInt(actor,OpeningFlashTiming.MinraEffect,"distance",5));
                if(steps>0)PrepareOpeningFlash(actor,OpeningFlashTiming.MinraEffect,() => {
                    state.InitialTunnelSteps=steps;
                    state.InitialTunnelActive=true;
                    if(!BeginMineraTunnel(actor))
                    {state.InitialTunnelSteps=0;state.InitialTunnelActive=false;}
                });
            }
        }
        private List<ActorClock> ProtectoraRecipients(ActorClock actor)
        {
            const string effect="protectora-del-mausoleo-sello-ancestral";
            return SelectAbilityArea(actor,effect,actor.Unit.CurrentCell,actor.Unit.Side,
                ()=>EronyaAllies(actor,EronyaGeotharInt(actor,effect,"range",4)),emitEffect:false);
        }
        private void EronyaGeotharResetStationary(ActorClock actor)
        {
            if (!EronyaGeotharOwns(actor) || (Id(actor) != "korran" && Id(actor) != "golem-tectonico")) return;
            var state = EronyaGeotharStateFor(actor);
            state.StationarySince = EronyaNowTick;
            state.StationaryApplied = false;
            EronyaRemoveEffect(actor, EronyaGeotharStationaryEffect(actor));
        }
        private void EronyaGeotharTick(ActorClock actor)
        {
            if (!EronyaGeotharOwns(actor) || !EronyaGeotharAlive(actor)) return;
            if (Id(actor)=="la-minera")
            {
                var tunnel=EronyaGeotharStateFor(actor);
                AdvanceMineraTunnel(actor,tunnel);
                if(!OpeningFlashPending(actor,OpeningFlashTiming.MinraEffect)&&
                    tunnel.TunnelPhase==MineraTunnelPhase.Surface&&EronyaHasTrick(actor,0)&&!actor.Unit.IsPassiveTrainingTarget&&
                    EronyaSelectBasicAction(actor).Status!=CombatTargetSelectionStatus.ReadyToAttack)BeginMineraTunnel(actor);
                return;
            }
            if (Id(actor) != "korran") return;
            if (EronyaIsMoving(actor)) { EronyaGeotharResetStationary(actor); return; }
            var state = EronyaGeotharStateFor(actor);
            if (state.StationaryApplied) return;
            string effect = EronyaGeotharStationaryEffect(actor);
            int elapsed = EronyaNowTick - state.StationarySince;
            int required = EronyaGeotharTicks(actor, effect, "stationarySeconds",Id(actor)=="korran"?5:2);
            if (Id(actor) == "korran" ? elapsed < required : elapsed <= required) return;
            // An application that loses arbitration is discarded, never retried every tick.
            state.StationaryApplied = true;
            EronyaApplyPermanentStatus(actor, actor, EronyaStatusKind.DamageReduction, effect,
                V(actor, effect, "damageReductionPercent",Id(actor)=="korran"?20:15) / 100f);
        }
        private void EronyaGeotharEndTick(ActorClock actor)
        {
            // Korran's third Trick is driven by his editable Alarde profile.
        }
        private bool EronyaGeotharTryPlanCast(ActorClock actor, out EronyaCastPlan plan)
        {
            plan = null;
            if (!EronyaGeotharOwns(actor) || !EronyaGeotharAlive(actor) || actor.Unit.CurrentCell == null || Id(actor)=="la-minera") return false;
            string id = Id(actor), effect;
            ActorClock target;
            if(id=="korran") {effect="korran-bastion-imperial";target=EronyaSelectBasicTarget(actor);
                if(!EronyaGeotharMeleeSuperTarget(actor,target,EronyaGeotharInt(actor,effect,"range",1)))return false;}
            else if (id == "protectora-del-mausoleo")
            {
                effect = "protectora-del-mausoleo-sello-ancestral";
                target = EronyaSelection.MostInjured(ProtectoraRecipients(actor),
                    a=>EronyaDistance(actor.Unit.CurrentCell,a.Unit.CurrentCell),EronyaHealthFraction,EronyaTeamSlot,a=>a.Unit.UnitId);
            }
            else
            {
                effect = id == "la-minera" ? "la-minera-fractura" : "golem-tectonico-guardia-de-piedra";
                target = EronyaSelectBasicTarget(actor);
                if (!EronyaGeotharMeleeSuperTarget(actor, target, EronyaGeotharInt(actor, effect, "range", 1))) return false;
            }
            if (target == null) return false;
            plan = new EronyaCastPlan { EffectId = effect, Target = target.Unit };
            return true;
        }
        private void EronyaGeotharResolveCast(ActorClock actor, EronyaCastPlan plan)
        {
            if (!EronyaGeotharOwns(actor) || !EronyaGeotharAlive(actor) || plan == null) return;
            string effect = plan.EffectId;
            var target = Clock(plan.Target);
            switch (effect)
            {
                case "korran-bastion-imperial":
                    KorranImpact(actor,target);break;
                case "golem-tectonico-guardia-de-piedra":
                    TergonSlam(actor);break;
                case "la-minera-fractura":
                    if (!EronyaGeotharMeleeSuperTarget(actor, target, EronyaGeotharInt(actor, effect, "range", 1))) return;
                    // One primary packet; the shield-breaking hit keeps its pre-absorption bonus.
                    float fractureDamage=V(actor,effect,"damage",17);
                    if(EronyaHasTemporaryShield(target))fractureDamage+=V(actor,effect,"shieldBonusDamage",9);
                    EronyaDealDamage(actor,target,fractureDamage,effect);
                    const string vein = "la-minera-veta-expuesta";
                    if (Has(actor, vein)) EronyaDrainMana(target, V(actor, vein, "manaDrain", 10));
                    const string collapse = "la-minera-derrumbe";
                    if (Has(actor, collapse)) foreach (var secondary in SelectAbilityArea(actor,collapse,target.Unit.CurrentCell,target.Unit.Side,
                        ()=>EronyaInRadius(target.Unit.CurrentCell,target.Unit.Side,EronyaGeotharInt(actor,collapse,"radius",1)),excluded:target.Unit.CurrentCell))
                        if (secondary != target) EronyaDealDamage(actor, secondary, V(actor, collapse, "secondaryDamage", 8), collapse);
                    break;
                case "protectora-del-mausoleo-sello-ancestral":
                    int duration=EronyaGeotharTicks(actor,effect,"duration",3);
                    if(EronyaHasTrick(actor,2))duration+=EronyaGeotharTicks(actor,"protectora-del-mausoleo-ultima-inscripcion","extraDuration",1);
                    float reduction=V(actor,EronyaHasTrick(actor,0)?"protectora-del-mausoleo-nombre-protegido":effect,"reduction",EronyaHasTrick(actor,0)?15:10)/100f;
                    float reflection=V(actor,EronyaHasTrick(actor,1)?"protectora-del-mausoleo-memoria-compartida":effect,"mirrorPercent",EronyaHasTrick(actor,1)?20:10)/100f;
                    foreach(var ally in ProtectoraRecipients(actor))
                    {
                        EronyaApplyStatus(actor,ally,EronyaStatusKind.DamageReduction,effect,reduction,duration);
                        if(!maraMirrors.TryGetValue(ally,out var previous)||previous.Until<=tick||reflection>previous.Fraction||reflection==previous.Fraction&&tick+duration>previous.Until)
                            maraMirrors[ally]=new MaraMirror{Source=actor,SourceVersion=actor.Unit.CombatResetVersion,Version=ally.Unit.CombatResetVersion,Until=tick+duration,Fraction=reflection};
                    }
                    break;
                default: return;
            }
            EronyaEmitAbility(actor, effect, new[] { target?.Unit.CurrentCell ?? actor.Unit.CurrentCell });
        }
        private bool KorranIsolated(ActorClock source,ActorClock target)
        {
            if(target?.Unit?.CurrentCell==null)return false;
            int radius=EronyaGeotharInt(source,"korran-mandato-firme","isolationRadius",1);
            return !actors.Any(a=>a!=target&&EronyaValidActor(a)&&a.Unit.Side==target.Unit.Side&&
                Math.Max(Math.Abs(a.Unit.CurrentCell.X-target.Unit.CurrentCell.X),Math.Abs(a.Unit.CurrentCell.Y-target.Unit.CurrentCell.Y))<=radius);
        }
        private void KorranImpact(ActorClock actor,ActorClock target)
        {
            const string effect="korran-bastion-imperial";
            if(!EronyaGeotharMeleeSuperTarget(actor,target,EronyaGeotharInt(actor,effect,"range",1)))return;
            float damage=V(actor,effect,"damage",15)+(EronyaHasTrick(actor,0)?V(actor,"korran-raiz-de-piedra","extraDamage",10):0);
            float duration=V(actor,effect,"stunDuration",2)+(EronyaHasTrick(actor,0)?V(actor,"korran-raiz-de-piedra","extraStunDuration",.5f):0);
            foreach(var enemy in SelectAbilityArea(actor,effect,actor.Unit.CurrentCell,target.Unit.Side,
                ()=>EronyaEnemies(actor,EronyaGeotharInt(actor,effect,"radius",2))))
            {
                EronyaDealDamage(actor,enemy,damage,effect);
                EronyaPush(actor,enemy,EronyaGeotharInt(actor,effect,"pushCells",1),V(actor,effect,"pushTravelSeconds",.3f));
                EronyaApplyStatus(actor,enemy,EronyaStatusKind.Stun,effect,1,EffectDurationTicks(duration)+AbilityTiming.Ticks(enemy.Unit.PushRemaining));
            }
        }

        private void TergonSlam(ActorClock actor)
        {
            const string effect="golem-tectonico-guardia-de-piedra";
            string geometry=EronyaHasTrick(actor,1)?"golem-tectonico-amparo":effect;
            int width=EronyaGeotharInt(actor,effect,"width",3),radius=EronyaGeotharInt(actor,geometry,"radius",5);
            var area=new AbilityAreaDefinition{Shape=EronyaHasTrick(actor,1)?AbilityAreaShape.Diamond:AbilityAreaShape.Square,
                SquareSize=width,DiamondRadius=radius,IncludeCenter=true};
            var center=actor.Unit.CurrentCell;
            float duration=V(actor,effect,"stunDuration",2)+(EronyaHasTrick(actor,0)?V(actor,"golem-tectonico-escudo-reforzado","extraStunDuration",2):0);
            foreach(var enemy in SelectAbilityArea(actor,geometry,center,actor.Unit.Side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue,
                ()=>EronyaEnemies(actor,int.MaxValue).Where(e=>AbilityAreaResolver.Contains(area,e.Unit.CurrentCell.X-center.X,e.Unit.CurrentCell.Y-center.Y)).ToList()))
            {EronyaDealDamage(actor,enemy,V(actor,effect,"damage",5),effect);EronyaApplyStatus(actor,enemy,EronyaStatusKind.Stun,effect,1,EffectDurationTicks(duration));}
        }

        private void EronyaGeotharAfterOwnDamage(ActorClock source, EronyaHit hit)
        {
        }
        private void EronyaGeotharKilled(ActorClock killer, ActorClock victim, EronyaHit finalHit)
        {
        }
        private void EronyaGeotharShieldEnded(ActorClock owner, EronyaShieldEvent ended)
        {
            if (!EronyaGeotharOwns(owner) || ended == null || ended.Source != owner ||
                (ended.Reason != EronyaShieldEndReason.Consumed && ended.Reason != EronyaShieldEndReason.Expired) ||
                !EronyaGeotharEndedShields.Add(ended.InstanceId)) return;

            if (ended.EffectId == "golem-tectonico-guardia-de-piedra" && ended.Target == owner && EronyaGeotharAlive(owner))
            {
                const string effect = "golem-tectonico-relevo-de-guardia";
                if (Has(owner, effect)) EronyaHeal(owner, owner, EronyaGeotharInt(owner, effect, "heal", 12), effect);
            }

        }
        private void EronyaGeotharMovementStarted(ActorClock actor)
        {
            EronyaGeotharResetStationary(actor);
            if(Id(actor)!="la-minera"||!actor.Unit.IsUnderground)return;
            var state=EronyaGeotharStateFor(actor);
            state.TunnelStepTo=actor.MovementStep.Destination;
            actor.Unit.UndergroundRemaining=Math.Max(0,actor.MovementStep.ArrivalTick-tick)*TickDuration;
        }
        private void EronyaGeotharMoved(ActorClock actor, BoardCell from, BoardCell to, bool forced)
        {
            EronyaGeotharResetStationary(actor);
            if(Id(actor)!="la-minera"||!EronyaGeotharStates.TryGetValue(actor,out var state)||state.TunnelPhase==MineraTunnelPhase.Surface)return;
            if(forced){state.TunnelCell=to;state.TunnelStepTo=null;return;}
            if(!ReferenceEquals(from,state.TunnelCell)||!ReferenceEquals(to,state.TunnelStepTo))
            {CancelMineraTunnel(actor);return;}
            if(actor.Unit.IsUnderground&&EronyaHasTrick(actor,2))PlantMineraMine(actor,from);
            state.TunnelCell=to;state.TunnelStepTo=null;actor.Unit.UndergroundRemaining=0;
            if(state.InitialTunnelSteps>0)state.InitialTunnelSteps--;
        }
        private void EronyaGeotharBasicImpact(ActorClock actor, EronyaHit hit)
        {

        }
        private void EronyaGeotharAfterOwnImpact(ActorClock actor, EronyaHit hit) { }
        private void EronyaGeotharBeforeDamage(ActorClock defender, EronyaDamage damage) { }
        private void EronyaGeotharAfterDamage(ActorClock defender,EronyaHit hit)
        {
            if(Id(defender)=="golem-tectonico"&&EronyaHasTrick(defender,2)&&hit.PreciseHealthDamage+hit.PreciseShieldDamage>0m)
                VisualGrantMana(defender,V(defender,"golem-tectonico-relevo-de-guardia","energyOnReceivedHit",3));
        }
        private void EronyaGeotharBeforeOutgoing(ActorClock source,EronyaDamage damage)
        {
            float visualBefore=damage.Amount;
            if(Id(source)!="korran"||!EronyaHasTrick(source,1)||!KorranIsolated(source,damage.Target))return;
            if(damage.Origin==EronyaDamageOrigin.Basic)damage.Amount+=V(source,"korran-mandato-firme","basicBonusDamage",3);
            else if(damage.EffectId=="korran-bastion-imperial")damage.Amount+=V(source,"korran-mandato-firme","superBonusDamage",6);
                    if(damage.Amount>visualBefore)damage.IsolationVisual=true;
        }
        private void EronyaGeotharStatusAttempt(ActorClock target, ActorClock source, EronyaStatusKind kind, string effectId) { }
        private void EronyaGeotharInterrupt(ActorClock actor, EronyaInterruptReason reason) { if(reason!=EronyaInterruptReason.Stun&&reason!=EronyaInterruptReason.InvalidTarget)CancelMineraTunnel(actor); }
        // Do not remove source-owned Sello on caster death.
        private void EronyaGeotharDied(ActorClock actor) { CancelMineraTunnel(actor); }
        private void EronyaGeotharEnd(ActorClock actor) { CancelMineraTunnel(actor);if (actor != null) {EronyaGeotharStates.Remove(actor);mineraMines.RemoveAll(m=>m.Source==actor);} }
        private void EronyaGeotharClear() { foreach(var actor in EronyaGeotharStates.Keys.ToArray())CancelMineraTunnel(actor);EronyaGeotharStates.Clear(); EronyaGeotharEndedShields.Clear();ProtectoraShieldSpeed.Clear();maraMirrors.Clear(); }
        private float ProtectoraAttackSpeed(ActorClock actor)
        {
            if(actor==null||!eronyaStates.TryGetValue(actor,out var state))return 0;
            float speed=0;foreach(var layer in state.Shields.Layers)
                if(ProtectoraShieldSpeed.TryGetValue(layer.InstanceId,out var bonus))speed+=bonus;
            return speed;
        }

        private sealed class MaraMirror
        {public ActorClock Source;public int Version,SourceVersion,Until;public float Fraction;}
        private readonly Dictionary<ActorClock,MaraMirror> maraMirrors=new Dictionary<ActorClock,MaraMirror>();
        private void ReflectMaraHit(EronyaHit hit)
        {
            if(!hit.CanReflect||!hit.IsAttack||!hit.ValidContact||hit.Source==null||!maraMirrors.TryGetValue(hit.Target,out var mirror)||
                mirror.Version!=hit.Target.Unit.CombatResetVersion||mirror.Source.Unit.CombatResetVersion!=mirror.SourceVersion||mirror.Until<=tick||!EronyaValidActor(hit.Source))return;
            // Concentrated and joint returns take priority over the mirror.
            if(Has(hit.Target,"bugaloo-reflect")&&hit.Target.SuperUntil>tick || hit.ReductionEffectId==EronyaAireolaWinds)return;
            float amount=(float)(hit.PreciseHealthDamage+hit.PreciseShieldDamage)*mirror.Fraction;
            if(amount<=0)return;
            var payloads=eronyaAttackContexts.TryGetValue(hit.AttackId,out var original)?original.MirrorPayloads.Where(p=>p.Target==hit.Target).ToArray():Array.Empty<EronyaMirrorPayload>();
            EronyaQueueProjectile(hit.Target,hit.Source,hit.EffectId,()=>
            {
                bool landed=false;
                foreach(var target in MaraMirrorTargets(hit))
                {
                    var reflected=EronyaDealDamageCore(hit.Target,target,amount,hit.EffectId,EronyaDamageOrigin.Reflection,0,false,preciseReflection:true);
                    if(reflected.ValidContact)foreach(var payload in payloads)payload.Apply(hit.Target,target);
                    landed|=reflected.Landed;
                }
                if(landed&&EronyaGeotharAlive(mirror.Source))EronyaAddMana(mirror.Source,V(mirror.Source,"protectora-del-mausoleo-sello-ancestral","superEnergy",1));
            },allowDefeatedSource:true);
        }

        private IEnumerable<ActorClock> MaraMirrorTargets(EronyaHit hit)
        {
            var center=hit.Source.Unit.CurrentCell;
            if(center==null)return Array.Empty<ActorClock>();
            BoardCell[] cells;
            if(AbilityAreaCatalog.Supports(hit.EffectId))
            {
                var area=hit.Source.Unit.BaseStats.AreaFor(hit.EffectId);
                var footprint=area?.IsEdited==true?AbilityAreaResolver.Resolve(area,center.X,center.Y,BoardManager.Width,BoardManager.Height):
                    AbilityAreaCatalog.OriginalPreview(hit.EffectId,(effect,key,fallback)=>V(hit.Source,effect,key,fallback),effect=>Has(hit.Source,effect),center.X,center.Y,hit.Source.Unit.Side==BoardSide.Red);
                cells=footprint.Select(c=>board.GetCell(c.X,c.Y)).Where(c=>c!=null).ToArray();
            }
            else cells=ImpactAreaCells(new PendingImpact{Source=hit.Source,Target=hit.Source.Unit,Effect=hit.EffectId},out _);
            if(cells.Length==0)return new[]{hit.Source};
            var set=new HashSet<BoardCell>(cells);
            return actors.Where(a=>EronyaValidActor(a)&&a.Unit.Side==hit.Source.Unit.Side&&set.Contains(a.Unit.CurrentCell)).ToArray();
        }

        private bool BeginMineraTunnel(ActorClock actor)
        {
            if(!EronyaValidActor(actor)||actor.Unit.IsFlying||IsTravelling(actor)||actor.AbilityMotionUntil>tick||actor.EronyaBasicMotionUntil>tick||
                pending.Any(p=>p.Source==actor&&p.RequiresRange&&p.ReleaseTick>tick))return false;
            var state=EronyaGeotharStateFor(actor);if(state.TunnelPhase!=MineraTunnelPhase.Surface)return false;
            int entry=Math.Max(0,EronyaGeotharTicks(actor,"la-minera-veta-expuesta","entryDuration",.2f));
            state.TunnelPhase=MineraTunnelPhase.Entering;state.TunnelCell=actor.Unit.CurrentCell;state.TunnelStepTo=null;
            state.TunnelTransitionEnd=tick+entry;
            actor.Unit.SetState(UnitState.Moving);
            actor.Unit.BurrowEntryRemaining=entry*TickDuration;
            if(entry>0)PublishMineraTransition(actor,state.TunnelTransitionEnd);
            AdvanceMineraTunnel(actor,state);return true;
        }
        private void PublishMineraTransition(ActorClock actor,int end)
        {
            var cell=actor.Unit.CurrentCell;
            EronyaPublishDisplacement(new CombatDisplacementSnapshot(actor.Unit,cell,cell,
                CombatDisplacementKind.Tunnel,++eronyaEventSequence,tick,end,end==tick));
        }
        private void AdvanceMineraTunnel(ActorClock actor,EronyaGeotharState state)
        {
            if(state.TunnelPhase==MineraTunnelPhase.Surface)return;
            if(!EronyaValidActor(actor)||actor.Unit.IsRoundFrozen||actor.Unit.IsFlying||
                !ReferenceEquals(actor.Unit.CurrentCell,state.TunnelCell))
            {CancelMineraTunnel(actor);return;}
            if(state.TunnelPhase==MineraTunnelPhase.Entering)
            {
                actor.Unit.BurrowEntryRemaining=Math.Max(0,state.TunnelTransitionEnd-tick)*TickDuration;
                if(tick<state.TunnelTransitionEnd)return;
                state.TunnelPhase=MineraTunnelPhase.Underground;actor.Unit.IsUnderground=true;
                // The opening flash travels beneath the surface occupancy layer.
                if(state.InitialTunnelActive)state.TunnelCell.ClearOccupant(actor.Unit);
                actor.Unit.BurrowEntryRemaining=0;

                PublishMineraTransition(actor,tick);
            }
            if(state.TunnelPhase==MineraTunnelPhase.Underground)
            {
                // Only the current cardinal step has a travel clock. Being underground has no timeout.
                actor.Unit.UndergroundRemaining=IsTravelling(actor)?Math.Max(0,actor.MovementStep.ArrivalTick-tick)*TickDuration:0;
                if(state.TunnelStepTo!=null&&!IsTravelling(actor))
                {CancelMovementStep(actor);state.TunnelStepTo=null;}
            }
            if(state.TunnelPhase==MineraTunnelPhase.Exiting)
            {
                actor.Unit.BurrowExitRemaining=Math.Max(0,state.TunnelTransitionEnd-tick)*TickDuration;
                if(tick>=state.TunnelTransitionEnd)CancelMineraTunnel(actor);
            }
        }
        private void ExitMineraTunnel(ActorClock actor,EronyaGeotharState state)
        {
            if(state.InitialTunnelActive&&!TrySurfaceMinera(actor,state))return;
            state.InitialTunnelSteps=0;state.InitialTunnelActive=false;state.TunnelPhase=MineraTunnelPhase.Exiting;
            state.TunnelTransitionEnd=tick+Math.Max(0,EronyaGeotharTicks(actor,"la-minera-veta-expuesta","exitDuration",.2f));
            actor.Unit.IsUnderground=false;actor.Unit.UndergroundRemaining=0;
            if(EronyaHasTrick(actor,1))EronyaShield(actor,actor,"la-minera-recuperacion-de-veta",
                EronyaGeotharInt(actor,"la-minera-recuperacion-de-veta","shield",10),
                EronyaGeotharTicks(actor,"la-minera-recuperacion-de-veta","duration",20));
            actor.Unit.BurrowExitRemaining=(state.TunnelTransitionEnd-tick)*TickDuration;
            PublishMineraTransition(actor,state.TunnelTransitionEnd);
            if(state.TunnelTransitionEnd==tick)CancelMineraTunnel(actor);
        }
        // Runs before the ordinary action gate so the opening advance can use the opening window.
        // The opening flash uses its own clock and crosses the surface layer.
        // Natural Trick movement retains normal navigation, reservations and speed.
        private bool ActMineraTunnel(ActorClock actor,List<BoardMovementIntent> moves,List<ActorClock> moving)
        {
            var state=EronyaGeotharStateFor(actor);
            if(state.TunnelPhase==MineraTunnelPhase.Surface)return false;
            if(state.TunnelPhase!=MineraTunnelPhase.Underground||IsTravelling(actor)||actor.Unit.IsStunned||actor.Unit.IsRooted||actor.Unit.IsBeingPulled||actor.StunUntil>tick||actor.RootUntil>tick)return true;
            if(state.InitialTunnelActive)
            {
                var cell=actor.Unit.CurrentCell;
                var next=state.InitialTunnelSteps>0?board.GetCell(cell.X,cell.Y+Forward(actor.Unit)):null;
                if(next!=null)
                {
                    if(tick>=actor.NextMove)
                    {
                        int duration=Math.Max(1,EronyaGeotharTicks(actor,"la-minera-tunel-subterraneo","initialStepSeconds",.6f));
                        actor.NextMove=tick+duration;actor.NextAttack=Math.Max(actor.NextAttack,actor.NextMove);
                        cell.ClearOccupant(actor.Unit);
                        BeginMovementStep(actor,next,true);
                    }
                    return true;
                }
                // Complete the authored distance (clamped only by the board), then emerge even with Trick 1.
                ExitMineraTunnel(actor,state);return true;
            }
            if(!EronyaHasTrick(actor,0)||actor.Unit.IsPassiveTrainingTarget)
            {ExitMineraTunnel(actor,state);return state.TunnelPhase!=MineraTunnelPhase.Surface;}
            var selection=EronyaSelectBasicAction(actor);
            if(selection.Target!=null)EronyaSetBasicTarget(actor,Clock(selection.Target));
            if(selection.Status==CombatTargetSelectionStatus.ReadyToAttack)
            {ExitMineraTunnel(actor,state);return state.TunnelPhase!=MineraTunnelPhase.Surface;}
            if(selection.Status==CombatTargetSelectionStatus.MoveRequested&&tick>=actor.NextMove&&selection.NextCell!=null&&
                CombatTargetSelector.ManhattanDistance(actor.Unit.CurrentCell,selection.NextCell)==1)
            {moves.Add(new BoardMovementIntent(actor.Unit,selection.NextCell));moving.Add(actor);}
            return true; // A valid blocked route may wait and retry without surfacing, re-entry heals or a timeout.
        }
        // Emerge at the authored endpoint. Move an occupant to the nearest free cell (Y/X ties).
        // A blocked terrain endpoint falls back to the nearest legal surface cell.
        // If the surface is full, remain underground and retry without corrupting occupancy.
        private bool TrySurfaceMinera(ActorClock actor,EronyaGeotharState state,bool displaceOccupant=true)
        {
            var unit=actor.Unit;var origin=unit.CurrentCell;
            if(origin==null)return false;
            if(ReferenceEquals(origin.OccupiedBy,unit))return true;
            if(displaceOccupant&&!origin.IsBlocked)
            {
                // An unconfirmed arrival is not an occupant: release that route before emerging.
                if(origin.ReservedBy!=null&&!ReferenceEquals(origin.ReservedBy,unit))
                {
                    var reservationOwner=origin.ReservedBy;
                    var reservingClock=actors.Find(a=>ReferenceEquals(a.Unit,reservationOwner));
                    if(reservingClock!=null)CancelMovementStep(reservingClock);
                    board.CancelReservation(reservationOwner);
                }
                if(origin.OccupiedBy is BattleUnit occupant&&!ReferenceEquals(occupant,unit))
                {
                    if(!MoveMineraLandingOccupant(occupant,origin))return false;
                }
                if(origin.CanBeOccupiedBy(unit)&&origin.TryOccupy(unit))return true;
            }
            var destination=board.GetAllCells().Where(c=>c.CanBeOccupiedBy(unit))
                .OrderBy(c=>CombatTargetSelector.ManhattanDistance(origin,c)).ThenBy(c=>c.Y).ThenBy(c=>c.X).FirstOrDefault();
            if(destination==null||!destination.TryOccupy(unit))return false;
            unit.SetCurrentCell(destination);state.TunnelCell=destination;actor.LastCell=destination;
            if(destination!=origin)EronyaPublishDisplacement(new CombatDisplacementSnapshot(unit,origin,destination,
                CombatDisplacementKind.Teleport,++eronyaEventSequence,tick,tick,true));
            return true;
        }
        private bool MoveMineraLandingOccupant(BattleUnit occupant,BoardCell origin)
        {
            if(occupant.IsProtectedDuringJump)return false;
            var destination=board.GetAllCells().Where(c=>c!=origin&&c.CanBeOccupiedBy(occupant))
                .OrderBy(c=>CombatTargetSelector.ManhattanDistance(origin,c)).ThenBy(c=>c.Y).ThenBy(c=>c.X).FirstOrDefault();
            if(destination==null)return false;
            var displaced=actors.Find(a=>ReferenceEquals(a.Unit,occupant));
            if(displaced!=null)CancelMovementStep(displaced);
            board.CancelReservation(occupant);
            if(!board.TryRepositionUnit(occupant,destination))return false;
            if(displaced!=null)
            {
                displaced.LastCell=destination;
                const int hopTicks=2;
                displaced.AbilityMotionUntil=Math.Max(displaced.AbilityMotionUntil,tick+hopTicks);
                displaced.NextMove=Math.Max(displaced.NextMove,tick+hopTicks);
                displaced.NextAttack=Math.Max(displaced.NextAttack,tick+hopTicks);
                // Update navigation bookkeeping without firing movement Tricks or treating the hop as a push.
                EronyaGeotharResetStationary(displaced);
                if(EronyaGeotharStates.TryGetValue(displaced,out var tunnel)&&tunnel.TunnelPhase!=MineraTunnelPhase.Surface)
                {tunnel.TunnelCell=destination;tunnel.TunnelStepTo=null;}
            }
            lastChangeTick=tick;
            EronyaPublishDisplacement(new CombatDisplacementSnapshot(occupant,origin,destination,
                CombatDisplacementKind.QuickHop,++eronyaEventSequence,tick,tick+2,false));
            return true;
        }
        private void CancelMineraTunnel(ActorClock actor)
        {
            if(actor==null||!EronyaGeotharStates.TryGetValue(actor,out var state)||state.TunnelPhase==MineraTunnelPhase.Surface)return;
            if(state.TunnelStepTo!=null&&actor.MovementStep?.Destination==state.TunnelStepTo)CancelMovementStep(actor);
            if(actor.Unit!=null)
            {
                if(state.TunnelStepTo!=null&&ReferenceEquals(actor.Unit.ReservedCell,state.TunnelStepTo))board.CancelReservation(actor.Unit);
                if(state.InitialTunnelActive&&actor.Unit.IsAlive&&state.ResetVersion==actor.Unit.CombatResetVersion&&
                    !TrySurfaceMinera(actor,state,false))board.ReleaseUnit(actor.Unit);
                actor.Unit.IsUnderground=false;
                actor.Unit.UndergroundRemaining=actor.Unit.BurrowEntryRemaining=actor.Unit.BurrowExitRemaining=0;
                if(actor.Unit.IsAlive)actor.Unit.SetState(UnitState.Idle);
            }
            state.TunnelPhase=MineraTunnelPhase.Surface;state.InitialTunnelSteps=0;state.InitialTunnelActive=false;state.TunnelStepTo=null;
        }
        private sealed class MineraMine
        {public ActorClock Source;public int Version,Until,Triggered;public BoardCell Cell;}
        private readonly List<MineraMine> mineraMines=new List<MineraMine>();
        // Presentation queries the authoritative mine ledger; death of its caster does not remove a planted mine.
        public bool HasActiveMineraMine(MonsterPouch.Gameplay.Units.BattleUnit source,BoardCell cell)
            =>begun&&!Finished&&source!=null&&cell!=null&&mineraMines.Any(m=>m.Source.Unit==source&&m.Cell==cell&&m.Version==source.CombatResetVersion);
        private void PlantMineraMine(ActorClock actor,BoardCell cell)
        {
            if(cell==null||mineraMines.Any(m=>m.Source==actor&&m.Cell==cell))return;
            mineraMines.Add(new MineraMine{Source=actor,Version=actor.Unit.CombatResetVersion,Cell=cell,
                Until=tick+EronyaGeotharTicks(actor,"la-minera-derrumbe","duration",5)});
            AreaEffect?.Invoke(actor.Unit,"la-minera-mine-planted",new[]{cell});
        }
        private void TickMineraMines(ActorClock actor)
        {
            foreach(var mine in mineraMines.Where(m=>m.Source==actor).ToArray())
            {
                if(actor.Unit.CombatResetVersion!=mine.Version){mineraMines.Remove(mine);continue;}
                var occupant=mine.Cell.OccupiedBy as MonsterPouch.Gameplay.Units.BattleUnit;
                if(mine.Triggered==0&&occupant!=null&&occupant.IsAlive&&occupant.Side!=actor.Unit.Side)
                    mine.Triggered=tick+Math.Max(1,EronyaGeotharTicks(actor,"la-minera-derrumbe","triggerDelay",.3f));
                if(tick<mine.Until&&(mine.Triggered==0||tick<mine.Triggered))continue;
                mineraMines.Remove(mine);
                var side=actor.Unit.Side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue;
                foreach(var enemy in SelectAbilityArea(actor,"la-minera-derrumbe",mine.Cell,side,
                    ()=>EronyaInRadius(mine.Cell,side,1),emitEffect:false))
                    EronyaDealDamage(actor,enemy,V(actor,"la-minera-derrumbe","damage",12),"la-minera-derrumbe");
                AreaEffect?.Invoke(actor.Unit,"la-minera-derrumbe",new[]{mine.Cell});
            }
        }
        private void CancelInvalidMineraTunnels()
        {
            foreach(var source in mineraMines.Select(m=>m.Source).Distinct().ToArray())TickMineraMines(source);
            foreach(var pair in EronyaGeotharStates)
                if(pair.Value.TunnelPhase!=MineraTunnelPhase.Surface&&!EronyaValidActor(pair.Key))CancelMineraTunnel(pair.Key);
        }
    }
}
