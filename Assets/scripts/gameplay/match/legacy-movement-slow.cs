using UnityEngine;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        int LegacyMoveTicks(ActorClock actor)
        {
            float bonuses=1+actor.SpeedBonus+actor.ExternalMoveBonus+RuleMoveBonus(actor)+BaltrikChaseMoveBonus(actor);
            float original=actor.Unit.BaseStats.MoveInterval/bonuses;
            float slow=Mathf.Clamp01((float)EronyaMagnitude(actor,EronyaStatusKind.Slow));
            if(slow<=0)return ToTicks(original / FrenzyMoveRate);
            // The ledger is authoritative. AttackSpeedMultiplier may mirror the same slow;
            // it is never multiplied into movement a second time. Preserve legacy speeds
            // outside Eronya's cap, and never speed up an already slower character.
            float before=1/Mathf.Max(.0001f,original),minimum=Mathf.Min(.4f,before);
            float speed=Mathf.Max(minimum,before*(1-slow));
            return ToTicks(1f / (speed * FrenzyMoveRate));
        }
    }
}
