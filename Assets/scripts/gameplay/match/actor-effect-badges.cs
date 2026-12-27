using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Status;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public readonly struct ActorEffectBadge
    {
        public readonly RuleEffectId Effect;
        public readonly float RemainingSeconds;
        public readonly int Stacks;
        public readonly bool ShowCount;
        public string Id=>RuleEffectSymbolCatalog.StatusId(Effect);
        public ActorEffectBadge(RuleEffectId effect,float remainingSeconds=-1,int stacks=1,bool showCount=false)
        {Effect=effect;RemainingSeconds=remainingSeconds;Stacks=Math.Max(1,stacks);ShowCount=showCount;}
    }

    public sealed partial class CombatSimulation
    {
        sealed class OverheadOrigin
        {public int Version,PersonalUntil,GroundUntil;}
        readonly Dictionary<long,long> overheadGroundInstances=new Dictionary<long,long>();
        readonly Dictionary<ActorClock,Dictionary<RuleEffectId,OverheadOrigin>> overheadOrigins=new Dictionary<ActorClock,Dictionary<RuleEffectId,OverheadOrigin>>();
        readonly List<ActiveStatus> overheadLegacyScratch=new List<ActiveStatus>(24);
        int overheadGroundDepth;
        void WithGroundEffect(Action action)
        {overheadGroundDepth++;try{action();}finally{overheadGroundDepth--;}}
        void ClearEffectBadgeOwnership()
        {overheadGroundInstances.Clear();overheadOrigins.Clear();overheadGroundDepth=0;}
        void RecordOverheadInstance(long instance,long revision)
        {if(overheadGroundDepth>0)overheadGroundInstances[instance]=revision;else overheadGroundInstances.Remove(instance);}
        void RecordPersonalContactAgainstGround(ActorClock actor,RuleEffectId effect,decimal magnitude,int until,EronyaEffectSlot winner)
        {
            // Equal direct contact has its own visible lifetime even if the longer ground
            // application wins the shared gameplay slot. Do not retain a losing modifier.
            if(overheadGroundDepth>0||winner.Magnitude!=magnitude||
                !overheadGroundInstances.TryGetValue(winner.InstanceId,out var revision)||revision!=winner.ApplicationRevision)return;
            RecordOverheadOrigin(actor,effect,Math.Min(until,winner.Until));
        }
        void RecordOverheadOrigin(ActorClock actor,RuleEffectId effect,int until)
        {
            if(actor?.Unit==null)return;
            if(!overheadOrigins.TryGetValue(actor,out var types))overheadOrigins[actor]=types=new Dictionary<RuleEffectId,OverheadOrigin>();
            if(!types.TryGetValue(effect,out var origin)||origin.Version!=actor.Unit.CombatResetVersion)
                types[effect]=origin=new OverheadOrigin{Version=actor.Unit.CombatResetVersion};
            if(overheadGroundDepth>0)origin.GroundUntil=Math.Max(origin.GroundUntil,until);
            else origin.PersonalUntil=Math.Max(origin.PersonalUntil,until);
        }
        bool OnlyGroundOrigin(ActorClock actor,RuleEffectId effect)=>
            overheadOrigins.TryGetValue(actor,out var types)&&types.TryGetValue(effect,out var origin)&&
            origin.Version==actor.Unit.CombatResetVersion&&origin.GroundUntil>tick&&origin.PersonalUntil<=tick;
        void CleanseEffectBadgeOwnership(ActorClock actor,Func<RuleEffectId,bool> cures)
        {if(overheadOrigins.TryGetValue(actor,out var types))foreach(var effect in types.Keys.Where(cures).ToArray())types.Remove(effect);}

        // Read-only actor projection. Ground occupancy and owned attack properties
        // are deliberately not enumerated. Same-tick cleanse/reset is reflected.
        public bool IsCloneOrHologram(BattleUnit unit)
        {
            if(unit==null||!unit.IsCombatSummon)return false;
            var actor=Clock(unit);
            return actor?.Summoner!=null&&(actor.SummonKind=="clone"||actor.SummonKind=="hologram");
        }
        public void CollectActorEffectBadges(BattleUnit unit,List<ActorEffectBadge> output)
        {
            if(output==null)throw new ArgumentNullException(nameof(output));output.Clear();
            if(!begun||Finished||unit==null||!unit.isActiveAndEnabled||unit.CurrentCell==null||(!unit.IsAlive&&!unit.IsReviving))return;
            var actor=Clock(unit);if(actor==null)return;
            float Remaining(int until)=>until==int.MaxValue?-1:Math.Max(0,until-tick)*TickDuration;
            void Add(RuleEffectId effect,float remaining=-1,int stacks=1,bool count=false,bool clone=false)
            {
                if(remaining==0||!clone&&!RuleEffectSymbolCatalog.IsPersonalState(effect))return;
                for(int i=0;i<output.Count;i++)if(output[i].Effect==effect)
                {
                    var old=output[i];float time=old.RemainingSeconds<0||remaining<0?-1:Math.Max(old.RemainingSeconds,remaining);
                    output[i]=new ActorEffectBadge(effect,time,Math.Max(old.Stacks,stacks),old.ShowCount||count);return;
                }
                output.Add(new ActorEffectBadge(effect,remaining,stacks,count));
            }
            if(IsCloneOrHologram(unit))
                Add(RuleEffectId.Clone,clone:true);
            if(unit.IsReviving){Add(RuleEffectId.Totem,Remaining(actor.ReviveDueTick));return;}
            var frame=CaptureStatusFrame(unit);
            foreach(var state in frame.Statuses)
            {
                bool ground=overheadGroundInstances.TryGetValue(state.InstanceId,out var revision)&&revision==state.ApplicationRevision;
                if(!RuleEffectSymbolCatalog.TryFromStatus(state.Id,out var effect))continue;
                if(effect==RuleEffectId.RootVines&&(state.EffectId?.Contains("gum")==true||state.EffectId?.StartsWith("tsu-",StringComparison.Ordinal)==true))effect=RuleEffectId.RootGum;
                if(ground)
                {
                    if(overheadOrigins.TryGetValue(actor,out var origins)&&origins.TryGetValue(effect,out var origin)&&
                        origin.Version==unit.CombatResetVersion&&origin.PersonalUntil>tick)
                        Add(effect,Remaining(Math.Min(origin.PersonalUntil,state.ExpiresTick)));
                    continue;
                }
                if(OnlyGroundOrigin(actor,effect))continue;
                Add(effect,state.RemainingSeconds);
            }
            CollectStatuses(unit,overheadLegacyScratch);
            foreach(var state in overheadLegacyScratch)
            {
                RuleEffectId effect;
                if(!RuleEffectSymbolCatalog.TryFromStatus(state.Id,out effect))
                {
                    if(state.Id==actor.DamageReductionId)effect=RuleEffectId.ReductionShield;
                    else if(state.Id==actor.ExternalSpeedId)effect=RuleEffectId.Enrage;
                    else continue;
                }
                if(effect==RuleEffectId.RootVines&&gumRootVersions.ContainsKey(unit))effect=RuleEffectId.RootGum;
                if(OnlyGroundOrigin(actor,effect))continue;
                // The canonical snapshot has exact timing; an aggregate legacy flag
                // must not replace its timer with an indefinite fallback.
                if(output.Any(s=>s.Effect==effect))continue;
                Add(effect,state.Remaining);
            }
            foreach(var state in ruleStatuses)
                if(state.Target==actor&&RuleLive(state)&&!state.GroundOrigin)
                    Add(state.Id,state.RoundLong?-1:Remaining(state.Until),state.Stacks,state.Stacks>1);
            var owned=unit.BaseStats.CombatOwner;
            if(owned!=null)
                foreach(var state in owned.PersistentRuleEffects.Values)
                    if(state.Amount!=0||state.Secondary!=0)Add(state.Effect,-1,state.Stacks,state.Stacks>1);
            if(((owned?.PersistentHealthBonus??0)>0||unit.BaseStats.MaxHealth>unit.RoundBaseHealth)&&!OnlyGroundOrigin(actor,RuleEffectId.MaxHealthAdd))Add(RuleEffectId.MaxHealthAdd);
            int revives=AnikuReviveCount(actor);
            if(revives>actor.RevivesUsed)Add(RuleEffectId.Totem,-1,revives-actor.RevivesUsed,true);
            if(actor.KazuruHealTicks>0)Add(RuleEffectId.Regeneration,Remaining(actor.KazuruHealNext+(actor.KazuruHealTicks-1)*10));
            if(actor.FocusTarget!=null&&actor.FocusTarget.IsAlive)Add(RuleEffectId.Focus,actor.FocusUntil>0?Remaining(actor.FocusUntil):-1);
            if(actor.ChocolateSource!=null&&actor.RootUntil>tick&&!OnlyGroundOrigin(actor,RuleEffectId.GumExplosives))Add(RuleEffectId.GumExplosives,Remaining(actor.RootUntil));
            if(Id(actor)=="legionario"&&EronyaVolkanarStates.TryGetValue(actor,out var legion)&&EronyaHasTrick(actor,1)&&legion.InitialSpeedUntil>tick)
                Add(RuleEffectId.Enrage,Remaining(legion.InitialSpeedUntil));
            if(maraMirrors.TryGetValue(actor,out var mirror)&&mirror.Version==unit.CombatResetVersion&&
                mirror.Source.Unit!=null&&mirror.Source.Unit.CombatResetVersion==mirror.SourceVersion&&mirror.Until>tick)
                Add(RuleEffectId.ReflectMirror,Remaining(mirror.Until));
            if(ruleProfiles.TryGetValue(Id(actor)??"",out var profiles))
                for(int index=0;index<(profiles.Escalator?.Length??0);index++)
                {
                    var profile=profiles.Escalator[index];if(profile==null||!profile.Enabled||profile.RequiredTrick>=0&&!unit.BaseStats.HasTrick(profile.RequiredTrick))continue;
                    string key=unit.UnitId+":escalator:"+index;
                    if(ruleProgress.TryGetValue(key,out var progress)&&progress.Version==unit.CombatResetVersion&&progress.Used>0&&
                        ruleStatuses.Any(s=>s.Target==actor&&s.Key.StartsWith(key+":",StringComparison.Ordinal)&&RuleLive(s)&&!s.GroundOrigin))
                    {
                        int stacks=ruleStatuses.Where(s=>s.Target==actor&&s.Key.StartsWith(key+":",StringComparison.Ordinal)&&RuleLive(s)&&!s.GroundOrigin).Max(s=>s.Stacks);
                        Add(RuleEffectId.Escalator,-1,stacks,true);
                    }
                }
            output.Sort((a,b)=>((int)a.Effect).CompareTo((int)b.Effect));
        }
    }
}
