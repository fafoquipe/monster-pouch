using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Progression;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class FactionTrophyRoutePlayTests
{
    static readonly PropertyInfo[] Overrides=new[]{"GuestProfileDirectoryOverride","ProgressionDirectoryOverride","DeckDirectoryOverride"}.Select(n=>typeof(LocalGameUI).GetProperty(n,BindingFlags.Static|BindingFlags.NonPublic)).ToArray();
    InteractionCaptureGameView captureView;
    string root;string[] previous;LocalGameUI ui;bool spanish,hadLanguage;string language;
    LocalGuestProfileStore Store=>new LocalGuestProfileStore(Path.Combine(root,"Guest"));
    [UnitySetUp] public IEnumerator Setup()
    {
        root=Path.Combine(Path.GetTempPath(),"MonsterPouchFactionRouteTests",Guid.NewGuid().ToString("N"));previous=Overrides.Select(p=>(string)p.GetValue(null)).ToArray();
        for(int i=0;i<Overrides.Length;i++)Overrides[i].SetValue(null,Path.Combine(root,new[]{"Guest","Progress","Decks"}[i]));
        spanish=GameText.Spanish;hadLanguage=PlayerPrefs.HasKey("monster-pouch.language");language=PlayerPrefs.GetString("monster-pouch.language");GameText.SetLanguage(true);
        captureView=new InteractionCaptureGameView();if(TestContext.CurrentContext.Test.MethodName==nameof(Qa15GuestPouchOpensWithFirstPress))
        {
            Store.OpenOrCreate(false);
            var catalogue=Resources.Load<MonsterPouch.Gameplay.Match.MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
            Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,Store.ChooseStarter(catalogue,"cael"));
        }
        else Store.OpenOrCreate(true);
        yield return captureView.Open();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+15;while(LoadingArtworkScreen.IsBlocking&&Time.realtimeSinceStartup<deadline)yield return null;Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.CloseModal();ui.Match.Menu();ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);}yield return null;
        for(int i=0;i<Overrides.Length;i++)Overrides[i].SetValue(null,previous[i]);
        GameText.SetLanguage(spanish);if(hadLanguage)PlayerPrefs.SetString("monster-pouch.language",language);else PlayerPrefs.DeleteKey("monster-pouch.language");PlayerPrefs.Save();
        captureView.RestoreSelection();yield return captureView.WaitForRestoration();
        string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchFactionRouteTests"))+Path.DirectorySeparatorChar;
        string target=Path.GetFullPath(root);Assert.IsTrue(target.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));if(Directory.Exists(target))Directory.Delete(target,true);
    }
    IEnumerator Capture(string name)
    {
        yield return new WaitForEndOfFrame();string directory=Environment.GetEnvironmentVariable("MONSTER_POUCH_FACTION_ROUTE_CAPTURES");
        if(string.IsNullOrEmpty(directory))directory=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","faction-route");
        Directory.CreateDirectory(directory);string path=Path.Combine(directory,name+".png");ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<45;i++){yield return null;if(i>1&&File.Exists(path)&&new FileInfo(path).Length>64)break;}
        Assert.IsTrue(File.Exists(path)&&new FileInfo(path).Length>64,path);TestContext.WriteLine("Native faction route capture: "+path);
    }
    sealed class ClaimProfile : ICanonicalLobbyProfileBinding, ICanonicalRoadBinding
    {
        public string UserId=>"ugs:RoadFixture";
        public bool IsCurrent{get;set;}=true;
        public event Action Revoked { add{} remove{} }
        public int Attempts,Reads;
        public OnlineCanonicalProfile Value;
        public readonly TaskCompletionSource<CanonicalRoadState> List=new TaskCompletionSource<CanonicalRoadState>();
        public readonly TaskCompletionSource<CanonicalRoadClaim> Paid=new TaskCompletionSource<CanonicalRoadClaim>();
        public Task<OnlineCanonicalProfile> ReadAsync(CancellationToken cancel){Reads++;return Task.FromResult(Value);}
        public Task<CanonicalRoadState> ReadRoadAsync(CancellationToken cancel)=>List.Task;
        public Task<CanonicalRoadClaim> ClaimRoadAsync(string id,CancellationToken cancel){Attempts++;return Paid.Task;}
        public void Dispose(){}
    }
    static T BuildRoad<T>(params object[] args)=>(T)Activator.CreateInstance(typeof(T),BindingFlags.Instance|BindingFlags.NonPublic,null,args,null);
    static OnlineCanonicalProfile Ledger(long revision,long earth,long cups=100,long highest=350,long sun=25,string[] characters=null)=>BuildRoad<OnlineCanonicalProfile>(
        new object(),"fixture-profile:"+revision,"ugs:RoadFixture",new string('a',64),revision,cups,highest,earth,sun,0L,
        characters??new[]{"cael"},Array.Empty<OnlineCanonicalAbilityAccess>(),3,19,Array.Empty<string>(),Array.Empty<string>(),null,new string('b',64),null);
    ClaimProfile BindRoad(long cups=100,long highest=350)
    {
        var binding=new ClaimProfile{Value=Ledger(12,75,cups,highest)};
        ui.ConfigureCanonicalLobbyProjection(new string('a',64),_=>Task.FromResult<ICanonicalLobbyProfileBinding>(binding));
        return binding;
    }
    [UnityTest] public IEnumerator Qa15OneTapWhileLoadingAppliesOnlyOnceAndSurvivesReopen()
    {
        ui.OpenHome();yield return null;
        var binding=BindRoad();yield return null;
        ui.OpenProgressionRoad();yield return null;
        var screen=Object.FindFirstObjectByType<ProgressionRoadScreen>();Assert.NotNull(screen);
        const string id="road-v1-0100";
        var claim=screen.GetComponentsInChildren<Button>().Single(b=>b.name=="Claim "+id);
        claim.onClick.Invoke();claim.onClick.Invoke();
        Assert.AreEqual(1,binding.Attempts);Assert.IsFalse(claim.interactable);
        Assert.AreEqual(75L,ui.CanonicalLobbyProjection.Profile.Earthkens);
        binding.Value=Ledger(13,575);
        binding.Paid.SetResult(BuildRoad<CanonicalRoadClaim>(binding.Value,id,null,"earthkens",500L,true));
        yield return null;yield return null;
        binding.List.SetResult(BuildRoad<CanonicalRoadState>(binding.UserId,12L,350L,Array.Empty<string>()));
        yield return null;
        Assert.AreEqual(RoadRewardStatus.Claimed,screen.State.Rewards.Single(r=>r.Id==id).Status);
        Assert.AreEqual(575L,ui.CanonicalLobbyProjection.Profile.Earthkens);
        Assert.False(screen.GetComponentsInChildren<Button>().Any(b=>b.name=="Claim "+id&&b.interactable));
        screen.Close();ui.OpenProgressionRoad();yield return null;
        var again=Object.FindFirstObjectByType<ProgressionRoadScreen>();
        Assert.AreEqual(RoadRewardStatus.Claimed,again.State.Rewards.Single(r=>r.Id==id).Status);
        Assert.AreEqual(1,binding.Attempts);Assert.AreEqual(100L,again.State.Trophies);
    }
    static Button RoadButton(ProgressionRoadScreen screen,string name)
        =>screen.GetComponentsInChildren<Button>().Single(b=>b.name==name);
    static Text RoadText(ProgressionRoadScreen screen,string name)
        =>screen.GetComponentsInChildren<Text>().Single(t=>t.name==name);

    [UnityTest] public IEnumerator Qa20SkinPeakCannotPayAheadAndPastClaimsOnlyShowANotice()
    {
        ui.OpenHome();yield return null;
        var binding=BindRoad(180,1800);yield return null;
        ui.OpenProgressionRoad();yield return null;
        var screen=Object.FindFirstObjectByType<ProgressionRoadScreen>();
        Assert.AreEqual(3,screen.GetComponentsInChildren<Button>().Count(b=>b.name.StartsWith("Claim ")));
        RoadButton(screen,"Inspect road-v1-0200").onClick.Invoke();
        Assert.AreEqual("BLOQUEADO",RoadText(screen,"Selected reward status").text);
        Assert.That(RoadText(screen,"Selected reward threshold").text,Does.Contain("20"));
        Assert.AreEqual(0,binding.Attempts);
        binding.List.SetResult(BuildRoad<CanonicalRoadState>(binding.UserId,12L,1800L,new[]{"road-v1-0050","road-v1-0200"}));
        yield return null;yield return null;
        Assert.AreEqual(2,screen.GetComponentsInChildren<Image>().Count(i=>i.name=="Claimed"));
        RoadButton(screen,"Inspect road-v1-0200").onClick.Invoke();
        Assert.AreEqual("RECLAMADO",RoadText(screen,"Selected reward status").text);
        Assert.IsFalse(screen.GetComponentsInChildren<Transform>().Any(t=>t.name=="Reward information"||t.name=="Road reward receipt"));
        Assert.AreEqual(0,binding.Attempts);Assert.AreEqual(75,ui.CanonicalLobbyProjection.Profile.Earthkens);
        Assert.AreEqual(25,ui.CanonicalLobbyProjection.Profile.Sunkens);
    }
    [UnityTest] public IEnumerator Qa20SingleTapOpensCaseAndShowsActualSunBalanceEvenAfterLateList()
    {
        ui.OpenHome();yield return null;
        var binding=BindRoad(200,1800);yield return null;
        ui.OpenProgressionRoad();yield return null;
        var screen=Object.FindFirstObjectByType<ProgressionRoadScreen>();
        const string id="road-v1-0200";
        var claim=RoadButton(screen,"Claim "+id);
        claim.onClick.Invoke();claim.onClick.Invoke();
        Assert.AreEqual(1,binding.Attempts);
        Assert.IsNull(screen.GetComponentInChildren<CaseOpeningController>());
        binding.Value=Ledger(13,75,200,1800,325);
        binding.Paid.SetResult(BuildRoad<CanonicalRoadClaim>(binding.Value,id,null,"sunkens",300L,true));
        yield return null;yield return null;
        var flow=screen.GetComponentInChildren<CaseOpeningController>();
        Assert.NotNull(flow);Assert.IsTrue(flow.Committed);Assert.AreEqual(1,flow.TapCount);
        Assert.IsNotNull(screen.GetComponentInChildren<CasePouchGraphic>().Artwork);
        binding.List.SetResult(BuildRoad<CanonicalRoadState>(binding.UserId,12L,1800L,Array.Empty<string>()));
        float limit=Time.realtimeSinceStartup+12;
        while(screen.GetComponentInChildren<CaseRewardArrival>()==null&&Time.realtimeSinceStartup<limit)yield return null;
        Assert.AreEqual("+300 Sunkens",RoadText(screen,"Road case prize").text);
        Assert.AreEqual(325,ui.CanonicalLobbyProjection.Profile.Sunkens);
        Assert.AreEqual(75,ui.CanonicalLobbyProjection.Profile.Earthkens);
        var next=RoadButton(screen,"Continue road reward");
        while(!next.interactable&&Time.realtimeSinceStartup<limit)yield return null;
        Assert.True(next.interactable);Assert.AreEqual("325",RoadText(screen,"Road wallet Sunkens").text);
        next.onClick.Invoke();yield return null;
        Assert.AreEqual(RoadRewardStatus.Claimed,screen.State.Rewards.Single(r=>r.Id==id).Status);
        Assert.False(screen.GetComponentsInChildren<Transform>().Any(t=>t.name=="Road reward receipt"));
        Assert.AreEqual(1,binding.Attempts);
    }
    [UnityTest] public IEnumerator Qa20ConfirmedCharacterGetsItsOwnRevealWithoutAnotherClaim()
    {
        ui.OpenHome();yield return null;
        var binding=BindRoad(150,1800);yield return null;
        binding.List.SetResult(BuildRoad<CanonicalRoadState>(binding.UserId,12L,1800L,Array.Empty<string>()));
        ui.OpenProgressionRoad();yield return null;
        var screen=Object.FindFirstObjectByType<ProgressionRoadScreen>();
        const string id="road-v1-0150";
        RoadButton(screen,"Claim "+id).onClick.Invoke();
        binding.Value=Ledger(13,75,150,1800,25,new[]{"cael","flo"});
        binding.Paid.SetResult(BuildRoad<CanonicalRoadClaim>(binding.Value,id,"flo",null,0L,true));
        float limit=Time.realtimeSinceStartup+12;
        while(screen.GetComponentInChildren<CaseRewardArrival>()==null&&Time.realtimeSinceStartup<limit)yield return null;
        Assert.AreEqual(ui.Match.Config.Get("flo").DisplayName,RoadText(screen,"Road case prize").text);
#if !ERONYA_BOT_BETA
        Assert.IsNull(screen.GetComponentInChildren<CharacterUnlockFlourish>(true),"Floru is a Whelp.");
        Assert.AreEqual("MASCOTA DESBLOQUEADA",RoadText(screen,"Character reward title").text);
#endif
        Assert.IsTrue(ui.CanonicalLobbyProjection.Profile.CharacterIds.Contains("flo"));
        Assert.AreEqual(1,binding.Attempts);
        Assert.IsFalse(screen.GetComponentsInChildren<Transform>().Any(t=>t.name=="Road wallet"));
        binding.IsCurrent=false;ui.CanonicalLobbyProjection.InvalidateIdentity();
        Assert.True(screen==null||!screen.gameObject.activeInHierarchy);
    }
