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
        const string VeldorSeeds="veldor-rooting-seeds";
        sealed class VeldorStillness {public int Version,Next;public BoardCell Cell;}
        sealed class VeldorSeed {public ActorClock Source;public BoardCell Cell;public int Version,Until;}
        sealed class VeldorRootDamage {public ActorClock Source,Target;public int SourceVersion,TargetVersion,Until,Next,Damage;}
        readonly Dictionary<ActorClock,VeldorStillness> veldorStillness=new Dictionary<ActorClock,VeldorStillness>();
        readonly List<VeldorSeed> veldorSeeds=new List<VeldorSeed>();
        readonly List<VeldorRootDamage> veldorRootDamage=new List<VeldorRootDamage>();
        bool CurrentVeldor(ActorClock source)=>source!=null&&Has(source,VeldorSeeds);
        int VeldorHealInterval(ActorClock source)=>Math.Max(1,ToTicks(V(source,"veldor-stillness","interval",5)));
        void ResetVeldorStillness(ActorClock source)
        {veldorStillness[source]=new VeldorStillness{Version=source.Unit.CombatResetVersion,Cell=source.Unit.CurrentCell,Next=tick+VeldorHealInterval(source)};}
        void TickVeldorStillness(ActorClock source)
        {
            if(!veldorStillness.TryGetValue(source,out var state)||state.Version!=source.Unit.CombatResetVersion||state.Cell!=source.Unit.CurrentCell||EronyaIsMoving(source)){ResetVeldorStillness(source);return;}
            if(tick<state.Next)return;state.Next=tick+VeldorHealInterval(source);EronyaHeal(source,source,Mathf.Max(0,Mathf.RoundToInt(V(source,"veldor-stillness","heal",5))),"veldor-stillness");
        }
        int VeldorSeedLimit(ActorClock source)
        {float value=Has(source,"veldor-broad-sowing")?V(source,"veldor-broad-sowing","seedLimit",0):V(source,VeldorSeeds,"seedLimit",3);return value<=0?int.MaxValue:Mathf.Max(0,Mathf.RoundToInt(value));}
        List<BoardCell> VeldorSeedCells(ActorClock source)
        {
            var origin=source.Unit.CurrentCell;if(origin==null)return new List<BoardCell>();
            int available=Math.Max(0,VeldorSeedLimit(source)-veldorSeeds.Count(s=>s.Source==source&&s.Version==source.Unit.CombatResetVersion));
            if(available==0)return new List<BoardCell>();
            // Original geometry is the potential forward search zone, never a whole cast.
            var candidates=new HashSet<AbilityAreaCell>(AbilityAreaCatalog.OriginalPreview(VeldorSeeds,
                (effect,key,fallback)=>V(source,effect,key,fallback),effect=>Has(source,effect),origin.X,origin.Y,source.Unit.Side==BoardSide.Red));
            var edited=HasEditedArea(source,VeldorSeeds)?new HashSet<BoardCell>(ResolveAbilityArea(source,VeldorSeeds,origin,Array.Empty<BoardCell>(),emitEffect:false)):null;
            for(int depth=1;depth<BoardManager.Height;depth++) {
                int y=origin.Y+Forward(source.Unit)*depth;
                // First row with any eligible gap. Do not advance one lane independently.
                var row=board.GetAllCells().Where(c=>c.Y==y&&candidates.Contains(new AbilityAreaCell(c.X,c.Y))&&
                    (edited==null||edited.Contains(c))&&Free(c)&&!veldorSeeds.Any(s=>s.Cell==c))
                    .OrderBy(c=>Math.Abs(c.X-origin.X)).ThenByDescending(c=>(c.X-origin.X)*-Forward(source.Unit)).Take(available).ToList();
                if(row.Count>0)return row;
            }
            return new List<BoardCell>();
        }
        int PlantVeldorSeeds(ActorClock source)
        {
            var cells=VeldorSeedCells(source);float lifetime=V(source,VeldorSeeds,"seedDuration",0);int until=lifetime<=0?int.MaxValue:EffectUntilTick(lifetime);
            foreach(var cell in cells)veldorSeeds.Add(new VeldorSeed{Source=source,Cell=cell,Version=source.Unit.CombatResetVersion,Until=until});
            if(cells.Count>0)EronyaEmitAbility(source,VeldorSeeds,cells.ToArray());return cells.Count;
        }
        IEnumerable<CombatGroundEffect> VeldorGroundEffects()=>veldorSeeds.Select(s=>new CombatGroundEffect{Cell=s.Cell,Kind="veldor-roots",Side=s.Source.Unit.Side,RemainingSeconds=s.Until==int.MaxValue?float.PositiveInfinity:Mathf.Max(0,(s.Until-tick)*TickDuration)});
        void TickVeldorSeeds()
        {
            foreach(var seed in veldorSeeds.ToArray()) {
                if(seed.Source.Unit==null||seed.Source.Unit.CombatResetVersion!=seed.Version||seed.Until<=tick){veldorSeeds.Remove(seed);continue;}
                var unit=seed.Cell.OccupiedBy as BattleUnit;if(unit==null||!unit.IsAlive||unit.Side==seed.Source.Unit.Side||unit.IsFlying||unit.IsProtectedDuringJump)continue;
                var target=Clock(unit);if(target==null)continue;veldorSeeds.Remove(seed);
                float duration=V(seed.Source,VeldorSeeds,"rootDuration",2)+(Has(seed.Source,"veldor-lasting-roots")?V(seed.Source,"veldor-lasting-roots","extraDuration",1.5f):0);
                bool applied=EronyaApplyStatus(seed.Source,target,EronyaStatusKind.Root,VeldorSeeds,1,EffectDurationTicks(duration));
                if(applied&&Has(seed.Source,"veldor-harmful-seeds")) {
                    var previous=veldorRootDamage.FirstOrDefault(d=>d.Target==target);int next=previous?.Next??tick+Math.Max(1,ToTicks(V(seed.Source,"veldor-harmful-seeds","interval",1)));
                    veldorRootDamage.RemoveAll(d=>d.Target==target);
                    veldorRootDamage.Add(new VeldorRootDamage{Source=seed.Source,Target=target,SourceVersion=seed.Version,TargetVersion=unit.CombatResetVersion,Until=target.RootUntil,Next=next,Damage=Mathf.Max(0,Mathf.RoundToInt(V(seed.Source,"veldor-harmful-seeds","damage",4)))});
                }
            }
            foreach(var dot in veldorRootDamage.ToArray()) {
                if(dot.Source.Unit==null||dot.Source.Unit.CombatResetVersion!=dot.SourceVersion||!EronyaValidActor(dot.Target)||dot.Target.Unit.CombatResetVersion!=dot.TargetVersion||dot.Target.RootUntil!=dot.Until||tick>dot.Until){veldorRootDamage.Remove(dot);continue;}
                if(tick<dot.Next)continue;
                EronyaDealDamage(dot.Source,dot.Target,dot.Damage,"veldor-harmful-seeds",EronyaDamageOrigin.Periodic);
                dot.Next=tick+Math.Max(1,ToTicks(V(dot.Source,"veldor-harmful-seeds","interval",1)));if(dot.Next>dot.Until)veldorRootDamage.Remove(dot);
            }
        }
        void ClearVeldorSeeds(){veldorSeeds.Clear();veldorRootDamage.Clear();veldorStillness.Clear();}
    }
}
