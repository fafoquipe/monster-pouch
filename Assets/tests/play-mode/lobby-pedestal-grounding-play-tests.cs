using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Small batches keep each native scene/capture scope below the runner's timeout.
// Source floor lines were reviewed in the nine approved clean background PNGs.
public sealed class LobbyPedestalGroundingPlayTests
{
    static readonly string[][] Groups={new[]{"classic","lounge","casino-night"},new[]{"naturalis","aquarion","geothar"},new[]{"volkanar","aireola","royal"}};
    InteractionCaptureGameView view;LobbyArtworkReviewAccount account;LocalGameUI ui;bool oldPlayback;
    [SetUp] public void Setup(){oldPlayback=LobbyAnimationDirector.PlaybackEnabled;LobbyAnimationDirector.PlaybackEnabled=false;}
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.CloseModal();ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);ui=null;}
        yield return null;
        account?.Dispose();account=null;LobbyAnimationDirector.PlaybackEnabled=oldPlayback;
        view?.RestoreSelection();yield return null;if(view!=null)yield return view.WaitForRestoration();
    }
    [UnityTest,Timeout(300000)] public IEnumerator Phone540GroupA(){yield return Capture(540,960,0);}
    [UnityTest,Timeout(300000)] public IEnumerator Phone540GroupB(){yield return Capture(540,960,1);}
    [UnityTest,Timeout(300000)] public IEnumerator Phone540GroupC(){yield return Capture(540,960,2);}
    [UnityTest,Timeout(300000)] public IEnumerator Tall1080GroupA(){yield return Capture(1080,2400,0);}
    [UnityTest,Timeout(300000)] public IEnumerator Tall1080GroupB(){yield return Capture(1080,2400,1);}
    [UnityTest,Timeout(300000)] public IEnumerator Tall1080GroupC(){yield return Capture(1080,2400,2);}
    [UnityTest,Timeout(300000)] public IEnumerator Tablet768GroupA(){yield return Capture(768,1024,0);}
    [UnityTest,Timeout(300000)] public IEnumerator Tablet768GroupB(){yield return Capture(768,1024,1);}
    [UnityTest,Timeout(300000)] public IEnumerator Tablet768GroupC(){yield return Capture(768,1024,2);}
    static float FloorTop(string id)
    {
        // Top-left normalized coordinates in the source artwork, at the central
        // clear foreground after the last stair/rail. This is not viewport y.
        switch(id)
        {
            case "classic":return 0.581f;case "lounge":return 0.570f;case "casino-night":return 0.519f;
            case "naturalis":return 0.569f;case "aquarion":return 0.591f;case "geothar":return 0.629f;
            case "volkanar":return 0.551f;case "aireola":return 0.496f;case "royal":return 0.625f;
            default:throw new ArgumentException(id);
        }
    }
    static string BackgroundGuid(string id)
    {
        switch(id)
        {
            case "classic":return "4d1d66003a2452deaa1ee54cd59777b7";
            case "lounge":return "54953948200456d68e92e84b7e3a7dfa";
            case "casino-night":return "1bad555c374e5b10a6cf66c21632629b";
            case "naturalis":return "15e0aa7ef51f50929340fbdb619cabfa";
            case "aquarion":return "ee290eb4b9ab5c65ae5d1c67820f3689";
            case "geothar":return "4d2060d195155f99aac49e136a61129e";
            case "volkanar":return "1aabd5cb11d45c2e890bdde5d12576a5";
            case "aireola":return "89b4d023fded5048b6c4e6aec91653ff";
            case "royal":return "1b355bd8a57b5efebb9da2d9c25c9dce";
            default:throw new ArgumentException(id);
        }
    }
    static Rect ScreenBounds(RectTransform r)
    {
        var corners=new Vector3[4];r.GetWorldCorners(corners);
        return Rect.MinMaxRect(corners.Min(p=>p.x),corners.Min(p=>p.y),corners.Max(p=>p.x),corners.Max(p=>p.y));
    }
    IEnumerator Capture(int width,int height,int group)
    {
        account=new LobbyArtworkReviewAccount();view=new InteractionCaptureGameView();yield return view.Open(width,height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        float ready=Time.realtimeSinceStartup+40;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<ready)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        account.AssertReady(ui);
        foreach(string id in Groups.SelectMany(g=>g))
            Assert.IsTrue(ui.CanSelectTrophyBoard(CardTableTheme.FromMapId(id)),id+" is available to the isolated artwork-review account");
        string folder=Path.Combine(Environment.GetEnvironmentVariable("MONSTER_POUCH_PEDESTAL_CAPTURES")??Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs/local-validation/pedestal-grounding"),DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-"+width+"x"+height+"-group"+group);
        Directory.CreateDirectory(folder);
        foreach(string id in Groups[group])
        {
            LobbyThemeSelection.Select(id);ui.CloseModal();ui.OpenHome();ui.RenderPage();yield return null;yield return null;
            // A cosmetic change swaps/rebuilds the page under the iris. Measure
            // the completed map, not a page that its pending callback will retire.
            float settled=Time.realtimeSinceStartup+20;
            while(ui.MapTransitionActive&&Time.realtimeSinceStartup<settled)yield return null;
            Assert.IsFalse(ui.MapTransitionActive,id+" map transition completed before measuring");
            yield return null;Canvas.ForceUpdateCanvases();
            Assert.AreEqual(id,LobbyThemeSelection.Id,"Measure the requested map, never its access fallback.");
            var art=LobbyArtwork.Find(id);Assert.IsNotNull(art);
            Assert.AreEqual(FloorTop(id),art.BackgroundFloorStart,.00001f,"Calibration must match the measured active background.");
#if UNITY_EDITOR
            Assert.AreEqual(BackgroundGuid(id),UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(art.Background)),"Floor calibration belongs to this specific artwork.");
#endif
            var pedestal=ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Home character pedestal");
            var background=ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Painted lobby artwork");
            Assert.AreSame(art.Pedestal,pedestal.sprite,id+" rendered pedestal identity");
            Assert.AreSame(art.Background,background.sprite,id+" rendered background identity");
            var ground=ui.CanvasRoot.GetComponentsInChildren<LobbyPedestalContactShadow>().Single();
            var hero=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Choose featured Monster");
            var controls=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Selected battle mode");
            var frame=ScreenBounds(pedestal.rectTransform);var backdrop=ScreenBounds(background.rectTransform);var shadow=ScreenBounds(ground.rectTransform);var figure=ScreenBounds(hero);
            var foot=new Vector2(Mathf.Lerp(frame.xMin,frame.xMax,art.PedestalFootAnchor.x),Mathf.Lerp(frame.yMax,frame.yMin,art.PedestalFootAnchor.y));
            TestContext.WriteLine(id+" pedestal="+frame+"; hero="+figure+"; paintedFoot="+foot+
                "; anchor="+art.PedestalFootAnchor+"; canvasScale="+hero.GetComponentInParent<Canvas>().scaleFactor);
            Assert.Less(Vector2.Distance(foot,new Vector2(figure.center.x,figure.yMin)),1f,id+" feet remain on the painted surface");
            var drawing=hero.GetComponentsInChildren<LobbyFrameGraphic>().Single();
            // Breathing deforms the drawing about its fixed foot, never the
            // interaction rectangle or the pedestal registration.
            foreach(float sample in new[]{0f,.25f,.5f,1f,2f,3f,5f,8f})
            {
                drawing.SamplePlayableIdle(sample);
                var drawnFoot=(Vector2)drawing.rectTransform.TransformPoint(drawing.FootAnchor);
                Assert.Less(Vector2.Distance(foot,drawnFoot),1f,id+" breathing foot contact at "+sample+"s");
            }
            Assert.AreEqual(new Vector2(224,230),hero.sizeDelta,id+" preserve approved character bounds");
            var navigation=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Navigation");
            Assert.LessOrEqual(backdrop.yMin,ScreenBounds(navigation).yMax+.6f,"Backdrop must cover every pixel above navigation.");
            float back=(backdrop.yMax-shadow.yMax)/backdrop.height;
            float center=(backdrop.yMax-shadow.center.y)/backdrop.height;
            float front=(backdrop.yMax-shadow.yMin)/backdrop.height;
            File.WriteAllText(Path.Combine(folder,id+"-geometry.txt"),"source floor top="+FloorTop(id)+"; footprint back="+back+"; center="+center+"; front="+front+"; pedestal="+frame+"; shadow="+shadow+"; background="+backdrop);
            // Validate the back of the whole footprint, not just the bottom of
            // the image: the base must sit in the foreground floor, not on stairs.
            Assert.GreaterOrEqual(back+.004f,FloorTop(id),id+" ground footprint lies on the source floor after cover framing");
            Assert.Greater(shadow.yMin,ScreenBounds(controls).yMax+4,id+" shadow clears the battle controls");
            Assert.IsFalse(ground.raycastTarget);Assert.IsTrue(pedestal.preserveAspect);
            string path=Path.Combine(folder,id+".png");ScreenCapture.CaptureScreenshot(path);float deadline=Time.realtimeSinceStartup+20;
            do{yield return null;}while((!File.Exists(path)||new FileInfo(path).Length<24)&&Time.realtimeSinceStartup<deadline);
            Assert.IsTrue(File.Exists(path),path);var png=File.ReadAllBytes(path);Assert.Greater(png.Length,24);
            Assert.AreEqual(width,(png[16]<<24)|(png[17]<<16)|(png[18]<<8)|png[19]);
            Assert.AreEqual(height,(png[20]<<24)|(png[21]<<16)|(png[22]<<8)|png[23]);
        }
    }
}

