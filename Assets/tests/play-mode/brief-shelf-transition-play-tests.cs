using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class BriefShelfTransitionPlayTests
{
    LocalGameUI ui;EronyaMapTestAccount account;
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    DeckLibrary Decks=>(DeckLibrary)typeof(LocalGameUI).GetField("decks",Private).GetValue(ui);
    RectTransform Part(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name==name);
    RectTransform Optional(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().SingleOrDefault(r=>r.name==name);
    void Press(string name)=>Part(name).GetComponent<Button>().onClick.Invoke();
    void PressOutside()
    {
        var pointer=new PointerEventData(EventSystem.current){position=new Vector2(Screen.width-4,Screen.height-4),button=PointerEventData.InputButton.Left};
        var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
        Assert.IsNotEmpty(hits,"The exterior must intercept screen touches.");
        Assert.AreSame(Part("Character selection").gameObject,ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject));
        ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,pointer,ExecuteEvents.pointerClickHandler);
    }
    [UnitySetUp]public IEnumerator LoadRealMenu()
    {
        account=new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+15;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        ui.OpenDecks();yield return new WaitForSecondsRealtime(.4f);
        Assert.AreEqual("decks",ui.MenuPage);Assert.IsNotNull(Part("Brief cabinet"));
        // Equal native decks exercise reuse: changing the active deck must light
        // the existing figures rather than replacing the cabinet or its drawings.
        string monster=Decks.Current.Monster;var pieces=(string[])Decks.Current.Whelps.Clone();
        Assert.IsFalse(string.IsNullOrEmpty(monster));
        foreach(var deck in Decks.Decks){deck.Monster=monster;deck.Whelps=(string[])pieces.Clone();}
        ui.SelectDeck(0);yield return null;yield return null;
#if !ERONYA_BOT_BETA
        Assert.IsFalse(Part("Brief cabinet").GetComponentsInChildren<Transform>(true).Any(t=>t.name=="Character role emblem"),
            "The shelf keeps its figures without type emblems.");
#endif
        // Warm the native collection/art path before measuring partial motion.
        ui.OpenCharacterPicker(0);yield return AwaitCompact(Part("Brief cabinet"));
        ui.CloseModal();yield return null;
    }
    [UnityTearDown]public IEnumerator Restore()
    {
        if(ui!=null){ui.CloseModal();ui.Match.Menu();}
        account?.Dispose();account=null;yield return null;
    }
    IEnumerator AwaitCompact(RectTransform cabinet)
    {
        float previous=cabinet.localScale.x,deadline=Time.realtimeSinceStartup+1;
        // SmoothStep can look compact before its position reaches the rest pose.
        // Wait for the native coroutine to finish, then validate the final pose.
        var motion=typeof(LocalGameUI).GetField("cabinetMotion",Private);
        Assert.IsNotNull(motion);
        while(motion.GetValue(ui)!=null&&Time.realtimeSinceStartup<deadline)
        {
            yield return null;Canvas.ForceUpdateCanvases();
            Assert.AreSame(cabinet,Part("Brief cabinet"));
            Assert.LessOrEqual(cabinet.localScale.x,previous+.0001f,"Opening cannot expand or restart.");
            previous=cabinet.localScale.x;
        }
        Assert.IsNull(motion.GetValue(ui),"The opening coroutine must finish before the compact pose is sampled.");
        Canvas.ForceUpdateCanvases();
        Assert.AreEqual(.6f,cabinet.localScale.x,.0001f);
        Assert.Less(Vector2.Distance(new Vector2(108,-4),cabinet.anchoredPosition),.001f);
    }
    [UnityTest]public IEnumerator NativeXAndOutsideReverseOpeningWithoutJumpOrRepeatedClose()
    {
        var cabinet=Part("Brief cabinet");
        foreach(bool outside in new[]{false,true})
        {
            Press("deck-slot-0");
            yield return new WaitForSecondsRealtime(.11f);
            float scale=cabinet.localScale.x;
            Assert.That(scale,Is.InRange(.6001f,.9999f));
            var modal=Part("Character selection");
            var close=outside?modal.GetComponent<Button>():Part("Close brief selection").GetComponent<Button>();
            if(outside)PressOutside();else close.onClick.Invoke();
            Assert.AreEqual(scale,cabinet.localScale.x,.00001f,"Closing starts at the currently visible pose.");
            float previous=scale,deadline=Time.realtimeSinceStartup+1;
            while(Optional("Character selection")!=null&&Time.realtimeSinceStartup<deadline)
            {
                // Invoke twice even though the native button becomes disabled:
                // programmatic repeats must also leave the close in progress.
                if(close!=null){close.onClick.Invoke();close.onClick.Invoke();}
                yield return null;Canvas.ForceUpdateCanvases();
                Assert.AreSame(cabinet,Part("Brief cabinet"));
                Assert.GreaterOrEqual(cabinet.localScale.x,previous-.0001f);
                previous=cabinet.localScale.x;
            }
            Assert.IsNull(Optional("Character selection"));
            Assert.AreEqual(1,cabinet.localScale.x,.0001f);
            Assert.AreEqual(Vector2.zero,cabinet.anchoredPosition);
            Assert.IsTrue(cabinet.Find("Brief required count").gameObject.activeSelf);
        }
        Press("deck-slot-0");Assert.AreEqual(1,cabinet.localScale.x,.0001f);
        yield return AwaitCompact(cabinet);
    }
    [UnityTest]public IEnumerator SlotAndDeckChangesDuringOpeningKeepTheSamePoseAndOnlyOneEntrance()
    {
        var cabinet=Part("Brief cabinet");Press("deck-slot-0");
        yield return new WaitForSecondsRealtime(.1f);
        var modal=Part("Character selection");float before=cabinet.localScale.x;
        Press("deck-slot-1");
        Assert.AreSame(modal,Part("Character selection"));Assert.AreEqual(before,cabinet.localScale.x,.00001f);
        Assert.IsNull(Optional("Selected position arrow"));
        var focused=Part("deck-slot-1").GetComponentInChildren<BriefFigureFocus>();
        if(!string.IsNullOrEmpty(Decks.Current.Whelps[1]))Assert.IsTrue(focused!=null&&focused.IsSelected);
        Press("Brief deck portrait 2");
        Assert.AreEqual(1,ui.ActiveDeck);Assert.AreSame(cabinet,Part("Brief cabinet"));
        Assert.AreSame(modal,Part("Character selection"));Assert.AreEqual(before,cabinet.localScale.x,.00001f);
        yield return AwaitCompact(cabinet);
    }
    [UnityTest]public IEnumerator FullyOpenXAndOutsideGrowSlowlyAndRestoreTheSameCabinetControls()
    {
        var cabinet=Part("Brief cabinet");
        foreach(bool outside in new[]{false,true})
        {
            Press("deck-slot-0");yield return AwaitCompact(cabinet);
            var modal=Part("Character selection");
            if(outside)PressOutside();else Part("Close brief selection").GetComponent<Button>().onClick.Invoke();
            Assert.AreEqual(.6f,cabinet.localScale.x,.0001f);
            int intermediateFrames=0;float previous=.6f,deadline=Time.realtimeSinceStartup+1;
            while(Optional("Character selection")!=null&&Time.realtimeSinceStartup<deadline)
            {
                yield return null;Canvas.ForceUpdateCanvases();
                Assert.GreaterOrEqual(cabinet.localScale.x,previous-.0001f);
                if(cabinet.localScale.x>.6001f&&cabinet.localScale.x<.9999f)intermediateFrames++;
                previous=cabinet.localScale.x;
            }
            Assert.Greater(intermediateFrames,1,"Closing must render intermediate poses.");
            Assert.IsNull(Optional("Character selection"));Assert.AreSame(cabinet,Part("Brief cabinet"));
            Assert.AreEqual(1,cabinet.localScale.x,.0001f);
            Assert.IsTrue(Part("deck-slot-0").GetComponent<Button>().IsInteractable());
        }
    }
    [UnityTest]public IEnumerator EveryFrameStaysCompactAcrossFiveDecksAndExistingFiguresLightOnce()
    {
        var cabinet=Part("Brief cabinet");Press("deck-slot-0");yield return AwaitCompact(cabinet);
        var modal=Part("Character selection");var bay=Part("Display bays");
        var figures=cabinet.GetComponentsInChildren<LobbyFrameGraphic>();Assert.IsNotEmpty(figures);
        var slots=bay.GetComponentsInChildren<Button>().Select(b=>b.GetInstanceID()).ToArray();
        for(int index=1;index<=10;index++)
        {
            int target=index%DeckLibrary.DeckCount;Press("Brief deck portrait "+(target+1));
            Assert.AreEqual(target,ui.ActiveDeck);Assert.AreSame(modal,Part("Character selection"));
            Assert.AreSame(cabinet,Part("Brief cabinet"));Assert.AreSame(bay,Part("Display bays"));
            CollectionAssert.AreEqual(slots,bay.GetComponentsInChildren<Button>().Select(b=>b.GetInstanceID()));
            CollectionAssert.AreEqual(figures,cabinet.GetComponentsInChildren<LobbyFrameGraphic>());
            AssertCompactPose(cabinet);
            foreach(var figure in figures)Assert.IsTrue(IsLightPlaying(figure),figure.UnitId+" must light on the existing drawing.");
            float until=Time.unscaledTime+.12f;
            do{yield return null;Canvas.ForceUpdateCanvases();AssertCompactPose(cabinet);}while(Time.unscaledTime<until);
        }
        yield return new WaitForSecondsRealtime(1);
        foreach(var figure in figures)Assert.IsFalse(IsLightPlaying(figure));
        Press("Brief deck portrait "+(ui.ActiveDeck+1));yield return null;
        foreach(var figure in figures)Assert.IsFalse(IsLightPlaying(figure),"Pressing the selected deck cannot restart its light.");
    }
    static void AssertCompactPose(RectTransform cabinet)
    {
        Assert.AreEqual(.6f,cabinet.localScale.x,.0001f,"A large-shelf frame is a regression, including the click frame.");
        Assert.Less(Vector2.Distance(new Vector2(108,-4),cabinet.anchoredPosition),.001f);
    }
    static bool IsLightPlaying(LobbyFrameGraphic drawing)
    {
        var light=drawing.GetComponents<Component>().SingleOrDefault(c=>c!=null&&c.GetType().Name=="BriefFigureLight");
        Assert.IsNotNull(light,"BriefFigureLight must be mounted on the active drawing.");
        var property=light.GetType().GetProperty("IsPlaying",BindingFlags.Instance|BindingFlags.Public);
        Assert.IsNotNull(property);Assert.AreEqual(typeof(bool),property.PropertyType);
        return (bool)property.GetValue(light);
    }
    [Serializable]public sealed class ViewManifest{public LobbyFrameClip[] clips;}
    [UnityTest]public IEnumerator EveryShelfCharacterUsesCleanDirectionalSpriteWithExistingHeightFeetAndShader()
    {
        var go=new GameObject("Shelf quality probe",typeof(RectTransform),typeof(CanvasRenderer));
        go.transform.SetParent(ui.CanvasRoot,false);var rect=(RectTransform)go.transform;
        rect.sizeDelta=new Vector2(90,104);rect.pivot=new Vector2(.5f,0);
        var graphic=go.AddComponent<LobbyFrameGraphic>();
        try
        {
            foreach(var unit in ui.Match.Config.Units.Where(u=>u!=null))
            {
                var art=CharacterUiArtwork.GetCharacter(unit.Id)?.Visuals;Assert.IsNotNull(art,unit.Id);
                var source=PlayableMenuIdle.FigureSprite(unit.Id,art);Assert.IsNotNull(source,unit.Id);
                var playable=new PlayableMenuIdle(art);
                float expectedHeight=playable.Fit(rect.rect,art.GetShelfScale())*playable.Height;
                Assert.IsTrue(graphic.Configure(unit.Id,false,LobbyArtworkContext.DeckShelf,true),unit.Id);
                Assert.AreSame(source,graphic.CurrentSprite,unit.Id+" must reuse current menu art directly.");
                Assert.IsFalse(graphic.UsesLobbyView);Assert.IsFalse(graphic.HasAuthoredFrames);
                Assert.AreEqual(expectedHeight,graphic.BodyHeight,.001f,unit.Id+" fits current art.");
                Assert.AreSame(Graphic.defaultGraphicMaterial.shader,graphic.material.shader,unit.Id);
                Assert.Less(Vector2.Distance(graphic.FootAnchor,graphic.RestPoint(new Vector2(.5f,0))),.001f,unit.Id);
                Assert.AreEqual(art.GetShelfScale(),graphic.ContextScale,.00001f);
                yield return null;Canvas.ForceUpdateCanvases();
                Assert.AreSame(source.texture,graphic.mainTexture);
            }
        }
        finally{Object.Destroy(go);}
    }
    static Vector3 FeetRelativeToPedestal(LobbyFrameGraphic drawing,RectTransform pedestal)
        =>pedestal.InverseTransformPoint(drawing.rectTransform.TransformPoint(drawing.FootAnchor));
    [UnityTest]public IEnumerator SelectedFigureGrowsFromItsRealPedestalAndPreviousFigureReturnsSmoothly()
    {
        var occupied=Enumerable.Range(0,7).Where(i=>!string.IsNullOrEmpty(Decks.Current.Whelps[i])).Take(2).ToArray();
        Assert.AreEqual(2,occupied.Length);
        int first=occupied[0],second=occupied[1];
        var cabinet=Part("Brief cabinet");
        var a=Part("deck-slot-"+first).GetComponentInChildren<LobbyFrameGraphic>();
        var b=Part("deck-slot-"+second).GetComponentInChildren<LobbyFrameGraphic>();
        var pa=Part("Whelp wooden pedestal "+first);var pb=Part("Whelp wooden pedestal "+second);
        var footA=FeetRelativeToPedestal(a,pa);var footB=FeetRelativeToPedestal(b,pb);
        var pedestalPosition=pa.localPosition;var pedestalScale=pa.localScale;
        Press("deck-slot-"+first);yield return AwaitCompact(cabinet);
        Assert.AreEqual(1.12f,a.rectTransform.localScale.x,.0001f);Assert.AreEqual(1,b.rectTransform.localScale.x,.0001f);
        Assert.IsNull(Optional("Selected position arrow"));
        Press("deck-slot-"+second);
        Assert.AreEqual(1.12f,a.rectTransform.localScale.x,.0001f);Assert.AreEqual(1,b.rectTransform.localScale.x,.0001f);
        float previousA=1.12f,previousB=1,until=Time.unscaledTime+.32f;int changing=0;
        do
        {
            yield return null;Canvas.ForceUpdateCanvases();
            Assert.AreSame(pa,Part("Whelp wooden pedestal "+first));
            Assert.AreEqual(pedestalPosition,pa.localPosition);Assert.AreEqual(pedestalScale,pa.localScale);
            Assert.Less(Vector3.Distance(footA,FeetRelativeToPedestal(a,pa)),.001f);
            Assert.Less(Vector3.Distance(footB,FeetRelativeToPedestal(b,pb)),.001f);
            Assert.LessOrEqual(a.rectTransform.localScale.x,previousA+.0001f);
            Assert.GreaterOrEqual(b.rectTransform.localScale.x,previousB-.0001f);
            if(a.rectTransform.localScale.x>1.0001f&&a.rectTransform.localScale.x<1.1199f)changing++;
            previousA=a.rectTransform.localScale.x;previousB=b.rectTransform.localScale.x;
        }while(Time.unscaledTime<until);
        Assert.Greater(changing,1);Assert.AreEqual(1,a.rectTransform.localScale.x,.0001f);Assert.AreEqual(1.12f,b.rectTransform.localScale.x,.0001f);
        Press("Close brief selection");yield return new WaitForSecondsRealtime(.45f);
        Assert.IsEmpty(cabinet.GetComponentsInChildren<BriefFigureFocus>());
        Assert.AreEqual(1,a.rectTransform.localScale.x,.0001f);Assert.AreEqual(1,b.rectTransform.localScale.x,.0001f);
        Assert.Less(Vector3.Distance(footA,FeetRelativeToPedestal(a,pa)),.001f);
    }
    [UnityTest]public IEnumerator EmptySlotHasNoFocusAndEquippingOrChangingDeckRetainsFocusAndLight()
    {
        int slot=Enumerable.Range(0,7).First(i=>!string.IsNullOrEmpty(Decks.Current.Whelps[i]));
        var cabinet=Part("Brief cabinet");Press("deck-slot-"+slot);yield return AwaitCompact(cabinet);
        Press("REMOVE FROM BRIEF");yield return null;yield return null;
        Assert.IsTrue(string.IsNullOrEmpty(Decks.Current.Whelps[slot]));
        Assert.IsNull(Optional("Selected position arrow"));
        Assert.IsFalse(cabinet.GetComponentsInChildren<BriefFigureFocus>().Any(f=>f.IsSelected));
        Assert.IsNull(Part("deck-slot-"+slot).GetComponentInChildren<LobbyFrameGraphic>());
        string id=ui.Match.Config.Units.First(u=>!u.IsMonster&&!Decks.Current.Whelps.Contains(u.Id)).Id;
        var window=Part("Collection viewport").GetComponent<CollectionGridWindow>();Assert.IsTrue(window.EnsureVisible(id));yield return null;
        Press("loadout-"+id);yield return null;Press("character-preview-use");yield return null;
        var drawing=Part("deck-slot-"+slot).GetComponentInChildren<LobbyFrameGraphic>();Assert.IsNotNull(drawing);
        Assert.IsTrue(drawing.GetComponent<BriefFigureFocus>().IsSelected);
        Assert.IsTrue(drawing.GetComponent<BriefFigureLight>().IsPlaying);
        var pedestal=Part("Whelp wooden pedestal "+slot);var feet=FeetRelativeToPedestal(drawing,pedestal);
        yield return new WaitForSecondsRealtime(.26f);
        Assert.AreEqual(1.12f,drawing.rectTransform.localScale.x,.0001f);
        Assert.Less(Vector3.Distance(feet,FeetRelativeToPedestal(drawing,pedestal)),.001f);
        int next=(ui.ActiveDeck+1)%DeckLibrary.DeckCount;Press("Brief deck portrait "+(next+1));yield return null;
        drawing=Part("deck-slot-"+slot).GetComponentInChildren<LobbyFrameGraphic>();Assert.IsNotNull(drawing);
        Assert.IsTrue(drawing.GetComponent<BriefFigureFocus>().IsSelected);Assert.IsTrue(drawing.GetComponent<BriefFigureLight>().IsPlaying);
        pedestal=Part("Whelp wooden pedestal "+slot);feet=FeetRelativeToPedestal(drawing,pedestal);
        yield return new WaitForSecondsRealtime(.26f);Assert.AreEqual(1.12f,drawing.rectTransform.localScale.x,.0001f);
        Assert.Less(Vector3.Distance(feet,FeetRelativeToPedestal(drawing,pedestal)),.001f);
        Assert.IsNull(Optional("Selected position arrow"));
    }

}
