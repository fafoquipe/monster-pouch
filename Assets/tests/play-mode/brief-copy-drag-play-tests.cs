using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class BriefCopyDragPlayTests
{
    static readonly PropertyInfo[] Overrides=new[]{"GuestProfileDirectoryOverride","ProgressionDirectoryOverride","DeckDirectoryOverride"}
        .Select(n=>typeof(LocalGameUI).GetProperty(n,BindingFlags.Static|BindingFlags.NonPublic)).ToArray();
    readonly string[] keys={"monster-pouch.progress.v1","monster-pouch.decks.v1","monster-pouch.monster","monster-pouch.whelps","monster-pouch.language"};
    string directory;string[] oldDirectories,saved;bool[] existed;bool spanish;float timeScale;int frameRate;
    LocalGameUI ui;InteractionCaptureGameView view;

    [UnitySetUp] public IEnumerator Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"MonsterPouchBriefCopyDragTests",Guid.NewGuid().ToString("N"));
        oldDirectories=Overrides.Select(p=>(string)p.GetValue(null)).ToArray();
        for(int i=0;i<Overrides.Length;i++)Overrides[i].SetValue(null,Path.Combine(directory,"store-"+i));
        new LocalGuestProfileStore(Path.Combine(directory,"store-0")).OpenOrCreate(true);
        saved=keys.Select(PlayerPrefs.GetString).ToArray();existed=keys.Select(PlayerPrefs.HasKey).ToArray();spanish=GameText.Spanish;
        timeScale=Time.timeScale;frameRate=Application.targetFrameRate;Time.timeScale=1;
        view=new InteractionCaptureGameView();yield return view.Open();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;ui.CloseModal();
        Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"atori"},741));ui.Match.Player.AddCombatCoins(100);
        Assert.IsTrue(ui.Match.Place("bugaloo",ui.Match.Board.GetCell(4,7)));ui.RenderPage();
        yield return Ready();
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        try
        {
            if(ui!=null){ui.CloseModal();ui.Match.Pause(false);ui.Match.Menu();ui.enabled=false;}
            Time.timeScale=timeScale;Application.targetFrameRate=frameRate;
            for(int i=0;i<Overrides.Length;i++)Overrides[i].SetValue(null,oldDirectories[i]);
            GameText.SetLanguage(spanish);
            for(int i=0;i<keys.Length;i++){if(existed[i])PlayerPrefs.SetString(keys[i],saved[i]);else PlayerPrefs.DeleteKey(keys[i]);}
            PlayerPrefs.Save();
        }
        finally {view?.RestoreSelection();}
        yield return null;if(view!=null)yield return view.WaitForRestoration();
        string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchBriefCopyDragTests"))+Path.DirectorySeparatorChar;
        string target=Path.GetFullPath(directory);Assert.IsTrue(target.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(target))Directory.Delete(target,true);
    }
    IEnumerator Ready()
    {
        float until=Time.realtimeSinceStartup+LoadingArtworkScreen.MinimumDisplaySeconds+LoadingArtworkScreen.FadeSeconds+3;
        while((!ui.BriefReady||ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsTrue(ui.BriefReady);Assert.IsFalse(ui.MapTransitionActive);Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        yield return null;yield return null;Canvas.ForceUpdateCanvases();
    }
    RectTransform Named(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name==name);
    static Vector2 Center(RectTransform rect)=>RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
    Vector2 CellPoint(int x,int y)=>ui.GameCamera.WorldToScreenPoint(ui.Match.Mapper.GetWorldPosition(ui.Match.Board.GetCell(x,y)));
    void Drag(int slot,Vector2 destination)
    {
        var card=Named("offer-"+slot);var gesture=card.GetComponent<BriefOfferGesture>();Assert.IsNotNull(gesture);
        Assert.AreEqual(ui.Match.Player.Offers[slot].UnitId,gesture.UnitId);
        int coins=ui.Match.Player.Coins;var offer=ui.Match.Player.Offers[slot];
        var pointer=new PointerEventData(EventSystem.current){pointerId=41,button=PointerEventData.InputButton.Left,position=Center(card)};
        gesture.OnPointerDown(pointer);pointer.position+=new Vector2(50,0);gesture.OnDrag(pointer);
        pointer.position=destination;gesture.OnDrag(pointer);
        Assert.AreEqual(coins,ui.Match.Player.Coins,"Hovering the copy does not buy it.");Assert.AreSame(offer,ui.Match.Player.Offers[slot]);
        gesture.OnPointerUp(pointer);
    }
    static string State(PouchState pouch)=>string.Join("|",pouch.Coins,pouch.OfferVersion,pouch.PoolCount,
        string.Join(";",pouch.Offers.Select(o=>o==null?"null":o.UnitId+":"+o.Token)),
        string.Join(";",pouch.Owned.Values.Select(u=>u.Definition.Id+":"+u.Copies+":"+u.Paid+":"+u.Location+":"+u.Deployment+":"+u.BriefSlot+":"+u.NextTrick+":"+string.Join(",",u.Tricks))));

    [UnityTest] public IEnumerator AtoriGuideDistinguishesPlacementFromAnUpgrade()
        => VerifyPlacementLight("atori");

    [UnityTest] public IEnumerator DagataGuideDistinguishesPlacementFromAnUpgrade()
        => VerifyPlacementLight("dagata");

    static Vector2 RibbonEdge(Image ribbon,bool tip)
    {
        var rect=ribbon.rectTransform.rect;
        var point=new Vector2(tip?rect.xMax:rect.xMin,rect.center.y);
        return RectTransformUtility.WorldToScreenPoint(null,ribbon.rectTransform.TransformPoint(point));
    }

    static float PlacementLightOn(Renderer renderer)
    {
        var block=new MaterialPropertyBlock();renderer.GetPropertyBlock(block);
        return block.GetFloat("_PlacementLight");
    }

    IEnumerator VerifyPlacementLight(string id)
    {
        if(ui.Match.Player.Offers[0]?.UnitId!=id)
        {
            ui.Match.Menu();
            Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{id},741));
            ui.Match.Player.AddCombatCoins(100);
            Assert.IsTrue(ui.Match.Place("bugaloo",ui.Match.Board.GetCell(4,7)));
            ui.RenderPage();
            yield return Ready();
        }
        var offer=ui.Match.Player.Offers[0];
        var cell=ui.Match.Board.GetCell(1,7);
        var finger=CellPoint(cell.X,cell.Y);
        ui.PreviewOffer(0,offer.Token,finger);
        var held=Named("Dragged Whelp");
        var front=held.GetComponentsInChildren<Image>().Single(i=>i.sprite!=null);
        var ghost=GameObject.Find("Placement hologram").GetComponent<SpriteRenderer>();
        var tile=GameObject.Find("Placement cell light").GetComponent<SpriteRenderer>();
        var catalog=(UnitArtCatalog)typeof(LocalGameUI).GetField("art",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(ui);
        Assert.AreSame(PlayableMenuIdle.Illustration(id),front.sprite);
        Assert.AreSame(catalog.Get(id).Idle(UnitFacing.North),ghost.sprite);
        Assert.Greater(front.color.a,ghost.color.a);
        Assert.IsTrue(tile.enabled&&ghost.enabled);
        Canvas.ForceUpdateCanvases();
        var guide=Named("Placement guide").Find("Gold mist").GetComponent<Image>();
        if(!UnitVisibleGeometry.TryBounds(id,ghost.sprite,UnitFacing.North,out var silhouette))silhouette=ghost.sprite.bounds;
        var hologramCenter=silhouette.center;
        if(ghost.flipX)hologramCenter.x=-hologramCenter.x;
        Assert.Less(Vector2.Distance(RibbonEdge(guide,true),ui.GameCamera.WorldToScreenPoint(ghost.transform.TransformPoint(hologramCenter))),2);
        Assert.AreEqual(ui.Match.Mapper.GetWorldPosition(cell),tile.transform.position);
        var corners=new Vector3[4];held.GetWorldCorners(corners);
        Assert.Greater(RectTransformUtility.WorldToScreenPoint(null,corners[0]).y,finger.y);
        float bottom=RectTransformUtility.WorldToScreenPoint(null,corners[0]).y;
        float top=RectTransformUtility.WorldToScreenPoint(null,corners[1]).y;
        Assert.That(Mathf.InverseLerp(bottom,top,RibbonEdge(guide,false).y),Is.InRange(.25f,.75f));
        Assert.Greater(held.rect.width,74);
        Assert.IsFalse(ui.Match.Player.Owned.ContainsKey(id));
        ui.PreviewOffer(0,offer.Token,CellPoint(4,7));
        Assert.IsFalse(tile.enabled||ghost.enabled);
        ui.EndDragPreview();
        Assert.IsNull(GameObject.Find("Placement guide"));
        ui.DropOffer(0,offer.Token,finger);
        yield return Ready();
        var unit=ui.Match.Player.Owned[id];
        var duplicate=ui.Match.Player.Offers[1];
        var otherCell=CellPoint(4,7);
        int copies=unit.Copies,coins=ui.Match.Player.Coins;
        Assert.IsTrue(ui.Match.ChooseTrick(id,2));
        yield return Ready();
        ui.PreviewOffer(1,duplicate.Token,otherCell);
        tile=GameObject.Find("Placement cell light").GetComponent<SpriteRenderer>();
        ghost=GameObject.Find("Placement hologram").GetComponent<SpriteRenderer>();
        Assert.IsTrue(tile.enabled);
        Assert.IsFalse(ghost.enabled);
        var ribbon=Named("Placement guide").Find("Gold mist").GetComponent<Image>();
        var receiver=ui.Match.Actors[unit].GetComponent<UnitPresentation>();
        var otherPiece=ui.Match.Actors[ui.Match.Player.Monster].GetComponent<UnitPresentation>();
        Assert.AreEqual(1,PlacementLightOn(receiver.Renderer));
        Assert.AreEqual(0,PlacementLightOn(otherPiece.Renderer));
        Assert.AreEqual(0,PlacementLightOn(receiver.ContactShadowRenderer));
        Assert.IsTrue(receiver.TryGetPresentationAnchors(out var anchors));
        var torso=(anchors.FootPivotWorldPosition+anchors.HeadWorldPosition)*.5f;
        Assert.Less(Vector2.Distance(RibbonEdge(ribbon,true),ui.GameCamera.WorldToScreenPoint(torso)),2);
        Assert.IsTrue(ribbon.isActiveAndEnabled);
        Assert.Greater(ribbon.rectTransform.rect.width,60);
        Assert.Greater(ribbon.color.a,.7f);
        Assert.AreEqual("Tapered placement guide",ribbon.sprite.texture.name);
        var towardTip=RectTransformUtility.WorldToScreenPoint(null,ribbon.rectTransform.TransformPoint(Vector3.right))-
            RectTransformUtility.WorldToScreenPoint(null,ribbon.rectTransform.position);
        Assert.Greater(Vector2.Dot(towardTip.normalized,(finger-otherCell).normalized),.9f);
        if(id=="dagata")
        {
            yield return null;yield return null;
            var directory=Path.GetFullPath(Path.Combine(Application.dataPath,"..","Logs","local-validation"));
            Directory.CreateDirectory(directory);
            ScreenCapture.CaptureScreenshot(Path.Combine(directory,"mejora-receptor-iluminado.png"));
            yield return null;yield return null;
        }
        Assert.AreEqual(ui.Match.Mapper.GetWorldPosition(cell),tile.transform.position);
        Assert.AreEqual(coins,ui.Match.Player.Coins);
        Assert.AreEqual(copies,unit.Copies);
        ui.PreviewOffer(1,duplicate.Token,new Vector2(-100,-100));
        Assert.AreEqual(0,PlacementLightOn(receiver.Renderer));
        ui.PreviewOffer(1,duplicate.Token,otherCell);
        Assert.AreEqual(1,PlacementLightOn(receiver.Renderer));
        ui.EndDragPreview();
        Assert.AreEqual(0,PlacementLightOn(receiver.Renderer));
        Assert.IsNull(GameObject.Find("Field upgrade light"));
        ui.DropOffer(1,duplicate.Token,otherCell);
        yield return null;
        Assert.AreEqual(copies+1,unit.Copies);
        Assert.AreEqual(cell.Coordinates,unit.Deployment);
        Assert.IsNotNull(GameObject.Find("Field upgrade light"));
        var icon=Named("Applied trick icon").GetComponent<Image>();
        float until=Time.realtimeSinceStartup+2;
        while(!icon.enabled && Time.realtimeSinceStartup<until)yield return null;
        var purchased=unit.Definition.Tricks[2];
        Assert.IsTrue(icon.enabled);
        Assert.AreEqual(1,PlacementLightOn(receiver.Renderer));
        var mist=Named("Field upgrade light").Find("Gold mist").GetComponent<Image>();
        Assert.Greater(mist.rectTransform.rect.width,30);
        Assert.IsNotNull(mist.sprite);
        Assert.AreSame(AbilityArtwork.Get(purchased.EffectId??purchased.Id),icon.sprite);
        yield return new WaitForSecondsRealtime(.75f);
        yield return null;
        Assert.IsNull(GameObject.Find("Field upgrade light"));
        Assert.AreEqual(0,PlacementLightOn(receiver.Renderer));
    }

    [UnityTest] public IEnumerator DraggingCopyOntoAnotherCharacterBuysItsSelectedUpgradeWithoutMovingEitherUnit()
    {
        Drag(0,CellPoint(1,7));yield return Ready();
        var own=ui.Match.Player.Owned["atori"];var actor=ui.Match.Actors[own];var ownCell=actor.CurrentCell;
        Assert.IsTrue(ui.Match.ChooseTrick("atori",2));yield return Ready();
        var occupant=ui.Match.Player.Monster;var otherActor=ui.Match.Actors[occupant];var otherCell=otherActor.CurrentCell;
        var otherTricks=occupant.Tricks.ToArray();int otherCopies=occupant.Copies,otherPaid=occupant.Paid;
        int balance=ui.Match.Player.Coins,price=ui.Match.Player.GetOfferCost(1),paid=own.Paid,actorCount=ui.Match.Actors.Count;
        var copy=ui.Match.Player.Offers[1];int rejected=0;ui.Match.ActionRejected+=_=>rejected++;
        Drag(1,CellPoint(otherCell.X,otherCell.Y));yield return Ready();
        Assert.AreEqual(0,rejected,"An occupied drop cell must not reject an already-owned copy.");
        Assert.AreEqual(2,own.Copies);CollectionAssert.AreEqual(new[]{false,false,true},own.Tricks);Assert.AreEqual(-1,own.NextTrick);
        Assert.AreEqual(balance-price,ui.Match.Player.Coins);Assert.AreEqual(paid+price,own.Paid);Assert.IsNull(ui.Match.Player.Offers[1]);
        Assert.AreSame(actor,ui.Match.Actors[own]);Assert.AreSame(ownCell,actor.CurrentCell);Assert.AreSame(actor,ownCell.OccupiedBy);Assert.AreEqual(ownCell.Coordinates,own.Deployment);
        Assert.AreSame(otherActor,ui.Match.Actors[occupant]);Assert.AreSame(otherCell,otherActor.CurrentCell);Assert.AreSame(otherActor,otherCell.OccupiedBy);
        CollectionAssert.AreEqual(otherTricks,occupant.Tricks);Assert.AreEqual(otherCopies,occupant.Copies);Assert.AreEqual(otherPaid,occupant.Paid);
        Assert.AreEqual(actorCount,ui.Match.Actors.Count);Assert.IsFalse(ui.IsPlacementExchanging);Assert.AreEqual("atori",ui.SelectedId);
        string after=State(ui.Match.Player);ui.DropOffer(1,copy.Token,CellPoint(otherCell.X,otherCell.Y));Assert.AreEqual(after,State(ui.Match.Player),"A stale drag cannot charge or consume a second time.");
    }

    [UnityTest] public IEnumerator NewUnitsStillNeedFreeCellsAndOutsideBriefAndBankDropsKeepTheirExistingRules()
    {
        var initial=ui.Match.Player.Offers[0];string before=State(ui.Match.Player);
        Drag(0,CellPoint(4,7));Assert.AreEqual(before,State(ui.Match.Player));Assert.IsFalse(ui.Match.Player.Owned.ContainsKey("atori"));
        yield return Ready();Drag(0,CellPoint(1,7));yield return Ready();
        var own=ui.Match.Player.Owned["atori"];var actor=ui.Match.Actors[own];var ownCell=actor.CurrentCell;
        Assert.IsTrue(ui.Match.ChooseTrick("atori",2));yield return Ready();before=State(ui.Match.Player);
        Drag(1,new Vector2(-100,-100));Assert.AreEqual(before,State(ui.Match.Player));yield return Ready();
        Drag(1,Center(Named("Brief drop")));Assert.AreEqual(before,State(ui.Match.Player));yield return Ready();
        int balance=ui.Match.Player.Coins,paid=own.Paid;
        var suppressed=ui.Match.Player.Offers[2];Assert.IsNotNull(suppressed);
        // A duplicate dropped into the bank reserves a separate base copy without buying a Trick.
        Drag(1,Center(Named("Bench drop")));yield return Ready();
        var reserve=ui.Match.Player.FindOwned("atori",true);
        Assert.IsNotNull(reserve);Assert.AreNotSame(own,reserve);
        Assert.AreEqual(balance,ui.Match.Player.Coins);Assert.AreEqual(1,own.Copies);Assert.IsFalse(own.Tricks.Any(active=>active));
        Assert.AreEqual(1,reserve.Copies);Assert.AreEqual(0,reserve.Paid);
        Assert.AreEqual(UnitLocation.Field,own.Location);Assert.AreSame(ownCell,actor.CurrentCell);Assert.AreSame(actor,ownCell.OccupiedBy);
        Assert.IsTrue(ui.Match.Player.Offers.All(o=>o==null||o.UnitId!="atori"));
        Assert.IsTrue(ui.Match.Store("atori",true));yield return Ready();
        Assert.AreEqual(balance+paid,ui.Match.Player.Coins,"Merging into the bank returns the field investment.");
        Assert.AreSame(reserve,ui.Match.Player.Owned["atori"]);Assert.AreEqual(UnitLocation.Bench,reserve.Location);
        Assert.IsFalse(ui.Match.Player.Owns(own));Assert.AreEqual(2,reserve.Copies);
        CollectionAssert.AreEqual(new[]{true,false,false},reserve.Tricks,"Bank fusion uses the next numerical Trick, not the selected offer Trick.");
        Assert.AreEqual(Mathf.Max(0,reserve.Definition.BaseCost)+Mathf.Max(0,reserve.Definition.Tricks[0].Cost),reserve.BankRedeployCost);
        Assert.IsFalse(ui.Match.Actors.ContainsKey(own));Assert.IsNull(ownCell.OccupiedBy);
        Assert.IsTrue(ui.Match.Player.Offers.All(o=>o==null||o.UnitId!="atori"));before=State(ui.Match.Player);
        ui.DropOffer(2,suppressed.Token,CellPoint(4,7));Assert.AreEqual(before,State(ui.Match.Player));
    }
    sealed class CosmeticAccount : ICharacterSkinOwnership,ICharacterSkinPreferences
    {
        public string ProfileId=>"brief-costume-test";
        public bool OwnsCharacter(string id)=>CharacterSkinSelection.KnownCharacter(id);
        public bool OwnsEntitlement(string id)=>CharacterSkinCatalog.All.Any(s=>s.Entitlement==id);
        readonly System.Collections.Generic.Dictionary<string,string> data=new System.Collections.Generic.Dictionary<string,string>();
        public void Write(string key,string value)=>data[key]=value;
        public string Read(string key)=>data.TryGetValue(key,out var value)?value:"";
    }
    [UnityTest] public IEnumerator AllCostumesRetainTheirPreviewAndLandingPoseDuringPlacement()
    {
        var account=new CosmeticAccount();
        CharacterSkinRuntime.Bind(account,account);
        const BindingFlags hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        try
        {
            var held=typeof(LocalGameUI).GetField("dragGhost",hidden);
            var landing=typeof(LocalGameUI).GetField("landingFigure",hidden);
            var target=ui.Match.Board.GetCell(2,8);
            foreach(var skin in CharacterSkinCatalog.All)
            {
                Assert.True(CharacterSkinRuntime.Select(skin.CharacterId,skin.Id),skin.Id);
                var offer=new OwnedUnit(ui.Match.Config.Get(skin.CharacterId));
                var pointer=CellPoint(2,8);
                ui.DragPreview(offer,pointer);
                var ghost=(RectTransform)held.GetValue(ui);
                Assert.NotNull(ghost,skin.Id);
                Assert.True(ghost.GetComponentsInChildren<Image>().Any(i=>i.sprite==CharacterSkinArtwork.Preview(skin)),skin.Id);
                var figure=(SpriteRenderer)landing.GetValue(ui);
                Assert.IsNotNull(figure);
                // Make the fixture independent of legal purchase level/price and bank contents.
                typeof(LocalGameUI).GetField("rangeDragCell",hidden).SetValue(ui,target);
                typeof(LocalGameUI).GetField("rangeDragUnit",hidden).SetValue(ui,offer);
                typeof(LocalGameUI).GetMethod("PosePlacementDrag",hidden).Invoke(ui,new object[]{offer,pointer,true});
                Assert.IsTrue(figure.enabled,skin.Id);
                Assert.AreSame(CharacterSkinArtwork.Pose(skin,UnitFacing.North,"idle"),figure.sprite,skin.Id);
                var saved=figure.sprite;
                typeof(LocalGameUI).GetMethod("PosePlacementDrag",hidden).Invoke(ui,new object[]{offer,pointer+Vector2.one,true});
                Assert.AreSame(saved,figure.sprite);
                ui.EndDragPreview();
                Assert.IsNull(held.GetValue(ui));
            }
        }
        finally { ui.EndDragPreview(); CharacterSkinRuntime.Clear(); }
        yield return null;
    }
}
