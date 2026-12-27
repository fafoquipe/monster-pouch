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
        // The actual impact cell can differ from the centre of a clipped area at a board edge.
        public event Action<BoardCell, bool> JazzyBarrelDetonated;
        sealed class JazzyBarrel
        {public ActorClock Source,Actor;public BoardCell Origin;public int SourceVersion,Version;public bool Queued,Triggered,Landed;public Action<BattleUnit,decimal> OnHealthLost;}
        readonly Dictionary<BattleUnit,JazzyBarrel> jazzyBarrels=new Dictionary<BattleUnit,JazzyBarrel>();
        public bool TryGetJazzyBarrelLaunch(BattleUnit unit,out BoardCell origin)
        {origin=null;if(unit!=null&&unit.IsFlying&&jazzyBarrels.TryGetValue(unit,out var b)&&b.Version==unit.CombatResetVersion){origin=b.Origin;return true;}return false;}
        void ClearJazzyBarrels()
        {foreach(var pair in jazzyBarrels)if(pair.Key!=null)pair.Key.PreciseHealthLost-=pair.Value.OnHealthLost;jazzyBarrels.Clear();}
        BoardCell[] JazzyBarrelCells(ActorClock source)
        {
            if(source?.Unit?.CurrentCell==null)return Array.Empty<BoardCell>();
            var targets=Enemies(source).OrderBy(t=>CombatTargetSelector.DistanceSquared(source.Unit.CurrentCell,t.CurrentCell)).ThenBy(t=>t.UnitId,StringComparer.Ordinal).ToArray();
            if(targets.Length==0)return Array.Empty<BoardCell>();
            int live=jazzyBarrels.Values.Count(b=>b.Source==source&&b.SourceVersion==source.Unit.CombatResetVersion&&!b.Triggered&&b.Actor.Unit!=null&&b.Actor.Unit.IsAlive);
            int count=Math.Min(SummonCombatRules.BarrelSlots(live),1+(Has(source,JazzyReworkDefinition.Extra)?N(source,JazzyReworkDefinition.Extra,"additionalBarrels",2):0));
            if(count<=0)return Array.Empty<BoardCell>();
            var preferences=new List<Vector2Int>();
            if(count>1)preferences.Add(source.Unit.CurrentCell.Coordinates+new Vector2Int(0,Forward(source.Unit)));
            foreach(var target in targets.Take(2))preferences.Add(target.CurrentCell.Coordinates+new Vector2Int(0,-Forward(target)));
            var result=new List<BoardCell>();
            for(int i=0;i<count;i++)
            {
                var desired=preferences[Math.Min(i,preferences.Count-1)];
                var cell=board.GetAllCells().Where(c=>Free(c)&&!result.Contains(c)).OrderBy(c=>Math.Max(Math.Abs(c.X-desired.x),Math.Abs(c.Y-desired.y))).ThenBy(c=>Math.Abs(c.X-desired.x)+Math.Abs(c.Y-desired.y)).ThenBy(c=>c.Y).ThenBy(c=>c.X).FirstOrDefault();
                if(cell!=null)result.Add(cell);
            }
            return result.ToArray();
        }
        bool SpawnJazzyBarrels(ActorClock source)
        {
            var cells=JazzyBarrelCells(source);if(cells.Length==0)return false;
            foreach(var cell in cells)
            {
                var definition=new UnitDefinition{Id="toxic-barrel",DisplayName="Barril tóxico",MaxHealth=N(source,JazzyReworkDefinition.Main,"health",3),Damage=0,AttackRange=1,AttackInterval=100,MoveInterval=100,IQSpeed=0,UsesDocumentedRules=true};
                string id=source.Unit.UnitId+"/barrel-"+(++source.SummonSequence);var go=new GameObject(id);go.transform.SetParent(board.transform,false);var unit=go.AddComponent<WhelpUnit>();unit.Initialize(id,source.Unit.Side,UnitStats.FromDefinition(definition),true);unit.IsPassiveTrainingTarget=true;
                if(!board.TryOccupyCell(unit,cell)){if(Application.isPlaying)UnityEngine.Object.Destroy(go);else UnityEngine.Object.DestroyImmediate(go);continue;}
                float travel=V(source,JazzyReworkDefinition.Main,"travelDuration",.4f);if(travel>0)unit.BeginFlight(ToTicks(travel)*TickDuration);
                var actor=new ActorClock{Unit=unit,LastCell=cell,Summoner=source.Unit,SummonKind="toxic-barrel",UnitResetVersion=unit.CombatResetVersion,NextAttack=int.MaxValue,NextMove=int.MaxValue,NextSummon=int.MaxValue};
                var barrel=new JazzyBarrel{Source=source,Actor=actor,Origin=source.Unit.CurrentCell,SourceVersion=source.Unit.CombatResetVersion,Version=unit.CombatResetVersion};
                barrel.OnHealthLost=(damaged,amount)=>{if(amount>0&&!barrel.Triggered&&barrel.Version==damaged.CombatResetVersion)barrel.Queued=true;};unit.PreciseHealthLost+=barrel.OnHealthLost;
                jazzyBarrels.Add(unit,barrel);actors.Add(actor);combatOnlyUnits.Add(unit);lastChangeTick=tick;Summoned?.Invoke(unit,definition);
            }
            return true;
        }
        void ResolveJazzyBarrels()
        {
            foreach(var barrel in jazzyBarrels.Values)
                if(!barrel.Landed&&!barrel.Triggered&&barrel.Actor.Unit!=null&&barrel.Actor.Unit.IsAlive&&!barrel.Actor.Unit.IsFlying)
                {barrel.Landed=true;EmitCombatSound(barrel.Source.Unit,"barrelLand");}
            // Health loss only enqueues. Resolve once after the normal batch, including lethal hits and chains.
            while(true)
            {
                var barrel=jazzyBarrels.Values.FirstOrDefault(b=>b.Queued&&!b.Triggered);if(barrel==null)break;barrel.Triggered=true;barrel.Queued=false;
                var unit=barrel.Actor.Unit;
                if(unit==null||unit.CombatResetVersion!=barrel.Version||barrel.Source.Unit==null||barrel.Source.Unit.CombatResetVersion!=barrel.SourceVersion)continue;
                var origin=unit.CurrentCell??barrel.Actor.LastCell;if(origin==null)continue;
                string effect=Has(barrel.Source,JazzyReworkDefinition.Expanded)?JazzyReworkDefinition.Expanded:JazzyReworkDefinition.Main;
                EmitCombatSound(barrel.Source.Unit,"barrelBurst");
                JazzyBarrelDetonated?.Invoke(origin,effect==JazzyReworkDefinition.Expanded);
                var cells=ResolveAbilityArea(barrel.Source,effect,origin,AreaCells(origin,1));
                var victims=actors.Where(a=>a.Unit!=null&&a.Unit.IsAlive&&a.Unit.Side!=unit.Side&&cells.Contains(a.Unit.CurrentCell)&&!a.Unit.IsFlying&&!a.Unit.IsProtectedDuringJump).ToArray();
                foreach(var victim in victims){DirectDamage(barrel.Source,victim,N(barrel.Source,JazzyReworkDefinition.Main,"damage",5));ApplyJazzySlow(barrel.Source,victim);}
                unit.SetPreciseCombatHealth(0);lastChangeTick=tick;
            }
        }
        void ApplyJazzySlow(ActorClock source,ActorClock target)
        {
            if(target?.Unit==null||!target.Unit.IsAlive||target.Unit.IsProtectedDuringJump||RuleBlocks(target,RuleEffectId.Slow))return;
            float amount=Has(source,JazzyReworkDefinition.Slow)?V(source,JazzyReworkDefinition.Slow,"reduction",100):source.Unit.BaseStats.BasicSlowPercent;
            float duration=source.Unit.BaseStats.BasicSlowDuration;if(amount<=0||duration<=0)return;
            const string key="jazzy-personal-slow";var previous=ruleStatuses.FirstOrDefault(s=>s.Target==target&&s.Id==RuleEffectId.Slow&&s.Key==key&&RuleLive(s));
            if(previous!=null&&previous.Amount>amount)return;
            if(previous!=null&&previous.Amount==amount)duration=Math.Max(duration,previous.RoundLong?40:(previous.Until-tick)*TickDuration);
            ApplyRulePayload(source,target,new EffectPayload{Effect=RuleEffectId.Slow,Amount=amount,DurationSeconds=duration,Stacking=EffectStacking.RefreshStrongest,MaxStacks=1},key);
            target.Unit.IsSlowed=EronyaMagnitude(target,EronyaStatusKind.Slow)>0m;target.Unit.SlowEffectId="jazar-radiation";
        }
        // Existing movement-only rule. Slow never prevents basic attacks.
        bool FullMovementSlow(ActorClock actor)=>EronyaMagnitude(actor,EronyaStatusKind.Slow)>=1m;
        void TickJazzySlowVisuals()
        {
            foreach(var actor in actors)if(actor.Unit!=null&&actor.Unit.IsAlive&&actor.Unit.SlowEffectId=="jazar-radiation")
            {actor.Unit.IsSlowed=actor.AttackSpeedMultiplier<.999f||EronyaMagnitude(actor,EronyaStatusKind.Slow)>0m;if(!actor.Unit.IsSlowed)actor.Unit.SlowEffectId=null;}
        }
    }
}
