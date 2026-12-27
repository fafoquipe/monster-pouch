using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        sealed class BrolTreeState {public ActorClock Tree,Owner;public int OwnerVersion,NextPull;public bool Grove;}
        sealed class BrolGroveState {public ActorClock Owner;public int Version,Next;public int LastGrowthTick=-1;public BoardCell Anchor;}
        readonly List<BrolTreeState> brolTrees=new List<BrolTreeState>();
        readonly List<BrolGroveState> brolGroves=new List<BrolGroveState>();
        bool CurrentBrol(ActorClock a)=>Id(a)=="arboreo"&&Has(a,BrolReworkDefinition.Main);
        int BrolLiveTrees(ActorClock owner)=>brolTrees.Count(t=>t.Owner==owner&&t.OwnerVersion==owner.Unit.CombatResetVersion&&t.Tree.Unit!=null&&t.Tree.Unit.IsAlive);
        int BrolNormalTrees(ActorClock owner)=>brolTrees.Count(t=>!t.Grove&&t.Owner==owner&&t.OwnerVersion==owner.Unit.CombatResetVersion&&t.Tree.Unit!=null&&t.Tree.Unit.IsAlive);
        int BrolTreeLimit(ActorClock owner)=>Has(owner,BrolReworkDefinition.Grove)?Mathf.Max(0,N(owner,BrolReworkDefinition.Grove,"maxTrees",8)):BoardManager.Width*BoardManager.Height;
        // The clock belongs to the defeated Brol's third Trick, never to each tree.
        // Read the authoritative due tick; presentation must not run a second timer.
        public bool TryGetBrolGrowthCountdown(BattleUnit source,out float remainingSeconds,out float intervalSeconds)
        {
            remainingSeconds=intervalSeconds=0;
            if(!begun||Finished||source==null)return false;
            var grove=brolGroves.FirstOrDefault(g=>g.Owner.Unit==source&&g.Version==source.CombatResetVersion);
            if(grove==null||source.IsAlive||!board.IsManagedCell(grove.Anchor)||
                BrolLiveTrees(grove.Owner)>=BrolTreeLimit(grove.Owner)||!board.GetAllCells().Any(EronyaIsFree))return false;
            intervalSeconds=Mathf.Max(1,ToTicks(V(grove.Owner,BrolReworkDefinition.Grove,"interval",5)))*TickDuration;
            remainingSeconds=Mathf.Max(0,grove.Next-tick)*TickDuration;
            return true;
        }
        public bool DidBrolGroveGrowThisTick(BattleUnit source)=>begun&&!Finished&&source!=null&&
            brolGroves.Any(g=>g.Owner.Unit==source&&g.Version==source.CombatResetVersion&&g.LastGrowthTick==tick);
        void RegisterBrolTree(ActorClock tree,ActorClock owner,bool grove=false)
        {
            tree.Summoner=owner.Unit;tree.SummonKind=BrolReworkDefinition.Tree;tree.NextAttack=tree.NextMove=tree.NextSummon=int.MaxValue;
            if(!combatOnlyUnits.Contains(tree.Unit))combatOnlyUnits.Add(tree.Unit);
            brolTrees.Add(new BrolTreeState{Tree=tree,Owner=owner,Grove=grove,OwnerVersion=owner.Unit.CombatResetVersion,NextPull=tick+Mathf.Max(1,ToTicks(V(owner,BrolReworkDefinition.Pull,"interval",5)))});
        }
        void BeginBrolCombat(IReadOnlyDictionary<BattleUnit,OwnedUnit> loadouts)
        {
            brolTrees.Clear();brolGroves.Clear();
            foreach(var tree in actors.Where(a=>Id(a)==BrolReworkDefinition.Tree).ToArray())
            {
                var owner=actors.FirstOrDefault(a=>CurrentBrol(a)&&tree.Unit.UnitId==a.Unit.UnitId+"/brol-tree-decoy");
                if(owner!=null)RegisterBrolTree(tree,owner);
            }
            // Pure simulation/tools can also provide authoritative preparation history.
            if(loadouts==null)return;
            foreach(var pair in loadouts.OrderBy(p=>p.Key.UnitId,StringComparer.Ordinal))
            {
                var owner=Clock(pair.Key);var own=pair.Value;
                if(!CurrentBrol(owner)||own.PreviousDeploymentRound<=0||own.Location!=UnitLocation.Field||own.Deployment==own.PreviousDeployment||brolTrees.Any(t=>t.Owner==owner))continue;
                var destination=board.GetCell(own.PreviousDeployment.x,own.PreviousDeployment.y);
                SpawnBrolTree(owner,destination,N(owner,BrolReworkDefinition.Passive,"health",40),true);
            }
        }
        ActorClock SpawnBrolTree(ActorClock owner,BoardCell cell,int health,bool decoy=false,bool grove=false)
        {
            if(owner?.Unit==null||!EronyaIsFree(cell)||(grove?BrolLiveTrees(owner)>=BrolTreeLimit(owner):SummonCombatRules.NormalTreeSlots(BrolNormalTrees(owner))==0))return null;
            string id=owner.Unit.UnitId+(decoy?"/brol-tree-decoy":"/brol-tree-"+(++owner.SummonSequence));
            if(actors.Any(a=>a.Unit!=null&&a.Unit.UnitId==id))return null;
            var definition=BrolReworkDefinition.TreeDefinition(health);var go=new GameObject(id);go.transform.SetParent(board.transform,false);
            var unit=go.AddComponent<WhelpUnit>();unit.Initialize(id,owner.Unit.Side,UnitStats.FromDefinition(definition),true);
            if(!board.TryOccupyCell(unit,cell)){if(Application.isPlaying)UnityEngine.Object.Destroy(go);else UnityEngine.Object.DestroyImmediate(go);return null;}
            var tree=new ActorClock{Unit=unit,LastCell=cell,UnitResetVersion=unit.CombatResetVersion};actors.Add(tree);combatOnlyUnits.Add(unit);RegisterBrolTree(tree,owner,grove);
            lastChangeTick=tick;Summoned?.Invoke(unit,definition);return tree;
        }
        BoardCell BrolCenterCell(ActorClock owner)
        {
            if(SummonCombatRules.NormalTreeSlots(BrolNormalTrees(owner))==0)return null;
            var enemies=EronyaEnemies(owner,int.MaxValue);if(enemies.Count==0)return null;
            long sx=enemies.Sum(a=>(long)a.Unit.CurrentCell.X),sy=enemies.Sum(a=>(long)a.Unit.CurrentCell.Y),n=enemies.Count;
            return board.GetAllCells().Where(EronyaIsFree).OrderBy(c=>Math.Abs(c.X*n-sx)+Math.Abs(c.Y*n-sy))
                .ThenBy(c=>EronyaDistance(c,owner.Unit.CurrentCell)).ThenBy(c=>owner.Unit.Side==BoardSide.Blue?c.Y:BoardManager.Height-1-c.Y)
                .ThenBy(c=>owner.Unit.Side==BoardSide.Blue?c.X:BoardManager.Width-1-c.X).FirstOrDefault();
        }
        ActorClock BrolPlanTarget(ActorClock owner)=>BrolCenterCell(owner)==null?null:EronyaEnemies(owner,int.MaxValue).FirstOrDefault();
        void CastBrolTree(ActorClock owner)
        {var tree=SpawnBrolTree(owner,BrolCenterCell(owner),N(owner,BrolReworkDefinition.Main,"health",40));if(tree!=null)EronyaEmitAbility(owner,BrolReworkDefinition.Main,new[]{tree.Unit.CurrentCell});}
        BoardCell[] BrolArea(ActorClock owner,string effect,BoardCell center)
        {
            var area=owner.Unit.BaseStats.AreaFor(effect);
            if(area==null||!area.IsEdited)area=effect==BrolReworkDefinition.Burst?new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3,IncludeCenter=true}:new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=4,IncludeCenter=true};
            return board.GetAllCells().Where(c=>AbilityAreaResolver.Contains(area,c.X-center.X,c.Y-center.Y)).ToArray();
        }
        void TickBrolTrees()
        {
            foreach(var tree in brolTrees.ToArray())
            {
                var unit=tree.Tree.Unit;var owner=tree.Owner;
                if(unit==null||!unit.IsAlive||unit.CurrentCell==null||owner.Unit==null||owner.Unit.CombatResetVersion!=tree.OwnerVersion)continue;
                if(!Has(owner,BrolReworkDefinition.Pull)||tick<tree.NextPull)continue;
                tree.NextPull=tick+Mathf.Max(1,ToTicks(V(owner,BrolReworkDefinition.Pull,"interval",5)));
                var area=new HashSet<BoardCell>(BrolArea(owner,BrolReworkDefinition.Pull,unit.CurrentCell));
                var targets=EronyaOrder(actors.Where(a=>EronyaValidActor(a)&&a.Unit.Side!=unit.Side&&!IsInvisible(a.Unit)&&area.Contains(a.Unit.CurrentCell)),unit.CurrentCell).Take(Mathf.Max(0,N(owner,BrolReworkDefinition.Pull,"targets",2))).ToArray();
                foreach(var target in targets)
                {
                    if(RuleBlocks(target,RuleEffectId.Pull)||target.Unit.IsFlying||target.Unit.IsProtectedDuringJump||target.RootUntil>tick)continue;
                    var cell=ResolvePullDestination(target.Unit.CurrentCell,unit.CurrentCell);
                    if(cell!=null)StartHookPullWithTiming(tree.Tree,target,cell,V(owner,BrolReworkDefinition.Pull,"pullDuration",.45f),0);
                }
                AreaEffect?.Invoke(unit,BrolReworkDefinition.Pull,area.ToArray());
            }
            foreach(var grove in brolGroves.ToArray())
            {
                if(grove.Owner.Unit==null||grove.Owner.Unit.CombatResetVersion!=grove.Version){brolGroves.Remove(grove);continue;}
                if(tick<grove.Next)continue;grove.Next=tick+Mathf.Max(1,ToTicks(V(grove.Owner,BrolReworkDefinition.Grove,"interval",5)));
                if(BrolLiveTrees(grove.Owner)>=BrolTreeLimit(grove.Owner))continue;
                var cell=BrolGrowthCell(grove);
                if(SpawnBrolTree(grove.Owner,cell,N(grove.Owner,BrolReworkDefinition.Grove,"health",40),grove:true)!=null)
                    grove.LastGrowthTick=tick;
            }
        }
        BoardCell BrolGrowthCell(BrolGroveState grove)
        {
            if(!board.IsManagedCell(grove.Anchor))return null;
            var origins=brolTrees.Where(t=>t.Owner==grove.Owner&&t.OwnerVersion==grove.Version&&
                t.Tree.Unit!=null&&t.Tree.Unit.IsAlive&&t.Tree.Unit.CurrentCell!=null)
                .Select(t=>t.Tree.Unit.CurrentCell).Append(grove.Anchor).ToArray();
            // A surrounded tree used to lose every pulse even with free board cells.
            // Prefer adjacent cells, then the nearest free ring. No occupant or
            // reservation is displaced, and a blocked pulse never queues a backlog.
            return board.GetAllCells().Where(EronyaIsFree)
                .OrderBy(c=>origins.Min(o=>EronyaDistance(c,o)))
                .ThenBy(c=>EronyaDistance(c,grove.Anchor)).ThenBy(c=>c.Y).ThenBy(c=>c.X).FirstOrDefault();
        }
        void BrolAfterDeath(ActorClock actor)
        {
            var state=brolTrees.FirstOrDefault(t=>t.Tree==actor);
            if(state!=null&&state.Owner.Unit!=null&&state.Owner.Unit.CombatResetVersion==state.OwnerVersion&&Has(state.Owner,BrolReworkDefinition.Burst))
            {
                var cells=BrolArea(state.Owner,BrolReworkDefinition.Burst,actor.LastCell);
                foreach(var enemy in actors.Where(a=>EronyaValidActor(a)&&a.Unit.Side!=actor.Unit.Side&&cells.Contains(a.Unit.CurrentCell)).ToArray())
                    EronyaDealDamage(state.Owner,enemy,V(state.Owner,BrolReworkDefinition.Burst,"damage",12),BrolReworkDefinition.Burst);
                AreaEffect?.Invoke(actor.Unit,BrolReworkDefinition.Burst,cells);
            }
            if(!CurrentBrol(actor)||!Has(actor,BrolReworkDefinition.Grove)||
                brolGroves.Any(g=>g.Owner==actor&&g.Version==actor.Unit.CombatResetVersion))return;
            var anchor=actor.LastCell;SpawnBrolTree(actor,anchor,N(actor,BrolReworkDefinition.Grove,"health",40),grove:true);
            brolGroves.Add(new BrolGroveState{Owner=actor,Version=actor.Unit.CombatResetVersion,Anchor=anchor,Next=tick+Mathf.Max(1,ToTicks(V(actor,BrolReworkDefinition.Grove,"interval",5)))});
        }
        void ResolveBrolDeathChains()
        {
            if(brolTrees.Count==0)return;
            // Defeat bursts may defeat another tree. Finish that finite chain on
            // this tick before freezing health or deciding the winning team.
            for(int wave=0;wave<BoardManager.Width*BoardManager.Height*4;wave++)
            {
                bool deaths=actors.Any(a=>a.Unit!=null&&!a.Unit.IsAlive&&!a.Unit.IsReviving&&!a.DeathHandled&&a.Unit.CurrentCell!=null);
                if(!deaths&&eronyaDamageQueue.Count==0&&eronyaHealQueue.Count==0)return;
                EronyaFlushPackets();ResolveDocumentedDeaths();
            }
        }
    }
}
