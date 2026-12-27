using System.Collections.Generic;
using UnityEngine;
using System;
using System.Linq;
using MonsterPouch.Gameplay.Units;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        sealed class PinnyContacts {public int Version;public readonly HashSet<int> Basics=new HashSet<int>();}
        readonly Dictionary<ActorClock,PinnyContacts> pinnyContacts=new Dictionary<ActorClock,PinnyContacts>();
        bool IsPinnyEscalation(ActorClock actor)=>actor!=null&&Has(actor,"pinny-landed-escalation");
        int PinnyEscalationStacks(ActorClock actor) {
            int stacks=0;string prefix=actor.Unit.UnitId+":escalator:";
            foreach(var status in ruleStatuses)if(status.Target==actor&&RuleLive(status)&&status.Key.StartsWith(prefix,System.StringComparison.Ordinal))stacks=Mathf.Max(stacks,status.Stacks);
            return stacks;
        }
        void PinnyLandedBasic(PendingImpact impact)
        {
            var source=impact.Source;if(impact.Super||!IsPinnyEscalation(source)||source.Unit.CombatResetVersion!=impact.SourceResetVersion)return;
            if(!pinnyContacts.TryGetValue(source,out var state)||state.Version!=impact.SourceResetVersion)pinnyContacts[source]=state=new PinnyContacts{Version=impact.SourceResetVersion};
            if(state.Basics.Add(impact.BasicSequence))RuleTrigger(source,EffectTrigger.BasicHits);
        }
        int PinnyShieldDamage(PendingImpact impact,ActorClock target)=>!impact.Super&&IsPinnyEscalation(impact.Source)&&Has(impact.Source,"pinny-shieldbreaker")&&EronyaHasTemporaryShield(target)?Mathf.Max(0,Mathf.RoundToInt(V(impact.Source,"pinny-shieldbreaker","damage",5))):0;

        sealed class PinnySchedule { public int Version,AttackVersion;public long Next;public bool Emitted; }
        readonly Dictionary<ActorClock,PinnySchedule> pinnySchedules=new Dictionary<ActorClock,PinnySchedule>();
        public static int PinnyIntervalSlots(float interval,float speed) => Math.Max(1,(int)Math.Ceiling(Math.Max(.01,interval)/Math.Max(.05,speed)/.01-0.00001));
        void PinnyTiming(ActorClock actor,out int period,out int prep,out float phaseSpeed)
        {
            var u=actor.Unit;
            float initial=V(actor,"pinny-landed-escalation","initialInterval",u.BaseStats.AttackInterval);
            float speed=AttackSpeed(actor);
            period=PinnyIntervalSlots(initial,speed);
            phaseSpeed=Mathf.Max(1,speed);
            float cycle=u.BaseStats.AttackWindup+u.BaseStats.AttackHold+u.BaseStats.AttackRecovery;
            phaseSpeed=Mathf.Max(phaseSpeed,cycle/(period*.01f));
            prep=Math.Max(0,(int)Math.Ceiling(Mathf.Max(0,u.BaseStats.AttackWindup/phaseSpeed)/.01f-.00001f));
        }
        // Snapshot before InterruptAttack removes an unreleased precision projectile.
        // Next is a preparation start normally, and the preserved release during resume.
        long PinnyDeathResumeRelease(ActorClock actor)
        {
            if(!IsPinnyEscalation(actor)||!pinnySchedules.TryGetValue(actor,out var clock)||!clock.Emitted)return 0;
            if(actor.ResumeBuguiAttack)return clock.Next;
            PinnyTiming(actor,out _,out int prep,out _);
            long release=clock.Next+prep;
            foreach(var impact in pending)
                if(impact.Source==actor&&!impact.Super&&impact.PinnyDue>0&&!impact.RangeValidated&&impact.PinnyRelease>=pinnyClock)
                    release=Math.Min(release,impact.PinnyRelease);
            return release;
        }
        void PreservePinnyDeathRelease(ActorClock actor,long release)
        {
            var clock=pinnySchedules[actor];
            clock.AttackVersion=actor.Unit.AttackResetVersion;
            clock.Next=release;
        }
        void TickPinnyPrecision()
        {
            // Canonical source order comes from Begin. Every loop is bounded by actors or pending shots.
            foreach(var actor in actors)
            {
                if(!IsPinnyEscalation(actor))continue;
                var u=actor.Unit;
                if(!pinnySchedules.TryGetValue(actor,out var clock)||clock.Version!=u.CombatResetVersion||clock.AttackVersion!=u.AttackResetVersion)
                    pinnySchedules[actor]=clock=new PinnySchedule{Version=u.CombatResetVersion,AttackVersion=u.AttackResetVersion,Next=pinnyClock};
                bool ready=actor.UnitResetVersion==u.CombatResetVersion&&actor.NextAttack<=tick&&!actor.SleepStarted&&u.IsAlive&&u.isActiveAndEnabled&&!u.IsRoundFrozen&&!u.IsPassiveTrainingTarget&&tick>openingWindowTicks&&
                    !IsTravelling(actor)&&!OpeningFlashBusy(actor)&&!u.IsFlying&&!u.IsBeingPulled&&!u.IsBeingPushed&&
                    actor.StunUntil<=tick&&actor.PullUntilTick<=tick&&actor.DashUntilTick<=tick&&actor.AbilityMotionUntil<=tick&&
                    !EronyaState(actor).AttackBlocked.Active(tick);
                var target=actor.LockedTarget;
                if(!ready||target==null||!CanReach(actor,target)){clock.Next=Math.Max(clock.Next,pinnyClock);continue;}
                if(pinnyClock<clock.Next)continue;
                bool immediatePreparation;
                do
                {
                PinnyTiming(actor,out int period,out int normalPrep,out float phaseSpeed);
                bool resume=actor.ResumeBuguiAttack;
                bool counted=resume&&actor.ResumeCountedAttack;
                actor.ResumeBuguiAttack=actor.ResumeCountedAttack=false;
                int prep=resume?0:normalPrep;
                u.AttackPhaseSpeed=phaseSpeed;u.AttackWindupOverride=prep*.01f;
                CommitBasicAttackTarget(actor,target);actor.LastBasicTick=tick;if(!counted)actor.Attacks++;
                var impact=new PendingImpact{Source=actor,Target=target,Effect="bugui",Damage=BasicDamage(actor),BasicSequence=actor.Attacks,
                    SourceResetVersion=u.CombatResetVersion,TargetResetVersion=target.CombatResetVersion,RequiresRange=true,Projectile=u.BaseStats.AttackRange>1,
                    ReleaseTick=int.MaxValue,DueTick=int.MaxValue,PinnyRelease=pinnyClock+prep,
                    PinnyDue=pinnyClock+prep+Math.Max(0,(int)Math.Ceiling(GetProjectileTravelTime(u,target)/.01f-.00001f))};
                pending.Add(impact);impact.PinnyPresentation=PublishAttackPresentation(actor,target,"bugui",false);
                clock.Emitted=true;
                clock.Next=pinnyClock+period-(resume?normalPrep:0);
                u.SetState(UnitState.Attacking);
                // At a one-slot cycle the following preparation starts on this same
                // slot. Only a resumed release can enter twice; the next action is normal.
                immediatePreparation=resume&&clock.Next<=pinnyClock&&u.IsAlive&&
                    u.CombatResetVersion==clock.Version&&u.AttackResetVersion==clock.AttackVersion&&CanReach(actor,target);
                }while(immediatePreparation);
            }
            foreach(var impact in pending)
                if(impact.PinnyDue>0&&!impact.RangeValidated&&impact.PinnyRelease<=pinnyClock)
                {
                    impact.RangeValidated=true;impact.ReleaseTick=tick;impact.PushOrigin=impact.Source.Unit.CurrentCell;
                    impact.Missed=!impact.Source.Unit.IsAlive||impact.Source.Unit.CombatResetVersion!=impact.SourceResetVersion||
                        impact.Target==null||impact.Target.CombatResetVersion!=impact.TargetResetVersion||!CanReleaseContact(impact.Source,impact.Target);
                    if(impact.PinnyPresentation!=null)impact.PinnyPresentation.PinnyLaunchConfirmed=!impact.Missed;
                    if(!impact.Missed)EmitCombatSound(impact.Source.Unit,"basicLaunch");
                }
            if(pending.Any(p=>p.PinnyDue>0&&p.PinnyDue<=pinnyClock))
            {ResolveDocumentedImpacts(true);EronyaFlushPackets();ResolveDocumentedDeaths();}
        }
    }
}