#if !ERONYA_BOT_BETA
    [UnityTest] public IEnumerator Qa25OnlyFreshMonstersHaveAnIntroAndTheNormalRewardFollows()
    {
        var binding=BindingFlags.Instance|BindingFlags.NonPublic;
        var show=typeof(LocalGameUI).GetMethod("ShowPouchRoomReward",binding);
        var celebrate=typeof(LocalGameUI).GetMethod("CelebrateNewCharacter",binding);
        var dir=Environment.GetEnvironmentVariable("ERONYA_MONSTER_FRAMES");
        var oldClock=Time.captureDeltaTime;
        ui.OpenHome();yield return null;
        try
        {
            if(!string.IsNullOrEmpty(dir)){Directory.CreateDirectory(dir);Time.captureDeltaTime=1f/24;}
            foreach(var id in new[]{"cael","flo","arboreo","anuik","kazuru","popow","bugaloo","sepora","tauris"})
            {
                var receipt=new GuestPouchOpenReceipt{RewardKind=GuestPouchRewardKind.Character,CharacterId=id};
                show.Invoke(ui,new object[]{receipt});
                var arrival=ui.CanvasRoot.GetComponentsInChildren<CaseRewardArrival>().Single(a=>a.isActiveAndEnabled);
                Transform panel=arrival.transform.parent;
                Assert.IsNull(panel.GetComponentInChildren<CharacterUnlockFlourish>(true),"A historical receipt has no intro");
                celebrate.Invoke(ui,new object[]{id,null});
                var intro=panel.GetComponentInChildren<CharacterUnlockFlourish>(true);
                Assert.IsNull(arrival.transform.Find("Case character "+id+"/Character role emblem"),id);
                var def=ui.Match.Config.Get(id);
                string expected=id=="cael"?"LÍDER DESBLOQUEADO":id=="flo"?"MASCOTA DESBLOQUEADA":
                    id=="arboreo"?"ERONY DESBLOQUEADO":"MONSTER DESBLOQUEADO";
                var heading=panel.Find("Character reward title").GetComponent<Text>();
                Assert.AreEqual(expected,heading.text,id);
                if(!CharacterUnlockFlourish.Supports(def))
                {
                    Assert.IsNull(intro,id);
                    float limit=Time.realtimeSinceStartup+6;
                    while(arrival.enabled&&Time.realtimeSinceStartup<limit)yield return null;
                    Assert.IsFalse(arrival.enabled);
                    Assert.AreEqual(expected,heading.text,id);
                    yield return Capture("desbloqueo-"+id);
                    ui.CloseModal();yield return null;continue;
                }
                Assert.IsNotNull(intro,id);
                Assert.AreEqual(id,intro.CharacterId);
                Assert.IsFalse(intro.GetComponent<CanvasGroup>().blocksRaycasts);
                Assert.NotNull(intro.transform.Find("Hidden monster").GetComponent<Image>().sprite);
                Assert.AreEqual(2,intro.GetComponentsInChildren<MonsterNightGraphic>().Length);
                var button=panel.Find("Continue after pouch reward").GetComponent<Button>();
                var opacity=arrival.GetComponent<CanvasGroup>();
                Assert.AreEqual(0,opacity.alpha);
                int frame=0;float age=0;bool examined=false;
                var stamps=new System.Collections.Generic.List<string>();
                var animationClock=typeof(CaseRewardArrival).GetField("age",binding);
                float deadline=Time.realtimeSinceStartup+40;
                while((!button.interactable||age<intro.Length+1.36f)&&Time.realtimeSinceStartup<deadline)
                {
                    yield return new WaitForEndOfFrame();
                    if(intro.isActiveAndEnabled&&intro.GetComponent<CanvasGroup>().alpha>.999f)
                    {
                        Assert.Less(opacity.alpha,.03f,"The body appeared before the hint.");
                        Assert.IsFalse(button.interactable);
                    }
                    if(!examined&&age>=1.70f)
                    {
                        examined=true;
                        foreach(var layer in intro.GetComponentsInChildren<MonsterNightGraphic>())
                        {
                            var capturedMesh=layer.canvasRenderer.GetMesh();
                            TestContext.WriteLine(id+" "+layer.name+" "+layer.rectTransform.rect+" drawn="+capturedMesh?.vertexCount+" culled="+layer.canvasRenderer.cull);
                            Assert.IsNotNull(capturedMesh,layer.name);
                            Assert.Greater(capturedMesh.vertexCount,100,layer.name);
                            Assert.IsFalse(layer.canvasRenderer.cull,layer.name);
                        }
                        var pixels=ScreenCapture.CaptureScreenshotAsTexture();
                        try
                        {
                            int caption=0,signs=0;
                            for(int y=0;y<pixels.height;y+=2)for(int x=0;x<pixels.width;x+=2)
                            {
                                var col=pixels.GetPixel(x,y);
                                if(y>pixels.height*.846f&&y<pixels.height*.89f&&col.r>.82f&&col.g>.79f)caption++;
                                if(y>pixels.height*.38f&&y<pixels.height*.64f&&Mathf.Abs(x-pixels.width*.5f)<pixels.width*.30f
                                    &&Mathf.Max(col.r,col.g)>.72f)signs++;
                            }
                            TestContext.WriteLine(id+" title-zone highlights="+caption+" central highlights="+signs);
                            Assert.Less(caption,45,"The reward title must remain hidden during the hint.");
                            Assert.Greater(signs,14,"The character's luminous clue must actually render.");
                        }
                        finally{Object.Destroy(pixels);}
                    }
                    if(!string.IsNullOrEmpty(dir)&&frame<112)
                    {
                        stamps.Add(((float)animationClock.GetValue(arrival)).ToString("0.00000",System.Globalization.CultureInfo.InvariantCulture));
                        var snap=ScreenCapture.CaptureScreenshotAsTexture();
                        File.WriteAllBytes(Path.Combine(dir,id+"-"+frame.ToString("D3")+".jpg"),snap.EncodeToJPG(94));
                        Object.Destroy(snap);
                    }
                    frame++;age+=Mathf.Min(.1f,Time.unscaledDeltaTime);
                }
                if(stamps.Count>0)File.WriteAllLines(Path.Combine(dir,id+".txt"),stamps);
                Assert.IsTrue(examined);Assert.IsTrue(button.interactable,id);
                Assert.IsFalse(intro.gameObject.activeSelf,id);
                Assert.AreEqual(1,opacity.alpha);
                Assert.AreEqual(expected,heading.text,id);
                Assert.IsFalse(panel.GetComponentsInChildren<Transform>().Any(item=>item.name=="Character role emblem"));
                Assert.AreEqual(def.DisplayName,arrival.GetComponentsInChildren<Text>().Single(t=>t.name=="Pouch room reward character").text);
                ui.CloseModal();yield return null;
                show.Invoke(ui,new object[]{receipt});
                celebrate.Invoke(ui,new object[]{id,null});
                Assert.IsNull(ui.CanvasRoot.GetComponentInChildren<CharacterUnlockFlourish>(),id+" cannot celebrate twice");
                ui.CloseModal();yield return null;
            }
        }
        finally{Time.captureDeltaTime=oldClock;}
    }

    [UnityTest] public IEnumerator Qa25MonsterRoadClaimWaitsForItsOwnIntro()
    {
        ui.OpenHome();yield return null;
        var binding=BindRoad(150,1800);yield return null;
        binding.List.SetResult(BuildRoad<CanonicalRoadState>(binding.UserId,12L,1800L,Array.Empty<string>()));
        ui.OpenProgressionRoad();yield return null;
        var screen=Object.FindFirstObjectByType<ProgressionRoadScreen>();
        const string id="road-v1-0150";
        RoadButton(screen,"Claim "+id).onClick.Invoke();
        binding.Value=Ledger(13,75,150,1800,25,new[]{"cael","anuik"});
        binding.Paid.SetResult(BuildRoad<CanonicalRoadClaim>(binding.Value,id,"anuik",null,0L,true));
        float limit=Time.realtimeSinceStartup+16;
        while(screen.GetComponentInChildren<CaseRewardArrival>()==null&&Time.realtimeSinceStartup<limit)yield return null;
        var scene=screen.GetComponentInChildren<CharacterUnlockFlourish>();
        Assert.NotNull(scene);Assert.AreEqual("anuik",scene.CharacterId);
        var next=RoadButton(screen,"Continue road reward");
        Assert.IsFalse(next.interactable);
        while(!next.interactable&&Time.realtimeSinceStartup<limit)yield return null;
        Assert.IsFalse(scene.isActiveAndEnabled);
        Assert.IsTrue(next.interactable);
        Assert.AreEqual(ui.Match.Config.Get("anuik").DisplayName,RoadText(screen,"Road case prize").text);
        Assert.AreEqual("MONSTER DESBLOQUEADO",RoadText(screen,"Character reward title").text);
        Assert.IsNull(scene.transform.parent.Find("Road case result/Character role emblem"));
        yield return Capture("camino-monster");
        Assert.AreEqual(1,binding.Attempts);
        next.onClick.Invoke();yield return null;
        Assert.IsNull(screen.GetComponentInChildren<CharacterUnlockFlourish>());
    }

