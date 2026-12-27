using System;
using System.Linq;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Gameplay.Match
{
    // Staging only. Shared helpers and simultaneous settlement belong to core contracts 1.0-1.11.
    public sealed partial class CombatSimulation
    {
        private sealed class EronyaVolkanarState
        {
            public int ResetVersion, ConquestCount, SpeedStacks, InitialSpeedUntil;
            public bool OpeningAttempted, HiddenBladeReady;
            public bool JumpActive, JumpLanded;
            public BoardCell JumpFrom, JumpTo;
            public ActorClock JumpTarget;
            public int JumpTargetVersion;
            public DagataJumpTiming JumpTiming;
        }
        private readonly Dictionary<ActorClock, EronyaVolkanarState> EronyaVolkanarStates =
            new Dictionary<ActorClock, EronyaVolkanarState>();
        private bool EronyaVolkanarOwns(ActorClock actor)
        {
            if (actor == null || actor.Unit == null) return false;
            string id = Id(actor);
            return id == "serya" || id == "legionario" || id == "dagata" || id == "canonero-del-orvek";
        }
        private EronyaVolkanarState EronyaVolkanarStateFor(ActorClock actor)
        {
            EronyaVolkanarState state;
            if (!EronyaVolkanarStates.TryGetValue(actor, out state) || state.ResetVersion != actor.Unit.CombatResetVersion)
            {
                state = new EronyaVolkanarState { ResetVersion = actor.Unit.CombatResetVersion };
                EronyaVolkanarStates[actor] = state;
            }
            return state;
        }
        private int EronyaVolkanarInt(ActorClock actor, string effect, string key, int fallback) =>
            Math.Max(0, (int)Math.Round(V(actor, effect, key, fallback), MidpointRounding.AwayFromZero));
        private int EronyaVolkanarTicks(ActorClock actor, string effect, string key, float seconds) =>
            FactionParameterTicks(key, V(actor, effect, key, seconds));
        private bool EronyaVolkanarLegal(ActorClock actor, ActorClock target, int range) =>
            actor != null && actor.Unit != null && actor.Unit.IsAlive && actor.Unit.CurrentCell != null &&
            target != null && target.Unit != null && target.Unit.IsAlive && target.Unit.CurrentCell != null &&
            actor.Unit.Side != target.Unit.Side && EronyaDistance(actor.Unit.CurrentCell, target.Unit.CurrentCell) <= range;
        // Serya's Super uses square primary reach, consistent with her basic attacks.
        private bool EronyaVolkanarSuperLegal(ActorClock actor, ActorClock target, int range) =>
            Id(actor) == "serya"
                ? EronyaVolkanarLegal(actor, target, int.MaxValue) &&
                    CombatTargetSelector.IsInAttackRange(actor.Unit.CurrentCell, target.Unit.CurrentCell, range) &&
                    EronyaCanReach(actor, target)
                : EronyaVolkanarLegal(actor, target, range);
        // Equal distance/health retains EronyaEnemies canonical team-slot ordering.
        // Contract1.6 guarantees this order; verify its connected implementation during integration.
        private ActorClock EronyaVolkanarNearest(ActorClock actor, int range)
        {
            ActorClock chosen = null;
            int distance = int.MaxValue;
            decimal health = decimal.MaxValue;
            foreach (var enemy in EronyaEnemies(actor, Id(actor) == "serya" ? int.MaxValue : range))
            {
                if (!EronyaVolkanarSuperLegal(actor, enemy, range)) continue;
                int d = EronyaDistance(actor.Unit.CurrentCell, enemy.Unit.CurrentCell);
                decimal hp = EronyaHealthFraction(enemy);
                if (d > distance || d == distance && hp >= health) continue;
                chosen = enemy; distance = d; health = hp;
            }
            return chosen;
        }
        private string EronyaVolkanarActiveId(ActorClock actor)
        {
            switch (Id(actor))
            {
                case "serya": return "serya-avance-de-la-llama";
                case "canonero-del-orvek": return "canonero-del-orvek-bomba-de-crater";
                default: return null;
            }
        }
        private void EronyaVolkanarBegin(ActorClock actor)
        {
            if (!EronyaVolkanarOwns(actor) || !actor.Unit.IsAlive) return;
            var state = EronyaVolkanarStateFor(actor);
            if (state.OpeningAttempted) return;
            state.OpeningAttempted = true;
            if (Id(actor) == "legionario")
            {
                if(EronyaHasTrick(actor,1))
                    PrepareOpeningFlash(actor,"legionario-segunda-marcha",() => {
                        state.InitialSpeedUntil=tick+EronyaVolkanarTicks(actor,"legionario-segunda-marcha","boostDuration",5);
                        AbilityUsed?.Invoke(actor.Unit,"legionario-segunda-marcha");
                    });
            }
            else if (Id(actor) == "dagata") EronyaVolkanarOpeningJump(actor, state);
        }
        private bool EronyaVolkanarOpeningJump(ActorClock actor, EronyaVolkanarState state, bool ignoreNearby = false)
        {
            var origin = actor.Unit.CurrentCell;
            if (origin == null || state.JumpActive) return false;
            if (!ignoreNearby && EronyaEnemies(actor, BoardManager.Width + BoardManager.Height).Exists(e =>
                CombatTargetSelector.IsInAttackRange(origin,e.Unit.CurrentCell,EronyaVolkanarInt(actor,DagataOpeningEffect,"nearbyRange",1)))) return false;
            ActorClock target = null;
            int farthest = -1;
            decimal health = decimal.MaxValue;
            foreach (var enemy in EronyaEnemies(actor, BoardManager.Width + BoardManager.Height))
            {
                if (!EronyaVolkanarLegal(actor, enemy, BoardManager.Width + BoardManager.Height)) continue;
                int distance = EronyaDistance(origin, enemy.Unit.CurrentCell);
                decimal fraction = EronyaHealthFraction(enemy);
                if (distance < farthest || distance == farthest && fraction >= health) continue;
                target = enemy; farthest = distance; health = fraction;
            }
            if (target == null) return false;
            var center = target.Unit.CurrentCell;
            var candidates = new List<BoardCell>();
            int[] dx = { 0, 1, 0, -1 }, dy = { -1, 0, 1, 0 };
            for (int i = 0; i < 4; i++)
            {
                var cell = board.GetCell(center.X + dx[i], center.Y + dy[i]);
                if (cell != null && EronyaIsFree(cell)) candidates.Add(cell);
            }
            candidates.Sort((a, b) =>
            {
                int distance = EronyaDistance(origin, a).CompareTo(EronyaDistance(origin, b));
                if (distance != 0) return distance;
                int row = actor.Unit.Side == BoardSide.Blue ? a.Y.CompareTo(b.Y) : b.Y.CompareTo(a.Y);
                return row != 0 ? row : actor.Unit.Side == BoardSide.Blue ? a.X.CompareTo(b.X) : b.X.CompareTo(a.X);
            });
            if (candidates.Count == 0) return false;
            return BeginDagataJump(actor, state, target, candidates[0]);
        }
        private void EronyaVolkanarTick(ActorClock actor)
        {
            if (Id(actor) == "dagata" && EronyaVolkanarStates.TryGetValue(actor, out var jumpState))
                {
                AdvanceDagataJump(actor, jumpState);
                if(!jumpState.JumpActive && !jumpState.HiddenBladeReady && !actor.Unit.IsPassiveTrainingTarget)
                    EronyaVolkanarOpeningJump(actor,jumpState);
            }
            TickSeryaFlames(actor);
        }
        private bool EronyaVolkanarTryPlanCast(ActorClock actor, out EronyaCastPlan plan)
        {
            plan = null;
            if (!EronyaVolkanarOwns(actor) || !actor.Unit.IsAlive || actor.Unit.CurrentCell == null || Id(actor)=="dagata" || Id(actor)=="legionario") return false;
            if(Id(actor)=="serya"){plan=new EronyaCastPlan{EffectId="serya-avance-de-la-llama",Target=actor.Unit};return true;}
            bool cannon = Id(actor) == "canonero-del-orvek";
            int range = EronyaVolkanarInt(actor, EronyaVolkanarActiveId(actor), "range", cannon ? 8 : 1);
            var target = cannon ? null : EronyaBasicTarget(actor);
            if (!EronyaVolkanarSuperLegal(actor, target, range)) target = EronyaVolkanarNearest(actor, range);
            if (target == null) return false;
            plan = new EronyaCastPlan { EffectId = EronyaVolkanarActiveId(actor), Target = target.Unit };
            return true;
        }
        private void EronyaVolkanarBurn(ActorClock actor, ActorClock target, string effect, string damageKey,
            int damage, string durationKey, float seconds)
        {
            EronyaPeriodic(actor, target, EronyaStatusKind.Burn, effect, EronyaVolkanarInt(actor, effect, damageKey, damage),
                EronyaVolkanarTicks(actor, effect, durationKey, seconds), 10);
        }
        private void EronyaVolkanarResolveCast(ActorClock actor, EronyaCastPlan plan)
        {
            if (!EronyaVolkanarOwns(actor) || plan == null || plan.EffectId != EronyaVolkanarActiveId(actor)) return;
            string id = Id(actor), effect = plan.EffectId;
            if(id=="serya"){SeryaShareFlame(actor);return;}
            int range = EronyaVolkanarInt(actor, effect, "range", id == "canonero-del-orvek" ? 8 : 1);
            var target = id == "canonero-del-orvek" ? EronyaVolkanarNearest(actor, range) : plan.Target == null ? null : Clock(plan.Target);
            if (!EronyaVolkanarSuperLegal(actor, target, range)) return;
            if(id=="canonero-del-orvek")
            {BrankoLaunch(actor);return;}

        }
        private void BrankoLaunch(ActorClock actor)
        {
            const string effect="canonero-del-orvek-bomba-de-crater";
            var enemies=EronyaEnemies(actor,EronyaVolkanarInt(actor,effect,"range",8));
            var targets=enemies.Take(1).ToList();
            if(EronyaHasTrick(actor,0))
            {
                int extra=EronyaVolkanarInt(actor,"canonero-del-orvek-carga-fundida","extraProjectiles",2);
                foreach(var enemy in enemies.Take(Math.Max(1,extra)).Concat(enemies.AsEnumerable().Reverse().Take(1)))
                    if(!targets.Contains(enemy)&&targets.Count<1+extra)targets.Add(enemy);
            }
            var damaged=new HashSet<ActorClock>();var grounded=new HashSet<BoardCell>();
            foreach(var target in targets)EronyaQueueAreaProjectile(actor,target,effect,cell=>BrankoBomb(actor,cell,damaged,grounded));
        }
        private void EronyaVolkanarImpactBomb(ActorClock actor,ActorClock target,string effect)
            =>BrankoBomb(actor,target.Unit.CurrentCell,new HashSet<ActorClock>(),new HashSet<BoardCell>());
        private void BrankoBomb(ActorClock actor,BoardCell center,HashSet<ActorClock> damaged,HashSet<BoardCell> grounded)
        {
            if(center==null)return;
            const string effect="canonero-del-orvek-bomba-de-crater";
            string geometry=EronyaHasTrick(actor,2)?"canonero-del-orvek-horno-abierto":effect;
            int width=EronyaVolkanarInt(actor,effect,"width",3),radius=EronyaVolkanarInt(actor,geometry,"radius",4);
            var fallback=new AbilityAreaDefinition{Shape=EronyaHasTrick(actor,2)?AbilityAreaShape.Diamond:AbilityAreaShape.Square,
                SquareSize=width,DiamondRadius=radius,IncludeCenter=true};
            var footprint=ResolveAbilityArea(actor,geometry,center,
                board.GetAllCells().Where(c=>AbilityAreaResolver.Contains(fallback,c.X-center.X,c.Y-center.Y)).ToArray());
            var side=actor.Unit.Side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue;
            foreach(var enemy in EronyaEnemies(actor,int.MaxValue).Where(e=>e.Unit.Side==side&&footprint.Contains(e.Unit.CurrentCell)))
                if(damaged.Add(enemy))EronyaDealDamage(actor,enemy,V(actor,effect,"damage",15),effect);
            if(EronyaHasTrick(actor,1))
            {
                const string floor="canonero-del-orvek-ascuas-persistentes";
                var newCells=footprint.Where(grounded.Add).ToArray();
                if(newCells.Length>0)AddRuleGroundDamage(actor,newCells,EronyaVolkanarInt(actor,floor,"damagePerPulse",3),
                    EffectDurationTicks(V(actor,floor,"duration",3)),Math.Max(1,ToTicks(V(actor,floor,"pulseInterval",1))));
            }
            EronyaEmitAbility(actor,effect,footprint);
        }

        private void EronyaVolkanarBasicImpact(ActorClock actor, EronyaHit hit)
        {
            if (!EronyaVolkanarOwns(actor) || hit == null || !hit.Landed || hit.Origin != EronyaDamageOrigin.Basic ||
                hit.Target == null || hit.Target.Unit == null || hit.SourceResetVersion != actor.Unit.CombatResetVersion ||
                hit.TargetResetVersion != hit.Target.Unit.CombatResetVersion) return;
            string id = Id(actor);
            if(id=="serya") { /* The attack effect is applied for every confirmed basic packet by the core. */ }
            else if (id == "canonero-del-orvek") { }
            else if (id == "legionario")
            {
                var state=EronyaVolkanarStateFor(actor);
                // Base Escalator is driven only by the character effect profile.
                if(EronyaHasTrick(actor,2)&&EronyaValidActor(hit.Target)&&!RuleBlocks(hit.Target,RuleEffectId.Burn))
                {
                    const string effect="legionario-fuego-interior";
                    int duration=EronyaVolkanarTicks(actor,effect,"burnDuration",2);
                    int interval=EronyaVolkanarTicks(actor,effect,"tickInterval",1);
                    int stacks=EronyaVolkanarInt(actor,effect,"maxStacks",1);
                    if(duration>0&&interval>0&&stacks>0)
                    {
                        eronyaPeriodic.ApplyLegionarioBurn(actor.Unit.UnitId,actor.Unit.CombatResetVersion,
                            hit.Target.Unit.UnitId,hit.Target.Unit.CombatResetVersion,effect,
                            (decimal)V(actor,effect,"burnDamage",3),tick,duration,interval,stacks,V(actor,effect,"refreshOnHit",1)>0);
                        EronyaState(hit.Target).Revision++;
                    }
                }
            }

        }
        private float LegionarioAttackSpeed(ActorClock actor)
        {
            if(Id(actor)!="legionario"||!EronyaVolkanarStates.TryGetValue(actor,out var state)||state.ResetVersion!=actor.Unit.CombatResetVersion)return 0;
            float result=0;
            if(EronyaHasTrick(actor,1)&&tick<state.InitialSpeedUntil)result+=V(actor,"legionario-segunda-marcha","attackSpeed",30)/100f;
            return result;
        }
        private void EronyaVolkanarKilled(ActorClock killer, ActorClock victim, EronyaHit finalHit)
        {
            if(Id(killer)=="dagata" && EronyaHasTrick(killer,1) && EronyaValidActor(killer) && finalHit?.Source==killer)
            {
                CancelDagataJump(killer);CancelMovementStep(killer);board.CancelReservation(killer.Unit);
                var jump=EronyaVolkanarStateFor(killer);
                if(EronyaVolkanarOpeningJump(killer,jump,true))EronyaSetBasicTarget(killer,jump.JumpTarget);
                return;
            }
        }
        private sealed class SeryaSharedFire
        {public ActorClock Owner,Ally;public int OwnerVersion,AllyVersion,Until;}
        private sealed class SeryaSpread
        {
            public ActorClock Owner,Source;public int OwnerVersion,Next,Remaining;public BoardCell Cell;
            public float Damage,Duration;public bool Stacking;
            public readonly HashSet<ActorClock> Visited=new HashSet<ActorClock>();
        }
        private readonly List<SeryaSharedFire> seryafires=new List<SeryaSharedFire>();
        private readonly List<SeryaSpread> seryaspreads=new List<SeryaSpread>();
        private void SeryaShareFlame(ActorClock actor)
        {
            const string effect="serya-avance-de-la-llama";
            var recipients=SelectAbilityArea(actor,effect,actor.Unit.CurrentCell,actor.Unit.Side,
                ()=>EronyaAllies(actor,EronyaVolkanarInt(actor,effect,"radius",2)),includeSource:true);
            foreach(var ally in recipients)
            {
                seryafires.RemoveAll(p=>p.Owner==actor&&p.Ally==ally);
                seryafires.Add(new SeryaSharedFire{Owner=actor,Ally=ally,OwnerVersion=actor.Unit.CombatResetVersion,
                    AllyVersion=ally.Unit.CombatResetVersion,Until=EffectUntilTick(V(actor,effect,"duration",5))});
                NotifyEffectVisual(ally,"imbue");
            }
            EronyaEmitAbility(actor,effect,recipients.Select(a=>a.Unit.CurrentCell).ToArray());
        }
        private void SeryaAlliedBasic(ActorClock source,ActorClock target)
        {
            foreach(var fire in seryafires.Where(p=>p.Ally==source&&p.Until>tick&&p.Owner.Unit.CombatResetVersion==p.OwnerVersion&&
                p.Ally.Unit.CombatResetVersion==p.AllyVersion).ToArray())
                SeryaBurn(fire.Owner,source,target,V(fire.Owner,"serya-avance-de-la-llama","burnDamage",1),
                    V(fire.Owner,"serya-avance-de-la-llama","burnDuration",3),true);
        }
        private void SeryaBurn(ActorClock owner,ActorClock source,ActorClock target,float damage,float duration,bool stacking,bool propagate=true)
        {
            if(!EronyaValidActor(target)||RuleBlocks(target,RuleEffectId.Burn)||damage<=0||duration<=0)return;
            string effect=stacking?"serya-avance-de-la-llama":"serya-impetu";
            if(stacking)eronyaPeriodic.ApplySeryaBurn(source.Unit.UnitId,source.Unit.CombatResetVersion,
                target.Unit.UnitId,target.Unit.CombatResetVersion,effect,(decimal)damage,tick,EffectDurationTicks(duration));
            else EronyaPeriodic(source,target,EronyaStatusKind.Burn,effect,Math.Max(1,(int)Math.Round(damage)),EffectDurationTicks(duration),10);
            if(propagate&&Id(owner)=="serya"&&EronyaHasTrick(owner,0))
            {
                const string spread="serya-combustion";
                int count=EronyaVolkanarInt(owner,spread,"propagationTargets",2);
                if(count<=0)return;
                var chain=new SeryaSpread{Owner=owner,Source=source,OwnerVersion=owner.Unit.CombatResetVersion,Cell=target.Unit.CurrentCell,
                    Remaining=count,Next=tick+Math.Max(1,EronyaVolkanarTicks(owner,spread,"propagationInterval",.5f)),Damage=damage,Duration=duration,Stacking=stacking};
                chain.Visited.Add(target);seryaspreads.Add(chain);
            }
        }
        private void TickSeryaFlames(ActorClock actor)
        {
            if(Id(actor)!="serya"||!EronyaValidActor(actor))return;
            seryafires.RemoveAll(p=>p.Until<=tick||p.Owner.Unit.CombatResetVersion!=p.OwnerVersion||p.Ally.Unit.CombatResetVersion!=p.AllyVersion);
            const string spread="serya-combustion";
            foreach(var chain in seryaspreads.Where(p=>p.Owner==actor).ToArray())
            {
                if(actor.Unit.CombatResetVersion!=chain.OwnerVersion){seryaspreads.Remove(chain);continue;}
                if(tick<chain.Next)continue;
                int width=EronyaVolkanarInt(actor,spread,"propagationWidth",3);
                var area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=width,IncludeCenter=true};
                var next=EronyaEnemies(actor,int.MaxValue).Where(e=>!chain.Visited.Contains(e)&&
                    AbilityAreaResolver.Contains(area,e.Unit.CurrentCell.X-chain.Cell.X,e.Unit.CurrentCell.Y-chain.Cell.Y))
                    .OrderBy(e=>EronyaDistance(e.Unit.CurrentCell,chain.Cell)).ThenBy(e=>e.Unit.UnitId,StringComparer.Ordinal).FirstOrDefault();
                if(next==null){seryaspreads.Remove(chain);continue;}
                chain.Visited.Add(next);chain.Cell=next.Unit.CurrentCell;
                SeryaBurn(actor,chain.Source,next,chain.Damage,chain.Duration,chain.Stacking,false);
                if(!RuleBlocks(next,RuleEffectId.Burn))NotifyEffectVisual(next,"spread");
                chain.Next=tick+Math.Max(1,EronyaVolkanarTicks(actor,spread,"propagationInterval",.5f));
                if(--chain.Remaining<=0)seryaspreads.Remove(chain);
            }
            int burning=EronyaEnemies(actor,int.MaxValue).Count(e=>EronyaHasStatus(e,EronyaStatusKind.Burn));
            const string rage="serya-frente-abrasador";
            if(EronyaHasTrick(actor,1)&&burning>0)EronyaApplyPermanentStatus(actor,actor,EronyaStatusKind.AttackSpeed,rage,
                burning*V(actor,rage,"attackSpeedPerBurningEnemy",5)/100f);
            else EronyaRemoveEffect(actor,rage);
            if(EronyaHasTrick(actor,2)&&burning>0&&tick%10==0)
                EronyaHeal(actor,actor,Math.Max(0,(int)Math.Round(burning*V(actor,"serya-conquista","healPerBurningEnemy",5))),"serya-conquista");
        }

        private void EronyaVolkanarEndTick(ActorClock actor) { }
        private void EronyaVolkanarBeforeOutgoing(ActorClock source, EronyaDamage damage) { }
        private void EronyaVolkanarBeforeDamage(ActorClock defender, EronyaDamage damage) { }
        private void EronyaVolkanarAfterDamage(ActorClock defender, EronyaHit hit) { }
        private void EronyaVolkanarAfterOwnDamage(ActorClock source, EronyaHit hit) { }
        private void EronyaVolkanarAfterOwnImpact(ActorClock source, EronyaHit hit) { }
        private void EronyaVolkanarShieldEnded(ActorClock owner, EronyaShieldEvent ended) { }
        private void EronyaVolkanarStatusAttempt(ActorClock target, ActorClock source, EronyaStatusKind kind, string effectId) { }
        private void EronyaVolkanarMovementStarted(ActorClock actor) { }
        private void EronyaVolkanarMoved(ActorClock actor, BoardCell from, BoardCell to, bool forced) { CancelDagataJumpOnMovement(actor,to); }
        private void EronyaVolkanarInterrupt(ActorClock actor, EronyaInterruptReason reason) { CancelDagataJump(actor); }
        private void EronyaVolkanarDied(ActorClock actor) { CancelDagataJump(actor); EronyaVolkanarStates.Remove(actor); }
        private void EronyaVolkanarEnd(ActorClock actor) { CancelDagataJump(actor); EronyaVolkanarStates.Remove(actor);seryafires.RemoveAll(p=>p.Owner==actor||p.Ally==actor);seryaspreads.RemoveAll(p=>p.Owner==actor); }
        private void EronyaVolkanarClear() { foreach(var pair in EronyaVolkanarStates)CancelDagataJump(pair.Key,pair.Value); EronyaVolkanarStates.Clear(); }
    }
}
