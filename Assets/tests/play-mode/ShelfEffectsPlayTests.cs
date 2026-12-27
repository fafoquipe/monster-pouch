using System.Collections;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed partial class AbilitySummaryCardsPlayTests
{
    [UnityTest] public IEnumerator ShelfTabsOpenAllFiftySixIllustratedMedallionsAndCompactPopover()
    {
        ui.OpenDecks();yield return new WaitForSecondsRealtime(.5f);
        RectTransform FindVisible(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().First(r=>r.name==name&&r.gameObject.activeInHierarchy);
        Rect Bounds(RectTransform r){var corners=new Vector3[4];r.GetWorldCorners(corners);return Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);}
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name.StartsWith("shelf-")));
        FindVisible("deck-monster").GetComponent<Button>().onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
        var tabs=new[]{"collection-deck-tab","collection-effects-tab","collection-maps-tab"}.Select(FindVisible).ToArray();Rect previous=default;
        for(int i=0;i<tabs.Length;i++){Rect area=Bounds(tabs[i]);Assert.GreaterOrEqual(area.xMin,0);Assert.LessOrEqual(area.xMax,Screen.width+1);if(i>0)Assert.Greater(area.xMin,previous.xMax);previous=area;}
        yield return new WaitForEndOfFrame();SaveShelfImage("shelf-navigation");tabs[1].GetComponent<Button>().onClick.Invoke();yield return null;
        var viewport=FindVisible("Effect viewport");var scroll=viewport.GetComponent<MenuCollectionScroll>();var map=FindVisible("Effect map");
        Assert.AreEqual(56,EffectCatalog.All.Length);Assert.IsNull(viewport.GetComponent<CollectionGridWindow>());
        Assert.AreEqual(56,map.GetComponentsInChildren<Button>().Length);Assert.AreEqual(0,map.GetComponentsInChildren<Text>().Length,"The map has medallions; explanations belong to the compact popover.");
        foreach(var entry in EffectCatalog.All)
        {
            var node=FindVisible("Effect "+entry.Id);var image=node.GetComponent<Image>();Assert.NotNull(image.sprite,entry.Id.ToString());
            Assert.AreSame(Resources.Load<Sprite>(RuleEffectHudIcons.Reference(entry.Id)),image.sprite);Assert.IsTrue(image.preserveAspect);Assert.IsTrue(node.GetComponent<Button>().interactable);
            Assert.IsNotEmpty(EffectGlossary.Meaning(entry.Id,true));Assert.IsNotEmpty(EffectGlossary.Meaning(entry.Id,false));
        }
        var first=EffectCatalog.All[0];var control=FindVisible("Effect "+first.Id).GetComponent<Button>();control.onClick.Invoke();yield return null;
        var popup=FindVisible("Effect info");Assert.IsFalse(popup.IsChildOf(viewport),"The popover must escape the scroll mask.");
        Assert.AreSame(FindVisible("Effects panel"),popup.parent);Assert.LessOrEqual(popup.rect.height,116);Assert.LessOrEqual(popup.rect.width,302);
        Assert.AreEqual(EffectGlossary.Meaning(first.Id,GameText.Spanish),popup.GetComponentsInChildren<Text>().Single(t=>t.name=="Effect meaning").text);
        yield return new WaitForEndOfFrame();SaveShelfImage("effect-medallion-map-popover");
        control.onClick.Invoke();yield return null;Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Effect info"));
        control.onClick.Invoke();yield return null;
        ExecuteEvents.Execute(FindVisible("Effects panel").gameObject,new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left},ExecuteEvents.pointerClickHandler);
        yield return null;Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Effect info"),"An outside click dismisses the explanation.");
        control.onClick.Invoke();yield return null;scroll.verticalNormalizedPosition=0;Canvas.ForceUpdateCanvases();yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Effect info"),"Scrolling dismisses the anchored explanation.");
        var last=FindVisible("Effect "+EffectCatalog.All.Last().Id);Assert.Less(Bounds(last).yMin,Bounds(viewport).yMax);Assert.Greater(Bounds(last).yMax,Bounds(viewport).yMin);
        yield return new WaitForEndOfFrame();SaveShelfImage("effect-medallion-map-bottom");
        FindVisible("collection-maps-tab").GetComponent<Button>().onClick.Invoke();yield return null;Assert.NotNull(FindVisible("Map gallery"));
        FindVisible("collection-deck-tab").GetComponent<Button>().onClick.Invoke();yield return null;Assert.NotNull(FindVisible("Collection viewport"));
    }
    [UnityTest] public IEnumerator ActiveEffectMiniHudUsesCroppedArtInsideSeventeenPixelTimers()
    {
        var go=new GameObject("Illustrated mini HUD",typeof(RectTransform));go.transform.SetParent(ui.CanvasRoot,false);LocalGameUI.SetRect((RectTransform)go.transform,new Rect(250,430,52,28));
        try
        {
            var hud=go.AddComponent<UnitStatusBadges>();var active=new[]{new ActorEffectBadge(RuleEffectId.Burn,3,2,true),new ActorEffectBadge(RuleEffectId.Enrage,5),new ActorEffectBadge(RuleEffectId.AbsorptionShield,-1,10,true)};
            hud.PresentEffects(active,new PassiveProgress[0],0);yield return null;Canvas.ForceUpdateCanvases();Assert.AreEqual(3,hud.VisibleCount);
            foreach(var state in active)
            {
                var ring=hud.GetComponentsInChildren<CombatBadgeRing>().Single(r=>r.name=="status-"+state.Id);var image=ring.GetComponentInChildren<Image>();
                Assert.AreEqual(new Vector2(17,17),ring.rectTransform.sizeDelta);Assert.AreEqual(new Vector2(15,15),image.rectTransform.sizeDelta);Assert.IsFalse(image.raycastTarget);
                Assert.AreSame(Resources.Load<Sprite>(RuleEffectHudIcons.SmallReference(state.Effect)),image.sprite);Assert.AreNotSame(RuleEffectHudIcons.Get(state.Effect),image.sprite);
            }
            yield return new WaitForEndOfFrame();SaveShelfImage("effect-illustrated-mini-hud");
            hud.PresentEffects(new[]{new ActorEffectBadge(RuleEffectId.Burn,1.5f,2,true)},new PassiveProgress[0],1.5f);Assert.AreEqual(1,hud.VisibleCount);
            var burn=hud.GetComponentsInChildren<CombatBadgeRing>().Single();Assert.AreEqual(.5f,burn.RemainingFraction,.001f);Assert.AreEqual("2",burn.GetComponentInChildren<Text>().text);
            hud.PresentEffects(new ActorEffectBadge[0],new PassiveProgress[0],3);Assert.AreEqual(0,hud.VisibleCount);
        }
        finally{UnityEngine.Object.Destroy(go);}
    }
    static void SaveShelfImage(string name)
    {
        Directory.CreateDirectory("Logs/local-validation");var texture=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes("Logs/local-validation/"+name+".png",texture.EncodeToPNG());}finally{UnityEngine.Object.DestroyImmediate(texture);}
    }
}
