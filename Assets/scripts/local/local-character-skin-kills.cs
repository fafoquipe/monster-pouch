using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        readonly CharacterSkinKillGate skinKillGate=new CharacterSkinKillGate();
        object skinKillSimulation;

        void ResetSkinKills()
        {
            if(skinEffectsLayer!=null)
                foreach(var effect in skinEffectsLayer.GetComponentsInChildren<CharacterSkinKillPlayer>(true))effect.Cancel();
            skinKillGate.Reset();skinKillSimulation=null;
        }
        void SyncSkinKillRound()
        {
            var simulation=Match?.Simulation;
            if(!ReferenceEquals(skinKillSimulation,simulation)||Match==null||
                Match.Phase==MatchPhase.Menu||Match.Phase==MatchPhase.Preparation)
            {
                ResetSkinKills();skinKillSimulation=simulation;skinKillGate.Bind(simulation);
            }
        }
        bool PlaySkinKillOnVictim(BattleUnit victim)
        {
            if(Match==null||Match.Phase!=MatchPhase.Combat||skinEffectsLayer==null||victim==null)return false;
            SyncSkinKillRound();var simulation=Match.Simulation;
            if(simulation==null||!simulation.TryCaptureCosmeticKill(victim,out var receipt))return false;
            var binding=receipt.Source.GetComponent<CharacterSkinBinding>();
            var view=victim.GetComponent<UnitPresentation>();
            if(view==null||!skinKillGate.TryClaim(simulation,receipt,binding?.Skin,out var kind))return false;
            float width=Mathf.Abs(Match.Mapper.CellSize.x);
            return CharacterSkinKillPlayer.Play(skinEffectsLayer,kind,victim,view,width,
                ()=>this!=null&&isActiveAndEnabled&&Match!=null&&ReferenceEquals(Match.Simulation,simulation)&&
                    (Match.Phase==MatchPhase.Combat||Match.Phase==MatchPhase.RoundResult||Match.Phase==MatchPhase.MatchResult))!=null;
        }
    }
}
