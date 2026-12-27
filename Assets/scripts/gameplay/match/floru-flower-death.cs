using System;
using System.Linq;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        void ResolveFloruFlowerDeath(ActorClock flower,ActorClock owner)
        {
            var center=flower?.Unit?.CurrentCell;if(center==null||owner?.Unit==null||owner.Unit.CombatResetVersion!=owner.UnitResetVersion)return;
            bool expanded=Has(owner,FloruReworkDefinition.Expanded);string effect=expanded?FloruReworkDefinition.Expanded:FloruReworkDefinition.Main;
            int radius=expanded?4:2;
            var cells=ResolveAbilityArea(owner,effect,center,board.GetAllCells().Where(c=>Math.Abs(c.X-center.X)+Math.Abs(c.Y-center.Y)<=radius),emitEffect:false);
            AreaEffect?.Invoke(flower.Unit,"floru-daisy-bloom",cells);
            int amount=Has(owner,"flo-flower-heal")?N(owner,"flo-flower-heal","heal",30):N(owner,FloruReworkDefinition.Main,"heal",20);
            // The planted summon keeps its earned healing even if Floru has already been defeated.
            foreach(var ally in actors.ToArray())if(ally.Unit!=null&&ally.Unit.IsAlive&&ally.Unit.Side==flower.Unit.Side&&cells.Contains(ally.Unit.CurrentCell))Heal(ally,amount);
        }
    }
}
