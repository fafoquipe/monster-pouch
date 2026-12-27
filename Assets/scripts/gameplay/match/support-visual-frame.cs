using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        // Read-only view of the existing empowerment records, never a second timer.
        public bool HasSeryaSharedFlame(BattleUnit unit)
        {
            if(!begun||Finished||unit==null||!unit.IsAlive||unit.IsReviving||!unit.isActiveAndEnabled)return false;
            foreach(var fire in seryafires)
                if(fire.Ally.Unit==unit&&fire.Until>tick&&fire.Owner.Unit!=null&&
                    fire.Owner.Unit.CombatResetVersion==fire.OwnerVersion&&unit.CombatResetVersion==fire.AllyVersion)return true;
            return false;
        }

        // A cast protects its original recipients even after they leave the area.
        // Retain its resolved cells while any of those protection records is live.
        // Never reconstruct from the caster's later position, width, or pulse area.
        public void CollectPokrakSupportCells(List<BoardCell> output)
        {
            output.Clear();
            if(!begun||Finished)return;
            foreach(var bubble in pokrakBubbles)
            {
                if(!ActiveBubble(bubble)||bubble.VisualCells==null)continue;
                foreach(var cell in bubble.VisualCells)
                    if(cell!=null&&board.GetCell(cell.X,cell.Y)==cell&&!output.Contains(cell))output.Add(cell);
            }
        }
    }
}
