#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class LobbyPlazaAndBattleModePlayTests
{
    const string LanguageKey="monster-pouch.language";
    static readonly string[] Modes={"duel","bot","friend"};
    static readonly string[] Icons={"duelo","bot","amistosa"};
    static readonly string[] SpanishTitles={"DUELO","CONTRA BOT","CONTRA AMIGO"};
    static readonly string[] EnglishTitles={"DUEL","VS BOT","WITH A FRIEND"};
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    LocalGameUI ui;
    string modeKey,savedLanguage;
    bool hadLanguage,wasSpanish;

    [UnitySetUp] public IEnumerator Load()
    {
        wasSpanish=GameText.Spanish;
        hadLanguage=PlayerPrefs.HasKey(LanguageKey);savedLanguage=PlayerPrefs.GetString(LanguageKey);
        account=new EronyaMapTestAccount(0);
        modeKey="monster-pouch.lobby.mode."+PremiumMapQaAccount.Store().Reload().ProfileId;
        view=new InteractionCaptureGameView();yield return view.Open(393,852);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        float until=Time.realtimeSinceStartup+20;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        ui.CloseModal();ui.OpenHome();yield return null;
        Assert.AreEqual(2,ui.MenuTab);
    }

    [UnityTearDown] public IEnumerator Restore()
    {
        if(ui!=null)ui.CloseModal();
        account?.Dispose();
        if(modeKey!=null)PlayerPrefs.DeleteKey(modeKey);
        GameText.SetLanguage(wasSpanish);
        if(hadLanguage)PlayerPrefs.SetString(LanguageKey,savedLanguage);else PlayerPrefs.DeleteKey(LanguageKey);
        PlayerPrefs.Save();
        view?.RestoreSelection();
        yield return null;
        if(view!=null)yield return view.WaitForRestoration();
    }

    RectTransform Find(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name==name);
    static Rect Bounds(RectTransform parent,RectTransform child)
    {
        var corners=new Vector3[4];child.GetWorldCorners(corners);
        Vector3 min=parent.InverseTransformPoint(corners[0]),max=parent.InverseTransformPoint(corners[2]);
        return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
    }
    static Image Art(RectTransform parent,string path)
    {
        var expected=Resources.Load<Sprite>("MonsterPouch/UI/"+path);Assert.IsNotNull(expected,path);
        var image=parent.GetComponentsInChildren<Image>().Single(i=>i.sprite==expected);
        Assert.IsTrue(image.preserveAspect);Assert.IsFalse(image.raycastTarget);
        Assert.GreaterOrEqual(image.color.a,.9f);
        return image;
    }
    static string Locale=>GameText.Spanish?"es":"en";
    IEnumerator Capture(string name)
    {
        string dir=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(string.IsNullOrWhiteSpace(dir))yield break;
        Directory.CreateDirectory(dir);
        string path=Path.Combine(dir,"qa16-plaza-"+Locale+"-"+name+".png");
        DateTime previous=File.GetLastWriteTimeUtc(path);
        Canvas.ForceUpdateCanvases();view.RepaintForCapture();yield return null;
        ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<90;i++)
        {
            view.RepaintForCapture();yield return null;
            if(i>=2&&File.GetLastWriteTimeUtc(path)>previous&&new FileInfo(path).Length>64)yield break;
        }
        Assert.Fail("Missing capture "+path);
    }

    [UnityTest] public IEnumerator PlayPlazaOffersLinkWithoutChatOrAutomaticSignIn()
    {
        var field=typeof(LocalGameUI).GetField("plazaSimulatePlayEntry",
            System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(field);
        field.SetValue(ui,true);
        int calls=0;
        ui.ConfigureCanonicalLobbyProjection(new string('a',64),token=>{
            calls++;
            return System.Threading.Tasks.Task.FromResult<ICanonicalLobbyProfileBinding>(null);
        });
        Assert.AreEqual(1,calls);
        foreach(bool spanish in new[]{true,false})
        {
            GameText.SetLanguage(spanish);
            ui.OpenHome();yield return new WaitForSecondsRealtime(.45f);
            var button=Find("nav-PLAZA").GetComponent<Button>();
            Assert.IsTrue(button.IsInteractable());
            button.onClick.Invoke();yield return new WaitForSecondsRealtime(.5f);
            Assert.AreEqual(3,ui.MenuTab);
            var entry=Find("Plaza link");
            Assert.IsTrue(entry.GetComponent<Button>().IsInteractable());
            Assert.AreEqual(spanish?"VINCULAR Y ENTRAR":"LINK AND ENTER",entry.GetComponentInChildren<Text>().text);
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Transform>().Any(t=>t.name=="Plaza native"||t.name=="Plaza wallet"));
            Assert.AreEqual(1,calls,"Opening Plaza cannot sign in or repeatedly poll a guest.");
            yield return Capture("access");
        }
        ui.OpenHome();yield return new WaitForSecondsRealtime(.5f);
        Assert.AreEqual(2,ui.MenuTab);
        field.SetValue(ui,false);
    }

    [UnityTest] public IEnumerator PlazaIsEnabledWithoutLockAndSwipesVisitItInBothDirections()
    {
        foreach(bool spanish in new[]{true,false})
        {
            ui.OpenHome();yield return new WaitForSecondsRealtime(.4f);
            GameText.SetLanguage(spanish);ui.RenderPage();yield return null;Canvas.ForceUpdateCanvases();
            var tabs=Find("Menu navigation").GetComponentsInChildren<Button>();
            Assert.AreEqual(5,tabs.Length);Assert.IsTrue(tabs.All(b=>b.IsInteractable()));
            var plaza=(RectTransform)tabs[3].transform;
            Assert.AreEqual("nav-PLAZA",plaza.name);
            var title=plaza.GetComponentsInChildren<Text>().Single();
            Assert.AreEqual("PLAZA",title.text);Assert.GreaterOrEqual(title.color.a,.9f);
            Assert.IsTrue(plaza.GetComponents<CanvasGroup>().All(g=>g.alpha>=.9f));
            Art(plaza,"Lobby/plaza-social");
            Assert.IsFalse(plaza.GetComponentsInChildren<LobbyPictogram>().Any(p=>p.LockFill.HasValue));
            var tap=new PointerEventData(EventSystem.current){
                position=RectTransformUtility.WorldToScreenPoint(null,plaza.TransformPoint(plaza.rect.center))};
            var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(tap,hits);
            Assert.IsTrue(hits.Any(h=>h.gameObject.GetComponentInParent<Button>()==tabs[3]),"Plaza receives real dock taps.");
            tabs[3].onClick.Invoke();yield return new WaitForSecondsRealtime(.4f);
            Assert.AreEqual(3,ui.MenuTab);Assert.AreEqual("plaza",ui.MenuPage);Assert.IsNotNull(Find("Plaza native"));
            tabs=Find("Menu navigation").GetComponentsInChildren<Button>();
            Assert.Greater(((RectTransform)tabs[3].transform).rect.height,((RectTransform)tabs[2].transform).rect.height,"Selected Plaza is raised like the other tabs.");
            ui.OpenHome();yield return new WaitForSecondsRealtime(.4f);
            float drag=ui.CanvasRoot.rect.width*ui.CanvasRoot.GetComponentInParent<Canvas>().scaleFactor*.65f;
            foreach(int target in new[]{3,4,3,2})
            {
                int origin=ui.MenuTab;var delta=(target>origin?Vector2.left:Vector2.right)*drag;
                Assert.IsTrue(ui.BeginMenuSwipe(delta));yield return new WaitForSecondsRealtime(.4f);
                Assert.AreEqual(origin,ui.MenuTab,"Holding never selects Plaza or skips it.");
                Assert.IsNotNull(Find("Menu swipe preview"));
                ui.EndMenuSwipe(delta);yield return new WaitForSecondsRealtime(.55f);
                Assert.AreEqual(target,ui.MenuTab);
                Assert.AreEqual(target==3?"plaza":target==4?"challenges":"home",ui.MenuPage);
                if(target==3)Assert.IsNotNull(Find("Plaza native"));
            }
        }
    }

    [UnityTest] public IEnumerator DarkButtonCentersEveryIconAndTitleWithThePlayButtonGap()
    {
        foreach(bool spanish in new[]{true,false})
        {
            GameText.SetLanguage(spanish);
            for(int i=0;i<Modes.Length;i++)
            {
                // Restore the isolated preference directly. Selecting Duel would start a latency probe.
                PlayerPrefs.SetString(modeKey,Modes[i]);ui.RenderPage();yield return null;Canvas.ForceUpdateCanvases();
                Assert.AreEqual(Modes[i],ui.SelectedLobbyMode);
                var mode=Find("Selected battle mode");var play=Find("BATALLA");
                var text=mode.GetComponentsInChildren<Text>();
                var title=text.Single(t=>t.text==(spanish?SpanishTitles:EnglishTitles)[i]);
                var arrow=Bounds(mode,text.Single(t=>t.text=="▼").rectTransform);
                string path="BoardMenu/"+Icons[i]+"-madera";
                var icon=Bounds(mode,Art(mode,path).rectTransform);
                var word=Bounds(mode,title.rectTransform);
                var playIcon=Bounds(play,Art(play,path).rectTransform);
                var playWord=Bounds(play,play.GetComponentsInChildren<Text>().Single(t=>t.text==GameText.Battle).rectTransform);
                Assert.AreEqual(1,title.cachedTextGenerator.lineCount);
                Assert.That(word.width-title.preferredWidth,Is.InRange(-1f,6f));
                Assert.That(word.xMin-icon.xMax,Is.InRange(7f,11f));
                Assert.AreEqual(playWord.xMin-playIcon.xMax,word.xMin-icon.xMax,.1f);
                Assert.AreEqual(mode.rect.center.x,(word.xMax+icon.xMin)*.5f,.1f);
                Assert.AreEqual(icon.center.y,word.center.y,.1f);
                Assert.GreaterOrEqual(arrow.xMin-word.xMax,7f);
                Assert.LessOrEqual(arrow.xMax,mode.rect.xMax);
                yield return Capture(Modes[i]);
            }
        }
    }

    [UnityTest] public IEnumerator CompactChoicesKeepTheirTitlesAndTheFriendRoomCodeField()
    {
        foreach(bool spanish in new[]{true,false})
        {
            GameText.SetLanguage(spanish);ui.RenderPage();yield return null;
            Find("Selected battle mode").GetComponent<Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(.4f);Canvas.ForceUpdateCanvases();
            var panel=Find("Battle modes").GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Room panel");
            var rows=panel.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("mode-",StringComparison.Ordinal)).ToArray();
            Assert.AreEqual(Modes.Length,rows.Length);Assert.Less(panel.rect.height,450f);
            for(int i=0;i<Modes.Length;i++)
            {
                var row=(RectTransform)rows[i].transform;Assert.AreEqual("mode-"+Modes[i],row.name);
                var title=row.GetComponentsInChildren<Text>().Single();
                Assert.AreEqual((spanish?SpanishTitles:EnglishTitles)[i],title.text);
                Assert.AreEqual(TextAnchor.MiddleLeft,title.alignment);
                var icon=Art(row,"BoardMenu/"+Icons[i]+"-madera");
                Assert.AreEqual(row.rect.center.y,Bounds(row,icon.rectTransform).center.y,.1f);
                Assert.AreEqual(row.rect.center.y,Bounds(row,title.rectTransform).center.y,.1f);
                Assert.LessOrEqual(row.rect.height-icon.rectTransform.rect.height,20f);
                Assert.GreaterOrEqual(Bounds(panel,row).yMin,panel.rect.yMin);
                Assert.IsTrue(rows[i].IsInteractable());
            }
            yield return Capture("selector");
            rows[2].onClick.Invoke();yield return null;
            Assert.AreEqual("friend",ui.SelectedLobbyMode);
            Find("BATALLA").GetComponent<Button>().onClick.Invoke();yield return null;
            Assert.IsNotNull(Find("Online room"));
            ui.ShowJoinRoom();yield return null;
            var field=Find("Room code input").GetComponent<InputField>();
            Assert.IsTrue(field.IsInteractable());Assert.AreEqual(6,field.characterLimit);
            field.text="abc123";Assert.AreEqual("ABC123",field.text);
            ui.CloseModal();yield return null;
        }
    }
}
#endif
