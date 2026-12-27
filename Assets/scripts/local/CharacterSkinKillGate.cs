using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Local
{
    public enum CharacterSkinKillKind { None, NutcrackerHats, BlueSoul }

    /// <summary>Presentation receipt deduplication, scoped to one simulation instance.</summary>
    public sealed class CharacterSkinKillGate
    {
        object context;
        readonly HashSet<(BattleUnit,int,int)> claimed=new HashSet<(BattleUnit,int,int)>();
        public void Reset(){context=null;claimed.Clear();}
        public void Bind(object simulation)
        {
            if(ReferenceEquals(context,simulation))return;
            context=simulation;claimed.Clear();
        }
        public static CharacterSkinKillKind Kind(CosmeticKillReceipt receipt, CharacterSkin boundSkin)
        {
            var source=receipt.Source;
            if(source==null||receipt.Victim==null||source.CombatResetVersion!=receipt.SourceVersion||
                receipt.Victim.CombatResetVersion!=receipt.VictimVersion)return CharacterSkinKillKind.None;
            // Only the skin frozen/validated on THIS actor. Never read local selection here.
            if(boundSkin?.Id=="wudo-nutcracker"&&boundSkin.CharacterId=="kayon"&&
                (receipt.WudoDoll||!source.IsCombatSummon&&source.BaseStats.DefinitionId=="kayon"))
                return CharacterSkinKillKind.NutcrackerHats;
            if(boundSkin?.Id=="pombu-dragon"&&boundSkin.CharacterId=="popow"&&
                !source.IsCombatSummon&&source.BaseStats.DefinitionId=="popow")
                return CharacterSkinKillKind.BlueSoul;
            return CharacterSkinKillKind.None;
        }
        public bool TryClaim(object simulation,CosmeticKillReceipt receipt,CharacterSkin skin,out CharacterSkinKillKind kind)
        {
            kind=Kind(receipt,skin);
            if(simulation==null||kind==CharacterSkinKillKind.None)return false;
            Bind(simulation);
            return claimed.Add((receipt.Victim,receipt.VictimVersion,receipt.DeathTick));
        }
    }
}
