using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;
using TouchPhase=UnityEngine.InputSystem.TouchPhase;

// Run in the existing PlayMode assembly. Synthetic touches go through the shipped
// InputSystemUIInputModule, native raycasts, Button and ScrollRect, not onClick.Invoke.
// This is an engine fixture; it does not certify a physical Android device.
public sealed class LobbyAllSurfacesGesturePlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    LocalGameUI ui;EronyaMapTestAccount account;InteractionCaptureGameView view;
    InputSettings shippedSettings,testSettings;Touchscreen touchscreen;
    readonly List<InputDevice> disabledDevices=new List<InputDevice>();
    bool playback;string testProfileId;MatchConfig fixtureCatalogue;

    [SetUp] public void Setup()
    {
        playback=LobbyAnimationDirector.PlaybackEnabled;LobbyAnimationDirector.PlaybackEnabled=false;
        account=new EronyaMapTestAccount(0);
        // Reuse existing directory/preference isolation, but use a valid starter
        // inventory rather than the legacy-access profile (its shop is disabled).
        var directory=typeof(LocalGameUI).GetProperty("GuestProfileDirectoryOverride",BindingFlags.Static|BindingFlags.NonPublic);
        string starterDirectory=Path.Combine((string)directory.GetValue(null),"gesture-starter");directory.SetValue(null,starterDirectory);
        var store=new LocalGuestProfileStore(starterDirectory);testProfileId=store.OpenOrCreate(false).ProfileId;
        fixtureCatalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();Assert.IsNotNull(fixtureCatalogue);
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(fixtureCatalogue,"cael"));
        shippedSettings=InputSystem.settings;testSettings=Object.Instantiate(shippedSettings);
        testSettings.hideFlags=HideFlags.HideAndDontSave;
        testSettings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
        testSettings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings=testSettings;
    }
    IEnumerator Load(int width=540,int height=960)
    {
        view=new InteractionCaptureGameView();yield return view.Open(width,height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);Assert.IsNotNull(ui.Match);ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+15;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        ui.Match.Menu();ui.CloseModal();ui.OpenHome();yield return Settle();
        foreach(var device in InputSystem.devices.ToArray())
            if(device.enabled){disabledDevices.Add(device);InputSystem.DisableDevice(device);}
        touchscreen=InputSystem.AddDevice<Touchscreen>("EronyaLobbyGestureQA");touchscreen.MakeCurrent();yield return null;
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        try
        {
            if(touchscreen!=null&&touchscreen.added)InputSystem.RemoveDevice(touchscreen);
            if(ui!=null){ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);}
            yield return null;
        }
        finally
        {
            account?.Dispose();LobbyAnimationDirector.PlaybackEnabled=playback;
            if(fixtureCatalogue!=null)Object.Destroy(fixtureCatalogue);
            if(testProfileId!=null)
            {
                PlayerPrefs.DeleteKey(ShopMachineUnlockState.PreferenceKey(testProfileId));
                PlayerPrefs.DeleteKey(LobbyAvatarSelection.PreferenceKey(testProfileId));
                PlayerPrefs.DeleteKey("monster-pouch.lobby.mode."+testProfileId);PlayerPrefs.Save();
            }
            if(shippedSettings!=null)InputSystem.settings=shippedSettings;
            if(testSettings!=null)Object.Destroy(testSettings);
            foreach(var device in disabledDevices)if(device.added)InputSystem.EnableDevice(device);
            disabledDevices.Clear();view?.RestoreSelection();
        }
        yield return null;if(view!=null)yield return view.WaitForRestoration();
    }
    RectTransform Rect(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name==name);
    ScrollRect Scroll(string name)=>Rect(name).GetComponent<ScrollRect>();
    Button ButtonStarting(string prefix)=>ui.CanvasRoot.GetComponentsInChildren<Button>().First(b=>b.name.StartsWith(prefix,StringComparison.Ordinal));
    float PixelWidth=>ui.CanvasRoot.rect.width*ui.CanvasRoot.GetComponentInParent<Canvas>().scaleFactor;
    static Vector2 Center(RectTransform rect)=>RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
    static IEnumerator Settle(){yield return new WaitForSecondsRealtime(.45f);Canvas.ForceUpdateCanvases();}
    void Queue(Vector2 position,TouchPhase phase)=>InputSystem.QueueStateEvent(touchscreen,new TouchState{touchId=17,position=position,phase=phase});
    IEnumerator Frame(Vector2 position,TouchPhase phase){Queue(position,phase);yield return null;yield return null;}
    RaycastResult Hit(Vector2 point)
    {
        var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=point},hits);
        Assert.IsNotEmpty(hits,"A real raycast target must receive this gesture.");return hits[0];
    }
    void AssertTarget(Vector2 point,GameObject expected)=>Assert.AreSame(expected,ExecuteEvents.GetEventHandler<IDragHandler>(Hit(point).gameObject));
    string MoneyAndInventory()
    {
        var store=(LocalGuestProfileStore)typeof(LocalGameUI).GetField("guestProfileStore",Hidden).GetValue(ui);
        var profile=store.Reload();
        return string.Join("|",new[]{profile.ProfileId,
            profile.FreeBalance(PermanentCurrency.Earthcoins).ToString(),profile.FreeBalance(PermanentCurrency.Suncoins).ToString(),
            profile.FreeBalance(PermanentCurrency.Saturncoins).ToString(),JsonUtility.ToJson(new Receipts{Profile=profile})});
    }
    [Serializable] sealed class Receipts{public LocalGuestProfile Profile;}
    IEnumerator Horizontal(Vector2 start,float fraction,int origin,int target,ScrollRect scroll=null,bool cancel=false)
    {
        float offset=scroll!=null?scroll.content.anchoredPosition.y:0;
        yield return Frame(start,TouchPhase.Began);
        // The first movement is intentionally diagonal: X still dominates Y.
        yield return Frame(start+new Vector2(PixelWidth*Mathf.Sign(fraction)*.08f,PixelWidth*.07f),TouchPhase.Moved);
        Vector2 end=start+new Vector2(PixelWidth*fraction,PixelWidth*.07f);
        yield return Frame(end,TouchPhase.Moved);yield return new WaitForSecondsRealtime(.4f);
        Assert.AreEqual(origin,ui.MenuTab,"Crossing one third while held must not commit.");
        Assert.AreEqual(ui.CanvasRoot.rect.width*fraction,Rect("Page").anchoredPosition.x,.05f,"The page must follow the finger.");
        if(scroll!=null)Assert.AreEqual(offset,scroll.content.anchoredPosition.y,.05f,"Horizontal swipe must not scroll the list vertically.");
        yield return Frame(end,cancel?TouchPhase.Canceled:TouchPhase.Ended);yield return Settle();
        Assert.AreEqual(cancel?origin:target,ui.MenuTab);
        Assert.AreEqual(Vector2.zero,Rect("Page").anchoredPosition);
    }

    [UnityTest] public IEnumerator ShopTouch393x852(){yield return ShopAtSize(393,852);}
    [UnityTest] public IEnumerator ShopTouch540x960(){yield return ShopAtSize(540,960);}
    [UnityTest] public IEnumerator ShopTouch1080x2400(){yield return ShopAtSize(1080,2400);}
    [UnityTest] public IEnumerator ShopTouch1280x720(){yield return ShopAtSize(1280,720);}
    IEnumerator ShopAtSize(int width,int height)
    {
        yield return Load(width,height);
        foreach(int section in new[]{0,1,2})
        {
            ui.NavigateMenu(0);yield return Settle();
            var tab=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Shop tab "+section);
            Vector2 point=Center((RectTransform)tab.transform);yield return Frame(point,TouchPhase.Began);yield return Frame(point,TouchPhase.Ended);
            yield return null;Canvas.ForceUpdateCanvases();
            var scroll=Scroll("Shop viewport");Assert.IsInstanceOf<MenuCollectionScroll>(scroll);
            var inspect=ButtonStarting("Shop inspect ");Vector2 start=Center((RectTransform)inspect.transform);
            Assert.IsTrue(inspect.IsInteractable(),"Exercise a live COMPRAR control, not a disabled button.");
            AssertTarget(start,scroll.gameObject);int clicks=0;inspect.onClick.AddListener(()=>clicks++);
            yield return Horizontal(start,-.42f,0,1,scroll);Assert.AreEqual(0,clicks,"A swipe over COMPRAR must never click it.");
        }
    }

    [UnityTest] public IEnumerator EveryActiveTabRoutesButtonsAndEmptySurface()
    {
        yield return Load();
        foreach(int tab in new[]{0,1,2,4})
        {
            ui.CloseModal();ui.NavigateMenu(tab);yield return Settle();
            string name=tab==0?"Shop inspect ":tab==1?"deck-monster":tab==2?"Choose featured Monster":"Claim challenge reward 1";
            var button=ButtonStarting(name);Vector2 start=Center((RectTransform)button.transform);
            var scroll=button.GetComponentInParent<ScrollRect>();
            AssertTarget(start,scroll!=null?scroll.gameObject:ui.CanvasRoot.gameObject);
            int target=tab==4?2:tab==2?4:tab+1;
            yield return Horizontal(start,tab==4?.42f:-.42f,tab,target,scroll);
            ui.NavigateMenu(tab);yield return Settle();
            // Left edge inside the safe portrait, outside cards and dock.
            start=RectTransformUtility.WorldToScreenPoint(null,ui.CanvasRoot.TransformPoint(new Vector2(-ui.CanvasRoot.rect.width*.49f,0)));
            AssertTarget(start,ui.CanvasRoot.gameObject);
            yield return Horizontal(start,tab==4?.2f:-.2f,tab,tab);
        }
    }

    [UnityTest] public IEnumerator BrowseCollectionsEffectsAndMapsAllPermitHorizontalNavigation()
    {
        yield return Load();
        foreach(string surface in new[]{"characters","effects","maps"})
        {
            ui.CloseModal();ui.OpenDecks();yield return Settle();
            if(surface=="characters")ui.OpenCollection();else if(surface=="effects")ui.OpenEffectCollection();else ui.ShowTableSkins();
            yield return null;yield return null;Canvas.ForceUpdateCanvases();Assert.IsTrue(ui.CanSwipeMenu,surface);
            var scroll=ui.CanvasRoot.GetComponentsInChildren<MenuCollectionScroll>().Single();
            var viewport=scroll.viewport;Vector2 start=Center(viewport);AssertTarget(start,scroll.gameObject);
            yield return Horizontal(start,-.42f,1,2,scroll);
        }
    }

    [UnityTest] public IEnumerator ShopVerticalScrollKeepsAxisShortDragNeverClicksAndTapStillWorks()
    {
        yield return Load();ui.NavigateMenu(0);yield return Settle();
        var scroll=Scroll("Shop viewport");scroll.inertia=false;scroll.verticalNormalizedPosition=1;
        var button=ButtonStarting("Shop inspect ");int clicks=0;button.onClick.AddListener(()=>clicks++);
        Vector2 start=Center((RectTransform)button.transform);float before=scroll.content.anchoredPosition.y;
        yield return Frame(start,TouchPhase.Began);
        yield return Frame(start+new Vector2(2,24),TouchPhase.Moved);
        yield return Frame(start+new Vector2(12,100),TouchPhase.Moved);
        // Once vertical, even a subsequent horizontal excursion stays in this list.
        yield return Frame(start+new Vector2(150,120),TouchPhase.Moved);
        yield return Frame(start+new Vector2(150,120),TouchPhase.Ended);yield return Settle();
        Assert.AreEqual(0,ui.MenuTab);Assert.AreEqual(0,clicks);Assert.Greater(scroll.content.anchoredPosition.y,before+30);
        scroll.verticalNormalizedPosition=1;yield return null;yield return null;
        start=Center((RectTransform)button.transform);yield return Horizontal(start,-.2f,0,0,scroll);Assert.AreEqual(0,clicks);
        var section=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Shop tab 1");start=Center((RectTransform)section.transform);
        yield return Frame(start,TouchPhase.Began);yield return Frame(start,TouchPhase.Ended);yield return null;
        Assert.AreEqual(1,(int)typeof(LocalGameUI).GetField("shopSection",Hidden).GetValue(ui),"A stationary tap must still activate the shop tab.");
    }

    [UnityTest] public IEnumerator Qa16MissingEndDragReleasesBothHomeAndShopAndTheVeryNextTouchWorks()
    {
        yield return Load();
        foreach(int tab in new[]{2,0})
        {
            ui.NavigateMenu(tab);yield return Settle();
            var scroll=tab==0?Scroll("Shop viewport"):null;
            var receiver=scroll!=null?scroll.gameObject:ui.CanvasRoot.gameObject;
            var start=scroll!=null?Center(scroll.viewport):Center(Rect("Choose featured Monster"));
            // Deliver the initial Android drag to its actual receiver, then drop
            // the corresponding contact and omit the release callback entirely.
            var data=new UnityEngine.InputSystem.UI.ExtendedPointerEventData(EventSystem.current)
            {
                device=touchscreen,touchId=91,pointerId=91,pressPosition=start,
                position=start+Vector2.right*PixelWidth*(tab==0?-.52f:.52f),
                button=PointerEventData.InputButton.Left
            };
            ExecuteEvents.Execute(receiver,data,ExecuteEvents.beginDragHandler);
            ExecuteEvents.Execute(receiver,data,ExecuteEvents.dragHandler);
            Assert.Greater(Mathf.Abs(Rect("Page").anchoredPosition.x),ui.CanvasRoot.rect.width*.5f);
            yield return null;yield return null;
            Assert.AreEqual(tab,ui.MenuTab);Assert.AreEqual(Vector2.zero,Rect("Page").anchoredPosition);
            Assert.IsTrue(Rect("Page").GetComponent<CanvasGroup>().blocksRaycasts);
            yield return Horizontal(start,tab==0?-.42f:.42f,tab,1,scroll);
        }
    }

    [UnityTest] public IEnumerator CancelledTouchBeyondThresholdReturnsShopAndKeepsMoneyInventory()
    {
        yield return Load();ui.NavigateMenu(0);yield return Settle();
        string before=MoneyAndInventory();var scroll=Scroll("Shop viewport");var button=ButtonStarting("Shop inspect ");int clicks=0;
        button.onClick.AddListener(()=>clicks++);Vector2 start=Center((RectTransform)button.transform);
        yield return Horizontal(start,-.7f,0,0,scroll,true);
        Assert.AreEqual(0,clicks);Assert.AreEqual(before,MoneyAndInventory());
        yield return Horizontal(start,-.42f,0,1,scroll);Assert.AreEqual(0,clicks,"Cancellation must allow the very next gesture.");
    }

    [UnityTest] public IEnumerator ReversalEdgesAndOneThirdChooseOnlyTheReleasedDestination()
    {
        yield return Load();ui.OpenHome();yield return Settle();
        Vector2 start=Center(Rect("Choose featured Monster"));
        yield return Frame(start,TouchPhase.Began);
        yield return Frame(start+Vector2.right*PixelWidth*.72f,TouchPhase.Moved);Assert.AreEqual(2,ui.MenuTab);
        yield return Frame(start-Vector2.right*PixelWidth*.72f,TouchPhase.Moved);Assert.AreEqual(2,ui.MenuTab);
        yield return Frame(start-Vector2.right*PixelWidth*.2f,TouchPhase.Moved);
        yield return Frame(start-Vector2.right*PixelWidth*.2f,TouchPhase.Ended);yield return Settle();Assert.AreEqual(2,ui.MenuTab);
        yield return Horizontal(start,-1f/3f,2,4);
        // Last tab resists rather than wraps; a long held drag still changes zero tabs.
        start=Center(Rect("Challenge heading"));yield return Frame(start,TouchPhase.Began);
        yield return Frame(start-Vector2.right*PixelWidth*.8f,TouchPhase.Moved);yield return new WaitForSecondsRealtime(.4f);
        Assert.LessOrEqual(Mathf.Abs(Rect("Page").anchoredPosition.x),ui.CanvasRoot.rect.width*.12f+.02f);
        yield return Frame(start-Vector2.right*PixelWidth*.8f,TouchPhase.Ended);yield return Settle();Assert.AreEqual(4,ui.MenuTab);
    }

    [UnityTest] public IEnumerator OtherPointerCannotStealVerticalScrollAndPauseCancelsHorizontal()
    {
        yield return Load();ui.NavigateMenu(0);yield return Settle();
        var scroll=(MenuCollectionScroll)Scroll("Shop viewport");scroll.inertia=false;
        Vector2 start=Center(scroll.viewport);
        var first=new PointerEventData(EventSystem.current){pointerId=51,pressPosition=start,position=start+Vector2.up*20,button=PointerEventData.InputButton.Left,eligibleForClick=true};
        scroll.OnInitializePotentialDrag(first);scroll.OnBeginDrag(first);first.position=start+Vector2.up*80;scroll.OnDrag(first);
        float offset=scroll.content.anchoredPosition.y;
        var second=new PointerEventData(EventSystem.current){pointerId=52,pressPosition=start,position=start+Vector2.right*PixelWidth*.5f,button=PointerEventData.InputButton.Left};
        scroll.OnBeginDrag(second);scroll.OnDrag(second);scroll.OnEndDrag(second);
        Assert.AreEqual(offset,scroll.content.anchoredPosition.y,.01f);Assert.AreEqual(Vector2.zero,Rect("Page").anchoredPosition);
        first.position=start+Vector2.up*120;scroll.OnDrag(first);Assert.Greater(scroll.content.anchoredPosition.y,offset+10);scroll.OnEndDrag(first);
        first.position=start-Vector2.right*PixelWidth*.6f;scroll.OnBeginDrag(first);scroll.OnDrag(first);
        scroll.SendMessage("OnApplicationPause",true);yield return null;
        Assert.AreEqual(0,ui.MenuTab);Assert.AreEqual(Vector2.zero,Rect("Page").anchoredPosition);
        scroll.OnEndDrag(first);Assert.AreEqual(0,ui.MenuTab);
        var group=Rect("Page").GetComponent<CanvasGroup>();Assert.IsTrue(group.blocksRaycasts);Assert.IsTrue(group.interactable);
    }
}
