using System;
using MonsterPouch.Gameplay.Units;
namespace MonsterPouch.Gameplay.Match
{
    public static class SummonCombatRules
    {
        public static bool CanReceiveHealing(UnitCategory category,bool combatSummon)=>!combatSummon&&category!=UnitCategory.Summon;
        public static int BarrelSlots(int live)=>Math.Max(0,3-Math.Max(0,live));
        public static int NormalTreeSlots(int live)=>Math.Max(0,2-Math.Max(0,live));
    }
}
