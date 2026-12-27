#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using UnityEngine;
using UnityEngine.UI;

// Presentation capture only. Requires the account-isolated native preview owner.
public static class MatchInspectionNativeReview
{
    static GameObject introPreview;
    static void RequireQa()
    {
        if(!MonsterPouchNationNativePreview.Status().StartsWith("Ready; QA only;",StringComparison.Ordinal))
            throw new InvalidOperationException("Begin the isolated native preview first.");
    }
    public static string Clear()
    {
        RequireQa();
        if(introPreview!=null)UnityEngine.Object.DestroyImmediate(introPreview);
        LoadingArtworkScreen.Current?.Dismiss();
        return "QA presentation overlays removed.";
    }
    public static string Intro(string seconds)
    {
        RequireQa();Clear();
        if(!float.TryParse(seconds,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float age)||age<0||age>3.5f)
            throw new ArgumentException("Use 0 to 3.5 seconds.");
        introPreview=new GameObject("QA native intro sample",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
        var canvas=introPreview.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=32000;
        introPreview.GetComponent<CanvasScaler>().uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;
        var intro=FafoStudioIntro.Create(introPreview.transform);intro.Present(age);
        Canvas.ForceUpdateCanvases();
        return "Native Fafo presentation held at "+seconds+" seconds; sample only, no timing measurement.";
    }
    public static string Loading()
    {
        RequireQa();Clear();
        LoadingArtworkScreen.Show();
        return "Native loading shown; no completion requested. Clear before resuming inspection.";
    }
    public static string Show(string view)
    {
        RequireQa();Clear();
        bool collection=view=="lobby";
        bool enemy=view=="enemy";
        if(!collection && view!="preparation" && view!="combat" && !enemy)
            throw new ArgumentException("Use lobby, preparation, combat or enemy.");
        if(collection)MonsterPouchNationNativePreview.Lobby("naturalis");
        else if(view=="preparation")MonsterPouchNationNativePreview.Preparation("naturalis");
        else MonsterPouchNationNativePreview.Battle("naturalis");
        var ui=UnityEngine.Object.FindFirstObjectByType<LocalGameUI>();
        var owned=collection?new OwnedUnit(ui.Match.Config.Units.Single(x=>x.Id=="bugaloo")):
            enemy?ui.Match.Bot.Monster:ui.Match.Player.Monster;
        typeof(LocalGameUI).GetMethod("ShowAbilityCard",BindingFlags.Instance|BindingFlags.NonPublic)
            .Invoke(ui,new object[]{owned,enemy,collection,-1,null});
        Canvas.ForceUpdateCanvases();
        return "Native inspection="+view+"; unit="+owned.Definition.Id+"; QA account; simulation frozen.";
    }
}
#endif