// Uses the existing development-only AllContent store in a new temporary root.
// Trophy wins alone do not own the first-week Playground or paid map cosmetics.
// Preserve the prior account's directories, preference scope and legacy values.
sealed class LobbyArtworkReviewAccount : IDisposable
{
    const BindingFlags Hidden=BindingFlags.Static|BindingFlags.NonPublic;
    static readonly string[] Keys={CardTableTheme.PreferenceKey,CardTableTheme.LobbyPreferenceKey,
        "monster-pouch.progress.v1","monster-pouch.decks.v1","monster-pouch.monster","monster-pouch.whelps"};
    readonly PropertyInfo[] overrides;
    readonly FieldInfo scopeField;
    readonly string[] oldDirectories,values;
    readonly bool[] present;
    readonly string oldScope,root;
    string reviewScope;

    public LobbyArtworkReviewAccount()
    {
        overrides=new[]{"GuestProfileDirectoryOverride","ProgressionDirectoryOverride","DeckDirectoryOverride","DevelopmentPersistentDirectoryOverride"}
            .Select(n=>typeof(LocalGameUI).GetProperty(n,Hidden)).ToArray();
        scopeField=typeof(LocalAccountPreferences).GetField("DevelopmentScope",Hidden);
        if(overrides.Any(p=>p==null)||scopeField==null)
            Assert.Ignore("The isolated AllContent artwork account requires an editor or development test player.");
        foreach(var old in Object.FindObjectsByType<LocalGameUI>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {old.gameObject.SetActive(false);Object.Destroy(old.gameObject);}
        oldDirectories=overrides.Select(p=>(string)p.GetValue(null)).ToArray();
        oldScope=(string)scopeField.GetValue(null);
        values=Keys.Select(PlayerPrefs.GetString).ToArray();present=Keys.Select(PlayerPrefs.HasKey).ToArray();
        root=Path.Combine(Path.GetTempPath(),"EronyaLobbyArtworkQa",Guid.NewGuid().ToString("N"));
        Assert.IsTrue(Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.Combine(Path.GetTempPath(),"EronyaLobbyArtworkQa"))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));
        foreach(var property in overrides)property.SetValue(null,null);
        overrides[3].SetValue(null,root);
    }
    public void AssertReady(LocalGameUI ui)
    {
        var profile=(LocalGuestProfile)typeof(LocalGameUI).GetField("guestProfile",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
        Assert.IsNotNull(profile);Assert.IsTrue(AndroidDeveloperContent.IsUnlocked(profile),"Review uses the real isolated AllContent path.");
        reviewScope=(string)scopeField.GetValue(null);
        Assert.AreEqual(profile.ProfileId,reviewScope,"Map preferences belong to this review profile.");
        Assert.AreEqual(root,overrides[3].GetValue(null));
    }
    public void Dispose()
    {
        for(int i=0;i<overrides.Length;i++)overrides[i].SetValue(null,oldDirectories[i]);
        scopeField.SetValue(null,oldScope);
        if(!string.IsNullOrEmpty(reviewScope))foreach(string key in Keys)
            PlayerPrefs.DeleteKey("monster-pouch.development."+reviewScope+"."+key);
        for(int i=0;i<Keys.Length;i++)
            if(present[i])PlayerPrefs.SetString(Keys[i],values[i]);else PlayerPrefs.DeleteKey(Keys[i]);
        PlayerPrefs.Save();
    }
}
