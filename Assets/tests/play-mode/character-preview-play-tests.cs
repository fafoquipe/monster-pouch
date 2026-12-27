using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class CharacterPreviewPlayTests
{
    LocalGameUI ui;
    LobbyAnimationDirector director;
    EronyaMapTestAccount account;
    string[] saved;
    bool[] existed;
    readonly string[] keys={"monster-pouch.decks.v1","monster-pouch.monster","monster-pouch.whelps"};
    DeckLibrary Decks => (DeckLibrary)typeof(LocalGameUI).GetField("decks",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);

    [UnitySetUp] public IEnumerator LoadRealMenu()
    {
        RoadmapTestProgress.Step("Character preview: loading scene");
        // Reuse the isolated legacy account used by menu tests. A fresh human
        // account correctly shows onboarding instead of a populated Home/Brief.
        account=new EronyaMapTestAccount(0);
        // Exercise the current static presentation; browsing must not revive old gestures.
        LobbyAnimationDirector.PlaybackEnabled=false;
        saved=keys.Select(PlayerPrefs.GetString).ToArray();existed=keys.Select(PlayerPrefs.HasKey).ToArray();
        var loading=SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        RoadmapTestProgress.Step("Character preview: scene load requested");
        yield return loading;
        RoadmapTestProgress.Step("Character preview: scene loaded");
        yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);
        ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+15;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking,"Finish loading before testing menu interaction.");
        Assert.IsFalse(ui.MapTransitionActive,"Finish the actual menu transition before testing portraits.");
        Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);
        ui.OpenDecks();yield return new WaitForSecondsRealtime(.3f);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Starter selection"),
            "The isolated legacy account must reach the real Brief, not onboarding.");
        Assert.AreEqual("decks",ui.MenuPage);
        RoadmapTestProgress.Step("Character preview: Brief opened");
        director=ui.LobbyDirector;director.enabled=false;
        yield return null;
    }

    [UnityTearDown] public IEnumerator RestoreSavedChoices()
    {
        LobbyAnimationDirector.PlaybackEnabled=false;
        if(ui!=null){ui.CloseModal();ui.Match.Menu();ui.Match.enabled=true;}
        if(director!=null)director.enabled=true;
        for(int i=0;i<keys.Length;i++)
        {
            if(existed[i])PlayerPrefs.SetString(keys[i],saved[i]);else PlayerPrefs.DeleteKey(keys[i]);
        }
        PlayerPrefs.Save();
        account?.Dispose();account=null;yield return null;
    }

    [UnityTest] public IEnumerator WhelpIsOnlyAssignedAfterUseAndDetailsPreserveTheOriginalSlot()
    {
        int slot=2;string id=UnusedWhelp();string before=Decks.Serialize();
        string[] original=(string[])Decks.Current.Whelps.Clone();
        ui.OpenCharacterPicker(slot);yield return null;
        AssertStaticGrid(false);Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name.StartsWith("info-")));
        yield return Tap("loadout-"+id);
        AssertUnchanged(before);AssertPreview(id);AssertMobileTargets(PanelNamed("Character actions"));
        yield return Tap("character-preview-details");
        Assert.IsNotNull(PanelNamed("Character details"));AssertUnchanged(before);
        AssertMobileTargets(PanelNamed("Character details"));
        yield return Tap("character-details-back");
        AssertPreview(id);AssertUnchanged(before);
        yield return Tap("character-preview-use");
        Assert.AreEqual(id,Decks.Current.Whelps[slot]);
        for(int i=0;i<original.Length;i++)if(i!=slot)Assert.AreEqual(original[i],Decks.Current.Whelps[i],"Another Brief slot was silently changed.");
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Character actions"));
        string directory=(string)typeof(LocalGameUI).GetProperty("DeckDirectoryOverride",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        Assert.AreEqual(id,new LocalDeckStore(directory).LoadOrImport("",ui.Match.Config,Decks.Current.Monster,original).Current.Whelps[slot]);
    }

    [UnityTest] public IEnumerator CompactBriefKeepsCrestSlotsAndFiveDeckPortraitsWhileSelectedFigureApproaches()
    {
        var shelf=PanelNamed("Brief cabinet");
        var crest=PanelNamed("Cabinet crest");
        Vector2 GetFeet(int i)=>PanelNamed(i<0?"deck-monster":"deck-slot-"+i).anchoredPosition;
        var positions=Enumerable.Range(-1,8).Select(GetFeet).ToArray();
        int initial=ui.ActiveDeck;
        yield return SaveBriefView("estante-completo");
        int selectedSlot=System.Array.FindIndex(Decks.Current.Whelps,id=>!string.IsNullOrEmpty(id));
        Assert.GreaterOrEqual(selectedSlot,0);
        yield return Tap("deck-slot-"+selectedSlot);
        Assert.AreSame(shelf,PanelNamed("Brief cabinet"));
        Assert.AreSame(crest,PanelNamed("Cabinet crest"));
        Assert.IsTrue(crest.gameObject.activeInHierarchy);
        Assert.AreSame(PanelNamed("Character selection"),shelf.parent);
        CollectionAssert.AreEqual(positions,Enumerable.Range(-1,8).Select(GetFeet).ToArray());
        Assert.AreEqual(5,PanelNamed("Brief deck portraits").GetComponentsInChildren<Button>().Length);
        Assert.IsNull(shelf.Find("Cabinet controls"));
        Assert.AreEqual(45,PanelNamed("Collection viewport").GetComponent<CollectionGridWindow>().ItemCount);
        var selected=PanelNamed("deck-slot-"+selectedSlot).GetComponentInChildren<LobbyFrameGraphic>();
        Assert.IsTrue(selected.GetComponent<BriefFigureFocus>().IsSelected);
        Assert.AreEqual(1.12f,selected.rectTransform.localScale.x,.0001f);
        Assert.IsFalse(shelf.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Selected position arrow"));
        yield return SaveBriefView("seleccion-y-retratos");
        yield return Tap("deck-monster");
        var selectedHero=PanelNamed("deck-monster").GetComponentInChildren<BriefFigureFocus>();
        if(!string.IsNullOrEmpty(Decks.Current.Monster))Assert.IsTrue(selectedHero!=null&&selectedHero.IsSelected);
        int next=(initial+1)%DeckLibrary.DeckCount;
        yield return Tap("Brief deck portrait "+(next+1));
        Assert.AreEqual(next,ui.ActiveDeck);
        selectedHero=PanelNamed("deck-monster").GetComponentInChildren<BriefFigureFocus>();
        if(!string.IsNullOrEmpty(Decks.Current.Monster))Assert.IsTrue(selectedHero!=null&&selectedHero.IsSelected);
        yield return Tap("Close brief selection");
        yield return new WaitForSecondsRealtime(.15f);
        shelf=PanelNamed("Brief cabinet");
        Assert.AreEqual(Vector3.one,shelf.localScale);
        Assert.IsNull(shelf.Find("Cabinet controls"));
        Assert.IsTrue(PanelNamed("Cabinet crest").gameObject.activeInHierarchy);
        ui.SelectDeck(initial);
    }

    IEnumerator SaveBriefView(string name)
    {
        yield return new WaitForEndOfFrame();
        var dir=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","brief-selection");
        System.IO.Directory.CreateDirectory(dir);
        var shot=ScreenCapture.CaptureScreenshotAsTexture();
        try{System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir,name+".png"),shot.EncodeToPNG());}
        finally{Object.Destroy(shot);}
    }

    [UnityTest] public IEnumerator OutsideMiniPanelCardPressChoosesAnotherCardInOneTap()
    {
        var heroes=ui.Match.Config.Units.Where(d=>d.IsMonster).ToArray();
        string before=Decks.Serialize();ui.OpenCharacterPicker(-1);yield return null;
        yield return Tap("loadout-"+heroes[0].Id);AssertPreview(heroes[0].Id);
        var rect=(RectTransform)ButtonNamed("loadout-"+heroes[1].Id).transform;
        var e=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center)),
            button=PointerEventData.InputButton.Left};
        var hits=new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(e,hits);
        var handler=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
        Assert.AreSame(ButtonNamed("loadout-"+heroes[1].Id).gameObject,handler);
        ExecuteEvents.Execute(handler,e,ExecuteEvents.pointerClickHandler);
        yield return null;AssertPreview(heroes[1].Id);AssertUnchanged(before);
        Assert.AreEqual(1,ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Count(r=>r.name=="Character actions"));
        AssertStaticGrid(true);AssertUnchanged(before);
    }

    [UnityTest] public IEnumerator DisabledPresentationKeepsLobbyBriefAndEveryPreviewIdleAfterTimeAndTaps()
    {
        Assert.IsFalse(LobbyAnimationDirector.PlaybackEnabled);
        string before=Decks.Serialize();
        RoadmapTestProgress.Step("Static portraits: opening Home");
        ui.OpenHome();yield return new WaitForSecondsRealtime(.3f);
        RoadmapTestProgress.Step("Static portraits: checking Home");
        yield return AssertStaticPortraits(ui.CanvasRoot,false,expectedId:Decks.Current.Monster);
        RoadmapTestProgress.Step("Static portraits: opening Brief");
        ui.OpenDecks();yield return new WaitForSecondsRealtime(.3f);
        yield return AssertStaticPortraits(ui.CanvasRoot,false,true,Decks.Current.Monster+","+string.Join(",",Decks.Current.Whelps));
        foreach(var definition in ui.Match.Config.Units)
        {
            RoadmapTestProgress.Step("Static portraits: "+definition.Id);
            ui.OpenCharacterPicker(definition.IsMonster?-1:0);yield return null;
            yield return Tap("loadout-"+definition.Id);AssertPreview(definition.Id);
            AssertStaticGrid(definition.IsMonster);
            yield return Tap("character-preview-details");
            Assert.IsFalse(PanelNamed("Character details").GetComponentsInChildren<RectTransform>().Any(r=>r.name=="art-"),definition.Id+": empty serialized abilities must not request artwork.");
            yield return AssertStaticPortraits(PanelNamed("Character details"),true,expectedId:definition.Id);
            yield return Tap("character-details-back");
            AssertStaticGrid(definition.IsMonster);AssertUnchanged(before);
        }
        Assert.AreEqual(0,director.ActiveCount);
    }

    [UnityTest] public IEnumerator PublicDetailsStayIdleEvenWhenLobbyGesturesAreEnabled()
    {
        LobbyAnimationDirector.PlaybackEnabled=true;
        string id=UnusedWhelp();string before=Decks.Serialize();
        ui.OpenCharacterPicker(0);yield return null;
        yield return Tap("loadout-"+id);yield return Tap("character-preview-details");
        var stage=PanelNamed("Figure stage");
        Assert.IsEmpty(stage.GetComponentsInChildren<LobbyPersonality>());
        Assert.IsNull(stage.GetComponent<Button>(),"The idle cannot be tapped to trigger a gesture.");
        var idle=stage.GetComponentInChildren<LobbyFrameGraphic>();Assert.IsNotNull(idle);
        var sprite=idle.CurrentSprite;
        director.Advance(120);idle.SampleFrame(.5f);yield return null;
        Assert.IsFalse(idle.HasAuthoredFrames);Assert.IsTrue(idle.IsAtRest);Assert.AreSame(sprite,idle.CurrentSprite);
        AssertUnchanged(before);
        LobbyAnimationDirector.PlaybackEnabled=false;
    }

    [UnityTest] public IEnumerator LibraryWhelpRequiresAnExplicitDestinationAndReturnsToItsLibraryTab()
    {
        string id=UnusedWhelp();string before=Decks.Serialize();
        string[] original=(string[])Decks.Current.Whelps.Clone();
        ui.OpenCollection();yield return null;yield return Tap("WHELPS");AssertStaticGrid(false);
        yield return Tap("loadout-"+id);AssertUnchanged(before);
        yield return Tap("character-preview-use");
        Assert.IsNotNull(PanelNamed("Character destination"));AssertUnchanged(before);
        AssertMobileTargets(PanelNamed("Character destination"));
        Assert.IsEmpty(PanelNamed("Character destination").GetComponentsInChildren<LobbyPersonality>());
        yield return Tap("character-slot-4");AssertPreview(id);AssertUnchanged(before);
        yield return Tap("character-preview-details");
        yield return Tap("character-details-back");AssertPreview(id);AssertUnchanged(before);
        yield return Tap("character-preview-use");
        Assert.AreEqual(id,Decks.Current.Whelps[4]);
        for(int i=0;i<original.Length;i++)if(i!=4)Assert.AreEqual(original[i],Decks.Current.Whelps[i]);
        AssertStaticGrid(false);
    }

    [UnityTest] public IEnumerator LibraryHeroUsesTheHeroPositionAndPreservesTheMonsterTab()
    {
        string id=ui.Match.Config.Units.First(d=>d.IsMonster&&d.Id!=Decks.Current.Monster).Id;
        string before=Decks.Serialize();string[] original=(string[])Decks.Current.Whelps.Clone();
        ui.OpenCollection();yield return null;yield return Tap("MONSTERS");AssertStaticGrid(true);
        yield return Tap("loadout-"+id);AssertUnchanged(before);
        // The first press outside Detail/Use belongs to the dismiss surface.
        var tab=(RectTransform)ButtonNamed("MONSTERS").transform;
        var press=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,
            position=RectTransformUtility.WorldToScreenPoint(null,tab.TransformPoint(tab.rect.center))};
        var hits=new System.Collections.Generic.List<RaycastResult>();EventSystem.current.RaycastAll(press,hits);
        Assert.IsNotEmpty(hits);
        Assert.IsNotNull(hits[0].gameObject.GetComponent<OutsidePanelDismissal>(),hits[0].gameObject.name);
        ExecuteEvents.Execute(hits[0].gameObject,press,ExecuteEvents.pointerDownHandler);
        yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Character actions"));
        yield return Tap("MONSTERS");AssertStaticGrid(true);AssertUnchanged(before);
        yield return Tap("loadout-"+id);yield return Tap("character-preview-use");
        Assert.AreEqual(id,Decks.Current.Monster);CollectionAssert.AreEqual(original,Decks.Current.Whelps);
        AssertStaticGrid(true);
    }

    IEnumerator AssertStaticPortraits(Transform container,bool tapModel,bool brief=false,string expectedId=null)
    {
        RoadmapTestProgress.Step("Static portraits: canvas rebuild "+container.name);
        Canvas.ForceUpdateCanvases();
        var personalities=container.GetComponentsInChildren<LobbyPersonality>();
        if(tapModel||brief)Assert.IsEmpty(personalities,"Detail and Brief must never register lobby gestures.");
        else Assert.IsNotEmpty(personalities,"Exercise the real displayed Home figure.");
        var drawings=container.GetComponentsInChildren<LobbyFrameGraphic>();
        Assert.IsNotEmpty(drawings,"Exercise the real displayed idle artwork: container="+container.name+", page="+ui.MenuPage+", expected="+expectedId);
        var originals=drawings.Select(d=>d.CurrentSprite).ToArray();
        var feet=drawings.Select(d=>d.FootAnchor).ToArray();
        var meshes=drawings.Select(d=>d.canvasRenderer.GetMesh().vertices).ToArray();
        RoadmapTestProgress.Step("Static portraits: meshes captured");
        for(int i=0;i<drawings.Length;i++)
        {
            string id=drawings[i].UnitId;
            Assert.IsNotNull(drawings[i].transform.parent.GetComponentInChildren<LobbyContactShadow>(),id);
            Assert.IsTrue(drawings[i].UsesIllustratedIdle,id);
            Assert.AreSame(PlayableMenuIdle.Illustration(id),originals[i],id);
            var personality=personalities.FirstOrDefault(p=>p.UnitId==id);
            if(personality!=null)
            {
                Assert.IsNotNull(personality.GetComponentInChildren<LobbyContactShadow>(),id);
                Assert.IsFalse(personality.PlayGesture(),id+": a manual call bypassed the pause.");
                personality.Advance(120);
            }
            Assert.IsFalse(drawings[i].HasAuthoredFrames,id+": static presentation must not load a gesture atlas.");
            drawings[i].SampleFrame(.5f);
        }
        if(tapModel)
        {
            var stage=container.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Figure stage");
            var screen=RectTransformUtility.WorldToScreenPoint(null,stage.TransformPoint(stage.rect.center));
            var pointer=new PointerEventData(EventSystem.current){position=screen,button=PointerEventData.InputButton.Left};
            var hits=new System.Collections.Generic.List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
            Assert.IsNotEmpty(hits,"The visible portrait must be tested through the real UI raycast.");
            var handler=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.IsNotNull(handler);
            Assert.IsTrue(handler.transform.IsChildOf(container),"A foreground panel covers this portrait.");
            ExecuteEvents.Execute(handler,pointer,ExecuteEvents.pointerClickHandler);
        }
        director.Advance(120);yield return null;Canvas.ForceUpdateCanvases();
        Assert.AreEqual(0,director.ActiveCount,"Elapsed time or taps restarted a paused character.");
        for(int i=0;i<drawings.Length;i++)
        {
            string id=drawings[i].UnitId;
            Assert.IsFalse(personalities.Any(p=>p.UnitId==id&&p.IsGesturing),id);
            Assert.AreEqual(-1,drawings[i].FrameIndex,id);Assert.IsTrue(drawings[i].IsAtRest,id);
            Assert.AreSame(originals[i],drawings[i].CurrentSprite,id);
            Assert.AreEqual(feet[i],drawings[i].FootAnchor,id);
            CollectionAssert.AreEqual(meshes[i],drawings[i].canvasRenderer.GetMesh().vertices,id+": static geometry moved.");
        }
    }

    [UnityTest] public IEnumerator MenuContextSizeDoublesRealBodyAndShadowWithoutMovingPedestalFeet()
    {
        string heroId=Decks.Current.Monster;
        int pieceSlot=System.Array.FindIndex(Decks.Current.Whelps,id=>!string.IsNullOrEmpty(id));
        Assert.GreaterOrEqual(pieceSlot,0);
        string pieceId=Decks.Current.Whelps[pieceSlot];
        var hero=CharacterUiArtwork.GetCharacter(heroId).Visuals;
        var piece=CharacterUiArtwork.GetCharacter(pieceId).Visuals;
        float heroLobby=hero.LobbySizePercent,heroBrief=hero.BriefSizePercent,pieceBrief=piece.BriefSizePercent;
        float heroGame=hero.InGameSizePercent,pieceGame=piece.InGameSizePercent;
        try
        {
            for(int scenario=0;scenario<3;scenario++)
            {
                bool home=scenario==0;var art=scenario==2?piece:hero;
                hero.LobbySizePercent=hero.BriefSizePercent=piece.BriefSizePercent=100;
                string panel=home?"Choose featured Monster":scenario==1?"deck-monster":"deck-slot-"+pieceSlot;
                if(home)ui.OpenDecks();else ui.OpenHome();yield return new WaitForSecondsRealtime(.3f);
                if(home)ui.OpenHome();else ui.OpenDecks();yield return new WaitForSecondsRealtime(.3f);
                var original=CaptureMenuGeometry(PanelNamed(panel));
                if(home)art.LobbySizePercent=200;else art.BriefSizePercent=200;
                if(home)ui.OpenDecks();else ui.OpenHome();yield return new WaitForSecondsRealtime(.3f);
                if(home)ui.OpenHome();else ui.OpenDecks();yield return new WaitForSecondsRealtime(.3f);
                var doubled=CaptureMenuGeometry(PanelNamed(panel));
                Assert.That(doubled.body.x,Is.EqualTo(original.body.x*2).Within(.02f),panel+": actual rendered width");
                Assert.That(doubled.body.y,Is.EqualTo(original.body.y*2).Within(.02f),panel+": actual rendered height");
                Assert.That(doubled.shadow.x,Is.EqualTo(original.shadow.x*2).Within(.02f),panel+": actual shadow width");
                Assert.That(doubled.shadow.y,Is.EqualTo(original.shadow.y*2).Within(.02f),panel+": actual shadow height");
                Assert.That(Vector3.Distance(doubled.feet,original.feet),Is.LessThan(.02f),panel+": pedestal feet moved");
                Assert.AreSame(original.sprite,doubled.sprite,panel+": sizing changed idle artwork");
                Assert.AreEqual(heroGame,hero.InGameSizePercent);Assert.AreEqual(pieceGame,piece.InGameSizePercent);
                if(!home)Assert.IsEmpty(PanelNamed(panel).GetComponentsInChildren<LobbyPersonality>());
            }
        }
        finally
        {
            hero.LobbySizePercent=heroLobby;hero.BriefSizePercent=heroBrief;piece.BriefSizePercent=pieceBrief;
        }
    }
    [UnityTest] public IEnumerator ShelfUsesItsOwnEditableScaleAndHeroTapLeavesTrophyRouteReachable()
    {
        ui.OpenHome();yield return new WaitForSecondsRealtime(.3f);
        var art=CharacterUiArtwork.GetCharacter(Decks.Current.Monster).Visuals;
        float shelf=art.ShelfSizePercent,brief=art.BriefSizePercent,lobby=art.LobbySizePercent;
        try
        {
            var hero=PanelNamed("Choose featured Monster");
            var pedestal=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Home character pedestal");
            Vector2 pedestalSize=pedestal.rect.size;
            hero.GetComponent<Button>().onClick.Invoke();yield return new WaitForSecondsRealtime(.3f);
            Assert.AreEqual(1,ui.MenuTab);Assert.IsNotNull(PanelNamed("deck-monster"));
            art.ShelfSizePercent=100;art.BriefSizePercent=81;art.LobbySizePercent=100;
            ui.RenderPage();yield return null;
            var before=CaptureMenuGeometry(PanelNamed("deck-monster"));
            art.ShelfSizePercent=150;ui.RenderPage();yield return null;
            var after=CaptureMenuGeometry(PanelNamed("deck-monster"));
            Assert.That(after.body.x,Is.EqualTo(before.body.x*1.5f).Within(.02f));
            Assert.That(after.shadow.x,Is.EqualTo(before.shadow.x*1.5f).Within(.02f));
            Assert.Less(Vector3.Distance(before.feet,after.feet),.02f);Assert.AreSame(before.sprite,after.sprite);
            Assert.AreEqual(.81f,art.GetBriefScale());Assert.AreEqual(1,art.GetLobbyScale());
            ui.OpenHome();yield return new WaitForSecondsRealtime(.3f);
            Assert.AreEqual(pedestalSize,ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Home character pedestal").rect.size);
            PanelNamed("Lobby trophies").GetComponent<Button>().onClick.Invoke();yield return null;
            Assert.IsTrue(Object.FindFirstObjectByType<MonsterPouch.Local.Boards.ProgressionRoadScreen>()!=null||
                ui.CanvasRoot.GetComponentsInChildren<Text>().Any(t=>t.text=="Could not load progression. Please try again."||t.text=="No se pudo cargar el progreso. Vuelve a intentarlo."),"The trophy button reaches the road or its explicit account-availability gate.");
        }
        finally{art.ShelfSizePercent=shelf;art.BriefSizePercent=brief;art.LobbySizePercent=lobby;ui.CloseModal();}
    }
    (Vector2 body,Vector2 shadow,Vector3 feet,Sprite sprite) CaptureMenuGeometry(Transform panel)
    {
        Canvas.ForceUpdateCanvases();
        var body=panel.GetComponentsInChildren<LobbyFrameGraphic>().Single();
        var shadow=panel.GetComponentsInChildren<LobbyContactShadow>().Single();
        var bodyMesh=body.canvasRenderer.GetMesh();var shadowMesh=shadow.canvasRenderer.GetMesh();
        Assert.AreEqual(4,bodyMesh.vertexCount,"Measure the actual complete idle quad.");
        Assert.Greater(shadowMesh.vertexCount,0);
        Assert.IsTrue(body.IsAtRest);Assert.AreEqual(-1,body.FrameIndex);
        Vector3 feet=body.transform.TransformPoint(body.FootAnchor);
        Assert.That(Vector3.Distance(feet,shadow.transform.TransformPoint(shadow.FootAnchor)),Is.LessThan(.02f),"Body and shadow must share their world-space support.");
        return ((Vector2)bodyMesh.bounds.size,(Vector2)shadowMesh.bounds.size,feet,body.CurrentSprite);
    }

    [UnityTest] public IEnumerator FactionsIntersectBothCategoriesWithoutChangingDeckOrSelection()
    {
        ui.OpenCollection();yield return null;string before=Decks.Serialize(),selected=ui.SelectedId;
        foreach(string faction in new[]{""}.Concat(BriefCollectionFilter.FactionIds))
        {
            yield return Tap("Collection faction filter");
            AssertMobileTargets(PanelNamed("Faction choices"));
            yield return Tap("Collection faction "+(faction==""?"all":faction));
            foreach(bool monsters in new[]{true,false})
            {
                yield return Tap(monsters?"MONSTERS":"WHELPS");AssertStaticGrid(monsters);AssertUnchanged(before);
                Assert.AreEqual(selected,ui.SelectedId);AssertMobileTargets(PanelNamed("Collection filters"));
                var availability=(System.Collections.Generic.IEnumerable<string>)typeof(LocalGameUI)
                    .GetProperty(monsters?"AvailableMonsterIdsForDeck":"AvailableWhelpIdsForDeck",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
                foreach(var card in PanelNamed("Collection grid").GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("loadout-")))
                {
                    bool locked=availability!=null&&!availability.Contains(card.name.Substring(8));
                    Assert.AreEqual(locked,card.transform.Find("Locked character shade")!=null,card.name);
                }
            }
        }
    }
    [UnityTest] public IEnumerator FactionAndCategorySurviveDetailsAndReopening()
    {
        ui.OpenCollection();yield return null;string before=Decks.Serialize();
        yield return Tap("WHELPS");yield return Tap("Collection faction filter");yield return Tap("Collection faction naturalis");
        yield return Tap("loadout-rosie");yield return Tap("character-preview-details");yield return Tap("character-details-back");
        AssertPreview("rosie");AssertStaticGrid(false);AssertUnchanged(before);
        ui.CloseModal();ui.OpenCollection();yield return null;
        Assert.AreEqual("Naturalis",ButtonNamed("Collection faction filter").GetComponentInChildren<Text>().text);
        AssertStaticGrid(false);AssertUnchanged(before);
    }
    [UnityTest] public IEnumerator EmptyFactionKeepsTheChosenFilterAndDeck()
    {
        ui.OpenCollection();yield return null;yield return Tap("WHELPS");
        string before=Decks.Serialize(),selected=ui.SelectedId;var original=ui.Match.Config.Units;
        try
        {
            // Limit the fixture catalogue only after opening. Filter callbacks must not
            // normalize/save the deck, reload account data or choose another character.
            ui.Match.Config.Units=original.Where(d=>d.Id=="rosie").ToArray();
            yield return Tap("Collection faction filter");yield return Tap("Collection faction aquarion");
            Assert.IsNotNull(PanelNamed("Collection empty state"));
            Assert.AreEqual("Aquarion",ButtonNamed("Collection faction filter").GetComponentInChildren<Text>().text);
            Assert.AreEqual(0,PanelNamed("Collection viewport").GetComponent<CollectionGridWindow>().ItemCount);
            Assert.AreEqual(selected,ui.SelectedId);AssertUnchanged(before);
        }
        finally {ui.Match.Config.Units=original;}
    }

    string UnusedWhelp()=>ui.Match.Config.Units.First(d=>!d.IsMonster&&!Decks.Current.Whelps.Contains(d.Id)).Id;
    RectTransform PanelNamed(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name==name);
    Button ButtonNamed(string name)=>ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name==name);
    void AssertUnchanged(string before)
    {
        Assert.AreEqual(before,Decks.Serialize(),"Browsing or previewing must not assign a character.");
        for(int i=0;i<keys.Length;i++)
        {
            Assert.AreEqual(existed[i],PlayerPrefs.HasKey(keys[i]),keys[i]);
            Assert.AreEqual(saved[i],PlayerPrefs.GetString(keys[i]),keys[i]);
        }
    }
    void AssertPreview(string id)
    {
        var actions=PanelNamed("Character actions");
        var card=(RectTransform)ButtonNamed("loadout-"+id).transform;
        Assert.AreSame(card.parent,actions.parent,"Actions must stay inside the character grid.");
        Assert.AreEqual(card.anchoredPosition.x,actions.anchoredPosition.x);
        Assert.Less(actions.anchoredPosition.y,card.anchoredPosition.y-110);
        var details=(RectTransform)ButtonNamed("character-preview-details").transform;
        var use=(RectTransform)ButtonNamed("character-preview-use").transform;
        Assert.Greater(details.anchoredPosition.y,use.anchoredPosition.y,"Detalle goes above Usar.");
        Assert.IsEmpty(actions.GetComponentsInChildren<LobbyPersonality>());
    }

    void AssertStaticGrid(bool monsters)
    {
        var grid=PanelNamed("Collection grid");Assert.IsEmpty(grid.GetComponentsInChildren<LobbyPersonality>());
        Assert.IsTrue(grid.GetComponentsInChildren<LobbyFrameGraphic>().All(d=>d.IsAtRest&&d.FrameIndex==-1),
            "Collection thumbnails must remain in their original idle.");
        var ids=grid.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("loadout-")).Select(b=>b.name.Substring(8)).ToArray();
        var window=grid.parent.GetComponent<CollectionGridWindow>();Assert.IsNotNull(window);
        string faction=(string)typeof(LocalGameUI).GetField("collectionFaction",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
        var all=(window.HasCustomLayout?FactionCollectionLayout.Build(ui.Match.Config.Units,ui.CollectionShowsAll?(bool?)null:monsters,faction).Units:BriefCollectionFilter.Select(ui.Match.Config.Units,monsters,faction)).Select(d=>d.Id).ToArray();
        CollectionAssert.AreEqual(all,window.ItemIds,"The filtered model includes every matching character, even offscreen.");
        var scroll=grid.parent.GetComponent<ScrollRect>();
        int columns=Mathf.Max(1,Mathf.FloorToInt((scroll.viewport.rect.width+12)/124));
        float offset=scroll.content.anchoredPosition.y;
        var visible=(window.HasCustomLayout?Enumerable.Range(0,all.Length).Where(i=>window.ItemBounds(i).yMax>offset&&window.ItemBounds(i).yMin<offset+scroll.viewport.rect.height):BriefCollectionFilter.VisibleIndices(all.Length,columns,offset,scroll.viewport.rect.height)).Select(i=>all[i]);
        CollectionAssert.AreEquivalent(visible,ids,"Only viewport rows may instantiate full-body cards.");
        Assert.LessOrEqual(window.PooledCellCount,Mathf.Min(all.Length,columns*(Mathf.CeilToInt(scroll.viewport.rect.height/136)+1)));
        foreach(var picture in grid.GetComponentsInChildren<Image>().Where(i=>i.name=="Illustrated roster figure"))
        {
            string id=picture.transform.parent.name.Substring(8);
            Assert.AreSame(PlayableMenuIdle.Illustration(id),picture.sprite,id+": a recycled card must show the current character illustration");
            Assert.Greater(picture.color.a,0,id+": the portrait is transparent");
        }
        var bodies=grid.GetComponentsInChildren<LobbyFrameGraphic>();
        var illustrated=grid.GetComponentsInChildren<Image>().Where(i=>i.name=="Illustrated roster figure").Select(i=>i.transform.parent.name.Substring(8));
        CollectionAssert.AreEquivalent(ids,bodies.Select(d=>d.UnitId).Concat(illustrated),"Every selection card must contain its full body.");
        foreach(var body in bodies) {
            Assert.IsNotNull(body.CurrentSprite,body.UnitId);
            if(body.UsesCharacterIdle)Assert.AreSame(CharacterUiArtwork.GetCharacter(body.UnitId).Visuals.Idle(MonsterPouch.Gameplay.Presentation.UnitFacing.South),body.CurrentSprite);
            else Assert.AreEqual("gogos-minis-idle-"+body.UnitId,body.CurrentSprite.name);
            Assert.AreNotSame(CharacterUiArtwork.Icon(body.UnitId),body.CurrentSprite,"Profile icon leaked into selection.");
            Assert.IsFalse(body.HasAuthoredFrames,"Selection must never load gesture/combat frames.");
        }
        Assert.IsEmpty(grid.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("info-")));
    }
    void AssertMobileTargets(RectTransform panel)
    {
        Canvas.ForceUpdateCanvases();var corners=new Vector3[4];var safe=ui.CanvasRoot.rect;
        foreach(var button in panel.GetComponentsInChildren<Button>().Where(b=>b.interactable))
        {
            var rect=(RectTransform)button.transform;
            // The logical portrait is 540 wide; 68-unit controls remain at least
            // 44 pixels when the safe portrait is displayed on a 360-wide phone.
            Assert.GreaterOrEqual(rect.rect.width*(360f/540f),44,button.name+" has a narrow mobile target.");
            Assert.GreaterOrEqual(rect.rect.height*(360f/540f),44,button.name+" has a short mobile target.");
            rect.GetWorldCorners(corners);
            foreach(var corner in corners)
            {
                Vector3 local=ui.CanvasRoot.InverseTransformPoint(corner);
                Assert.That(local.x,Is.InRange(safe.xMin-.1f,safe.xMax+.1f),button.name);
                Assert.That(local.y,Is.InRange(safe.yMin-.1f,safe.yMax+.1f),button.name);
            }
        }
    }
    IEnumerator ScrollButtonIntoView(Button button)
    {
        var scroll=button.GetComponentInParent<ScrollRect>();
        if(scroll==null)yield break;
        var rect=(RectTransform)button.transform;
        // Drive the shipped ScrollRect through its real EventSystem handler.
        // Do not teleport the content or click a card behind the viewport mask.
        for(int attempt=0;attempt<32;attempt++)
        {
            Canvas.ForceUpdateCanvases();
            Bounds bounds=RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport,rect);
            Rect visible=scroll.viewport.rect;
            // Viewport edges are visible. Requiring extra padding at the top
            // asks an already visible first-row card to scroll beyond its limit.
            const float epsilon=.01f;
            if(bounds.min.y>=visible.yMin-epsilon&&bounds.max.y<=visible.yMax+epsilon)yield break;
            float direction=bounds.min.y<visible.yMin?-1:1;
            Vector2 screen=RectTransformUtility.WorldToScreenPoint(null,scroll.viewport.TransformPoint(visible.center));
            var pointer=new PointerEventData(EventSystem.current){position=screen,scrollDelta=new Vector2(0,direction*6)};
            var hits=new System.Collections.Generic.List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
            Assert.IsNotEmpty(hits,button.name+": the real scroll viewport is not reachable.");
            var handler=ExecuteEvents.GetEventHandler<IScrollHandler>(hits[0].gameObject);
            Assert.AreSame(scroll.gameObject,handler,button.name+": another control blocks scrolling.");
            Vector2 before=scroll.content.anchoredPosition;
            ExecuteEvents.Execute(handler,pointer,ExecuteEvents.scrollHandler);
            yield return null;Canvas.ForceUpdateCanvases();
            Assert.AreNotEqual(before,scroll.content.anchoredPosition,button.name+": wheel input did not reveal the clipped card.");
        }
        Assert.Fail(button.name+": failed to bring the complete touch target inside its viewport after scrolling.");
    }

    IEnumerator RevealVirtualCard(string id)
    {
        var viewport=PanelNamed("Collection viewport");var scroll=viewport.GetComponent<ScrollRect>();
        var window=viewport.GetComponent<CollectionGridWindow>();
        int index=System.Array.IndexOf(window.ItemIds.ToArray(),id);Assert.GreaterOrEqual(index,0,id+": absent from the selected filters.");
        for(int attempt=0;attempt<64;attempt++)
        {
            if(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name=="loadout-"+id))yield break;
            float direction=window.ItemBounds(index).y<scroll.content.anchoredPosition.y?1:-1;
            var pointer=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,viewport.TransformPoint(viewport.rect.center)),scrollDelta=new Vector2(0,direction*6)};
            var hits=new System.Collections.Generic.List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
            Assert.IsNotEmpty(hits);var handler=ExecuteEvents.GetEventHandler<IScrollHandler>(hits[0].gameObject);
            Assert.AreSame(scroll.gameObject,handler,"Use the actual scroll surface to materialize distant cards.");
            ExecuteEvents.Execute(handler,pointer,ExecuteEvents.scrollHandler);yield return null;Canvas.ForceUpdateCanvases();
        }
        Assert.Fail("Virtualized card never became visible: "+id);
    }

    [UnityTest] public IEnumerator FixedSlotPickerKeepsLibraryCategoryAndFactionAndReturnsToTheSameSlotFromDetails()
    {
        ui.OpenCollection();yield return null;
        yield return Tap("WHELPS");yield return Tap("Collection faction filter");yield return Tap("Collection faction aquarion");
        string before=Decks.Serialize(),selection=ui.SelectedId;
        ui.OpenCharacterPicker(-1);yield return null;
        var window=PanelNamed("Collection viewport").GetComponent<CollectionGridWindow>();
        Assert.IsTrue(window.HasCustomLayout);Assert.IsTrue(window.ItemIds.All(id=>ui.Match.Config.Get(id).IsMonster&&BriefCollectionFilter.FactionOf(id)=="aquarion"));
        string hero=window.ItemIds.First();yield return Tap("loadout-"+hero);AssertPreview(hero);
        yield return Tap("character-preview-details");yield return Tap("character-details-back");AssertPreview(hero);
        Assert.AreEqual(-1,(int)typeof(LocalGameUI).GetField("collectionPickerSlot",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui));
        AssertUnchanged(before);Assert.AreEqual(selection,ui.SelectedId);
        ui.CloseModal();ui.OpenCollection();yield return null;
        Assert.IsFalse(ui.CollectionShowsAll);AssertStaticGrid(false);
        Assert.IsFalse((bool)typeof(LocalGameUI).GetField("collectionMonsters",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui),"Opening the fixed hero slot must not change the library's Whelps filter");
        Assert.AreEqual("aquarion",(string)typeof(LocalGameUI).GetField("collectionFaction",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui));
        const int slot=5;ui.OpenCharacterPicker(slot);yield return null;
        yield return Tap("Collection faction filter");yield return Tap("Collection faction all");
        window=PanelNamed("Collection viewport").GetComponent<CollectionGridWindow>();
        Assert.IsTrue(window.ItemIds.All(id=>!ui.Match.Config.Get(id).IsMonster));
        CollectionAssert.AreEqual(BriefCollectionFilter.FactionIds,window.ItemIds.Select(BriefCollectionFilter.FactionOf).Distinct());
        string piece=window.ItemIds.Last(id=>!Decks.Current.Whelps.Contains(id));
        yield return Tap("loadout-"+piece);AssertPreview(piece);
        // The actual EventSystem tap below also checks the popover after scrolling
        // has rebound pooled cards; invoking onClick directly would miss overlap.
        yield return Tap("character-preview-details");yield return Tap("character-details-back");AssertPreview(piece);
        Assert.AreEqual(slot,(int)typeof(LocalGameUI).GetField("collectionPickerSlot",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui));
        AssertUnchanged(before);string[] original=(string[])Decks.Current.Whelps.Clone();string oldHero=Decks.Current.Monster;
        yield return Tap("character-preview-use");Assert.AreEqual(piece,Decks.Current.Whelps[slot]);Assert.AreEqual(oldHero,Decks.Current.Monster);
        for(int i=0;i<original.Length;i++)if(i!=slot)Assert.AreEqual(original[i],Decks.Current.Whelps[i]);
    }

    IEnumerator Tap(string name)
    {
        yield return new WaitForSecondsRealtime(.28f);Canvas.ForceUpdateCanvases();
        if(name.StartsWith("loadout-"))yield return RevealVirtualCard(name.Substring(8));
        var button=ButtonNamed(name);
        Assert.IsTrue(button.interactable,name);
        yield return ScrollButtonIntoView(button);
        var rect=(RectTransform)button.transform;
        Vector2 screen=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
        var pointer=new PointerEventData(EventSystem.current){position=screen,button=PointerEventData.InputButton.Left};
        var hits=new System.Collections.Generic.List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
        Assert.IsNotEmpty(hits,name+" is not reachable through the real EventSystem.");
        GameObject handler=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
        Assert.AreSame(button.gameObject,handler,name+" is covered by another control.");
        ExecuteEvents.Execute(handler,pointer,ExecuteEvents.pointerClickHandler);
        yield return new WaitForSecondsRealtime(.3f);
    }
}
