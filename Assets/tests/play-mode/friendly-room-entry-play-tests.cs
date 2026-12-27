#if UNITY_EDITOR && !ERONYA_BOT_BETA
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class FriendlyRoomEntryPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    const string LanguageKey="monster-pouch.language";
    LocalGameUI ui;
    OnlineRoom online;
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    string modeKey,savedLanguage;
    bool hadLanguage,wasSpanish;

    [UnitySetUp] public IEnumerator Setup()
    {
        wasSpanish=GameText.Spanish;
        hadLanguage=PlayerPrefs.HasKey(LanguageKey);savedLanguage=PlayerPrefs.GetString(LanguageKey);
        account=new EronyaMapTestAccount(0);
        modeKey="monster-pouch.lobby.mode."+PremiumMapQaAccount.Store().Reload().ProfileId;
        view=new InteractionCaptureGameView();yield return view.Open(393,852);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        online=(OnlineRoom)typeof(LocalGameUI).GetField("online",Hidden).GetValue(ui);
        float until=Time.realtimeSinceStartup+20;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        ui.CloseModal();ui.OpenHome();yield return null;
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(online!=null)typeof(OnlineRoom).GetProperty("Busy").SetValue(online,false);
        if(ui!=null)ui.CloseModal();
        account?.Dispose();
        if(modeKey!=null)PlayerPrefs.DeleteKey(modeKey);
        GameText.SetLanguage(wasSpanish);
        if(hadLanguage)PlayerPrefs.SetString(LanguageKey,savedLanguage);else PlayerPrefs.DeleteKey(LanguageKey);
        PlayerPrefs.Save();
        view?.RestoreSelection();yield return null;
        if(view!=null)yield return view.WaitForRestoration();
    }

    [UnityTest] public IEnumerator ChoosingFriendImmediatelyShowsCodeJoinAndCreateInBothLanguagesAndViewports()
    {
        foreach(var size in new[]{new Vector2Int(393,852),new Vector2Int(1280,720)})
        {
            yield return Resize(size);
            foreach(bool spanish in new[]{true,false})
            {
                GameText.SetLanguage(spanish);ui.RenderPage();yield return null;
                var selector=Find("Selected battle mode").GetComponent<Button>();Assert.IsTrue(selector.IsInteractable());
                selector.onClick.Invoke();yield return null;
                var friend=Find("mode-friend").GetComponent<Button>();Assert.IsTrue(friend.IsInteractable());
                friend.onClick.Invoke();yield return null;
                Assert.AreEqual("friend",ui.SelectedLobbyMode);
                AssertEntry();AssertNoConnection();
                yield return Capture(size,spanish);
                ui.CloseModal();yield return null;
                // Battle must retain the same direct entry after selection or reload.
                Find("BATALLA").GetComponent<Button>().onClick.Invoke();yield return null;
                AssertEntry();AssertNoConnection();ui.CloseModal();yield return null;
            }
        }
    }

    [UnityTest] public IEnumerator AndroidImeKeepsBothRoomButtonsVisibleAndReturnsToRest()
    {
        GameText.SetLanguage(true);ui.OpenOnline();yield return null;
        Canvas.ForceUpdateCanvases();
        var panel=Find("Room panel").GetComponent<RectTransform>();
        var start=panel.anchoredPosition;
        var input=Find("Room code input").GetComponent<InputField>();input.text="ab12cd";
        var position=typeof(LocalGameUI).GetMethod("PositionFriendlyRoom",Hidden);
        var corners=new Vector3[4];
        foreach(float ratio in new[]{390f/900f,.48f,.53f})
        {
            float keyboard=Screen.height*ratio;
            position.Invoke(ui,new object[]{keyboard,.5f});Canvas.ForceUpdateCanvases();
            Assert.Greater(panel.anchoredPosition.y,start.y);
            foreach(var button in new[]{ActionButton("UNIRSE"),ActionButton("CREAR SALA")})
            {
                Assert.IsTrue(button.IsInteractable());var box=(RectTransform)button.transform;
                box.GetWorldCorners(corners);
                Assert.Greater(RectTransformUtility.WorldToScreenPoint(null,corners[0]).y,keyboard+2);
            }
            panel.GetWorldCorners(corners);
            Assert.LessOrEqual(RectTransformUtility.WorldToScreenPoint(null,corners[1]).y,Screen.safeArea.yMax);
            position.Invoke(ui,new object[]{0f,.5f});
            Assert.AreEqual(start,panel.anchoredPosition);
            Assert.AreEqual("AB12CD",input.text);
        }
        AssertNoConnection();
    }

    [UnityTest] public IEnumerator CodeValidationClipboardAndBusyStateKeepBothActionsOnTheSameScreen()
    {
        GameText.SetLanguage(true);ui.ShowJoinRoom();yield return null;
        AssertEntry();var input=Find("Room code input").GetComponent<InputField>();
        var join=ActionButton("UNIRSE");var create=ActionButton("CREAR SALA");
        Assert.IsFalse(input.isFocused,"Opening friend rooms must not summon the mobile keyboard.");
        Assert.AreEqual(6,input.characterLimit);
        Assert.AreEqual(InputField.LineType.SingleLine,input.lineType);
        Assert.AreEqual(TouchScreenKeyboardType.ASCIICapable,input.keyboardType);
        // The editor getter hardcodes true on Windows. Inspect the setting read by Android.
        var mobileSetting=typeof(InputField).GetField("m_HideMobileInput",Hidden);
        Assert.IsNotNull(mobileSetting);
        Assert.IsFalse((bool)mobileSetting.GetValue(input));
        Assert.IsFalse(join.IsInteractable());Assert.IsTrue(create.IsInteractable());
        input.text="ab12";Assert.IsFalse(join.IsInteractable());
        // Even a programmatic invalid submit cannot reach the service gate.
        join.onClick.Invoke();yield return null;AssertNoConnection();AssertEntry();
        input.text="ab12cd";Assert.AreEqual("AB12CD",input.text);
        Assert.IsTrue(join.IsInteractable());Assert.IsTrue(create.IsInteractable());
        string clipboard=GUIUtility.systemCopyBuffer;
        try
        {
            GUIUtility.systemCopyBuffer=" z9-xy01 ";ActionButton("PEGAR").onClick.Invoke();
            Assert.AreEqual("Z9XY01",input.text);Assert.IsTrue(join.IsInteractable());
            ActionButton("COPIAR").onClick.Invoke();Assert.AreEqual("Z9XY01",GUIUtility.systemCopyBuffer);
        }
        finally{GUIUtility.systemCopyBuffer=clipboard;}
        Assert.AreEqual('\0',input.onValidateInput("",0,'ñ'));
        Assert.AreEqual('A',input.onValidateInput("",0,'a'));
        typeof(OnlineRoom).GetProperty("Busy").SetValue(online,true);
        typeof(LocalGameUI).GetMethod("RefreshOnlineRoom",Hidden).Invoke(ui,null);
        Assert.IsFalse(join.IsInteractable());Assert.IsFalse(create.IsInteractable());Assert.IsFalse(input.IsInteractable());
        typeof(OnlineRoom).GetProperty("Busy").SetValue(online,false);
        typeof(LocalGameUI).GetMethod("RefreshOnlineRoom",Hidden).Invoke(ui,null);
        Assert.IsTrue(join.IsInteractable());Assert.IsTrue(create.IsInteractable());Assert.IsTrue(input.IsInteractable());
        AssertNoConnection();
    }

    [UnityTest] public IEnumerator OldDuelMessagesAreHiddenAndFriendlyFailuresKeepTheEnteredCode()
    {
        foreach(bool spanish in new[]{true,false})
        {
            GameText.SetLanguage(spanish);
            // Simulate the existing room's events; no request reaches UGS or Relay.
            typeof(OnlineRoom).GetMethod("SetErrorStatus",Hidden).Invoke(online,
                new object[]{"No se pudo buscar un rival. Comprueba tu conexión e inténtalo de nuevo.",true});
            ui.OpenOnline();yield return null;
            AssertEntry();
            var input=Find("Room code input").GetComponent<InputField>();input.text="ab12cd";
            Assert.AreEqual("",FriendlyStatus());
            Assert.AreEqual("join",typeof(LocalGameUI).GetField("roomView",Hidden).GetValue(ui));
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Transient error notice"));
            typeof(LocalGameUI).GetField("friendlyRoomAttempt",Hidden).SetValue(ui,true);
            string invalid="El código debe tener 6 letras o números.";
            typeof(OnlineRoom).GetMethod("SetErrorStatus",Hidden).Invoke(online,new object[]{invalid,false});
            Assert.AreEqual(GameText.Resolve(invalid),FriendlyStatus());
            Assert.AreEqual("AB12CD",input.text);Assert.IsTrue(ActionButton("UNIRSE").IsInteractable());
            input.text="xy9876";Assert.AreEqual("",FriendlyStatus());
            typeof(LocalGameUI).GetField("friendlyRoomAttempt",Hidden).SetValue(ui,true);
            typeof(OnlineRoom).GetProperty("Mode").SetValue(online,OnlineRoomMode.CasualBeta);
            string failure="No se pudo abrir la sala. Comprueba el código y tu conexión e inténtalo de nuevo.";
            typeof(OnlineRoom).GetMethod("Fail",Hidden).Invoke(online,new object[]{failure});yield return null;
            Assert.AreSame(input,Find("Room code input").GetComponent<InputField>(),"A failed connection must not rebuild the input.");
            Assert.AreEqual("XY9876",input.text);Assert.AreEqual(GameText.Resolve(failure),FriendlyStatus());
            Assert.IsTrue(ActionButton("UNIRSE").IsInteractable());Assert.IsTrue(ActionButton("CREAR SALA").IsInteractable());
            AssertNoConnection();ui.CloseModal();yield return null;
            ui.OpenOnline();yield return null;Assert.AreEqual("",FriendlyStatus());ui.CloseModal();yield return null;
        }
    }

    [UnityTest] public IEnumerator MissingAccountOffersLinkAndDismissalAllowsFriendlyWithoutReenteringQueue()
    {
        var oldFactory=online.CanonicalSessionFactory;
        int calls=0;
        try
        {
            Assert.IsTrue(online.AuthorityConfigured);
            online.CanonicalSessionFactory=cancel=>
            {
                calls++;
                return System.Threading.Tasks.Task.FromException<OnlineCanonicalDuelSession>(
                    new MonsterPouch.Local.Accounts.EronyaAccountException("online-authentication-required"));
            };
            ui.OpenAutomaticDuel();
            for(int i=0;i<60&&online.DuelState!=AutomaticDuelState.Failed;i++)yield return null;
            yield return null;
            Assert.AreEqual(1,calls);
            Assert.AreEqual("play_games_link_required",online.DuelFailureCode);
            Assert.IsFalse(online.DuelPending);
            var modal=Find("Automatic duel");
            Assert.IsTrue(modal.GetComponentsInChildren<Text>().Any(t=>t.text==(GameText.Spanish?"VINCULAR Y JUGAR":"LINK AND PLAY")));
            Assert.IsFalse(modal.GetComponentsInChildren<Text>().Any(t=>t.text=="REINTENTAR"||t.text=="RETRY"));
            typeof(LocalGameUI).GetMethod("CancelDuelSearch",Hidden).Invoke(ui,null);yield return null;
            Assert.AreEqual(AutomaticDuelState.Idle,online.DuelState);
            ui.OpenOnline();yield return null;AssertEntry();AssertNoConnection();Assert.AreEqual(1,calls);
        }
        finally{online.CanonicalSessionFactory=oldFactory;}
    }

    RectTransform Find(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name==name);
    Button ActionButton(string text)=>Find("Online room").GetComponentsInChildren<Button>()
        .Single(b=>b.GetComponentsInChildren<Text>().Any(t=>t.text==GameText.Resolve(text)));
    string FriendlyStatus()=>(string)typeof(LocalGameUI).GetProperty("FriendlyRoomStatusText",Hidden).GetValue(ui);
    void AssertEntry()
    {
        var root=Find("Online room");var panel=root.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Room panel");
        Assert.Less(panel.rect.height,400);
        Assert.IsTrue(root.GetComponentsInChildren<Text>().Any(t=>t.text==GameText.Resolve("SALA DE AMIGOS")));
        Assert.IsNotNull(Find("Room code input").GetComponent<InputField>());
        AssertInsideScreen(Find("Room code input"));
        foreach(string title in new[]{"UNIRSE","CREAR SALA"})
        {
            var button=ActionButton(title);Assert.IsTrue(button.gameObject.activeInHierarchy);
            AssertInsideScreen((RectTransform)button.transform);
            Assert.GreaterOrEqual(((RectTransform)button.transform).rect.height,60);
        }
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Join room"||r.name=="Automatic duel"));
    }
    void AssertNoConnection()
    {
        Assert.IsFalse(online.Active);Assert.IsFalse(online.Busy);Assert.IsFalse(online.DuelPending);Assert.IsFalse(ui.Match.IsOnline);
        Assert.IsNull(typeof(OnlineRoom).GetField("manager",Hidden).GetValue(online));
        Assert.IsNull(typeof(OnlineRoom).GetField("duelDirectory",Hidden).GetValue(online));
    }
    static void AssertInsideScreen(RectTransform target)
    {
        var corners=new Vector3[4];target.GetWorldCorners(corners);
        foreach(var corner in corners)
        {
            var pixel=RectTransformUtility.WorldToScreenPoint(null,corner);
            Assert.That(pixel.x,Is.InRange(-1f,Screen.width+1f),target.name);
            Assert.That(pixel.y,Is.InRange(-1f,Screen.height+1f),target.name);
        }
    }
    IEnumerator Resize(Vector2Int size)
    {
        var preview=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        preview.GetMethod("Resize").Invoke(null,new object[]{size.x+"x"+size.y});
        for(int i=0;i<120&&(Screen.width!=size.x||Screen.height!=size.y);i++)yield return null;
        Assert.AreEqual(size,new Vector2Int(Screen.width,Screen.height));yield return null;yield return null;
    }
    IEnumerator Capture(Vector2Int size,bool spanish)
    {
        string directory=Environment.GetEnvironmentVariable("MONSTER_POUCH_LOBBY_CAPTURES");
        if(string.IsNullOrWhiteSpace(directory))yield break;
        Directory.CreateDirectory(directory);
        string path=Path.Combine(directory,"qa44-friend-"+(spanish?"es":"en")+"-"+size.x+"x"+size.y+".png");
        DateTime previous=File.GetLastWriteTimeUtc(path);
        Canvas.ForceUpdateCanvases();view.RepaintForCapture();yield return null;ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<90;i++)
        {
            view.RepaintForCapture();yield return null;
            if(i>=2&&File.GetLastWriteTimeUtc(path)>previous&&new FileInfo(path).Length>64)yield break;
        }
        Assert.Fail("Missing friend room capture "+path);
    }
}
#endif
