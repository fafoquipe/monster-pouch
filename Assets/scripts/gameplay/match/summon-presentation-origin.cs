using MonsterPouch.Gameplay.Units;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        // Read-only presentation ownership; it never changes summon stats or board occupancy.
        public string SummonerCharacterId(BattleUnit unit)=>unit!=null&&unit.IsCombatSummon
            ?Clock(unit)?.Summoner?.BaseStats?.DefinitionId:null;
    }
    public sealed partial class MatchController
    {
        public string SummonerCharacterId(BattleUnit unit,OwnedUnit owned)
        {
            if(unit==null||!unit.IsCombatSummon)return null;
            foreach(var pair in brolPreparationDecoys)
                if(ReferenceEquals(pair.Value,owned))return pair.Key.Definition.Id;
            return Simulation?.SummonerCharacterId(unit);
        }
    }
}
