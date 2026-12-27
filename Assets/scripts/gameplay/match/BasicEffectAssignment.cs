using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public enum BasicEffectDestination { OneTarget, Area, Ground }
    public enum BasicEffectOrientation { Board, TowardImpact, QuarterTurn, HalfTurn, ThreeQuarterTurn }
    public enum BasicGroundActivation { Pulses, OnEntry, EntryAndPulses }

    // Delivery data only. Effect identity, validation and execution belong to EffectCatalog.
    [Serializable] public sealed class BasicEffectAssignment
    {
        public EffectPayload Payload=new EffectPayload();
        public BasicEffectDestination Destination;
        public AbilityAreaDefinition Area=new AbilityAreaDefinition {Shape=AbilityAreaShape.Diamond,DiamondRadius=0,IncludeCenter=true};
        public bool AtCaster;
        public BasicEffectOrientation Orientation;
        public float GroundDuration=3,GroundInterval=1;
        public BasicGroundActivation Activation=BasicGroundActivation.EntryAndPulses;
        public BasicEffectAssignment Copy()=>JsonUtility.FromJson<BasicEffectAssignment>(JsonUtility.ToJson(this));
        public static BasicEffectAssignment[] Copy(BasicEffectAssignment[] values)=>(values??Array.Empty<BasicEffectAssignment>()).Select(v=>v?.Copy()).ToArray();
        public static bool Friendly(RuleEffectId id)
        {
            switch(id) {
                case RuleEffectId.Heal:case RuleEffectId.Regeneration:case RuleEffectId.ReductionShield:
                case RuleEffectId.AbsorptionShield:case RuleEffectId.Invulnerable:case RuleEffectId.Antidote:
                case RuleEffectId.Totem:case RuleEffectId.DamageAdd:case RuleEffectId.DamageMultiply:
                case RuleEffectId.Enrage:case RuleEffectId.Recharge:case RuleEffectId.Immovable:
                case RuleEffectId.Invisible:case RuleEffectId.MaxHealthAdd:return true;
                default:return false;
            }
        }
        public static bool HasAmount(RuleEffectId id)=>id!=RuleEffectId.Invulnerable&&id!=RuleEffectId.Antidote&&
            id!=RuleEffectId.Immovable&&id!=RuleEffectId.Invisible&&id!=RuleEffectId.RootGum&&id!=RuleEffectId.RootVines&&id!=RuleEffectId.Stun&&id!=RuleEffectId.Disarm&&id!=RuleEffectId.Taunt&&id!=RuleEffectId.Shrink&&id!=RuleEffectId.Confusion;
        public static bool HasInterval(RuleEffectId id)=>id==RuleEffectId.Regeneration||id==RuleEffectId.Burn||id==RuleEffectId.Poison;
        public static bool HasDuration(RuleEffectId id)=>id!=RuleEffectId.Heal&&id!=RuleEffectId.DirectDamage&&id!=RuleEffectId.Recharge&&id!=RuleEffectId.EnergyDrain&&id!=RuleEffectId.Push&&id!=RuleEffectId.MaxHealthAdd;
        public static BasicEffectAssignment[] Legacy(float slow,float slowTime,float burn,float burnTime,float stun,float energy,float disarm,float heal)
        {
            var result=new List<BasicEffectAssignment>();
            void Add(RuleEffectId id,float amount,float duration)=>result.Add(new BasicEffectAssignment {Payload=new EffectPayload{Effect=id,Amount=amount,DurationSeconds=duration}});
            if(slow>0&&slowTime>0)Add(RuleEffectId.Slow,slow,slowTime);
            if(burn>0&&burnTime>0)Add(RuleEffectId.Burn,burn,burnTime);
            if(stun>0)Add(RuleEffectId.Stun,1,stun);
            if(energy>0)Add(RuleEffectId.EnergyDrain,energy,0);
            if(disarm>0)Add(RuleEffectId.Disarm,1,disarm);
            if(heal>0)Add(RuleEffectId.Heal,heal,0);
            return result.ToArray();
        }
        public static void Validate(BasicEffectAssignment value)
        {
            if(value==null||value.Payload==null||!Enum.IsDefined(typeof(BasicEffectDestination),value.Destination)||
                !Enum.IsDefined(typeof(BasicEffectOrientation),value.Orientation)||!Enum.IsDefined(typeof(BasicGroundActivation),value.Activation)||value.Area==null||
                value.GroundDuration<0||float.IsNaN(value.GroundDuration)||float.IsInfinity(value.GroundDuration)||
                value.GroundInterval<=0||float.IsNaN(value.GroundInterval)||float.IsInfinity(value.GroundInterval)||value.Payload.PersistBetweenRounds)
                throw new InvalidOperationException("Invalid basic effect assignment.");
            EffectCatalog.Validate(new CompositeEffectProfile {Enabled=true,Payloads=new[]{value.Payload}});
        }
        // Up in the common geometry rotates toward the caster-to-impact dominant axis.
        public static int Turns(BasicEffectOrientation orientation,int dx,int dy)=>orientation==BasicEffectOrientation.Board?0:
            orientation==BasicEffectOrientation.QuarterTurn?1:orientation==BasicEffectOrientation.HalfTurn?2:orientation==BasicEffectOrientation.ThreeQuarterTurn?3:
            Math.Abs(dx)>Math.Abs(dy)?(dx>=0?1:3):(dy>=0?0:2);
        public bool Contains(int dx,int dy,int turns)
        {
            for(int i=0;i<turns;i++){int prior=dx;dx=-dy;dy=prior;}
            return AbilityAreaResolver.Contains(Area,dx,dy);
        }
    }
}
