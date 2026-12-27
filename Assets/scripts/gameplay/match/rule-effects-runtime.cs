using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Gameplay.Board;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        GlobalEffectRules ruleGlobals=new GlobalEffectRules();
        readonly Dictionary<string,CharacterEffectProfiles> ruleProfiles=new Dictionary<string,CharacterEffectProfiles>(StringComparer.Ordinal);
        sealed class RuleProgress {public int Version,Started,Next,Events,Used;}
        sealed class RuleStatus {public ActorClock Source,Target;public int Version,Until,Next,Interval,Stacks;public bool GroundOrigin,RoundLong;public RuleEffectId Id;public EffectDamageScope DamageScope;public float Amount,Secondary;public string Key;}
        readonly Dictionary<string,RuleProgress> ruleProgress=new Dictionary<string,RuleProgress>(StringComparer.Ordinal);
        readonly List<RuleStatus> ruleStatuses=new List<RuleStatus>();
        partial void NotifyZarekDamageGain(ActorClock actor);
        readonly Dictionary<BattleUnit,Vector3> ruleScales=new Dictionary<BattleUnit,Vector3>();
        sealed class RuleGroundDamage {public ActorClock Source;public BoardCell Cell;public int SourceVersion,Damage,Until,Next,Interval;}
        readonly List<RuleGroundDamage> ruleGround=new List<RuleGroundDamage>();
        void AddRuleGroundDamage(ActorClock source,IEnumerable<BoardCell> cells,int damage,int duration,int interval)
        {
            foreach(var cell in cells.Where(c=>c!=null).Distinct())ruleGround.Add(new RuleGroundDamage {Source=source,SourceVersion=source.Unit.CombatResetVersion,Cell=cell,Damage=damage,Until=tick+duration,Next=tick+interval,Interval=interval});
        }
        void TickRuleGroundDamage()
        {
            foreach(var ground in ruleGround.ToArray()) {
                if(ground.Until<tick||ground.Source.Unit==null||ground.Source.Unit.CombatResetVersion!=ground.SourceVersion){ruleGround.Remove(ground);continue;}
                if(tick<ground.Next)continue;ground.Next=tick+ground.Interval;
                var victim=ground.Cell.OccupiedBy as BattleUnit;
                if(victim==null||!victim.IsAlive||victim.Side==ground.Source.Unit.Side||victim.IsFlying||victim.IsProtectedDuringJump)continue;
                DirectDamage(ground.Source,Clock(victim),ground.Damage);
            }
        }
        /// <summary>Called with detached match config before Begin. No edits to assets at runtime.</summary>
        public void ConfigureRuleEffects(MatchConfig config)
        {
            if(begun)throw new InvalidOperationException("Configure effects before combat begins.");
            ruleGlobals=config?.GlobalEffects==null?new GlobalEffectRules():JsonUtility.FromJson<GlobalEffectRules>(JsonUtility.ToJson(config.GlobalEffects));
            EffectCatalog.Validate(ruleGlobals);
            ruleProfiles.Clear();
            foreach(var definition in config?.Units??Array.Empty<UnitDefinition>()) {
                if(definition?.Effects==null||string.IsNullOrEmpty(definition.Id))continue;
                var p=JsonUtility.FromJson<CharacterEffectProfiles>(JsonUtility.ToJson(definition.Effects));
                foreach(var entry in (p.Alarde??Array.Empty<CompositeEffectProfile>()).Concat(p.Escalator??Array.Empty<CompositeEffectProfile>()))EffectCatalog.Validate(entry);
                ruleProfiles[definition.Id]=p;
            }
        }
        void BeginRuleEffects(){basicEffectGround.Clear();ClearTemporaryAllyEffects();ClearEffectBadgeOwnership();RestoreRuleScales();ruleProgress.Clear();ruleStatuses.Clear();ruleGround.Clear();foreach(var actor in actors)if(actor.Unit!=null)RuleTrigger(actor,EffectTrigger.Time);}
        void RestoreRuleScales(){foreach(var pair in ruleScales)if(pair.Key!=null)pair.Key.transform.localScale=pair.Value;ruleScales.Clear();}
        bool RuleImmovable(ActorClock actor)=>actor!=null&&(Immune(actor)||EronyaOwns(actor)&&Id(actor)=="arboreo"||ruleStatuses.Any(s=>s.Target==actor&&s.Id==RuleEffectId.Immovable&&RuleLive(s)));
        bool RuleBlocks(ActorClock actor,RuleEffectId id)=>RuleImmovable(actor)&&ruleGlobals.Blocks(id);
        bool RuleLive(RuleStatus s)=>s.Target?.Unit!=null&&s.Target.Unit.IsAlive&&s.Version==s.Target.Unit.CombatResetVersion&&s.Until>tick;
        float RuleAmount(ActorClock actor,RuleEffectId id,bool secondary=false)=>
            ruleStatuses.Where(s=>s.Target==actor&&s.Id==id&&RuleLive(s)).Select(s=>secondary?s.Secondary:s.Amount).DefaultIfEmpty(0).Sum()+
            (actor?.Unit?.BaseStats.CombatOwner?.PersistentRuleEffects.Values.Where(s=>s.Effect==id).Select(s=>secondary?s.Secondary:s.Amount).DefaultIfEmpty(0).Sum()??0);
        decimal RuleDamage(ActorClock actor,decimal value)=>RuleDamage(actor,value,0m,1m);
        decimal RuleDamage(ActorClock actor,decimal baseDamage,decimal additiveBonus,decimal multiplier)=>RuleDamageForScope(actor,baseDamage,additiveBonus,multiplier,EffectDamageScope.Basic);
        decimal RuleDamageAmount(ActorClock actor,RuleEffectId effect,EffectDamageScope scope)=>
            (decimal)ruleStatuses.Where(s=>s.Target==actor&&s.Id==effect&&RuleLive(s)&&(s.DamageScope==EffectDamageScope.All||s.DamageScope==scope)).Sum(s=>s.Amount)+
            (decimal)(actor?.Unit?.BaseStats.CombatOwner?.PersistentRuleEffects.Values.Where(s=>s.Effect==effect&&(s.DamageScope==EffectDamageScope.All||s.DamageScope==scope)).Sum(s=>s.Amount)??0);
        decimal RuleDamageForScope(ActorClock actor,decimal baseDamage,decimal additiveBonus,decimal multiplier,EffectDamageScope scope)=>
            Math.Max(0m,(baseDamage+additiveBonus+RuleDamageAmount(actor,RuleEffectId.DamageAdd,scope))*(multiplier+RuleDamageAmount(actor,RuleEffectId.DamageMultiply,scope)/100m));
        decimal RuleWeakenedDamage(ActorClock source, decimal raw)
        {
            float strongest = ruleStatuses.Where(s => s.Target == source && s.Id == RuleEffectId.WeaknessPercent && RuleLive(s))
                .Select(s => s.Amount).DefaultIfEmpty(0).Max();
            return raw * (1m - (decimal)Mathf.Clamp01(strongest / 100f));
        }
        float RuleAttackBonus(ActorClock actor)=>RuleAmount(actor,RuleEffectId.Enrage)/100f;
        float RuleMoveBonus(ActorClock actor)=>RuleAmount(actor,RuleEffectId.Enrage,true)/100f;
        void TickRuleEffects()
        {
            TickRuleConfusion();
            ruleStatuses.RemoveAll(s=>s.Target?.Unit==null||(!s.Target.Unit.IsAlive&&(s.Id!=RuleEffectId.Totem||s.Target.DeathHandled))||s.Version!=s.Target.Unit.CombatResetVersion||s.Until<tick);
            foreach(var pair in ruleScales.ToArray())if(pair.Key==null||!ruleStatuses.Any(s=>s.Target.Unit==pair.Key&&s.Id==RuleEffectId.Shrink&&RuleLive(s))){if(pair.Key!=null)pair.Key.transform.localScale=pair.Value;ruleScales.Remove(pair.Key);}
            foreach(var status in ruleStatuses.ToArray()) {
                if(!ruleStatuses.Contains(status))continue;
                if(status.Id==RuleEffectId.Antidote)ApplyRuleAntidote(status.Target,ruleGlobals.Cures);
                if(tick<status.Next)continue;
                status.Next=tick+status.Interval;
                if(status.Id==RuleEffectId.Burn||status.Id==RuleEffectId.Poison)DirectDamage(status.Source,status.Target,Mathf.RoundToInt(status.Amount));
                else if(status.Id==RuleEffectId.Regeneration)Heal(status.Target,Mathf.RoundToInt(status.Amount));
            }
            foreach(var actor in actors.ToArray())if(actor.Unit!=null&&actor.Unit.IsAlive)RuleTrigger(actor,EffectTrigger.Time);
            TickRuleGroundDamage();
            TickBasicEffectGround();
        }
        void RuleTrigger(ActorClock source,EffectTrigger trigger)
        {
            if(source?.Unit==null||!source.Unit.IsAlive||string.IsNullOrEmpty(Id(source))||!ruleProfiles.TryGetValue(Id(source),out var profiles))return;
            for(int i=0;i<(profiles.Alarde?.Length??0);i++)RuleComposite(source,profiles.Alarde[i],"alarde:"+i,trigger,true);
            for(int i=0;i<(profiles.Escalator?.Length??0);i++)RuleComposite(source,profiles.Escalator[i],"escalator:"+i,trigger,false);
        }
        bool RuleOwnsComposite(ActorClock actor,bool alarde,int requiredTrick)
        {
            if(actor?.Unit==null||string.IsNullOrEmpty(Id(actor))||!ruleProfiles.TryGetValue(Id(actor),out var profiles))return false;
            return (alarde?profiles.Alarde:profiles.Escalator)?.Any(p=>p!=null&&p.Enabled&&p.RequiredTrick==requiredTrick)==true;
        }
        void RuleComposite(ActorClock source,CompositeEffectProfile profile,string key,EffectTrigger trigger,bool isTriumph)
        {
            if(profile==null||!profile.Enabled||(isTriumph?EffectTrigger.Kills:profile.Trigger)!=trigger||profile.RequiredTrick>=0&&!source.Unit.BaseStats.HasTrick(profile.RequiredTrick))return;
            string identity=source.Unit.UnitId+":"+key;
            if(!ruleProgress.TryGetValue(identity,out var progress)||progress.Version!=source.Unit.CombatResetVersion)
                ruleProgress[identity]=progress=new RuleProgress {Version=source.Unit.CombatResetVersion,Started=tick,Next=tick+Math.Max(1,ToTicks(profile.Every))};
            if(profile.LifetimeSeconds>0&&!RoundEffectDuration.IsRoundLong(profile.LifetimeSeconds)&&tick-progress.Started>=EffectDurationTicks(profile.LifetimeSeconds)||profile.Charges>0&&progress.Used>=profile.Charges)return;
            if(trigger==EffectTrigger.Time){if(tick<progress.Next)return;progress.Next=tick+Math.Max(1,ToTicks(profile.Every));}
            else if(++progress.Events<Math.Max(1,Mathf.RoundToInt(profile.Every)))return;
            progress.Events=0;progress.Used++;
            AbilityUsed?.Invoke(source.Unit,profile.RequiredTrick<0?"visual-passive":"visual-trick-"+profile.RequiredTrick);
            for(int i=0;i<(profile.Payloads?.Length??0);i++)foreach(var target in RuleTargets(source,profile.Payloads[i]))
                ApplyRulePayloadFromTrick(source,target,profile.Payloads[i],identity+":"+i,profile.RequiredTrick);
        }
        IEnumerable<ActorClock> RuleTargets(ActorClock source,EffectPayload p)
        {
            if(p.Target==EffectTarget.Self)return new[]{source};
            bool ally=p.Target==EffectTarget.NearestAlly||p.Target==EffectTarget.AlliesInArea;
            var origin=source.Unit.CurrentCell;
            if(origin==null)return Array.Empty<ActorClock>();
            var candidates=actors.Where(a=>a.Unit!=null&&a.Unit.IsAlive&&!a.Unit.IsProtectedDuringJump&&a.Unit.CurrentCell!=null&&
                (a.Unit.Side==source.Unit.Side)==ally&&(!ally||a!=source)&&AbilityAreaResolver.Contains(p.Area,a.Unit.CurrentCell.X-origin.X,a.Unit.CurrentCell.Y-origin.Y))
                .OrderBy(a=>Distance(origin,a.Unit.CurrentCell)).ThenBy(a=>a.Unit.UnitId,StringComparer.Ordinal);
            int limit=p.Target==EffectTarget.NearestAlly||p.Target==EffectTarget.NearestEnemy?1:p.TargetLimit;
            return candidates.Take(limit).ToArray();
        }
        void ApplyRulePayload(ActorClock source,ActorClock target,EffectPayload p,string key)
            => ApplyRulePayloadFromTrick(source,target,p,key,-1);

        void ApplyRulePayloadFromTrick(ActorClock source,ActorClock target,EffectPayload p,string key,int requiredTrick)
        {
            if(!EffectCatalog.CanPayload(p.Effect))throw new InvalidOperationException("Effect has no generic consumer: "+p.Effect);
            if(RuleBlocks(target,p.Effect))return;
            if(p.Effect==RuleEffectId.RootGum)key+=":gum";
            decimal damageBefore=RuleDamage(target,target.Unit.BaseStats.Attack);
            int authoredDuration = p.DurationSeconds <= 0 ? int.MaxValue : Math.Max(1, EffectDurationTicks(p.DurationSeconds));
            int duration = FrenzyDuration(p.Effect, authoredDuration);
            if (duration <= 0) return;
            int until = duration == int.MaxValue ? int.MaxValue : tick + duration;
            var current=ruleStatuses.FirstOrDefault(s=>s.Target==target&&s.Key==key&&s.Id==p.Effect&&RuleLive(s));
            int cap=p.MaxStacks+(p.StackLimitTrick>=0&&source.Unit.BaseStats.HasTrick(p.StackLimitTrick)?p.AdditionalStacks:0);
            if(p.Effect==RuleEffectId.Enrage&&IsPinnyEscalation(source)&&source==target&&source.Unit.BaseStats.HasTrick(1)&&key.StartsWith(source.Unit.UnitId+":escalator:",StringComparison.Ordinal))cap=int.MaxValue;
            int stacks=p.Stacking==EffectStacking.Accumulate?(current?.Stacks??0)>=cap?cap:(current?.Stacks??0)+1:1;
            float amount=p.Amount*stacks;
            if(p.Effect==RuleEffectId.MaxHealthAdd)
            {
                int gain=Mathf.Max(0,Mathf.RoundToInt(p.Amount * DefensiveFactor));
                if(gain==0)return;
                target.Unit.BaseStats.AddMaxHealth(gain);NotifyEffectVisual(target,"maxhp");
                RecordOverheadOrigin(target,RuleEffectId.MaxHealthAdd,int.MaxValue);
                if(p.PersistBetweenRounds)AwardPermanentHealth(target.Unit,gain,source==target && requiredTrick>=0);
                Heal(target,Mathf.Max(0,Mathf.RoundToInt(p.SecondaryAmount)));return;
            }
            if(p.PersistBetweenRounds&&target.Unit.BaseStats.CombatOwner!=null)
            {
                var ledger=target.Unit.BaseStats.CombatOwner.PersistentRuleEffects;
                string persistentKey=Id(source)+key.Substring(source.Unit.UnitId.Length);
                ledger.TryGetValue(persistentKey,out var previous);
                int persistentStacks=p.Stacking==EffectStacking.Accumulate?Math.Min(cap,(previous?.Stacks??0)+1):1;
                ledger[persistentKey]=new OwnedUnit.PersistentRuleModifier{Effect=p.Effect,DamageScope=p.DamageScope,Stacks=persistentStacks,RequiredTrick=requiredTrick,
                    Amount=p.Amount*persistentStacks,Secondary=p.SecondaryAmount*persistentStacks};
                if((p.Effect==RuleEffectId.DamageAdd||p.Effect==RuleEffectId.DamageMultiply)&&RuleDamage(target,target.Unit.BaseStats.Attack)>damageBefore)NotifyZarekDamageGain(target);
                return;
            }
            if (p.Effect == RuleEffectId.WeaknessPercent)
            {
                amount = Mathf.Min(100f, amount * OffensiveFactor);
                if (current != null && current.Amount > amount) return;
            }
            switch(p.Effect) {
                case RuleEffectId.Heal:Heal(target,Mathf.RoundToInt(amount));return;
                case RuleEffectId.DirectDamage:DirectDamage(source,target,Mathf.RoundToInt(amount));return;
                case RuleEffectId.Recharge:VisualGrantMana(target,amount);return;
                case RuleEffectId.EnergyDrain:EronyaDrainMana(target,amount);return;
                case RuleEffectId.Disarm:ApplyBasicDisarm(source,target,p.DurationSeconds<=0?40:p.DurationSeconds);break;
                case RuleEffectId.Antidote:ApplyRuleAntidote(target,ruleGlobals.Cures);if(p.DurationSeconds<=0)return;break;
                case RuleEffectId.Immovable:ApplyRuleAntidote(target,ruleGlobals.Blocks);break;
                case RuleEffectId.Shrink:
                    if(!ruleScales.ContainsKey(target.Unit))ruleScales[target.Unit]=target.Unit.transform.localScale;
                    target.Unit.transform.localScale=ruleScales[target.Unit]*ruleGlobals.ShrinkScale;
                    foreach(var child in ruleGlobals.ShrinkEffects??Array.Empty<EffectPayload>()) {if(child.Effect==RuleEffectId.Shrink)throw new InvalidOperationException("Recursive shrink composition.");ApplyRulePayloadFromTrick(source,target,child,key+":shrink:"+Array.IndexOf(ruleGlobals.ShrinkEffects,child),requiredTrick);}break;
                case RuleEffectId.ReductionShield:ApplyReduction(target,amount/100f,authoredDuration == int.MaxValue ? int.MaxValue : tick + authoredDuration,key);amount *= DefensiveFactor;break;
                case RuleEffectId.AbsorptionShield:
                    if(eronyaCombat)EronyaShield(source,target,key,Mathf.RoundToInt(amount),authoredDuration);else target.Unit.AddShield(Mathf.RoundToInt(amount * DefensiveFactor),until);
                    amount *= DefensiveFactor;break;
                case RuleEffectId.Totem: amount *= DefensiveFactor; if (amount <= 0f) return; break;
                case RuleEffectId.Confusion:if(!AcceptRuleConfusion(source,target,until))return;break;
                case RuleEffectId.Invulnerable:target.InvulnerableUntil=Math.Max(target.InvulnerableUntil,until);break;
                case RuleEffectId.Invisible:target.StealthUntil=Math.Max(target.StealthUntil,until);target.Unit.IsInvisible=true;break;
                case RuleEffectId.RootGum:case RuleEffectId.RootVines:
                    if(eronyaCombat)EronyaApplyStatus(source,target,EronyaStatusKind.Root,key,1,authoredDuration);
                    else {target.RootUntil=Math.Max(target.RootUntil,until);target.Unit.IsRooted=true;CancelMovementStep(target);board.CancelReservation(target.Unit);}
                    if(p.Effect==RuleEffectId.RootGum&&target.RootUntil>tick)MarkGumRoot(target,target.RootUntil);break;
                case RuleEffectId.Stun:Stun(target,authoredDuration);break;
                case RuleEffectId.Slow:
                    EronyaApplyStatus(source,target,EronyaStatusKind.Slow,key,amount/100f,authoredDuration);break;
                case RuleEffectId.AntiHeal:ApplyAntiHeal(target,amount/100f,until);amount = Mathf.Min(100f, amount * OffensiveFactor);break;
                case RuleEffectId.Taunt:
                    EronyaApplyStatus(source,target,EronyaStatusKind.Taunt,key,1,authoredDuration);break;
                case RuleEffectId.Push:EronyaPush(source,target,Mathf.RoundToInt(amount),p.DurationSeconds);return;
            }
            if(current!=null)ruleStatuses.Remove(current);
            var applied=new RuleStatus {Source=source,Target=target,Version=target.Unit.CombatResetVersion,Id=p.Effect,DamageScope=p.DamageScope,Key=key,Amount=amount,Secondary=p.SecondaryAmount*stacks,Stacks=stacks,Until=until,GroundOrigin=overheadGroundDepth>0,RoundLong=duration==authoredDuration && (p.DurationSeconds<=0||RoundEffectDuration.IsRoundLong(p.DurationSeconds)),Next=tick+Math.Max(1,ToTicks(p.IntervalSeconds)),Interval=Math.Max(1,ToTicks(p.IntervalSeconds))};
            ruleStatuses.Add(applied);if(p.Effect==RuleEffectId.Confusion)TrackRuleConfusion(target,applied);
            RecordOverheadOrigin(target,p.Effect,until);
            if((p.Effect==RuleEffectId.DamageAdd||p.Effect==RuleEffectId.DamageMultiply)&&RuleDamage(target,target.Unit.BaseStats.Attack)>damageBefore)NotifyZarekDamageGain(target);
        }
        // Unit-owned status is the only input. Neither tiles nor faction ground collections are touched.
        void ApplyRuleAntidote(ActorClock target,Func<RuleEffectId,bool> cures)
        {
            int visualBefore=target?.Unit==null?0:VisualCleanseCount(target,cures);
            if(target?.Unit==null||!target.Unit.IsAlive)return;
            var unit=target.Unit;var state=EronyaState(target);int blockedUntil=target.StunUntil;
            CleanseEffectBadgeOwnership(target,cures);
            ruleStatuses.RemoveAll(s=>s.Target==target&&cures(s.Id));
            TickRuleConfusion();
            if(cures(RuleEffectId.Burn)){burns.RemoveAll(b=>b.Target==unit);eronyaPeriodic.RemoveKind(unit.UnitId,unit.CombatResetVersion,EronyaPeriodicKind.Burn);}
            if(cures(RuleEffectId.Poison))eronyaPeriodic.RemoveKind(unit.UnitId,unit.CombatResetVersion,EronyaPeriodicKind.Poison);
            bool roots=cures(gumRootVersions.ContainsKey(unit)?RuleEffectId.RootGum:RuleEffectId.RootVines);
            foreach(var pair in state.Statuses) {
                RuleEffectId id=RuleStatusId(pair.Key,pair.Value.EffectId);
                if(cures(id)&&(pair.Key!=EronyaStatusKind.Root||roots))pair.Value.Clear();
            }
            if(roots){target.RootUntil=0;unit.IsRooted=false;state.Control.ClearRoot();gumRootVersions.Remove(unit);target.ChocolateSource=null;target.ChocolateNext=target.ChocolateStacks=0;}
            else if(cures(RuleEffectId.GumExplosives)){target.ChocolateSource=null;target.ChocolateNext=target.ChocolateStacks=0;}
            if(cures(RuleEffectId.Stun)){target.StunUntil=target.PopowStunUntil=target.ElectricStunUntil=0;unit.IsStunned=unit.IsPopowStunned=unit.IsElectrocuted=false;state.Control.ClearStun(tick);}
            if(cures(RuleEffectId.Slow)){target.AttackSpeedMultiplier=Math.Max(1,target.AttackSpeedMultiplier);unit.IsSlowed=false;unit.SlowEffectId=null;RetimeRoseAttack(target);}
            if(cures(RuleEffectId.Disarm)){state.AttackBlocked.Clear();}
            if(cures(RuleEffectId.Taunt))ClearTaunt(target,true);
            if(cures(RuleEffectId.Focus))target.FocusTarget=null;
            if(cures(RuleEffectId.AntiHeal)){target.AntiHealUntil=0;target.AntiHealMultiplier=1;foreach(var poison in eronyaPeriodic.Effects.Where(e=>e.TargetId==unit.UnitId&&e.TargetVersion==unit.CombatResetVersion&&e.Kind==EronyaPeriodicKind.Poison))poison.AntiHeal=0;}
            if(cures(RuleEffectId.VulnerabilityPercent)){target.WeakUntil=0;target.Weakness=1;}
            if(cures(RuleEffectId.Pull)){foreach(var pull in hookPulls.Where(p=>p.Target==target).ToArray())FinishHookPull(pull,false);unit.EndPull();target.PullUntilTick=0;}
            if(blockedUntil>tick&&target.StunUntil==0) {
                int actionReady=Math.Max(tick,Math.Max(target.AbilityMotionUntil,Math.Max(target.SuperRecoveryUntil,Math.Max(target.OpeningRecoveryUntil,Math.Max(target.DashUntilTick,target.PullUntilTick)))));
                if(target.NextMove<=blockedUntil)target.NextMove=actionReady;
                if(target.NextAttack<=blockedUntil)target.NextAttack=Math.Max(actionReady,target.LastBasicTick>0?target.LastBasicTick+BasicPeriod(target):tick);
            }
            state.Revision++;
                    if(visualBefore>VisualCleanseCount(target,cures))NotifyEffectVisual(target,"cleanse");
        }
        static RuleEffectId RuleStatusId(EronyaStatusKind kind,string effectId=null)
        {
            switch(kind){case EronyaStatusKind.Burn:return RuleEffectId.Burn;case EronyaStatusKind.Poison:return RuleEffectId.Poison;case EronyaStatusKind.Stun:return RuleEffectId.Stun;case EronyaStatusKind.Root:return effectId!=null&&(effectId.Contains("tsu")||effectId.Contains("gum"))?RuleEffectId.RootGum:RuleEffectId.RootVines;case EronyaStatusKind.Slow:return RuleEffectId.Slow;case EronyaStatusKind.Taunt:return RuleEffectId.Taunt;case EronyaStatusKind.AntiHeal:return RuleEffectId.AntiHeal;case EronyaStatusKind.Regeneration:return RuleEffectId.Regeneration;case EronyaStatusKind.DamageReduction:return RuleEffectId.ReductionShield;case EronyaStatusKind.AttackSpeed:return RuleEffectId.Enrage;case EronyaStatusKind.Damage:return RuleEffectId.DamageAdd;default:return RuleEffectId.WeaknessPercent;}
        }
    }
}
