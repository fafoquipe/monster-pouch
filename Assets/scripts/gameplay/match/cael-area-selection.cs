using System.Linq;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        private void EmitCaelContact(ActorClock actor,ActorClock target)
        {
            // Main.Area describes propagation, so an edited propagation mask must not suppress
            // the individual contact event or render its entire search area as a damage burst.
            AbilityUsed?.Invoke(actor.Unit,CaelAreaGeometry.Main);
            if(target?.Unit?.CurrentCell!=null)AreaEffect?.Invoke(actor.Unit,CaelAreaGeometry.Main,new[]{target.Unit.CurrentCell});
        }
        private ActorClock CaelCastTarget(ActorClock actor,EronyaCastPlan plan=null)
        {
            if(!EronyaValidActor(actor))return null;
            var area=CaelAreaGeometry.Range(actor.Unit.BaseStats.RangeAreaFor(CaelAreaGeometry.Main),
                EronyaNaturalisInt(actor,CaelAreaGeometry.Main,"range",3));
            var origin=actor.Unit.CurrentCell;
            var candidates=EronyaEnemies(actor,int.MaxValue).Where(e=>!e.Unit.IsProtectedDuringJump&&
                AbilityAreaResolver.Contains(area,e.Unit.CurrentCell.X-origin.X,e.Unit.CurrentCell.Y-origin.Y)).ToList();
            var planned=candidates.FirstOrDefault(e=>e.Unit==plan?.Target);
            if(planned!=null)return planned;
            var basic=EronyaBasicTarget(actor);
            return basic!=null&&candidates.Contains(basic)?basic:candidates.FirstOrDefault();
        }
        private List<ActorClock> CaelPropagationCandidates(ActorClock actor,BoardCell origin)
        {
            if(origin==null)return new List<ActorClock>();
            var area=CaelAreaGeometry.Propagation(actor.Unit.BaseStats.AreaFor(CaelAreaGeometry.Main),
                actor.Unit.BaseStats.AreaFor(CaelAreaGeometry.Expanded),
                EronyaNaturalisInt(actor,CaelAreaGeometry.Main,"propagationWidth",3),
                EronyaNaturalisInt(actor,CaelAreaGeometry.Expanded,"extraPropagationWidth",2),EronyaHasTrick(actor,1));
            return EronyaEnemies(actor,int.MaxValue).Where(e=>!e.Unit.IsProtectedDuringJump&&
                AbilityAreaResolver.Contains(area,e.Unit.CurrentCell.X-origin.X,e.Unit.CurrentCell.Y-origin.Y)).ToList();
        }
    }
}
