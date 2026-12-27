using System.Collections;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
namespace MonsterPouch.Local {
 public sealed partial class DocumentedBattleEffects {
  bool TryAlvoraNote(BattleUnit source,BattleUnit target){
   if(source?.BaseStats.DefinitionId!="alboguera"||!source.BaseStats.HasEffect("alvora-resounding-note"))return false;
   return true;
  }
  void AlvoraNoteLaunched(CombatSimulation.AlvoraNoteFlight flight){var emission=flight.Presentation;var art=AireolaFlightRendering.Resolve(AireolaFlightRendering.Note);if(art?.Flight==null||art.Flight.Length==0)return;var slot=ProjectileVisualSizing.ResolveEmission(projectileVisuals,emission,flight.Source,emission.Target);StartCoroutine(AlvoraNoteView(match.Simulation,flight,art,slot));}
  IEnumerator AlvoraNoteView(CombatSimulation simulation,CombatSimulation.AlvoraNoteFlight flight,MonsterPouch.Gameplay.Presentation.ProjectileArt art,MonsterPouch.Gameplay.Presentation.ProjectileVisualSlot slot){
   var root=EffectRoot("alvora-piercing-note");var image=Box("flight",root,Vector2.one,Color.white);var zero=match.Mapper.GetWorldPosition(match.Board.GetCell(0,0));var axisX=match.Mapper.GetWorldPosition(match.Board.GetCell(1,0))-zero;var axisY=match.Mapper.GetWorldPosition(match.Board.GetCell(0,1))-zero;
   Vector3 World(Vector2 cell) => zero + axisX * cell.x + axisY * cell.y + Vector3.up * .5f;
   var facing=new ProjectileFlightHeading();
   try{while(root!=null&&image!=null&&Current(simulation)&&flight.Active&&flight.Source!=null&&flight.Source.CombatResetVersion==flight.SourceVersion){float elapsed=ProjectileFlightRendering.TimelineElapsed(simulation,flight.StartedAt,flight.Duration);
     var cell = flight.Start + flight.Direction * flight.Length * Mathf.Clamp01(elapsed / Mathf.Max(.1f, flight.Duration));
     Vector3 position = World(cell);
     Vector2 point = Point(position);
     Vector2 heading = facing.HasSample ? Vector2.zero : Point(World(cell + flight.Direction)) - point;
     float angle = facing.Sample(point,heading);
     float pixels = ContactCellPixels(position);
     var pose = AireolaFlightRendering.Sample(art, slot?.AnimationTime(elapsed) ?? elapsed, pixels, angle);
     pose.Apply(image);
     bool large=flight.Presentation.EffectId=="alvora-resounding-note";
     // Keep the installed basic-size calibration until the independent large-note control is enabled.
     var sizeSlot=large&&slot?.OverrideSize!=true?ProjectileVisualSizing.Resolve(projectileVisuals,flight.Source):slot;
     ProjectileVisualSizing.Apply(image, sizeSlot, pixels, pose.Size);
     if(!large||slot?.OverrideSize!=true)image.rectTransform.sizeDelta = AireolaFlightRendering.NoteSize(image.rectTransform.sizeDelta, flight.Width);
     image.rectTransform.anchoredPosition = point + ProjectileVisualSizing.CenterOffset(image, slot);
                    OwnAttackFxRuntime.ApplyBound(image,"alboguera",flight.Presentation.EffectId=="alvora-resounding-note"?"passive":"attack","flight",facing.Direction,elapsed/Mathf.Max(.1f,flight.Duration),slot,source:flight.Source);
     yield return null;
   }}
   finally{ReleaseEffect(root);}
  }
 }
}
