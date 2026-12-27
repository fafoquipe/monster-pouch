using System;
using MonsterPouch.Gameplay.Units;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        // Presentation notification only: never applies damage or changes the combat clock.
        public event Action<BattleUnit,string> CombatSound;
        int combatSoundTick=-1;
        readonly System.Collections.Generic.HashSet<(BattleUnit,string)> combatSoundsThisTick=new System.Collections.Generic.HashSet<(BattleUnit,string)>();
        void EmitCombatSound(BattleUnit source,string cue)
        {
            if(source==null)return;
            if(combatSoundTick!=tick){combatSoundTick=tick;combatSoundsThisTick.Clear();}
            // Area contacts share one accent; independent barrels keep their own receipt.
            if(cue!="barrelLand"&&cue!="barrelBurst"&&!combatSoundsThisTick.Add((source,cue)))return;
            CombatSound?.Invoke(source,cue);
        }
    }
    public sealed partial class MatchController
    {
        public event Action<BattleUnit,string> CombatSound;
        public event Action<BattleUnit,string> CombatStatusSound;
        public void PresentCombatSound(BattleUnit source,string cue)
        {if(Phase==MatchPhase.Combat&&!Paused)CombatSound?.Invoke(source,cue);}
        public void PresentCombatStatusSound(BattleUnit target,string status)
        {if(Phase==MatchPhase.Combat&&!Paused)CombatStatusSound?.Invoke(target,status);}
    }
}
