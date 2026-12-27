using System;
using System.Linq;
using MonsterPouch.Gameplay.Board;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        int BugrumDefenseUntil(ActorClock actor) => InFrenzy ? actor.SuperDefenseUntil : actor.SuperUntil;
        bool BugrumAbsorber(ActorClock actor)=>EronyaValidActor(actor)&&Id(actor)=="bugaloo"&&Has(actor,"bugaloo-revenge");
        ActorClock BugrumAbsorberFor(ActorClock recipient)
        {
            if(recipient?.Unit?.CurrentCell==null)return null;
            // ABSORPTION is not an accumulating effect. The strongest current aura
            // wins; stable identity breaks ties independently of actor enumeration.
            return actors.Where(a=>a!=recipient&&BugrumAbsorber(a)&&BugrumDefenseUntil(a)>tick&&a.Unit.Side==recipient.Unit.Side&&
                    !a.Unit.IsFlying&&!a.Unit.IsUnderground&&!a.Unit.IsProtectedDuringJump&&
                    ResolveAbilityArea(a,"bugaloo-revenge",a.Unit.CurrentCell,
                        board.GetAllCells().Where(c=>Math.Max(Math.Abs(c.X-a.Unit.CurrentCell.X),Math.Abs(c.Y-a.Unit.CurrentCell.Y))<=
                            V(a,"bugaloo-revenge","radius",1)),emitEffect:false).Contains(recipient.Unit.CurrentCell))
                .OrderByDescending(a=>V(a,"bugaloo-revenge","absorbPercent",15)).ThenBy(a=>a.Unit.UnitId,StringComparer.Ordinal).FirstOrDefault();
        }
        decimal RedirectBugrumDamage(ActorClock source,ActorClock recipient,decimal amount,EronyaDamageOrigin origin,bool execute)
        {
            if(execute||amount<=0m||origin==EronyaDamageOrigin.Reflection||origin==EronyaDamageOrigin.Absorption)return amount;
            var absorber=BugrumAbsorberFor(recipient);if(absorber==null)return amount;
            decimal fraction=EronyaMechanics.Clamp((decimal)(V(absorber,"bugaloo-revenge","absorbPercent",15) * DefensiveFactor)/100m,0m,1m);
            decimal shared=amount*fraction;if(shared<=0m)return amount;
            // Split after the recipient's reduction, before either recipient's HP
            // shield. The absorber applies its own defenses once. Outgoing bonuses,
            // basic effects, recharge and further auras cannot reapply to this share.
            var transfer=EronyaDealDamageCore(source,absorber,(float)shared,"bugaloo-absorbed-damage",
                EronyaDamageOrigin.Absorption,preciseAttack:true,preciseAmount:shared);
            transfer.VisualAbsorbedAlly=recipient;
            return transfer.ValidContact?amount-shared:amount;
        }
        void CastBugrumTaunt(ActorClock actor)
        {
            float groundSeconds=V(actor,"bugaloo-reflect","tauntGroundDuration",.1f);
            if(groundSeconds<=0){PulseTaunt(actor);return;}
            var center=actor.Unit.CurrentCell;if(center==null)return;
            var cells=ResolveAbilityArea(actor,"bugaloo-reflect",center,
                board.GetAllCells().Where(c=>Math.Abs(c.X-center.X)+Math.Abs(c.Y-center.Y)<=V(actor,"bugaloo-reflect","radius",3)));
            var assignment=new BasicEffectAssignment {Destination=BasicEffectDestination.Ground,GroundDuration=groundSeconds,
                GroundInterval=TickDuration,Activation=BasicGroundActivation.OnEntry,
                Payload=new EffectPayload {Effect=RuleEffectId.Taunt,DurationSeconds=V(actor,"bugaloo-reflect","tauntDuration",4)}};
            var ground=new BasicEffectGround {Source=actor,Version=actor.Unit.CombatResetVersion,Assignment=assignment,Cells=cells,
                Key=actor.Unit.UnitId+":bugaloo-taunt",Until=EffectUntilTick(groundSeconds),Interval=1,Next=tick+1};
            basicEffectGround.Add(ground);TickBasicEffectGround(ground,true);
            if(!HasEditedArea(actor,"bugaloo-reflect"))AreaEffect?.Invoke(actor.Unit,"bugaloo-taunt",cells);
        }
    }
}
