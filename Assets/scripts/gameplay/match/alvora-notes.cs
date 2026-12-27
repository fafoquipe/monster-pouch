using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match {
 public sealed partial class CombatSimulation {
  const string AlvoraMain="alvora-resounding-note",AlvoraFan="alvora-triple-notes",AlvoraTotem="alvora-reviving-notes",AlvoraConfusion="alvora-opening-confusion";
  public sealed class AlvoraNoteFlight {
   public CombatAttackPresentationSnapshot Presentation{get;internal set;}
   public BattleUnit Source{get;internal set;}public Vector2 Start{get;internal set;}public Vector2 Direction{get;internal set;}public float Length{get;internal set;}public float Width{get;internal set;}public float Duration{get;internal set;}public float StartedAt{get;internal set;}public bool Active{get;internal set;}public int SourceVersion{get;internal set;}
   public bool Contains(Vector2 point,float from,float to){var delta=point-Start;float ahead=Vector2.Dot(delta,Direction),across=Math.Abs(delta.x*Direction.y-delta.y*Direction.x);return ahead>=0&&ahead<=Length+.00001f&&across<=Width*.5f+.00001f&&ahead>=from-.5f-.00001f&&ahead<=to+.5f+.00001f;}
  }
  sealed class AlvoraClock{public int Version,Basics;}
  sealed class AlvoraRay{public ActorClock Source;public AlvoraNoteFlight Flight;public int StartTick,TravelTicks;public float Travelled,Damage,Heal;public long Attack;public readonly HashSet<BattleUnit> Reached=new HashSet<BattleUnit>();}
  readonly Dictionary<ActorClock,AlvoraClock> alvoraClocks=new Dictionary<ActorClock,AlvoraClock>();readonly List<AlvoraRay> alvoraRays=new List<AlvoraRay>();
  public event Action<AlvoraNoteFlight> AlvoraNoteLaunched;
  bool CurrentAlvora(ActorClock a)=>a?.Unit!=null&&Id(a)=="alboguera"&&Has(a,AlvoraMain);
  void BeginAlvora(ActorClock a){
   if(!CurrentAlvora(a))return;
   alvoraClocks[a]=new AlvoraClock{Version=a.Unit.CombatResetVersion};
   if(EronyaHasTrick(a,2))PrepareOpeningFlash(a,AlvoraConfusion,() => ReleaseAlvoraFlash(a));
  }
  AlvoraClock AlvoraState(ActorClock a){if(!alvoraClocks.TryGetValue(a,out var c)||c.Version!=a.Unit.CombatResetVersion){BeginAlvora(a);c=alvoraClocks[a];}return c;}
  void ReleaseAlvoraFlash(ActorClock a){if(!CurrentAlvora(a)||!EronyaHasTrick(a,2))return;var target=EronyaEnemies(a,Math.Max(0,(int)Math.Round(V(a,AlvoraConfusion,"range",5)))).FirstOrDefault();if(target==null)return;ApplyRulePayloadFromTrick(a,target,new EffectPayload{Effect=RuleEffectId.Confusion,Amount=1,DurationSeconds=V(a,AlvoraConfusion,"duration",10)},a.Unit.UnitId+":"+AlvoraConfusion,2);AbilityUsed?.Invoke(a.Unit,AlvoraConfusion);}
  void QueueAlvoraNote(ActorClock a,BattleUnit target,int damage){int due=tick+ToTicks(GetAttackWindup(a.Unit));pending.Add(new PendingImpact{Source=a,Target=target,Damage=damage,PreciseDamage=EronyaRawBasicDamage(a),Effect="alvora-note-release",RequiresRange=true,Projectile=true,ReleaseTick=due,DueTick=due,SourceResetVersion=a.Unit.CombatResetVersion,TargetResetVersion=target.CombatResetVersion});Attacked?.Invoke(a.Unit,target,true);}
  void LaunchAlvoraNotes(PendingImpact impact){
   var a=impact.Source;if(!CurrentAlvora(a)||!EronyaValidActor(a)||!CanReach(a,impact.Target))return;var clock=AlvoraState(a);bool large=++clock.Basics%Math.Max(1,(int)Math.Round(V(a,AlvoraMain,"every",3)))==0;var origin=a.Unit.CurrentCell;var dest=impact.Target.CurrentCell;var direction=new Vector2(dest.X-origin.X,dest.Y-origin.Y).normalized;
   float raw=large?(float)RuleDamage(a,(decimal)V(a,AlvoraMain,"damage",8),a.DamageBonus+(a.ExternalDamageUntil>tick?a.ExternalDamageBonus:0),(decimal)(a.DamageMultiplier+(a.ExternalDamageUntil>tick?a.ExternalDamageMultiplier-1:0))):(float)(impact.PreciseDamage??impact.Damage);
   float width=large?V(a,AlvoraMain,"width",3):a.Unit.BaseStats.BasicProjectileWidth,heal=large?V(a,AlvoraMain,"heal",8):a.Unit.BaseStats.BasicAllyHeal;
   int count=EronyaHasTrick(a,0)?Math.Max(0,(int)Math.Round(V(a,AlvoraFan,"extraProjectiles",2))):0;long attack=++eronyaAttackSequence;
   for(int i=0;i<=count;i++){float angle=i==0?0:CombatVectorMath.DegreesToRadians(V(a,AlvoraFan,"angleDegrees",30),((i+1)/2)*(i%2==1?-1:1));var heading=CombatVectorMath.RotateRadians(direction,angle);float length=Math.Max(0,a.Unit.BaseStats.BasicProjectileRange);float duration=GetProjectileTravelTime(length,a.Unit.BaseStats.ProjectileSpeed);var note=new AlvoraNoteFlight{Source=a.Unit,SourceVersion=a.Unit.CombatResetVersion,Start=new Vector2(origin.X,origin.Y),Direction=heading,Length=length,Width=Math.Max(0,width),Duration=duration,StartedAt=Elapsed,Active=true};note.Presentation=new CombatAttackPresentationSnapshot(a.Unit,impact.Target,large?AlvoraMain:"alboguera",false,++presentationEmissionSequence,duration,null,note);var ray=new AlvoraRay{Source=a,Flight=note,StartTick=tick,TravelTicks=Math.Max(1,ToTicks(duration)),Damage=raw,Heal=heal,Attack=attack};ray.Reached.Add(a.Unit);alvoraRays.Add(ray);AlvoraNoteLaunched?.Invoke(note);}
   if(large)AbilityUsed?.Invoke(a.Unit,AlvoraMain);lastChangeTick=tick;
  }
  void TickAlvoraNotes(){foreach(var ray in alvoraRays.ToArray()){
   var note=ray.Flight;var a=ray.Source;if(note.Source==null||note.Source.CombatResetVersion!=note.SourceVersion){note.Active=false;alvoraRays.Remove(ray);continue;}float next=note.Length*Mathf.Clamp01((tick-ray.StartTick)/(float)ray.TravelTicks);
   EronyaWithAttack(a,ray.Attack,()=>{foreach(var other in actors.Where(RoseRecipient).OrderBy(e=>Vector2.Dot(new Vector2(e.Unit.CurrentCell.X,e.Unit.CurrentCell.Y)-note.Start,note.Direction)).ThenBy(e=>e.Unit.UnitId,StringComparer.Ordinal)){
    if(ray.Reached.Contains(other.Unit)||!note.Contains(new Vector2(other.Unit.CurrentCell.X,other.Unit.CurrentCell.Y),ray.Travelled,next))continue;ray.Reached.Add(other.Unit);
    if(other.Unit.Side==a.Unit.Side){if(a.Unit.BaseStats.BasicEffectsAuthored)ApplyAuthoredBasicAllyContact(a,other);else EronyaHealPreciseCore(a,other,(decimal)Math.Max(0,ray.Heal),AlvoraMain,true);if(EronyaHasTrick(a,1))ApplyRulePayloadFromTrick(a,other,new EffectPayload{Effect=RuleEffectId.Totem,Amount=V(a,AlvoraTotem,"healthPercent",10),SecondaryAmount=V(a,AlvoraTotem,"reviveDelay",.8f),DurationSeconds=V(a,AlvoraTotem,"duration",.2f)},a.Unit.UnitId+":"+AlvoraTotem,1);}
    else if(!IsInvisible(other.Unit)){EronyaDealDamageCore(a,other,ray.Damage,AlvoraMain,EronyaDamageOrigin.Basic,preciseAttack:true);if(!a.Unit.BaseStats.BasicPiercing){note.Active=false;break;}}
   }});ray.Travelled=next;if(!note.Active||tick-ray.StartTick>=ray.TravelTicks){note.Active=false;alvoraRays.Remove(ray);}
  }}
  void ClearAlvoraNotes(){foreach(var ray in alvoraRays)ray.Flight.Active=false;alvoraRays.Clear();alvoraClocks.Clear();}
 }
}
