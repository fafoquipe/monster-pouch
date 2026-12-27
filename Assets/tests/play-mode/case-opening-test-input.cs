using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

internal static class CaseOpeningTestInput
{
    public static IEnumerator Tap(LocalGameUI ui)
    {
        Canvas.ForceUpdateCanvases();
        var button=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Tap selected case");
        var rect=(RectTransform)button.transform;
        Vector2 position=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
        var pointer=new PointerEventData(EventSystem.current){pointerId=74,position=position,button=PointerEventData.InputButton.Left};
        var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
        Assert.IsNotEmpty(hits);Assert.AreSame(button,hits[0].gameObject.GetComponentInParent<Button>(),"The native touch surface must receive the Case tap.");
        ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerDownHandler);yield return null;
        ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler);
        yield return new WaitForSecondsRealtime(.38f);
    }
    public static IEnumerator Complete(LocalGameUI ui)
    {
        for(int i=0;i<3;i++)
        {
            var flow=ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>();
            if(flow==null||flow.Committed)break;
            yield return Tap(ui);
        }
        float deadline=Time.realtimeSinceStartup+8;
        while(Time.realtimeSinceStartup<deadline)
        {
            var flow=ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>();
            if(flow==null||flow.PresentationComplete)break;
            yield return null;
        }
        var remaining=ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>();
        Assert.IsTrue(remaining==null||remaining.PresentationComplete,"Wait for visual completion instead of the retired .65s reveal delay.");
        yield return null;
    }
}
