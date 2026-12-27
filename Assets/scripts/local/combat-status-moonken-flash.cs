using System.Collections.Generic;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Local
{
    public sealed partial class CombatStatusEffects
    {
        sealed class MoonkenFlash {public int Version;public float Tick;public bool Emitted;}
        readonly Dictionary<BattleUnit,MoonkenFlash> moonkenFlashes=new Dictionary<BattleUnit,MoonkenFlash>();
        readonly List<BattleUnit> expiredMoonkenFlashes=new List<BattleUnit>();
        void SharedAbilityUsed(BattleUnit unit,string effect)
        {
            if(unit!=null&&effect!=null&&effect.EndsWith("-kill",System.StringComparison.Ordinal))
                Spawn("shared-triumph",unit,unit.transform.position,1.24f);
            if(unit==null||unit.BaseStats.DefinitionId!="blotan"||(effect!="blotan-income"&&effect!="blotun-moonken-generation"))return;
            if(moonkenFlashes.TryGetValue(unit,out var previous)&&previous.Version==unit.CombatResetVersion&&previous.Tick==match.Simulation.Elapsed)return;
            moonkenFlashes[unit]=new MoonkenFlash{Version=unit.CombatResetVersion,Tick=match.Simulation.Elapsed};
        }
        void UpdateMoonkenFlashes()
        {
            expiredMoonkenFlashes.Clear();
            foreach(var pair in moonkenFlashes)
            {
                var unit=pair.Key;var state=pair.Value;
                if(unit==null||!unit.IsAlive||state.Version!=unit.CombatResetVersion)
                {expiredMoonkenFlashes.Add(unit);continue;}
                if(state.Emitted)continue;
                var view=unit.GetComponent<UnitPresentation>();
                if(view!=null&&view.TryGetMoonkenCoinAnchor(out int frame,out var point)&&frame>=4)
                {state.Emitted=true;Spawn("moonken-flash",unit,point,.36f,.7f);}
            }
            foreach(var unit in expiredMoonkenFlashes)moonkenFlashes.Remove(unit);
        }
    }
}
