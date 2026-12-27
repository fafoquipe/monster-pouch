using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class ProgressionRoadPlayTests
{
    ProgressionRoadScreen screen;
    object gameView;PropertyInfo selectedSize;MethodInfo resize;int originalSize;Vector2Int originalPixels;
    [UnitySetUp] public IEnumerator Setup()
    {
#if UNITY_EDITOR
        var assemblies=AppDomain.CurrentDomain.GetAssemblies();
        var viewType=assemblies.Select(a=>a.GetType("UnityEditor.GameView")).First(t=>t!=null);
        var windowType=assemblies.Select(a=>a.GetType("UnityEditor.EditorWindow")).First(t=>t!=null);
        var previewType=assemblies.Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        gameView=windowType.GetMethod("GetWindow",new[]{typeof(Type)}).Invoke(null,new object[]{viewType});
        selectedSize=viewType.GetProperty("selectedSizeIndex",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
        originalSize=(int)selectedSize.GetValue(gameView);originalPixels=new Vector2Int(Screen.width,Screen.height);
        resize=previewType.GetMethod("Resize",BindingFlags.Public|BindingFlags.Static);
#endif
        yield return null;
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(screen!=null)screen.Close();yield return null;
#if UNITY_EDITOR
        if(gameView!=null)
        {
            selectedSize.SetValue(gameView,originalSize);gameView.GetType().GetMethod("Repaint").Invoke(gameView,null);
            for(int i=0;i<120&&(Screen.width!=originalPixels.x||Screen.height!=originalPixels.y);i++)yield return null;
            Assert.AreEqual(originalSize,(int)selectedSize.GetValue(gameView));
        }
#endif
    }
    IEnumerator Resize(int width,int height)
    {
#if UNITY_EDITOR
        resize.Invoke(null,new object[]{width+"x"+height});
#else
        Screen.SetResolution(width,height,FullScreenMode.Windowed);
#endif
        for(int i=0;i<120&&(Screen.width!=width||Screen.height!=height);i++)yield return null;
        Assert.AreEqual(new Vector2Int(width,height),new Vector2Int(Screen.width,Screen.height));yield return null;
    }
    static ProgressionRoadState Fixture()=>new ProgressionRoadState{
        Spanish=true,Trophies=650,
        Worlds=GuestProgressionCatalogue.RoadWorlds.Select(w=>new RoadWorld{
            BoardId=w.BoardId,Name=w.Id,StartsAt=w.StartTrophies,
            Characters=(w.Id=="royal"?Array.Empty<string>():w.CharacterIds).Select(id=>new RoadCharacter{Id=id,Name=id,IsHero=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").Get(id)?.IsMonster??false,Owned=id=="suki",HideLockedArtwork=!GuestProgressionCatalogue.IsEronya(id)}).ToArray()
        }).ToArray(),
        Rewards=GuestProgressionCatalogue.Milestones.Select(m=>new RoadReward{
            Id=m.Id,Trophies=m.RequiredTrophies,Title="CASE",IconResource="MonsterPouch/UI/Lobby/Header/daily-pouch",
            Status=m.RequiredTrophies<650?RoadRewardStatus.Claimed:m.RequiredTrophies==650?RoadRewardStatus.Claimable:RoadRewardStatus.Locked
        }).ToArray()
    };
    Transform Named(string name)=>screen.GetComponentsInChildren<Transform>(true).Single(t=>t.name==name);
    [UnityTest] public IEnumerator ClaimStatesDoNotDoubleSubmitAndNeverRevealLockedLegacyArtwork()
    {
        yield return Resize(393,852);var state=Fixture();int calls=0;
        screen=ProgressionRoadScreen.Open(state,id=>{
            calls++;state.Rewards.Single(r=>r.Id==id).Status=RoadRewardStatus.Claimed;screen.Present(state);
        },()=>{});yield return null;
        var claim=Named("Claim road-v1-0650").GetComponent<Button>();claim.onClick.Invoke();claim.onClick.Invoke();
        Assert.AreEqual(1,calls);yield return null;
        Assert.IsFalse(screen.GetComponentsInChildren<Button>().Any(b=>b.name=="Claim road-v1-0700"));
        var hidden=Named("Road character anuik");
        var hiddenArt=hidden.GetComponentsInChildren<Graphic>().Single(g=>g.name=="Illustrated roster figure"&&g.enabled||g is LobbyFrameGraphic&&g.enabled);
        Assert.AreEqual(Color.black,hiddenArt.color);
        Assert.AreEqual("???",hidden.GetComponentsInChildren<Text>().Single(t=>t.name=="Roster character name").text);
        var gray=Named("Road character cael").GetComponentInChildren<AbilityAvailabilityVisual>();Assert.IsNotNull(gray);Assert.IsTrue(gray.IsGrayscale);
        var owned=Named("Road character suki");
        var ownedArt=owned.GetComponentsInChildren<Image>().Single(i=>i.name=="Illustrated roster figure");
        Assert.AreSame(PlayableMenuIdle.Illustration("suki",UnitFacing.SouthEast),ownedArt.sprite);Assert.AreEqual(Color.white,ownedArt.color);
        foreach(var tile in screen.GetComponentsInChildren<RectTransform>().Where(t=>t.name.StartsWith("Road character ")&&t.name!="Road character lock"))
        {
            Assert.IsEmpty(tile.GetComponentsInChildren<Button>(),"Road cards are read-only.");
            Assert.IsTrue(tile.GetComponentsInChildren<Graphic>().All(g=>!g.raycastTarget));
            Assert.IsNotNull(tile.GetComponentInChildren<FactionCardContour>());
        }
        Assert.AreEqual(0,screen.GetComponentsInChildren<PlayerAvatarGraphic>().Length,"Road characters use full bodies, never profile icons.");
    }
    [UnityTest] public IEnumerator FourResolutionsScrollBothEndsAndKeepSharedCardsInsideTheirTiles()
    {
        foreach(var size in new[]{new Vector2Int(320,568),new Vector2Int(393,852),new Vector2Int(1280,720),new Vector2Int(2560,1080)})
        {
            yield return Resize(size.x,size.y);
            if(screen==null)screen=ProgressionRoadScreen.Open(Fixture(),_=>{},()=>{});yield return null;
            var scroll=screen.RoadScroll;Assert.IsTrue(scroll.vertical);Assert.IsFalse(scroll.horizontal);
            Assert.Greater(scroll.content.rect.height,scroll.viewport.rect.height);
            scroll.verticalNormalizedPosition=0;yield return null;Assert.That(scroll.verticalNormalizedPosition,Is.EqualTo(0).Within(.001f));
            scroll.verticalNormalizedPosition=1;yield return null;Assert.That(scroll.verticalNormalizedPosition,Is.EqualTo(1).Within(.001f));
            screen.FocusCurrent();yield return null;
            Assert.Greater(scroll.content.anchoredPosition.y,0);Assert.Less(scroll.content.anchoredPosition.y,scroll.content.rect.height-scroll.viewport.rect.height);
            foreach(var platform in screen.GetComponentsInChildren<Image>().Where(i=>i.name=="Step platform"))
            {
                var node=(RectTransform)platform.transform.parent;float width=((RectTransform)node.parent).rect.width;
                Assert.GreaterOrEqual(node.anchoredPosition.x,0);Assert.LessOrEqual(node.anchoredPosition.x+node.rect.width,width);
            }
            foreach(var tile in screen.GetComponentsInChildren<RectTransform>().Where(t=>t.name.StartsWith("Road character ")&&t.name!="Road character lock"))
            {
                Assert.That(tile.rect.width/tile.rect.height,Is.EqualTo(112f/152).Within(.002f));
                var card=tile.Find("Roster card") as RectTransform;Assert.IsNotNull(card);
                Assert.AreEqual(new Vector2(112,152),card.rect.size);
                var band=card.Find("Character name band") as RectTransform;Assert.IsNotNull(band);
                Assert.AreEqual(new Vector2(112,39),band.rect.size);
                foreach(var figure in card.GetComponentsInChildren<Image>().Where(i=>i.name=="Illustrated roster figure"))
                {Assert.IsTrue(figure.preserveAspect);if(figure.enabled)Assert.IsNotNull(figure.sprite);}
                Assert.GreaterOrEqual(tile.anchoredPosition.x,0);
                Assert.LessOrEqual(tile.anchoredPosition.x+tile.rect.width,((RectTransform)tile.parent).rect.width+.1f);
            }
            Assert.AreEqual(36,screen.GetComponentsInChildren<Image>().Count(i=>i.name=="Step platform"));
            Assert.AreEqual(1,screen.GetComponentsInChildren<Transform>().Count(t=>t.name=="Current step marker"));
        }
    }
    [UnityTest] public IEnumerator RoadAndSuitcaseKeepTheirOwnPosesWithTheSameBandContourAndHeroBadge()
    {
        var root=new GameObject("Shared roster card fixture",typeof(RectTransform));
        try
        {
            var suitcase=RosterCharacterCard.Box(root.transform,"Suitcase card",new Rect(0,0,112,152),Color.clear);
            RosterCharacterCard.Draw(suitcase,"cael","Cael",true);
            var road=RoadRosterCard.Draw(root.transform,new RoadCharacter{Id="cael",Name="Cael",Owned=true,IsHero=true},new Rect(120,0,112,152));
            yield return null;
            var front=Resources.Load<Sprite>("MonsterPouch/UI/FrontIllustrations/cael");
            var turned=Resources.Load<Sprite>("MonsterPouch/UI/IllustratedIdles/cael");
            Assert.IsNotNull(front);Assert.IsNotNull(turned);Assert.AreNotSame(front,turned);
            foreach(var card in new Transform[]{suitcase,road.Find("Roster card")})
            {
                var figure=card.Find("Illustrated roster figure").GetComponent<Image>();Assert.AreSame(card==suitcase?front:turned,figure.sprite);Assert.IsTrue(figure.preserveAspect);
                Assert.AreEqual(new Vector2(102,110),figure.rectTransform.rect.size);
                var band=card.Find("Character name band").GetComponent<Image>();
                var colors=RosterCharacterCard.NameColors(BriefCollectionFilter.FactionOf("cael"));Assert.AreEqual((Color)colors.Background,band.color);
                var name=band.GetComponentInChildren<Text>();Assert.AreEqual("Cael",name.text);Assert.AreEqual((Color)colors.Text,name.color);
#if ERONYA_BOT_BETA
                Assert.AreSame(LeaderBadgeArtwork.Get("cael",false),card.Find("Hero roster emblem").GetComponent<Image>().sprite);
#else
                Assert.AreSame(LeaderBadgeArtwork.Get("cael",true),card.Find("Hero roster emblem").GetComponent<Image>().sprite);
#endif
                Assert.IsNotNull(card.GetComponentInChildren<FactionCardContour>());
                var text=((Color)colors.Text).linear;var background=((Color)colors.Background).linear;
                float foregroundL=.2126f*text.r+.7152f*text.g+.0722f*text.b;
                float backgroundL=.2126f*background.r+.7152f*background.g+.0722f*background.b;
                Assert.Greater((backgroundL+.05f)/(foregroundL+.05f),4.5f,"Pastel names must retain readable contrast.");
            }
            Assert.IsEmpty(road.GetComponentsInChildren<Button>());Assert.IsTrue(road.GetComponentsInChildren<Graphic>().All(g=>!g.raycastTarget));
        }
        finally{UnityEngine.Object.Destroy(root);}
    }
    static Vector2 RoadPoint(RectTransform rect,float x=.5f,float y=.5f)=>
        RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(new Vector2(Mathf.Lerp(rect.rect.xMin,rect.rect.xMax,x),Mathf.Lerp(rect.rect.yMin,rect.rect.yMax,y))));
    void RevealRoadReward(RectTransform reward)
    {
        var scroll=screen.RoadScroll;scroll.StopMovement();
        var bounds=RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.content,reward);
        float offset=-bounds.center.y-scroll.viewport.rect.height*.5f;
        scroll.content.anchoredPosition=new Vector2(0,Mathf.Clamp(offset,0,scroll.content.rect.height-scroll.viewport.rect.height));
        Canvas.ForceUpdateCanvases();
    }
    static RaycastResult RoadHit(Vector2 point,Button expected)
    {
        var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=point},hits);
        Assert.IsNotEmpty(hits,"A visible reward surface must receive a native UI raycast.");
        Assert.AreSame(expected.gameObject,ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject));return hits[0];
    }
    static void TapRoadReward(Vector2 point,Button expected)
    {
        var hit=RoadHit(point,expected);
        var pointer=new PointerEventData(EventSystem.current){pointerId=57,button=PointerEventData.InputButton.Left,position=point,pressPosition=point,pointerPressRaycast=hit,eligibleForClick=true};
        var down=ExecuteEvents.ExecuteHierarchy(hit.gameObject,pointer,ExecuteEvents.pointerDownHandler);
        if(down!=null)ExecuteEvents.Execute(down,pointer,ExecuteEvents.pointerUpHandler);
        ExecuteEvents.ExecuteHierarchy(hit.gameObject,pointer,ExecuteEvents.pointerClickHandler);
    }
    [UnityTest] public IEnumerator Qa15CurrentTrophiesTurnMilestonesAndEntrancesGoldAndBackToStone()
    {
        yield return Resize(393,852);var state=Fixture();state.HighestTrophies=1800;
        screen=ProgressionRoadScreen.Open(state,_=>{},()=>{});yield return null;
        foreach(long trophies in new long[]{299,300,650,299,300})
        {
            state.Trophies=trophies;screen.Present(state);yield return null;
            foreach(var reward in state.Rewards)
            {
                var image=Named("Milestone "+reward.Trophies).Find("Step platform").GetComponent<Image>();
                var board=state.Worlds[(int)(reward.Trophies/50-1)/6].BoardId;
                bool reached=reward.Trophies<=trophies;
                Assert.IsNotNull(image.sprite);
                Assert.AreSame(TrophyPlatformArtwork.Get(board,reached),image.sprite,"Milestone colour follows current trophies, even below a historical maximum.");
                if(reached)Assert.AreEqual(Color.white,image.color);
                else{Assert.Less(image.color.r,image.color.b);Assert.Less(image.color.r,.9f);}
                if(!reached&&board=="royal")Assert.AreEqual("MonsterPouch/UI/Ability Grayscale",image.material.shader.name,"The future royal crown must not retain its gold colour.");
            }
            foreach(var world in state.Worlds)
            {
                var image=Named("Arena "+world.BoardId).Find("Faction entrance platform").GetComponent<Image>();
                Assert.AreSame(TrophyPlatformArtwork.Get(world.BoardId,world.StartsAt<=trophies),image.sprite,"Faction entrances obey the same current-trophy threshold.");
            }
        }
    }
    [UnityTest] public IEnumerator Qa15ClaimedRewardStaysDarkAndGreenCheckedAfterDroppingBelowItsThreshold()
    {
        yield return Resize(393,852);var state=Fixture();int claims=0;
        state.Rewards.Single(r=>r.Trophies==650).Status=RoadRewardStatus.Claimed;
        screen=ProgressionRoadScreen.Open(state,_=>claims++,()=>{});yield return null;
        foreach(long trophies in new long[]{650,100})
        {
            state.Trophies=trophies;state.HighestTrophies=650;screen.Present(state);yield return null;
            var reward=(RectTransform)Named("Milestone 650");RevealRoadReward(reward);
            var art=reward.Find("Centered reward").GetComponent<Image>();
            Assert.LessOrEqual(Mathf.Max(art.color.r,art.color.g,art.color.b),.5f,"Claimed reward artwork remains visibly dark.");
            Assert.IsNull(reward.Find("Claimed badge"),"The check has no surrounding badge.");
            var check=reward.Find("Claimed").GetComponent<Image>();
            Assert.IsNotNull(check.sprite);Assert.AreSame(Resources.Load<Sprite>("MonsterPouch/UI/Lobby/road-claimed"),check.sprite);
            Assert.AreEqual(Color.white,check.color);Assert.IsTrue(check.preserveAspect);
            Assert.That(check.rectTransform.rect.width,Is.InRange(46f,50f));
            Assert.IsTrue(check.enabled);Assert.IsFalse(check.raycastTarget);
            Assert.IsFalse(reward.GetComponentsInChildren<Button>().Any(b=>b.name.StartsWith("Claim ")));
            var inspect=reward.GetComponentInChildren<Button>();TapRoadReward(RoadPoint(art.rectTransform),inspect);
            Assert.AreEqual(0,claims);Assert.AreEqual("RECLAMADO",Named("Selected reward status").GetComponent<Text>().text);
        }
    }
    [UnityTest] public IEnumerator Qa15OneTapOnIconOrPlatformClaimsAndPendingRequestCannotSubmitTwice()
    {
        yield return Resize(393,852);var state=Fixture();int calls=0;string lastId=null;
        screen=ProgressionRoadScreen.Open(state,id=>{calls++;lastId=id;screen.SetClaimPending(true);},()=>{});yield return null;
        foreach(bool icon in new[]{true,false})
        {
            screen.Present(state);yield return null;
            var reward=(RectTransform)Named("Milestone 650");RevealRoadReward(reward);
            var claim=reward.GetComponentInChildren<Button>();
            var surface=(RectTransform)reward.Find(icon?"Centered reward":"Step platform");
            var point=RoadPoint(surface,icon ? .5f : .88f,icon ? .5f : .18f);
            TapRoadReward(point,claim);
            Assert.AreEqual(icon?1:2,calls);Assert.AreEqual("road-v1-0650",lastId);
            Assert.IsFalse(claim.interactable,"The asynchronous caller can keep the surface locked through Submit's finally.");
            claim.onClick.Invoke();Assert.AreEqual(icon?1:2,calls);
            Assert.IsFalse(screen.GetComponentsInChildren<Transform>().Any(t=>t.name=="Reward information"),"A claimable reward needs no detail or confirmation step.");
        }
        screen.SetClaimPending(false);Assert.IsTrue(Named("Claim road-v1-0650").GetComponent<Button>().interactable);
        state.Rewards.Single(r=>r.Trophies==650).Status=RoadRewardStatus.Claimed;screen.Present(state);yield return null;
        Assert.IsFalse(screen.GetComponentsInChildren<Button>().Any(b=>b.name=="Claim road-v1-0650"));Assert.AreEqual(2,calls);
    }
    [UnityTest] public IEnumerator Qa15DraggingRewardScrollsWithoutClaimOrDetailsAndRefreshPreservesPosition()
    {
        yield return Resize(393,852);var state=Fixture();int calls=0;
        screen=ProgressionRoadScreen.Open(state,_=>calls++,()=>{});yield return null;
        foreach(long trophies in new long[]{650,700})
        {
            var reward=(RectTransform)Named("Milestone "+trophies);RevealRoadReward(reward);
            var button=reward.GetComponentInChildren<Button>();var point=RoadPoint((RectTransform)reward.Find("Centered reward"));
            var hit=RoadHit(point,button);var scroll=screen.RoadScroll;float before=scroll.content.anchoredPosition.y;
            var pointer=new PointerEventData(EventSystem.current){pointerId=58,button=PointerEventData.InputButton.Left,position=point,pressPosition=point,pointerPressRaycast=hit,eligibleForClick=true};
            ExecuteEvents.ExecuteHierarchy(hit.gameObject,pointer,ExecuteEvents.pointerDownHandler);
            var drag=ExecuteEvents.GetEventHandler<IDragHandler>(hit.gameObject);Assert.IsNotNull(drag);
            ExecuteEvents.Execute(drag,pointer,ExecuteEvents.initializePotentialDrag);
            ExecuteEvents.Execute(drag,pointer,ExecuteEvents.beginDragHandler);
            pointer.dragging=true;pointer.delta=new Vector2(0,-80);pointer.position+=pointer.delta;
            ExecuteEvents.Execute(drag,pointer,ExecuteEvents.dragHandler);
            Assert.Greater(Mathf.Abs(scroll.content.anchoredPosition.y-before),40,"Dragging a reward must move the actual ScrollRect.");
            pointer.dragging=false;ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler);
            ExecuteEvents.Execute(drag,pointer,ExecuteEvents.endDragHandler);
            Assert.AreEqual(0,calls);Assert.IsFalse(screen.GetComponentsInChildren<Transform>().Any(t=>t.name=="Reward information"));
            float position=scroll.content.anchoredPosition.y;screen.Present(state);
            Assert.IsFalse(button.interactable,"Controls from the previous view must stop accepting input before deferred destruction.");
            Assert.IsFalse(button.gameObject.activeInHierarchy);Assert.AreEqual(0,button.onClick.GetPersistentEventCount());
            button.onClick.Invoke();Assert.AreEqual(0,calls);
            Assert.IsFalse(screen.GetComponentsInChildren<Transform>().Any(t=>t.name=="Reward information"));yield return null;
            Assert.That(screen.RoadScroll.content.anchoredPosition.y,Is.EqualTo(position).Within(.1f));
        }
        var locked=(RectTransform)Named("Milestone 700");RevealRoadReward(locked);
        TapRoadReward(RoadPoint((RectTransform)locked.Find("Centered reward")),locked.GetComponentInChildren<Button>());
        Assert.AreEqual(0,calls);Assert.AreEqual("BLOQUEADO",Named("Selected reward status").GetComponent<Text>().text);
    }

    IEnumerator CaptureRoad(string name)
    {
        string directory=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(string.IsNullOrEmpty(directory))yield break;
        Directory.CreateDirectory(directory);
        string path=Path.Combine(directory,"qa16-road-"+name+"-"+Screen.width+"x"+Screen.height+".png");
        var before=File.GetLastWriteTimeUtc(path);
        Canvas.ForceUpdateCanvases();yield return null;
        ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<60;i++)
        {
            gameView?.GetType().GetMethod("Repaint",Type.EmptyTypes)?.Invoke(gameView,null);
            yield return null;
            if(i>=2&&File.GetLastWriteTimeUtc(path)!=before&&File.Exists(path)&&new FileInfo(path).Length>64)
            {TestContext.WriteLine(path);yield break;}
        }
        Assert.Fail("Missing road capture "+path);
    }
    [UnityTest] public IEnumerator Qa16CloudsBridgeAllFiveSeamsBehindTheUnmovedMilestones()
    {
        yield return Resize(393,852);
        var state=Fixture();screen=ProgressionRoadScreen.Open(state,_=>{},()=>{});yield return null;
        var scroll=screen.RoadScroll;var root=scroll.content;float width=root.rect.width;
        var scenery=root.Find("Road scenery");var clouds=root.Find("Road clouds");
        Assert.AreEqual(5,clouds.childCount);Assert.Less(scenery.GetSiblingIndex(),clouds.GetSiblingIndex());
        float top=0,step=ProgressionRoadLayout.StepHeight(width);
        foreach(var world in state.Worlds.Reverse())
        {
            var chapter=(RectTransform)root.Find("Biome "+world.BoardId);
            Assert.Greater(chapter.GetSiblingIndex(),clouds.GetSiblingIndex());
            Assert.AreEqual(Mathf.Round(top),-chapter.anchoredPosition.y);
            if(top>0)
            {
                var bank=clouds.Find("Faction clouds "+world.BoardId).GetComponent<MaskableGraphic>();
                Assert.IsFalse(bank.raycastTarget);Assert.AreEqual(width,bank.rectTransform.rect.width);
                Assert.AreEqual(chapter.anchoredPosition.y,bank.rectTransform.anchoredPosition.y+bank.rectTransform.rect.center.y);
                RevealRoadReward(bank.rectTransform);yield return null;Canvas.ForceUpdateCanvases();
                Assert.IsFalse(bank.canvasRenderer.cull);
                var mesh=bank.canvasRenderer.GetMesh();Assert.IsNotNull(mesh);
                Assert.GreaterOrEqual(mesh.bounds.size.x,width-.1f);Assert.Greater(mesh.bounds.size.y,30);
                Assert.IsTrue(mesh.colors32.Any(c=>c.a==0)&&mesh.colors32.Any(c=>c.a==255),"The cloud must feather into both backgrounds and conceal their join.");
                yield return CaptureRoad("clouds-"+world.BoardId);
            }
            for(int i=1;i<=6;i++)
            {
                var node=(RectTransform)chapter.Find("Milestone "+(world.StartsAt+50*i));
                Assert.AreEqual(Mathf.Round(74+(6-i)*step),-node.anchoredPosition.y);
                Assert.That(node.anchoredPosition.x+node.rect.width*.5f,Is.EqualTo(ProgressionRoadLayout.StepCenter(width,i)).Within(.51f));
            }
            top+=74+6*step+ProgressionRoadLayout.WorldHeight(width,world.Characters.Length);
        }
        Assert.That(root.rect.height,Is.EqualTo(top).Within(.01f));
        screen.FocusCurrent();yield return null;
        var focused=(RectTransform)Named("Milestone 650");
        float center=-((RectTransform)focused.parent).anchoredPosition.y-focused.anchoredPosition.y+step*.54f;
        Assert.That(root.anchoredPosition.y,Is.EqualTo(ProgressionRoadLayout.FocusOffset(center,scroll.viewport.rect.height,top)).Within(1.1f));
    }
    [UnityTest] public IEnumerator Qa16DraggingAcrossCloudsIsSilentAndTerrainFollowsScrollInTheSameFrame()
    {
        yield return Resize(393,852);
        var state=Fixture();int claims=0;var sounds=new List<string>();
        screen=ProgressionRoadScreen.Open(state,_=>claims++,()=>{});screen.PlayUiSound=sounds.Add;yield return null;
        var scroll=screen.RoadScroll;var id=state.Worlds[2].BoardId;
        var bank=(RectTransform)Named("Faction clouds "+id);
        var scene=(RectTransform)Named("Terrain "+id);var terrain=(RectTransform)scene.Find("Faction terrain");
        float top=-scene.anchoredPosition.y,span=scene.rect.height-scroll.viewport.rect.height,travel=scene.rect.height-terrain.rect.height;
        Assert.Greater(travel,0);Assert.GreaterOrEqual(span,travel);
        float error=0;int samples=0;
        scroll.onValueChanged.AddListener(_=>{
            float expected=Mathf.Clamp01((scroll.content.anchoredPosition.y-top)/span)*travel;
            error=Mathf.Max(error,Mathf.Abs(terrain.anchoredPosition.y+expected));samples++;
        });
        RevealRoadReward(bank);yield return null;
        var point=RoadPoint(bank);
        var pointer=new PointerEventData(EventSystem.current){pointerId=59,button=PointerEventData.InputButton.Left,position=point,pressPosition=point};
        var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);Assert.IsNotEmpty(hits);
        var drag=ExecuteEvents.GetEventHandler<IDragHandler>(hits[0].gameObject);Assert.AreSame(scroll.gameObject,drag);
        ExecuteEvents.Execute(drag,pointer,ExecuteEvents.initializePotentialDrag);
        ExecuteEvents.Execute(drag,pointer,ExecuteEvents.beginDragHandler);pointer.dragging=true;
        foreach(float dy in new[]{225f,-225f})
        {
            float previous=scroll.content.anchoredPosition.y;
            pointer.delta=new Vector2(0,dy);pointer.position+=pointer.delta;
            ExecuteEvents.Execute(drag,pointer,ExecuteEvents.dragHandler);yield return null;
            Assert.Greater((scroll.content.anchoredPosition.y-previous)*Mathf.Sign(dy),ProgressionRoadLayout.StepHeight(scene.rect.width));
        }
        ExecuteEvents.Execute(drag,pointer,ExecuteEvents.endDragHandler);scroll.StopMovement();
        scroll.content.anchoredPosition=new Vector2(0,top+span*.5f);yield return null;
        scroll.velocity=new Vector2(0,240);yield return null;yield return null;scroll.StopMovement();
        Assert.Greater(scroll.content.anchoredPosition.y,top+span*.5f);
        Assert.GreaterOrEqual(samples,4);Assert.Less(error,.05f,"The terrain lagged behind the drag or inertia.");
        Assert.IsEmpty(sounds);Assert.AreEqual(0,claims);
        Named("Focus current step").GetComponent<Button>().onClick.Invoke();
        CollectionAssert.AreEqual(new[]{"UI_seleccionar"},sounds,"Button feedback is independent of scrolling.");
    }
    [UnityTest] public IEnumerator Qa16ClaimedArtworkFitsBesideEveryPrizeEvenInTheOutsideLane()
    {
        var state=Fixture();
        foreach(var reward in state.Rewards)reward.Status=RoadRewardStatus.Claimed;
        foreach(int width in new[]{320,393})
        {
            yield return Resize(width,width==320?568:852);
            if(screen==null)screen=ProgressionRoadScreen.Open(state,_=>{},()=>{});yield return null;
            var checks=screen.GetComponentsInChildren<Image>().Where(i=>i.name=="Claimed").ToArray();
            Assert.AreEqual(36,checks.Length);
            foreach(var check in checks)
            {
                var mark=check.rectTransform;var node=(RectTransform)mark.parent;var prize=(RectTransform)node.Find("Centered reward");
                Assert.IsFalse(check.raycastTarget);Assert.IsTrue(check.preserveAspect);Assert.IsNotNull(check.sprite);
                Assert.That(mark.rect.width,Is.InRange(width==320?40f:46f,50f));
                Assert.GreaterOrEqual(mark.anchoredPosition.x,prize.anchoredPosition.x+prize.rect.width);
                Assert.LessOrEqual(node.anchoredPosition.x+mark.anchoredPosition.x+mark.rect.width,screen.RoadScroll.content.rect.width+.01f);
            }
            RevealRoadReward((RectTransform)Named("Milestone 600"));yield return null;
            yield return CaptureRoad("claimed");
        }
    }

    [TestCase(0,0)][TestCase(49,0)][TestCase(50,50)][TestCase(299,250)][TestCase(300,300)]
    [TestCase(1499,1450)][TestCase(1500,1500)][TestCase(1501,1500)]
    public void CurrentLightTracksActualTrophiesAtBoundaries(long trophies,long step)=>Assert.AreEqual(step,ProgressionRoadLayout.CurrentStep(trophies));
}