#endif
    [UnityTest] public IEnumerator Qa20DirectEarthAnimatesOnlyTheConfirmedBalance()
    {
        ui.OpenHome();yield return null;
        var binding=BindRoad(100,1800);yield return null;
        ui.OpenProgressionRoad();yield return null;
        var screen=Object.FindFirstObjectByType<ProgressionRoadScreen>();
        const string id="road-v1-0100";
        RoadButton(screen,"Claim "+id).onClick.Invoke();
        Assert.False(screen.GetComponentsInChildren<Transform>().Any(t=>t.name=="Road wallet"));
        binding.Value=Ledger(13,575,100,1800);
        binding.Paid.SetResult(BuildRoad<CanonicalRoadClaim>(binding.Value,id,null,"earthkens",500L,true));
        yield return null;yield return null;
        Assert.AreEqual(575,ui.CanonicalLobbyProjection.Profile.Earthkens);
        Assert.IsNull(screen.GetComponentInChildren<CaseOpeningController>());
        var balance=RoadText(screen,"Road wallet Earthkens");float limit=Time.realtimeSinceStartup+3;
        while(balance!=null && balance.text!="575" && Time.realtimeSinceStartup<limit)yield return null;
        Assert.NotNull(balance);Assert.AreEqual("575",balance.text);
        Assert.AreEqual(25,ui.CanonicalLobbyProjection.Profile.Sunkens);Assert.AreEqual(1,binding.Attempts);
    }
    [UnityTest] public IEnumerator Qa20ReplayRestoresClaimWithoutPresentingAnotherReward()
    {
        ui.OpenHome();yield return null;
        var binding=BindRoad(90,1800);yield return null;
        ui.OpenProgressionRoad();yield return null;
        var screen=Object.FindFirstObjectByType<ProgressionRoadScreen>();
        const string id="road-v1-0050";
        RoadButton(screen,"Claim "+id).onClick.Invoke();
        binding.Paid.SetResult(BuildRoad<CanonicalRoadClaim>(binding.Value,id,null,"sunkens",25L,false));
        yield return null;yield return null;
        Assert.AreEqual(RoadRewardStatus.Claimed,screen.State.Rewards.Single(r=>r.Id==id).Status);
        Assert.AreEqual(25,ui.CanonicalLobbyProjection.Profile.Sunkens);
        Assert.False(screen.GetComponentsInChildren<Transform>().Any(t=>t.name=="Road reward receipt"));
        RoadButton(screen,"Inspect "+id).onClick.Invoke();
        Assert.AreEqual(1,binding.Attempts);
    }
    [UnityTest] public IEnumerator Qa15NewerLedgerRestoresWalletAfterLostAcknowledgement()
    {
        ui.OpenHome();yield return null;
        var binding=BindRoad();yield return null;
        ui.OpenProgressionRoad();yield return null;
        var screen=Object.FindFirstObjectByType<ProgressionRoadScreen>();
        binding.Value=Ledger(13,575);
        binding.List.SetResult(BuildRoad<CanonicalRoadState>(binding.UserId,13L,350L,new[]{"road-v1-0100"}));
        yield return null;yield return null;
        Assert.AreEqual(2,binding.Reads);Assert.AreEqual(0,binding.Attempts);
        Assert.AreEqual(575L,ui.CanonicalLobbyProjection.Profile.Earthkens);
        Assert.AreEqual(RoadRewardStatus.Claimed,screen.State.Rewards.Single(r=>r.Id=="road-v1-0100").Status);
    }
    [UnityTest] public IEnumerator Qa15OldIdentityCannotProjectLatePouch()
    {
        ui.OpenHome();yield return null;
        var binding=BindRoad();yield return null;
        ui.OpenProgressionRoad();yield return null;
        var screen=Object.FindFirstObjectByType<ProgressionRoadScreen>();
        screen.GetComponentsInChildren<Button>().Single(b=>b.name=="Claim road-v1-0050").onClick.Invoke();
        Assert.AreEqual(1,binding.Attempts);
        binding.IsCurrent=false;ui.CanonicalLobbyProjection.InvalidateIdentity();
        binding.Paid.SetResult(BuildRoad<CanonicalRoadClaim>(Ledger(13,375),"road-v1-0050",null,"earthkens",300L,true));
        binding.List.SetResult(BuildRoad<CanonicalRoadState>(binding.UserId,13L,350L,new[]{"road-v1-0050"}));
        yield return null;yield return null;
        Assert.IsNull(ui.CanonicalLobbyProjection.Profile);Assert.True(screen==null||!screen.isActiveAndEnabled);
    }
    [UnityTest] public IEnumerator Qa15GuestPouchOpensWithFirstPress()
    {
        Reach(60);ui.OpenHome();yield return null;ui.OpenProgressionRoad();yield return null;
        var screen=Object.FindFirstObjectByType<ProgressionRoadScreen>();
        var button=screen.GetComponentsInChildren<Button>().Single(b=>b.name=="Claim road-v1-0050");
        button.onClick.Invoke();yield return null;
        Assert.True(screen!=null&&screen.isActiveAndEnabled);
        Assert.AreEqual(RoadRewardStatus.Claimed,screen.State.Rewards.Single(r=>r.Id=="road-v1-0050").Status);
        Assert.IsTrue(screen.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="Road reward receipt"));
        screen.Close();ui.OpenProgressionRoad();yield return null;
        var saved=Object.FindFirstObjectByType<ProgressionRoadScreen>();
        Assert.AreEqual(RoadRewardStatus.Claimed,saved.State.Rewards.Single(r=>r.Id=="road-v1-0050").Status);
        Assert.False(saved.GetComponentsInChildren<Button>().Any(b=>b.name=="Claim road-v1-0050"&&b.IsInteractable()));
    }
    sealed class PendingRoadProfile : ICanonicalLobbyProfileBinding
    {
        public string UserId=>"ugs:RoadFixture";
        public bool IsCurrent=>true;
        public event Action Revoked { add{} remove{} }
        public readonly System.Threading.Tasks.TaskCompletionSource<OnlineCanonicalProfile> Read=new System.Threading.Tasks.TaskCompletionSource<OnlineCanonicalProfile>();
        public System.Threading.Tasks.Task<OnlineCanonicalProfile> ReadAsync(System.Threading.CancellationToken cancel)=>Read.Task;
        public void Dispose(){}
    }
    [UnityTest] public IEnumerator DelayedOnlineRoadRetiresGuestAndRejectsStaleControls()
    {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var hash=new string('a',64);
        var binding=new PendingRoadProfile();
        ui.OpenHome();yield return null;
        ui.ConfigureCanonicalLobbyProjection(hash, _=>System.Threading.Tasks.Task.FromResult<ICanonicalLobbyProfileBinding>(binding));
        Assert.IsTrue(ui.CanonicalLobbyProjection.Busy);
        ui.OpenProgressionRoad();yield return null;
        var old=Object.FindFirstObjectByType<ProgressionRoadScreen>();Assert.NotNull(old);
        var store=typeof(LocalGameUI).GetField("guestProfileStore",flags).GetValue(ui);
        var guard=typeof(LocalGameUI).GetMethod("GuestRoadCurrent",flags);
        var snapshot=Store.Reload();
        bool Current(string id)=>(bool)guard.Invoke(ui,new object[]{old,store,id});
        Assert.True(Current(snapshot.ProfileId));Assert.False(Current("different-guest"));
        var click=(Action)typeof(ProgressionRoadScreen).GetField("boards",flags).GetValue(old);
        Assert.NotNull(click);
        var canonical=(OnlineCanonicalProfile)Activator.CreateInstance(typeof(OnlineCanonicalProfile),flags,null,
            new object[]{new object(),"fixture-profile:12",binding.UserId,hash,12L,65L,350L,75L,25L,0L,
                new[]{"cael"},Array.Empty<OnlineCanonicalAbilityAccess>(),3,19,Array.Empty<string>(),Array.Empty<string>(),
                null,new string('b',64),null},null);
        binding.Read.SetResult(canonical);
        float until=Time.realtimeSinceStartup+5;
        while(ui.CanonicalLobbyProjection.Busy&&Time.realtimeSinceStartup<until)yield return null;
        Assert.AreSame(canonical,ui.CanonicalLobbyProjection.Profile);
        Assert.True(old==null||!old.isActiveAndEnabled);Assert.False(Current(snapshot.ProfileId));
        click();Assert.IsNull(Object.FindFirstObjectByType<BoardProgressionScreen>());
        Assert.False(ui.CanvasRoot.GetComponentsInChildren<ScrollRect>().Any(r=>r.name=="Map gallery viewport"));
        ui.OpenProgressionRoad();yield return null;
        var live=Object.FindFirstObjectByType<ProgressionRoadScreen>();Assert.NotNull(live);
        Assert.AreEqual(65,live.State.Trophies);Assert.AreEqual(350,live.State.ReachedTrophies);
        Assert.False(live.GetComponentsInChildren<Button>().Any(b=>b.name.StartsWith("Claim ")));
        Assert.AreEqual(snapshot.ProfileId,Store.Reload().ProfileId);
        live.GetComponentsInChildren<Button>().Single(b=>b.name=="Choose board").onClick.Invoke();
        yield return null;
        CheckMapGallery();
        ui.CanonicalLobbyProjection.InvalidateIdentity();
        Assert.False(ui.CanvasRoot.GetComponentsInChildren<ScrollRect>().Any(r=>r.name=="Map gallery viewport"));
        Assert.True(live==null||!live.isActiveAndEnabled);
    }

    void CheckMapGallery()
    {
        var gallery=ui.CanvasRoot.GetComponentsInChildren<ScrollRect>().Single(r=>r.name=="Map gallery viewport");
        Assert.IsTrue(gallery.vertical);
        var cards=gallery.content.GetComponentsInChildren<Image>().Where(i=>i.name.StartsWith("map-miniature-")).ToArray();
        Assert.AreEqual(9,cards.Length);
        Assert.True(cards.All(i=>i.sprite!=null));
        Assert.False(gallery.GetComponentsInChildren<Text>().Any(t=>t.text=="LOCKED"||t.text=="PENDING"||t.text=="BLOQUEADO"||t.text=="PENDIENTE"));
        Assert.IsNull(Object.FindFirstObjectByType<BoardProgressionScreen>());
    }
    [UnityTest] public IEnumerator GuestRoadButtonUsesIllustratedMapGallery()
    {
        ui.OpenHome();yield return null;
        ui.OpenProgressionRoad();yield return null;
        var road=Object.FindFirstObjectByType<ProgressionRoadScreen>();Assert.NotNull(road);
        road.GetComponentsInChildren<Button>().Single(b=>b.name=="Choose board").onClick.Invoke();
        yield return null;
        CheckMapGallery();
        ui.CloseModal();
    }
    void Reach(long trophies)
    {
        // Isolated historical fixtures only. Real peer-declared results must
        // stay ineligible for competitive trophies.
        string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchFactionRouteTests"))+Path.DirectorySeparatorChar;
        Assert.True(Path.GetFullPath(root).StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
        var store=Store;var profile=store.Reload();
        bool victory=trophies>=0;
        Assert.That(trophies,Is.InRange(-1L,1800L));
        if(victory)Assert.AreEqual(0L,(trophies-profile.Trophies)%30L);
        int count=victory?(int)((trophies-profile.Trophies)/30):1;
        Assert.That(count,Is.InRange(0,60));
        if(count==0)return;
        for(int i=0;i<count;i++)
        {
            string match=Guid.NewGuid().ToString("N");
            var receipt=new TrophyMatchReceipt {
                PlayerId=profile.ProfileId,OpponentPlayerId="online-peer:map-ui-fixture",MatchId=match,SourceModeId="online",
                PlayerTrophiesBefore=profile.Trophies,OpponentTrophiesBefore=0,
                EligibilityEvidenceId="local-online:"+match+(victory?":3:0:":":0:3:")+new string('A',64),
                Outcome=victory?TrophyMatchOutcome.Victory:TrophyMatchOutcome.Defeat,
                Eligibility=TrophyMatchEligibility.ApprovedCompetitive };
            var result=GuestTrophyLadder.CreateEngine().Record(profile.TrophyLadder,receipt,profile.TrophyLadder.Revision);
            Assert.AreEqual(TrophyLadderStatus.Applied,result.Status);
            profile.TrophyLadder=result.State;
        }
        profile.Revision++;profile.Validate();
        typeof(LocalGuestProfileStore).GetMethod("Save",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(store,new object[]{profile});
        if(victory)Assert.AreEqual(trophies,store.Reload().Trophies);
    }
    static Rect LocalBounds(RectTransform rect)=>new Rect(rect.anchoredPosition.x,-rect.anchoredPosition.y,rect.rect.width,rect.rect.height);
    [UnityTest] public IEnumerator EveryArenaEntryShowsLegibleCanonicalMapAtMyStepWithoutCoveringPlaqueOrRoster()
    {
        foreach(long trophies in new long[]{0,300,600,900,1200,1500})
        {
            Reach(trophies);ui.OpenHome();yield return null;
            ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Lobby trophies"&&b.gameObject.activeInHierarchy).onClick.Invoke();yield return null;yield return null;
            var screen=Object.FindFirstObjectByType<ProgressionRoadScreen>();Assert.NotNull(screen);
            screen.GetComponentsInChildren<Button>().Single(b=>b.name=="Focus current step").onClick.Invoke();yield return null;Canvas.ForceUpdateCanvases();
            var world=screen.State.Worlds.Single(w=>w.StartsAt==trophies);
            var arena=screen.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Arena "+world.BoardId);
            var miniature=arena.GetComponentsInChildren<Image>().Single(i=>i.name=="Arena map miniature");
            Assert.AreSame(MapMiniatureArtwork.Get(world.BoardId),miniature.sprite);Assert.IsTrue(miniature.preserveAspect);Assert.IsFalse(miniature.raycastTarget);
            Assert.GreaterOrEqual(miniature.rectTransform.rect.width,128);Assert.AreEqual(miniature.rectTransform.rect.width,miniature.rectTransform.rect.height);
            var bounds=LocalBounds(miniature.rectTransform);
            foreach(string part in new[]{"Arena title","Arena threshold","Faction entrance platform","Entrance trophies"})
                Assert.IsFalse(bounds.Overlaps(LocalBounds((RectTransform)arena.Find(part))),world.BoardId+"/"+part);
            foreach(var card in arena.Cast<Transform>().Where(t=>t.name.StartsWith("Road character ")))
            {
                var cardBounds=LocalBounds((RectTransform)card);
                Assert.GreaterOrEqual(cardBounds.yMin,ProgressionRoadLayout.ArenaHeaderHeight(arena.rect.width)+12);
                Assert.LessOrEqual(cardBounds.yMax,arena.rect.height);
            }
            var corners=new Vector3[4];miniature.rectTransform.GetWorldCorners(corners);
            foreach(var corner in corners)
            {
                var point=screen.RoadScroll.viewport.InverseTransformPoint(corner);var viewport=screen.RoadScroll.viewport.rect;
                Assert.That(point.x,Is.InRange(viewport.xMin-.1f,viewport.xMax+.1f));Assert.That(point.y,Is.InRange(viewport.yMin-.1f,viewport.yMax+.1f));
            }
            var chapter=screen.RoadScroll.content.Find("Biome "+world.BoardId);
            Assert.AreSame(miniature.sprite,chapter.GetComponentsInChildren<Image>().Single(i=>i.name=="Faction landmark").sprite,"The illustration at the reward end remains present");
            Assert.AreEqual(1,screen.GetComponentsInChildren<Image>().Count(i=>i.name=="Current step marker"));
            yield return Capture("arena-entry-"+world.BoardId+"-"+Screen.width+"x"+Screen.height);
            screen.Close();yield return null;
        }
        ui.OpenCollection();yield return null;yield return null;
        ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Collection faction filter").onClick.Invoke();yield return null;
        var popup=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Faction choices");
        foreach(string id in BriefCollectionFilter.FactionIds)
        {
            var image=popup.GetComponentsInChildren<Image>().Single(i=>i.name=="Faction map miniature "+id);
            Assert.AreSame(MapMiniatureArtwork.Get(id),image.sprite);Assert.IsTrue(image.preserveAspect);Assert.IsFalse(image.raycastTarget);
            var label=image.transform.parent.GetComponentInChildren<Text>();Assert.IsFalse(LocalBounds(image.rectTransform).Overlaps(LocalBounds(label.rectTransform)));
        }
        yield return Capture("faction-menu-minimaps-"+Screen.width+"x"+Screen.height);
        ui.ShowMapSkins();yield return null;
        var gallery=ui.CanvasRoot.GetComponentsInChildren<ScrollRect>().Single(s=>s.name=="Map gallery viewport");
        foreach(string id in MapMiniatureArtwork.MapIds)
        {
            var image=gallery.content.GetComponentsInChildren<Image>().Single(i=>i.name=="map-miniature-"+id);
            Assert.AreSame(MapMiniatureArtwork.Get(id),image.sprite);Assert.IsTrue(image.preserveAspect);
        }
        yield return Capture("all-nine-map-gallery-"+Screen.width+"x"+Screen.height);
    }
    [UnityTest] public IEnumerator RealLobbyOpensCurrentFactionAtZeroBoundaryAndMaximumWithCurrentGold()
    {
        foreach(long target in new long[]{0,300,1500,-1})
        {
            Reach(target);
            var profile=Store.Reload();long trophies=profile.Trophies;
            if(target<0){Assert.Less(trophies,1500);Assert.AreEqual(1500,profile.HighestTrophies);}
            ui.OpenHome();yield return null;
            var button=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Lobby trophies"&&b.gameObject.activeInHierarchy);Assert.IsTrue(button.interactable);
            yield return Capture("lobby-"+trophies);button.onClick.Invoke();yield return null;yield return null;
            var screen=Object.FindFirstObjectByType<ProgressionRoadScreen>();Assert.NotNull(screen,"The normal lobby trophy button must open the redesigned road.");Assert.AreEqual(trophies,screen.State.Trophies);
            var progress=FactionTrophyProgress.For(trophies);var labels=screen.GetComponentsInChildren<Text>();
            string expected=progress.Current=="royal"?"Campo Real":screen.State.Worlds.Single(w=>w.BoardId==progress.Current).Name;
            Assert.AreEqual(expected,labels.Single(t=>t.name=="Current faction").text);
            if(progress.Complete)Assert.That(labels.Single(t=>t.name=="Next faction unlock").text,Does.Contain("MÁXIMO"));
            else Assert.That(labels.Single(t=>t.name=="Next faction unlock").text,Does.Contain(progress.Remaining.ToString("N0")));
            var platforms=screen.GetComponentsInChildren<Image>().Where(i=>i.name=="Step platform").ToArray();Assert.AreEqual(36,platforms.Length);
            foreach(var image in platforms)
            {
                long threshold=long.Parse(image.transform.parent.name.Substring("Milestone ".Length));string board=screen.State.Worlds[(int)((threshold-1)/300)].BoardId;
                Assert.NotNull(image.sprite);Assert.AreSame(TrophyPlatformArtwork.Get(board,threshold<=profile.Trophies),image.sprite);
            }
            Assert.IsFalse(screen.GetComponentsInChildren<Button>().Any(b=>b.name.StartsWith("Claim ")), "A historic collection may browse its platforms without acquiring new rewards.");
            foreach(var platform in platforms)
            {
                var node=platform.rectTransform.parent;
                var reward=(RectTransform)node.Find("Centered reward");
                var plaque=(RectTransform)node.Find("Step trophies");
                float RewardCenter(RectTransform rect)=>rect.anchoredPosition.x+rect.rect.width*.5f;
                Assert.That(RewardCenter(reward),Is.EqualTo(RewardCenter(platform.rectTransform)).Within(1));
                Assert.Less(-reward.anchoredPosition.y+reward.rect.height,-plaque.anchoredPosition.y);
            }
            Assert.AreEqual(1,screen.GetComponentsInChildren<Image>().Count(t=>t.name=="Current step marker"));
            yield return Capture("road-current-"+trophies);
            if(trophies==300)
            {
                foreach(var world in screen.State.Worlds)
                {
                    var section=(RectTransform)screen.RoadScroll.content.Find("Biome "+world.BoardId);
                    screen.RoadScroll.content.anchoredPosition=new Vector2(0,-section.anchoredPosition.y);
                    yield return null;yield return Capture("chapter-"+world.BoardId);
                }
            }
            screen.RoadScroll.verticalNormalizedPosition=1;yield return null;Assert.That(screen.RoadScroll.verticalNormalizedPosition,Is.EqualTo(1).Within(.001f));
            if(trophies==300)yield return Capture("road-future-from-boundary");
            screen.RoadScroll.verticalNormalizedPosition=0;yield return null;Assert.That(screen.RoadScroll.verticalNormalizedPosition,Is.EqualTo(0).Within(.001f));
            if(trophies==300)yield return Capture("road-history-from-boundary");
            screen.FocusCurrent();yield return null;screen.Close();yield return null;
        }
    }
}
