using System;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        bool IsAnikuClone(ActorClock actor)=>actor?.SummonKind=="clone"&&Id(actor)=="anuik";
        int AnikuReviveCount(ActorClock actor)
        {
            if(Id(actor)!="anuik")return Has(actor,"anuik-second-revive")?2:actor.Unit.BaseStats.RevivesPerCombat;
            if(IsAnikuClone(actor))return Has(actor,"anuik-second-revive")?N(actor,"anuik-clone","cloneRevives",1):0;
            return Has(actor,"anuik-second-revive")?N(actor,"anuik-second-revive","revives",2):actor.Unit.BaseStats.RevivesPerCombat;
        }
        bool CanCreateAnikuClone(ActorClock source)=>!IsAnikuClone(source)&&
            actors.Count(a=>a.Summoner==source.Unit&&a.SummonKind=="clone"&&(a.Unit.IsAlive||a.Unit.IsReviving))<N(source,"anuik-clone","maxClones",2)&&FindSummonCell(source.Unit)!=null;
        bool CreateAnikuClone(ActorClock source)
        {
            if(!CanCreateAnikuClone(source))return false;
            var destination=FindSummonCell(source.Unit);var stats=source.Unit.BaseStats;
            var definition=JsonUtility.FromJson<UnitDefinition>(JsonUtility.ToJson(stats.CombatOwner?.Definition??DocumentedRoster.CreateAnuik()));
            definition=AnikuReworkDefinitions.Apply(definition);
            definition.MaxHealth=Math.Max(1,N(source,"anuik-clone","health",1));definition.Damage=Math.Max(0,N(source,"anuik-clone","damage",2));
            definition.AttackRange=Math.Max(1,N(source,"anuik-clone","range",2));definition.AttackInterval=stats.AttackInterval;definition.AttackWindup=stats.AttackWindup;
            definition.MoveInterval=stats.MoveInterval;definition.ProjectileSpeed=stats.ProjectileSpeed;definition.IQSpeed=stats.IQSpeed;
            definition.EnergyMax=definition.EnergyPerAttack=definition.EnergyOnDamage=definition.EnergyPerSecond=0;
            definition.RevivesPerCombat=0;definition.ReviveHealthFraction=1;definition.ReviveDelay=stats.ReviveDelay;definition.PassiveAbility=null;
            float efficiency=Mathf.Max(0,V(source,"anuik-clone","trickEfficiency",50))/100f;
            var burst=definition.Tricks.Single(t=>t.EffectId=="anuik-revive-impact");
            burst.Parameters=new[]{new AbilityParameter{Key="damage",Value=V(source,"anuik-revive-impact","damage",10)*efficiency},
                new AbilityParameter{Key="pushCells",Value=V(source,"anuik-revive-impact","pushCells",2)*efficiency},
                new AbilityParameter{Key="pushTravelSeconds",Value=V(source,"anuik-revive-impact","pushTravelSeconds",.3f)},
                new AbilityParameter{Key="stunDuration",Value=V(source,"anuik-revive-impact","stunDuration",2)*efficiency}};
            var bounce=definition.Tricks.Single(t=>t.EffectId=="anuik-bounce");
            bounce.Parameters=new[]{new AbilityParameter{Key="bounceDamageMultiplier",Value=V(source,"anuik-clone","cloneBouncePercent",50)/100f},
                new AbilityParameter{Key="bounceRange",Value=V(source,"anuik-bounce","bounceRange",3)},new AbilityParameter{Key="energy",Value=0}};
            var owned=new OwnedUnit(definition);for(int i=0;i<3;i++)owned.Tricks[i]=stats.HasTrick(i);
            string id=source.Unit.UnitId+"/clone-"+(++source.SummonSequence);var go=new GameObject(id);go.transform.SetParent(board.transform,false);
            var unit=go.AddComponent<WhelpUnit>();unit.Initialize(id,source.Unit.Side,UnitStats.FromDefinition(definition,owned),true);
            if(!board.TryOccupyCell(unit,destination)){if(Application.isPlaying)UnityEngine.Object.Destroy(go);else UnityEngine.Object.DestroyImmediate(go);return false;}
            var actor=new ActorClock{Unit=unit,LastCell=destination,Summoner=source.Unit,SummonKind="clone",UnitResetVersion=unit.CombatResetVersion,
                NextAttack=tick+1,NextMove=tick+1,NextSummon=int.MaxValue};
            actors.Add(actor);combatOnlyUnits.Add(unit);lastChangeTick=tick;Summoned?.Invoke(unit,definition);return true;
        }
        void AnikuDefeatBurst(ActorClock actor)
        {
            if(Id(actor)!="anuik"||!Has(actor,"anuik-revive-impact"))return;
            string effect="anuik-revive-impact";var center=actor.Unit.CurrentCell;if(center==null)return;
            var cells=ResolveAbilityArea(actor,effect,center,board.GetAllCells().Where(c=>Math.Abs(c.X-center.X)+Math.Abs(c.Y-center.Y)<=2),emitEffect:false);
            AreaEffect?.Invoke(actor.Unit,effect,cells);
            foreach(var victim in actors.ToArray())
            {
                if(victim.Unit==null||!victim.Unit.IsAlive||victim.Unit.Side==actor.Unit.Side||!cells.Contains(victim.Unit.CurrentCell))continue;
                DirectDamage(actor,victim,N(actor,effect,"damage",10));int distance=Math.Max(0,N(actor,effect,"pushCells",2));
                PushFromOrigin(victim,center,distance,V(actor,effect,"pushTravelSeconds",.3f));
                float duration=V(actor,effect,"stunDuration",2);if(duration>0)Stun(victim,EffectDurationTicks(duration));
            }
            if(eronyaCombat)EronyaFlushPackets();
        }
    }
}
