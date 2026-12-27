using UnityEngine;
using UnityEngine.EventSystems;
namespace MonsterPouch.Local
{
 // The filter also covers legacy buttons whose callbacks predate the shared factories.
 public sealed class TutorialControlGate : MonoBehaviour, ICanvasRaycastFilter, IPointerDownHandler
 {
  public LocalGameUI Owner;
  TutorialInputStamp? context;bool pressed;
  void OnDisable(){pressed=false;context=null;}
  public bool ReleaseContextValid=>!pressed||Owner!=null&&Owner.TutorialContextValid(context);
  public void OnPointerDown(PointerEventData e){pressed=true;context=Owner?.TutorialInputContext;}
  public bool IsRaycastLocationValid(Vector2 point,Camera camera)
   =>Owner==null||!Owner.TutorialRestricted||Owner.TutorialAllowsControl(transform);
 }
}
