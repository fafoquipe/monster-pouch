using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Gameplay.Match
{
    /// <summary>A read-only view of the attribution already used by OnKill. No combat actions.</summary>
    public readonly struct CosmeticKillReceipt
    {
        public readonly BattleUnit Source, Victim;
        public readonly int SourceVersion, VictimVersion, DeathTick;
        public readonly bool WudoDoll;
        internal CosmeticKillReceipt(BattleUnit source, BattleUnit victim, int deathTick, bool wudoDoll)
        {
            Source=source;Victim=victim;DeathTick=deathTick;WudoDoll=wudoDoll;
            SourceVersion=source.CombatResetVersion;VictimVersion=victim.CombatResetVersion;
        }
    }

    public sealed partial class CombatSimulation
    {
        // Read synchronously from Died. LethalImpacted means a special lethal-hit property,
        // not every kill. Impacted can describe several sources in the same settlement.
        // This query deliberately reads the exact LastDamager that ResolveDocumentedDeaths
        // passes to OnKill; it does not choose a new winner among simultaneous packets.
        public bool TryCaptureCosmeticKill(BattleUnit victim, out CosmeticKillReceipt receipt)
        {
            receipt=default;
            if(!documentedCombat||victim==null||victim.IsAlive||victim.IsReviving)return false;
            var target=Clock(victim);
            if(target==null||!target.DeathHandled||target.DeathTick!=tick||
                target.UnitResetVersion!=victim.CombatResetVersion)return false;
            var source=Clock(target.LastDamager);
            if(source?.Unit==null||source.Unit==victim||
                source.UnitResetVersion!=source.Unit.CombatResetVersion)return false;
            // A dead source remains valid: projectiles and simultaneous kills retain attribution.
            bool doll=source.Unit.IsCombatSummon&&source.SummonKind=="dummy"&&
                source.Summoner!=null&&source.Summoner.BaseStats.DefinitionId=="kayon";
            receipt=new CosmeticKillReceipt(source.Unit,victim,target.DeathTick,doll);
            return true;
        }
    }
}
