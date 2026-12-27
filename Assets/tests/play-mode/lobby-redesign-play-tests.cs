using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Progression;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class LobbyRedesignPlayTests
{
    static readonly PropertyInfo[] Overrides=new[]{"GuestProfileDirectoryOverride","ProgressionDirectoryOverride","DeckDirectoryOverride"}.Select(n=>typeof(LocalGameUI).GetProperty(n,BindingFlags.Static|BindingFlags.NonPublic)).ToArray();
    readonly string[] keys={"monster-pouch.language","monster-pouch.player-name",CardTableTheme.PreferenceKey,CardTableTheme.LobbyPreferenceKey,"monster-pouch.decks.v1","monster-pouch.progress.v1","monster-pouch.monster","monster-pouch.whelps"};
    string root;string[] previous,saved;bool[] existed;bool spanish;LocalGameUI ui;string identity;
    float oldEffects,oldMusic;bool hadEffects,hadMusic;
    object gameView;PropertyInfo sizeSelection;int previousSize;Vector2Int previousPixels;MethodInfo resize;
    string GuestDirectory=>Path.Combine(root,"Guest");
    LocalGuestProfileStore Store=>new LocalGuestProfileStore(GuestDirectory);

    [SetUp] public void Setup()
    {
        root=Path.Combine(Path.GetTempPath(),"MonsterPouchLobbyRedesignTests",Guid.NewGuid().ToString("N"));
        previous=Overrides.Select(p=>(string)p.GetValue(null)).ToArray();
        Overrides[0].SetValue(null,GuestDirectory);Overrides[1].SetValue(null,Path.Combine(root,"Progress"));Overrides[2].SetValue(null,Path.Combine(root,"Decks"));
        saved=keys.Select(PlayerPrefs.GetString).ToArray();existed=keys.Select(PlayerPrefs.HasKey).ToArray();spanish=GameText.Spanish;
        hadEffects=PlayerPrefs.HasKey("monster-pouch.volume");oldEffects=PlayerPrefs.GetFloat("monster-pouch.volume");
        hadMusic=PlayerPrefs.HasKey("monster-pouch.music-volume");oldMusic=PlayerPrefs.GetFloat("monster-pouch.music-volume");
        foreach(string key in keys)PlayerPrefs.DeleteKey(key);GameText.SetLanguage(true);
        var assemblies=AppDomain.CurrentDomain.GetAssemblies();
        var viewType=assemblies.Select(a=>a.GetType("UnityEditor.GameView")).First(t=>t!=null);
        var windowType=assemblies.Select(a=>a.GetType("UnityEditor.EditorWindow")).First(t=>t!=null);
        var previewType=assemblies.Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        gameView=windowType.GetMethod("GetWindow",new[]{typeof(Type)}).Invoke(null,new object[]{viewType});
        sizeSelection=viewType.GetProperty("selectedSizeIndex",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
        previousSize=(int)sizeSelection.GetValue(gameView);previousPixels=new Vector2Int(Screen.width,Screen.height);
        resize=previewType.GetMethod("Resize",BindingFlags.Public|BindingFlags.Static);
    }
    IEnumerator Resize(int width,int height)
    {
        resize.Invoke(null,new object[]{width+"x"+height});
        for(int f=0;f<120&&(Screen.width!=width||Screen.height!=height);f++)yield return null;
        Assert.AreEqual(new Vector2Int(width,height),new Vector2Int(Screen.width,Screen.height));
        yield return null;yield return null;
        if(ui!=null){typeof(LocalGameUI).GetMethod("UpdateLayout",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,null);ui.RenderPage();yield return null;}
    }
    IEnumerator Load(bool legacy=true)
    {
        var p=Store.OpenOrCreate(legacy);identity=p.ProfileId;
        yield return Resize(393,852);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        float readyDeadline=Time.realtimeSinceStartup+10f;
        while(LoadingArtworkScreen.IsBlocking&&Time.realtimeSinceStartup<readyDeadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking,"The loading artwork must reveal the lobby before checking its controls.");
    }
    IEnumerator LoadEstablishedAccount()
    {
        var store=Store;identity=store.OpenOrCreate(false).ProfileId;
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(config,"bugaloo"));
        foreach(string module in GuestTutorialModules.OrderedIds.Take(6))
            Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(module));
        Object.Destroy(config);yield return Load(false);
    }
    Button Button(string name)=>ui.CanvasRoot.GetComponentsInChildren<Button>().Last(b=>b.name==name&&b.gameObject.activeInHierarchy);
    RectTransform Rect(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Last(t=>t.name==name&&t.gameObject.activeInHierarchy);
    static Rect Bounds(RectTransform rt){var c=new Vector3[4];rt.GetWorldCorners(c);return UnityEngine.Rect.MinMaxRect(c[0].x,c[0].y,c[2].x,c[2].y);}
    IEnumerator Capture(string name,bool required=false)
    {
        string dir=Environment.GetEnvironmentVariable("MONSTER_POUCH_LOBBY_CAPTURES");
        if(string.IsNullOrEmpty(dir))
        {if(!required)yield break;dir=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","pouch-room");}
        Directory.CreateDirectory(dir);string p=Path.Combine(dir,name+".png");
        if(required&&File.Exists(p))p=Path.Combine(dir,name+"-"+Path.GetFileName(root)+".png");
        ScreenCapture.CaptureScreenshot(p);
        for(int f=0;f<30;f++){yield return null;if(f>=2&&File.Exists(p)&&new FileInfo(p).Length>24)break;}
        if(required)Assert.IsTrue(File.Exists(p)&&new FileInfo(p).Length>24,"The native pouch-room capture must be written.");
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        // Unity may abort a nested coroutine before the enclosing using finishes.
        lockedGuest?.Dispose();lockedGuest=null;
        // Stop the old scene before restoring directory overrides or deleting its
        // account. Resize() also uses this field before loading the next scene.
        var previousUI=ui;ui=null;
        if(previousUI!=null)
        {
            previousUI.CloseModal();previousUI.Match.Menu();
            previousUI.gameObject.SetActive(false);Object.Destroy(previousUI.gameObject);
        }
        yield return null;
        Assert.IsTrue(previousUI==null,"The previous UI must be destroyed before its temporary account is removed.");
        if(identity!=null){PlayerPrefs.DeleteKey(LobbyAvatarSelection.PreferenceKey(identity));PlayerPrefs.DeleteKey("monster-pouch.lobby.mode."+identity);}
        for(int i=0;i<Overrides.Length;i++)Overrides[i].SetValue(null,previous[i]);
        GameText.SetLanguage(spanish);for(int i=0;i<keys.Length;i++){if(existed[i])PlayerPrefs.SetString(keys[i],saved[i]);else PlayerPrefs.DeleteKey(keys[i]);}PlayerPrefs.Save();
        if(hadEffects)PlayerPrefs.SetFloat("monster-pouch.volume",oldEffects);else PlayerPrefs.DeleteKey("monster-pouch.volume");
        if(hadMusic)PlayerPrefs.SetFloat("monster-pouch.music-volume",oldMusic);else PlayerPrefs.DeleteKey("monster-pouch.music-volume");PlayerPrefs.Save();
        if(gameView!=null){sizeSelection.SetValue(gameView,previousSize);gameView.GetType().GetMethod("Repaint").Invoke(gameView,null);for(int f=0;f<120&&(Screen.width!=previousPixels.x||Screen.height!=previousPixels.y);f++)yield return null;}
        string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchLobbyRedesignTests"))+Path.DirectorySeparatorChar;
        string target=Path.GetFullPath(root);Assert.IsTrue(target.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));if(Directory.Exists(target))Directory.Delete(target,true);
    }
    [UnityTest] public IEnumerator RebornClipsLoadAndUserActionsProduceOneSound()
    {
        yield return LoadEstablishedAccount();
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var bank=(Dictionary<string,AudioClip>)typeof(LocalGameUI).GetField("sounds",flags).GetValue(ui);
        var sequence=typeof(LocalGameUI).GetField("soundSequence",flags);
        int Count()=>(int)sequence.GetValue(ui);
        var clips=Resources.LoadAll<AudioClip>("MonsterPouch/Sfx/Reborn");
        Assert.AreEqual(43,clips.Count(c=>c.name.StartsWith("UI_",StringComparison.Ordinal)));
        var revised=Resources.LoadAll<AudioClip>("MonsterPouch/Sfx/UiRevised");
        CollectionAssert.AreEquivalent(new[]{"UI_mini_mejorar","UI_reroll","UI_listo","UI_listo_cancelar"},revised.Select(c=>c.name));
        foreach(var clip in revised){Assert.AreSame(clip,bank[clip.name]);Assert.AreEqual(48000,clip.frequency);Assert.AreEqual(AudioClipLoadType.DecompressOnLoad,clip.loadType);}
        Assert.That(bank["UI_mini_mejorar"].length,Is.EqualTo(.38f).Within(.002f));
        Assert.That(bank["UI_reroll"].length,Is.EqualTo(.23f).Within(.002f));
        Assert.That(bank["UI_listo"].length,Is.EqualTo(1.2f).Within(.002f));
        Assert.That(bank["UI_listo_cancelar"].length,Is.EqualTo(1.2f).Within(.002f));
        foreach(var clip in clips)
        {
            Assert.AreSame(revised.FirstOrDefault(c=>c.name==clip.name)??clip,bank[clip.name]);
            Assert.AreEqual(1,clip.channels,clip.name);
            Assert.Greater(clip.samples,0,clip.name);
        }
        for(int i=1;i<=5;i++)Assert.IsTrue(bank.ContainsKey("KO_"+i.ToString("00")));
        int before=Count();
        Button("Lobby settings").onClick.Invoke();
        Assert.AreEqual(before+1,Count());
        Button("Open settings").onClick.Invoke();
        Assert.AreEqual(before+2,Count());
        ui.CloseModal();
        ui.ShowBattleModes();
        int beforeMode=Count();
        Button("mode-friend").onClick.Invoke();
        Assert.AreEqual(beforeMode+1,Count());
        Assert.AreEqual("friend",ui.SelectedLobbyMode);

        Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"tsu"},417));
        ui.RenderPage();
        float readyDeadline=Time.realtimeSinceStartup+15;
        while(!ui.BriefReady&&Time.realtimeSinceStartup<readyDeadline)yield return null;
        Assert.IsTrue(ui.BriefReady);
        var events=new List<string>();
        ui.Match.Sound+=events.Add;
        try
        {
            before=Count();
            Button("LISTO").onClick.Invoke();
            CollectionAssert.AreEqual(new[]{"UI_listo"},events);
            Assert.AreEqual(before+1,Count(),"A semantic confirmation must replace the generic tap.");
            Button("LISTO").onClick.Invoke();
            CollectionAssert.AreEqual(new[]{"UI_listo","UI_listo_cancelar"},events);
            Assert.AreEqual(before+2,Count());
        }
        finally { ui.Match.Sound-=events.Add; }
    }

    [UnityTest] public IEnumerator MatchEffectsHoldMusicDownAndOnlyKnockoutsReplaceOneAnother()
    {
        yield return LoadEstablishedAccount();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var play = typeof(LocalGameUI).GetMethod("PlaySound",flags);
        var effects = (AudioSource)typeof(LocalGameUI).GetField("audioSource",flags).GetValue(ui);
        var ko = (AudioSource)typeof(LocalGameUI).GetField("koSource",flags).GetValue(ui);
        var music = ui.GetComponent<EronyaMusicPlayer>();
        var voice = ui.transform.Find("Music").GetComponent<AudioSource>();
        void Play(string id) => play.Invoke(ui,new object[]{id});
        music.SetMusicVolume(1f);
        typeof(LocalGameUI).GetMethod("SetVolume",flags).Invoke(ui,new object[]{1f});
        Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"tsu"},417,"classic","classic"));
        ui.Match.Ready();
        float deadline = Time.realtimeSinceStartup + 65;
        while (music.CurrentFile != "Playground_01_Preparacion_LOOP_V2" && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.AreEqual("Playground_01_Preparacion_LOOP_V2",music.CurrentFile,
            $"phase={ui.Match.Phase} map={ui.Match.RoundMap} paused={ui.Match.Paused} active={music.isActiveAndEnabled}");
        yield return new WaitForSecondsRealtime(1f);
        float baseline = voice.volume;
        Assert.That(baseline,Is.InRange(.25f,.35f));
        var selection = (AudioSource)typeof(LocalGameUI).GetField("selectionSource",flags).GetValue(ui);
        foreach (string id in new[]{"UI_mini_seleccionar","UI_heroe_seleccionar","UI_mini_seleccionar"})
        {
            Play(id);
            Assert.IsTrue(selection.isPlaying);
            Assert.IsFalse(effects.isPlaying);
            yield return null;
            Assert.That(voice.volume,Is.InRange(baseline*.899f,baseline+.001f),"Selection keeps the music close to its resting level.");
        }
        Play("KO_01");
        Play("UI_partida_buscar");
        yield return new WaitForSecondsRealtime(.15f);
        Assert.IsTrue(effects.isPlaying && ko.isPlaying);
        Assert.AreEqual("KO_01",ko.clip.name);
        Assert.That(voice.volume,Is.EqualTo(baseline*.35f).Within(.01f));
        Play("UI_heroe_seleccionar");
        yield return null;
        Assert.That(voice.volume,Is.EqualTo(baseline*.35f).Within(.01f),"A selection must not release an active KO's attenuation.");
        Play("KO_02");
        Play("hit");
        Assert.AreEqual("KO_02",ko.clip.name);
        yield return new WaitForSecondsRealtime(.22f);
        Assert.IsTrue(effects.isPlaying,"The longer UI effect should continue after both the KO and the short hit.");
        Assert.IsTrue(ko.isPlaying);
        while (ko.isPlaying) yield return null;
        yield return new WaitForSecondsRealtime(.15f);
        Assert.That(voice.volume,Is.EqualTo(baseline*.35f).Within(.01f));
        Play("hit");
        yield return new WaitForSecondsRealtime(.3f);
        Assert.That(voice.volume,Is.EqualTo(baseline*.35f).Within(.01f));
        yield return new WaitForSecondsRealtime(.5f);
        Assert.That(voice.volume,Is.InRange(baseline*.4f,baseline*.95f));
        yield return new WaitForSecondsRealtime(.8f);
        Assert.That(voice.volume,Is.EqualTo(baseline).Within(.01f));
    }

    [UnityTest] public IEnumerator FooterTouchesScreenEdgeAndOriginalPedestalRemainsAtPhoneSizes()
    {
        yield return Load();
        foreach(var size in new[]{new Vector2Int(320,568),new Vector2Int(393,852),new Vector2Int(768,1024)})
        {
            yield return Resize(size.x,size.y);Canvas.ForceUpdateCanvases();
            Assert.That(Bounds(Rect("Navigation")).yMin,Is.EqualTo(0).Within(1));
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Current brief"));
            var pedestal=Rect("Home wooden pedestal").GetComponent<Image>();
            Assert.AreSame(Resources.Load<LobbyFurnitureDefinition>("MonsterPouch/Styles/Furniture/classic").Pedestal,pedestal.sprite,"Keep the original base.");
            foreach(string name in new[]{"Lobby trophies","Lobby settings","Lobby news","Lobby missions","Lobby vending","Lobby resource Earthkens","Lobby resource Sunkens","Selected battle mode","BATALLA","Locked event"})
            {var bounds=Bounds((RectTransform)Button(name).transform);Assert.GreaterOrEqual(bounds.height,43.9f,name);Assert.GreaterOrEqual(bounds.width,43.9f,name);}
            foreach(var face in ui.CanvasRoot.GetComponentsInChildren<LobbyControlFace>())Assert.IsNotNull(face.GetComponent<CanvasRenderer>(),face.name);
            foreach(var face in ui.CanvasRoot.GetComponentsInChildren<PlayerAvatarGraphic>())Assert.IsNotNull(face.GetComponent<CanvasRenderer>(),face.CharacterId);
            Assert.Less(Bounds(Rect("Selected battle mode")).yMin,Bounds(Rect("Choose featured Monster")).yMin);
            Assert.Greater(Bounds(Rect("Lobby resource Earthkens")).yMin,Bounds(Rect("Lobby trophies")).yMax);
            Assert.Greater(Bounds(Rect("Lobby vending")).yMin,Bounds(Rect("Lobby missions")).yMax);
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Pouchpass reserved"));
            Assert.AreEqual(1,Rect("Lobby vending").GetComponentsInChildren<Button>().Length);
            Assert.AreEqual("0",Rect("Lobby trophy amount").GetComponent<Text>().text);
            yield return Capture("lobby-"+size.x+"x"+size.y);
        }
    }
    [UnityTest] public IEnumerator ModeIsSelectedAbovePlayAndRoutesToExistingBotAndFriendFlows()
    {
        yield return Load();ui.ShowBattleModes();Button("mode-friend").onClick.Invoke();yield return null;
        Assert.AreEqual("friend",ui.SelectedLobbyMode);Assert.IsTrue(Rect("Selected battle mode").GetComponentsInChildren<Text>().Any(t=>t.text.Contains("AMIGO")));
        Button("BATALLA").onClick.Invoke();yield return null;Assert.IsNotNull(Rect("Online room"));ui.CloseModal();
        ui.ShowBattleModes();yield return null;
        var duel=Button("mode-duel");Assert.IsTrue(duel.interactable);
        Assert.IsTrue(duel.GetComponentsInChildren<Text>().Any(t=>t.text.Contains("DUELO")));
        // Selecting DUELO starts live UGS discovery. Its screen and cancellation
        // are covered with isolated state by AutomaticDuelScreenPlayTests.
        // This fixture retains the existing AMIGO/BOT navigation checks.
        yield return Capture("battle-modes");Button("mode-bot").onClick.Invoke();yield return null;
        Button("BATALLA").onClick.Invoke();yield return null;Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);ui.Match.Menu();
        yield return Load();Assert.AreEqual("bot",ui.SelectedLobbyMode);
    }
    [UnityTest] public IEnumerator AvatarUnlockAndSelectionPersistWithoutChangingBriefOrOwnership()
    {
        var store=Store;identity=store.OpenOrCreate(false).ProfileId;
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(config,"popow"));
        foreach(string module in GuestTutorialModules.OrderedIds.Take(6))Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(module));
        Object.Destroy(config);yield return Load(false);
        ui.ShowProfileAvatars();yield return null;
        Assert.IsTrue(Button("Player avatar pokrak").interactable,"Locked icons remain inspectable.");
        Assert.IsFalse(ui.SelectProfileAvatar("pokrak"),"A missing character cannot be equipped.");
        Button("Player avatar pokrak").onClick.Invoke();yield return null;
        Assert.IsNotNull(Rect("Avatar requirement"));ui.CloseModal();
        Assert.AreEqual(LocalGuestProfileStore.UnlockResult.Unlocked,store.UnlockCharacter(ui.Match.Config,"test:cosmetic-unlock","pokrak",GuestUnlockSource.NormalPouch));
        var tricks=ui.Match.Config.Get("pokrak").Tricks;Assert.AreEqual(3,tricks.Length);
        for(int owned=0;owned<3;owned++)
        {
            ui.ShowProfileAvatars();yield return null;
            Assert.IsTrue(Button("Player avatar pokrak").interactable,"Locked icons remain inspectable with "+owned+" Tricks.");
            Assert.IsFalse(ui.SelectProfileAvatar("pokrak"),"Selection must remain blocked with "+owned+" permanent Tricks.");
            Assert.AreEqual(LobbyAvatarSelection.DefaultId,ui.SelectedProfileAvatar);
            Button("Player avatar pokrak").onClick.Invoke();yield return null;
            Assert.IsNotNull(Rect("Avatar requirement"));ui.CloseModal();
            Assert.AreEqual(LocalGuestProfileStore.UnlockResult.Unlocked,
                store.UnlockAbility(ui.Match.Config,"test:cosmetic-trick-"+owned,"pokrak",tricks[owned].Id,GuestUnlockSource.NormalPouch));
        }
        // Settle the existing inventory normalizer before measuring cosmetic-only changes.
        ui.RenderPage();yield return null;
        ui.ShowProfileAvatars();yield return null;Assert.IsTrue(Button("Player avatar pokrak").interactable);
        string guestFile=Path.Combine(GuestDirectory,"guest-profile.json"),deckFile=Path.Combine(root,"Decks","decks.json");
        string guest=File.ReadAllText(guestFile),deck=File.ReadAllText(deckFile);
        Assert.IsTrue(ui.SelectProfileAvatar("pokrak"));yield return null;
        Assert.AreEqual(guest,File.ReadAllText(guestFile));Assert.AreEqual(deck,File.ReadAllText(deckFile));
        Assert.AreEqual("pokrak",ui.SelectedProfileAvatar);yield return Capture("battle-card");
        yield return Load(false);Assert.AreEqual("pokrak",ui.SelectedProfileAvatar);
        ui.ShowProfileAvatars();yield return null;yield return Capture("profile-icons");
    }
    [UnityTest] public IEnumerator HeaderLinksSettingsAndDailyGiftUseRealLocalState()
    {
        yield return Load();
        var profileBefore=Store.OpenOrCreate(true);
        string deck=File.ReadAllText(Path.Combine(root,"Decks","decks.json"));
        Button("Lobby news").onClick.Invoke();yield return null;Assert.IsNotNull(Rect("Lobby notice"));ui.CloseModal();
        Button("Lobby missions").onClick.Invoke();yield return null;Assert.IsNotNull(Button("Open existing tutorials"));yield return Capture("missions");ui.CloseModal();
        Button("Lobby vending").onClick.Invoke();yield return null;Assert.IsNotNull(Rect("Lobby vending panel"));yield return Capture("vending");ui.CloseModal();
        Button("Lobby settings").onClick.Invoke();yield return null;yield return Capture("quick-menu");
        Button("Friendly room").onClick.Invoke();yield return null;Assert.IsNotNull(Rect("Online room"));ui.CloseModal();
        Button("Lobby settings").onClick.Invoke();Button("Open settings").onClick.Invoke();yield return null;yield return Capture("settings");
        var slider=Rect("Settings Effects slider").GetComponent<Slider>();slider.value=.37f;
        Assert.That(PlayerPrefs.GetFloat("monster-pouch.volume"),Is.EqualTo(.37f).Within(.001f));
        Assert.That(((AudioSource)typeof(LocalGameUI).GetField("audioSource",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(ui)).volume,Is.EqualTo(.37f).Within(.001f));
        Button("Settings rename").onClick.Invoke();yield return null;
        Rect("Player name").GetComponent<InputField>().text="Fafo";Button("Save player name").onClick.Invoke();yield return null;
        Assert.AreEqual("Fafo",PlayerPrefs.GetString("monster-pouch.player-name"));ui.CloseModal();
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Gift available"&&r.gameObject.activeInHierarchy));
        Button("Lobby settings").onClick.Invoke();Button("Daily gift").onClick.Invoke();yield return null;yield return Capture("daily-gift-ready");
        Assert.IsFalse(Rect("Daily gift panel").GetComponentsInChildren<Text>().Any(t=>t.text.Contains("%")),"Opening a gift must not show a probability table.");
        Assert.IsTrue(Button("Claim daily gift").interactable);
        Assert.IsTrue(Button("Gift artwork").interactable);Button("Gift artwork").onClick.Invoke();yield return null;yield return Capture("daily-gift-claimed");
        Assert.IsNotNull(Rect("Daily gift reward"));
        Assert.IsFalse(Rect("Daily gift reward").GetComponentsInChildren<Text>().Any(t=>t.text.Contains("%")));
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Gift available"&&r.gameObject.activeInHierarchy));
        var gifts=new LocalDailyGiftStore(Path.Combine(GuestDirectory,"DailyGifts"));var earned=gifts.Read(identity);
        Assert.AreEqual(1,earned.Receipts.Count);
        Assert.AreEqual("+"+earned.Receipts[0].Amount,Rect("Daily gift reward amount").GetComponent<Text>().text);
        var currencyIcon=Resources.Load<Sprite>("MonsterPouch/UI/Lobby/Header/"+earned.Receipts[0].Currency.ToString().ToLowerInvariant().TrimEnd('s'));
        Assert.IsNotNull(currencyIcon);
        Assert.IsTrue(Rect("Daily gift reward").GetComponentsInChildren<Image>().Any(i=>i.sprite==currencyIcon));
        Assert.IsFalse(Rect("Daily gift reward").GetComponentsInChildren<Text>().Any(t=>new[]{"earthkens","sunkens","saturnkens"}.Any(n=>t.text.IndexOf(n,StringComparison.OrdinalIgnoreCase)>=0)));
        Button("Close daily gift reward").onClick.Invoke();yield return null;
        Button("Lobby resource Earthkens").onClick.Invoke();yield return null;
        Assert.IsFalse(Button("Claim daily gift").interactable);Assert.IsFalse(Button("Gift artwork").interactable);
        Button("Claim daily gift").onClick.Invoke();yield return null;Assert.AreEqual(1,gifts.Read(identity).Receipts.Count);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Daily gift reward"&&r.gameObject.activeInHierarchy),"A repeated claim must not present another reward.");
        ui.CloseModal();yield return Capture("lobby-gift-claimed");Assert.AreEqual(LobbyAccountSummary.Number(earned.Balance(DailyGiftCurrency.Earthkens)),Rect("Lobby amount Earthkens").GetComponent<Text>().text);
        Assert.AreEqual(LobbyAccountSummary.Number(earned.Balance(DailyGiftCurrency.Sunkens)),Rect("Lobby amount Sunkens").GetComponent<Text>().text);
        var profileAfter=Store.OpenOrCreate(true);
        Assert.AreEqual(1,profileAfter.WalletEvents.Count,"The daily receipt must credit the spendable wallet once.");
        Assert.AreEqual(earned.Receipts[0].Amount,profileAfter.WalletEvents[0].Amounts.Single().Amount);
        var expectedCurrency=earned.Receipts[0].Currency==DailyGiftCurrency.Earthkens?PermanentCurrency.Earthcoins:
            earned.Receipts[0].Currency==DailyGiftCurrency.Sunkens?PermanentCurrency.Suncoins:PermanentCurrency.Saturncoins;
        Assert.AreEqual(expectedCurrency,profileAfter.WalletEvents[0].Amounts.Single().Currency);
        // A gift changes the wallet and its revision, never ownership or onboarding.
        profileAfter.WalletEvents=profileBefore.WalletEvents;profileAfter.Revision=profileBefore.Revision;
        Assert.AreEqual(JsonUtility.ToJson(profileBefore),JsonUtility.ToJson(profileAfter));
        Assert.AreEqual(deck,File.ReadAllText(Path.Combine(root,"Decks","decks.json")));
        yield return Load();Button("Lobby resource Earthkens").onClick.Invoke();yield return null;Assert.IsFalse(Button("Claim daily gift").interactable);
        Assert.AreEqual(1,Store.OpenOrCreate(true).WalletEvents.Count,"Reloading imports the same receipt without granting again.");
    }
    FileStream lockedGuest;
    IEnumerator CaseTap(string name)=>CaseRoomTestGuest.Tap(Button(name));
    IEnumerator LoadCaseAccount()
    {
        var store=Store;identity=store.OpenOrCreate(false).ProfileId;
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        try
        {
            Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(config,"cael"));
            foreach(string module in new[]{GuestTutorialModules.FirstContact,GuestTutorialModules.SimpleCombat})
                Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(module,config));
            // Keep both the historical mascot and the hidden Monster available for their fixtures.
            var profile=store.Reload();
            profile.QuickTutorialRewardOrder=new List<string>{"antidota","flo","rosie","kayon","anuik"};
            typeof(LocalGuestProfileStore).GetMethod("Save",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(store,new object[]{profile});
            CaseRoomTestGuest.FinishTutorial(store,config);
        }
        finally{Object.Destroy(config);}
        yield return Load(false);
        ui.Match.Menu();ui.CloseModal();ui.RenderPage();yield return null;
    }

    void CheckInert(int index,bool spent)
    {
        var slot=Rect("Pouch room slot "+index);
        Assert.IsEmpty(slot.GetComponentsInChildren<Button>(true));
        Assert.IsEmpty(slot.GetComponentsInChildren<Text>(true));
        Assert.IsNotNull(slot.Find((spent?"Pouch room spent ":"Pouch room empty ")+index));
        Assert.IsNull(slot.Find("Pouch room artwork "+index));
        Assert.IsNull(slot.Find("Case probabilities "+index));
    }

    IEnumerator ContinueCaseReward(string name="Continue after pouch reward")
    {
        float deadline=Time.realtimeSinceStartup+8;
        while(!Button(name).interactable&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(Button(name).interactable);
        yield return CaseTap(name);
    }

    [UnityTest] public IEnumerator PouchRoomOpensFiveEmptySlotsSafelyAndClosesWithoutChangingTheAccount()
    {
        yield return LoadCaseAccount();ui.RenderPage();yield return null;
        // The first read starts today's empty cycle. It grants no currency or character.
        var before=Store.Reload();yield return CaseTap("Lobby cases");
        var initialized=Store.Reload();Assert.AreEqual(before.WalletEvents.Count,initialized.WalletEvents.Count);
        foreach(PermanentCurrency currency in Enum.GetValues(typeof(PermanentCurrency)))Assert.AreEqual(before.FreeBalance(currency),initialized.FreeBalance(currency));
        Assert.AreEqual(before.CharacterUnlocks.Count,initialized.CharacterUnlocks.Count);Assert.AreEqual(before.Starter.Deck.Monster,initialized.Starter.Deck.Monster);
        yield return CaseTap("Close pouch room");
        var savedFiles=Directory.GetFiles(root,"*.json",SearchOption.AllDirectories).ToDictionary(p=>p,File.ReadAllText);
        foreach(var size in new[]{new Vector2Int(320,568),new Vector2Int(393,852),new Vector2Int(1280,720)})
        {
            GameText.SetLanguage(size.x!=1280);yield return Resize(size.x,size.y);
            var safe=size.x==393?new Rect(19,34,355,780):new Rect(0,0,size.x,size.y);
            typeof(LocalGameUI).GetMethod("ApplyViewportLayout",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,new object[]{safe});
            ui.RenderPage();yield return null;
            var entry=Button("Lobby cases");
            Assert.AreEqual(GameText.Spanish?"ESTUCHES":"CASES",entry.GetComponentInChildren<Text>().text);
            yield return CaseRoomTestGuest.Tap(entry);Canvas.ForceUpdateCanvases();
            var room=Rect("Pouch room panel");
            var slots=room.GetComponentsInChildren<RectTransform>().Where(r=>r.name.StartsWith("Pouch room slot ",StringComparison.Ordinal)).ToArray();
            Assert.AreEqual(5,slots.Length);
            for(int index=0;index<slots.Length;index++)
            {
                var slot=slots.Single(s=>s.name=="Pouch room slot "+index);
                Assert.IsEmpty(slot.GetComponentsInChildren<Button>(),"Empty containers cannot spend or open an invented reward.");
                CheckInert(index,false);
            }
            foreach(var control in slots.Concat(new[]{(RectTransform)Button("Close pouch room").transform}))
            {
                var bounds=Bounds(control);
                Assert.GreaterOrEqual(bounds.xMin,safe.xMin-1,control.name);Assert.LessOrEqual(bounds.xMax,safe.xMax+1,control.name);
                Assert.GreaterOrEqual(bounds.yMin,safe.yMin-1,control.name);Assert.LessOrEqual(bounds.yMax,safe.yMax+1,control.name);
            }
            yield return Capture("pouch-room-"+size.x+"x"+size.y,true);
            yield return CaseTap("Close pouch room");
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Pouch room panel"&&r.gameObject.activeInHierarchy));
            Assert.IsNotNull(Button("Lobby settings"));
        }
        CollectionAssert.AreEquivalent(savedFiles.Keys,Directory.GetFiles(root,"*.json",SearchOption.AllDirectories),"Navigation cannot create an inventory or reward receipt.");
        foreach(var savedFile in savedFiles)Assert.AreEqual(savedFile.Value,File.ReadAllText(savedFile.Key),savedFile.Key);
        GameText.SetLanguage(true);
    }
    [UnityTest] public IEnumerator FullMatchVictoryUnlocksOnePouchAndOpeningsKeepTheirSlotsAndCommittedRewards()
    {
        yield return LoadCaseAccount();
        yield return CompletePouchMatch(true);
        var earned=Store.Reload();Assert.AreEqual(1,earned.Pouches.Count);Assert.AreEqual(GuestPouchKind.Blue,earned.Pouches[0].Kind);
        Assert.AreEqual(ui.Match.SessionId,earned.PouchVictories.Single().MatchId);
        Assert.AreEqual("bot",earned.PouchVictories.Single().SourceModeId);
        ui.Match.Pause(true);ui.Match.Pause(false);yield return null;
        Assert.AreEqual(1,Store.Reload().Pouches.Count,"Repeated result notifications cannot grant another opportunity.");
        ui.Match.Menu();ui.RenderPage();yield return null;
        yield return CaseTap("Lobby cases");
        yield return CaseTap("Pouch room slot 0");yield return CaseRoomTestGuest.AwaitSingleTap(ui);
        var opened=Store.Reload();Assert.AreEqual(1,opened.PouchOpenings.Count);Assert.AreEqual(1,opened.Pouches.Count);
        var receipt=opened.PouchOpenings.Single();
        if(receipt.RewardKind==GuestPouchRewardKind.Resources)
        {
            var reward=receipt.Amounts.Single();Assert.AreEqual(earned.FreeBalance(reward.Currency)+reward.Amount,opened.FreeBalance(reward.Currency));
            Assert.AreEqual("+"+reward.Amount,Rect("Pouch room reward amount").GetComponent<Text>().text);
        }
        else
        {
            Assert.IsTrue(opened.OwnsCharacter(receipt.CharacterId));
            Assert.IsNotNull(Rect("Pouch room reward character"));
        }
        yield return Capture("pouch-room-fresh-reward-393x852",true);
        yield return ContinueCaseReward();
        CheckInert(0,true);CheckInert(1,false);

        // Synthetic completed victories only control rare art/prize selection in this
        // isolated fixture; the first opportunity above uses the real BO5 callback.
        GrantFixturePouch("fixture-room-two");GrantFixturePouch("fixture-room-three");
        GrantFixturePouch("fixture-room-character",true);GrantFixturePouch("fixture-room-five");
        ui.CloseModal();yield return CaseTap("Lobby cases");
        var full=Store.Reload();Assert.AreEqual(5,full.Pouches.Count);
        var dedicated=full.Pouches.Single(p=>p.SlotIndex==3);Assert.AreEqual(GuestPouchKind.Faction,dedicated.Kind);

        var expected=Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/"+dedicated.WorldId);
        Assert.IsNotNull(expected);Assert.IsTrue(Rect("Pouch room artwork 3").GetComponentsInChildren<Image>().Any(i=>i.sprite==expected));
        yield return Capture("pouch-room-earned-five-393x852",true);
        yield return CaseTap("Close pouch room");yield return Resize(1280,720);yield return CaseTap("Lobby cases");
        yield return Capture("pouch-room-earned-five-1280x720",true);
        yield return CaseTap("Pouch room slot 3");yield return CaseRoomTestGuest.AwaitSingleTap(ui);
        var characterReceipt=Store.Reload().PouchOpenings.Single(o=>o.PouchId==dedicated.Id);
        Assert.AreEqual(ui.Match.Config.Get(characterReceipt.CharacterId).DisplayName,Rect("Pouch room reward character").GetComponent<Text>().text);
        Assert.IsTrue(Store.Reload().OwnsCharacter(characterReceipt.CharacterId));Assert.AreEqual(2,Store.Reload().PouchOpenings.Count);
        yield return Capture("pouch-room-character-reward-1280x720",true);
        yield return Load(false);
        Assert.AreEqual(5,Store.Reload().Pouches.Count);Assert.AreEqual(2,Store.Reload().PouchOpenings.Count);
        yield return CompletePouchMatch(false);
        Assert.AreEqual(5,Store.Reload().Pouches.Count);Assert.AreEqual(5,Store.Reload().PouchVictories.Count,"A completed defeat does not grant a victory receipt.");
    }
    [UnityTest,Platform("Win")] public IEnumerator FailedPouchVictoryAndOpeningRetryWithoutLosingOrDuplicatingTheReceipt()
    {
        yield return LoadCaseAccount();
        int walletEventsBefore=Store.Reload().WalletEvents.Count;
        string primary=Path.Combine(GuestDirectory,"guest-profile.json"),before=File.ReadAllText(primary);
        using(lockedGuest=new FileStream(primary,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            yield return CompletePouchMatch(true);ui.Match.Menu();yield return null;
            Assert.AreEqual(before,File.ReadAllText(primary));
        }
        ui.RenderPage();yield return CaseTap("Lobby cases");
        Assert.AreEqual(1,Store.Reload().Pouches.Count);Assert.AreEqual(1,Store.Reload().PouchVictories.Count);
        // The wallet and pouch have separate retry queues. Let the fixed
        // victory credit settle first so that a later file lock tests only
        // the extra reward from opening this specific case.
        var victoryId=GuestMatchVictoryReward.ReceiptId(Store.Reload().PouchVictories.Single().MatchId);
        var deadline=Time.realtimeSinceStartup+12;
        while(!Store.Reload().WalletEvents.Any(entry=>entry.Id==victoryId)&&Time.realtimeSinceStartup<deadline)
            yield return new WaitForSecondsRealtime(.15f);
        var afterVictory=Store.Reload();
        var fixedCredit=afterVictory.WalletEvents.Single(entry=>entry.Id==victoryId);
        Assert.AreEqual(GuestMatchVictoryReward.ApprovalId,fixedCredit.SourceId);
        Assert.AreEqual(2,fixedCredit.Amounts.Length);
        foreach(var currency in new[]{PermanentCurrency.Earthcoins,PermanentCurrency.Suncoins})
            Assert.AreEqual(20,fixedCredit.Amounts.Single(amount=>amount.Currency==currency).Amount);
        Assert.AreEqual(walletEventsBefore+1,afterVictory.WalletEvents.Count);
        int beforeOpening=afterVictory.WalletEvents.Count;
        string granted=File.ReadAllText(primary);
        using(lockedGuest=new FileStream(primary,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            yield return CaseTap("Pouch room slot 0");
            Assert.IsFalse(ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>().Committed);
            Assert.IsTrue(Button("Tap selected case").interactable);
            Assert.AreEqual(granted,File.ReadAllText(primary));
            Assert.IsEmpty(Store.Reload().PouchOpenings);Assert.AreEqual(beforeOpening,Store.Reload().WalletEvents.Count);
        }
        yield return CaseTap("Tap selected case");yield return CaseRoomTestGuest.AwaitSingleTap(ui);
        var paid=Store.Reload();
        Assert.AreEqual(1,paid.PouchOpenings.Count);
        var openedReward=paid.PouchOpenings.Single();
        Assert.AreEqual(beforeOpening+(openedReward.RewardKind==GuestPouchRewardKind.Resources?1:0),paid.WalletEvents.Count);
        Assert.AreEqual(1,paid.WalletEvents.Count(entry=>entry.Id==victoryId));
        if(openedReward.RewardKind==GuestPouchRewardKind.Resources)
        {
            var prize=openedReward.Amounts.Single();
            Assert.AreEqual(afterVictory.FreeBalance(prize.Currency)+prize.Amount,paid.FreeBalance(prize.Currency));
        }
        else Assert.IsTrue(paid.OwnsCharacter(openedReward.CharacterId));
        yield return ContinueCaseReward();CheckInert(0,true);
        yield return Load(false);Assert.AreEqual(1,Store.Reload().Pouches.Count);Assert.AreEqual(1,Store.Reload().PouchOpenings.Count);
    }
    [UnityTest] public IEnumerator Qa34ExtraCasesPageIndependentlyAndDisappearOnlyWhenOpened()
    {
        yield return LoadCaseAccount();
        var grant=Store.GrantEconomyReward(ui.Match.Config,GuestEconomyConfig.LoadDefault(),"test-extra",
            Array.Empty<PlayerMachineAmount>(),new[]{new GuestEconomyPouchSpec{ProductId="general",Count=12}},DateTime.UtcNow);
        Assert.AreEqual(GuestPouchRoomStatus.Granted,grant.Status);
        string id=grant.Profile.EconomyPouches[10].Instance.Id;
        yield return CaseTap("Lobby cases");
        for(int i=0;i<5;i++)CheckInert(i,false);
        string primary=Path.Combine(GuestDirectory,"guest-profile.json"),before=File.ReadAllText(primary);
        yield return CaseTap("Pouch room other rewards");
        for(int page=0;page<3;page++)
        {
            var room=Rect("Other case rewards");
            var cases=room.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("Economy pouch ep-",StringComparison.Ordinal)).ToArray();
            Assert.AreEqual(page<2?5:2,cases.Length);
            Assert.IsTrue(cases.All(b=>b.GetComponentsInChildren<Text>(true).Length==0));
            Assert.AreEqual(page>0,Button("Other rewards previous").interactable);
            Assert.AreEqual(page<2,Button("Other rewards next").interactable);
            if(page<2){yield return CaseTap("Other rewards next");}
        }
        Assert.AreEqual(before,File.ReadAllText(primary),"Pagination cannot change the inventory or pay rewards.");
        var opening=Button("Economy pouch "+id);
        yield return CaseRoomTestGuest.Tap(opening,staleCallback:true);
        Assert.IsNotNull(Rect("Claimed case opening"));
        yield return CaseRoomTestGuest.AwaitSingleTap(ui);
        Assert.AreEqual(id,Store.Reload().EconomyOpenings.Single().PouchId);
        Assert.IsNotNull(Rect("Economy committed reward"));
        yield return ContinueCaseReward("Close economy reward");
        Assert.IsFalse(Rect("Other case rewards").GetComponentsInChildren<Button>().Any(b=>b.name=="Economy pouch "+id));
        Assert.IsTrue(Button("Other rewards previous").interactable);
        Assert.IsFalse(Button("Other rewards next").interactable);
        string saved=File.ReadAllText(primary);
        typeof(LocalGameUI).GetMethod("OpenEconomyRewardPouch",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,new object[]{id});
        yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="Economy committed reward"||t.name=="Claimed case opening"));
        Assert.AreEqual(saved,File.ReadAllText(primary));
    }

    [UnityTest] public IEnumerator PouchHookRequiresACompleteBestOfFiveAndIgnoresClientOnlineVictories()
    {
        yield return LoadCaseAccount();
        var match=ui.Match;match.StartMatch("bugaloo",StarterRoster.Whelps.ToArray(),20261025);
        var capture=typeof(LocalGameUI).GetMethod("UpdatePouchRoomVictory",BindingFlags.Instance|BindingFlags.NonPublic);
        var roundUI=match.Config.RoundUI;int oldWins=roundUI.maxRoundsToWin;
        Action<MatchPhase,int,int,bool> state=(phase,player,rival,training)=>{
            SetPouchMatchProperty("SessionId",Guid.NewGuid().ToString("N"));SetPouchMatchProperty("Phase",phase);
            SetPouchMatchProperty("PlayerWins",player);SetPouchMatchProperty("BotWins",rival);SetPouchMatchProperty("IsTraining",training);
            capture.Invoke(ui,new object[]{true});
        };
        try
        {
            state(MatchPhase.RoundResult,3,0,false);state(MatchPhase.MatchResult,3,0,true);
            state(MatchPhase.MatchResult,2,0,false);state(MatchPhase.MatchResult,3,3,false);
            state(MatchPhase.MatchResult,3,-1,false);
            roundUI.maxRoundsToWin=1;state(MatchPhase.MatchResult,1,0,false);
            Assert.AreEqual(0,Store.Reload().Pouches.Count);
            roundUI.maxRoundsToWin=3;
            foreach(bool online in new[]{false,true})
            {
                SetPouchMatchProperty("IsOnline",online);state(MatchPhase.MatchResult,3,2,false);
                capture.Invoke(ui,new object[]{true});
            }
            var profile=Store.Reload();
#if ERONYA_BOT_BETA
            Assert.IsEmpty(profile.Pouches,"The beta journal owns the result.");
#else
            Assert.AreEqual(1,profile.Pouches.Count);
            CollectionAssert.AreEquivalent(new[]{"bot"},profile.PouchVictories.Select(r=>r.SourceModeId));
#endif
        }
        finally{roundUI.maxRoundsToWin=oldWins;SetPouchMatchProperty("IsOnline",false);match.Menu();}
        yield return null;
    }
    void SetPouchMatchProperty(string name,object value)
    {
        var property=ui.Match.GetType().GetProperty(name,BindingFlags.Instance|BindingFlags.Public);
        Assert.IsNotNull(property,name);property.GetSetMethod(true).Invoke(ui.Match,new[]{value});
    }

    IEnumerator CompletePouchMatch(bool won)
    {
        var match=ui.Match;int before=Store.Reload().Pouches.Count;
        // BeginRound rejects callbacks on disabled controllers. Keep its real map
        // transition and introduction alive while advancing the combat clock.
        match.enabled=true;
        match.StartMatch("bugaloo",StarterRoster.Whelps.ToArray(),20261024);yield return null;
        Assert.AreEqual(3,match.WinsToWin);
        for(int round=1;round<=match.WinsToWin;round++)
        {
            float deadline=Time.realtimeSinceStartup+15;
            while((match.Phase==MatchPhase.RoundResult||match.RoundTransitionPending||match.RoundIntroductionPending||
                ui.MapTransitionActive||ui.AreRoundArrivalsInProgress)&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.AreEqual(MatchPhase.Preparation,match.Phase);
            Assert.AreEqual(round,match.Round);
            Assert.IsFalse(match.RoundIntroductionPending||match.RoundTransitionPending||ui.MapTransitionActive);
            match.Ready();
            Assert.AreEqual(MatchPhase.Combat,match.Phase);
            for(int tick=0;tick<200&&match.Phase==MatchPhase.Combat;tick++)
            {
                var losingSide=won?match.RivalSide:match.LocalSide;
                foreach(var actor in match.Actors.Values.Concat(match.Simulation.CombatOnlyUnits)
                    .Where(a=>a!=null&&a.IsAlive&&a.Side==losingSide).Distinct().ToArray())actor.ApplyDamage(actor.CurrentHealth);
                match.Advance(.1f);yield return null;
            }
            Assert.AreEqual(round,won?match.PlayerWins:match.BotWins);
            if(round<match.WinsToWin)
            {
                Assert.AreEqual(MatchPhase.RoundResult,match.Phase);
                Assert.AreEqual(before,Store.Reload().Pouches.Count,"A single round must not unlock an estuche.");
                match.Advance(match.RoundTransitionDuration+.1f);yield return null;
            }
        }
        Assert.AreEqual(MatchPhase.MatchResult,match.Phase);
    }
    [UnityTest] public IEnumerator Qa34SelectedOddsAreReadOnlyAndOneTapCommitsOnlyTheChosenCase()
    {
        yield return LoadCaseAccount();GrantFixturePouch("case-touch-selected");GrantFixturePouch("case-touch-other");
        yield return CaseTap("Lobby cases");
        var selected=Store.Reload().Pouches.First();string primary=Path.Combine(GuestDirectory,"guest-profile.json");
        string before=File.ReadAllText(primary);var expected=GuestCaseOdds.ForSelected(Store.Reload(),ui.Match.Config,selected.Id);
        yield return CaseTap("Case probabilities 0");
        var odds=Rect("Selected case probabilities").GetComponentsInChildren<Text>(true);
        var expectedPercentages=expected.Rows.Where(r=>r.Group==GuestCaseOddsGroup.Resources)
            .GroupBy(r=>new{r.Currency,r.Amount}).Select(g=>g.Sum(r=>r.Percentage)).ToList();
        if(expected.CharacterPercentage>0)expectedPercentages.Add(expected.CharacterPercentage);
        CollectionAssert.AreEquivalent(expectedPercentages.Select(p=>p.ToString("0.####",System.Globalization.CultureInfo.InvariantCulture)+"%"),
            odds.Where(t=>t.text.EndsWith("%",StringComparison.Ordinal)).Select(t=>t.text));
        Assert.AreEqual(before,File.ReadAllText(primary));yield return CaseTap("Close case probabilities");
        yield return CaseRoomTestGuest.Tap(Button("Pouch room slot 0"),staleCallback:true);
        var flow=ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>();
        Assert.IsTrue(flow.Committed);
        yield return CaseRoomTestGuest.AwaitSingleTap(ui);
        var after=Store.Reload();Assert.AreEqual(selected.Id,after.PouchOpenings.Single().PouchId);
        Assert.AreEqual(2,after.Pouches.Count);string committed=File.ReadAllText(primary);
        yield return ContinueCaseReward();CheckInert(0,true);
        Assert.IsNotNull(Button("Case probabilities 1"));
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="Pouch room reward"));
        Assert.AreEqual(committed,File.ReadAllText(primary));
        yield return Load(false);yield return CaseTap("Lobby cases");
        CheckInert(0,true);Assert.AreEqual(committed,File.ReadAllText(primary));
    }
    [UnityTest] public IEnumerator Qa34RoadBasicAndFactionCasesUseTheSameOneTouchInventoryFlow()
    {
        yield return LoadCaseAccount();
        // Seed the isolated trophy history directly. A client victory report is
        // deliberately ineligible for a fresh competitive reward.
        var store=Store;var profile=store.Reload();
        for(int i=0;i<5;i++)
        {
            string match=Guid.NewGuid().ToString("N");
            var fixture=new TrophyMatchReceipt{
                PlayerId=profile.ProfileId,OpponentPlayerId="online-peer:case-fixture",MatchId=match,SourceModeId="online",
                PlayerTrophiesBefore=profile.Trophies,OpponentTrophiesBefore=0,
                EligibilityEvidenceId="local-online:"+match+":3:0:"+new string('A',64),
                Outcome=TrophyMatchOutcome.Victory,Eligibility=TrophyMatchEligibility.ApprovedCompetitive};
            var result=GuestTrophyLadder.CreateEngine().Record(profile.TrophyLadder,fixture,profile.TrophyLadder.Revision);
            Assert.AreEqual(TrophyLadderStatus.Applied,result.Status);
            profile.TrophyLadder=result.State;
        }
        profile.Revision++;profile.Validate();
        typeof(LocalGuestProfileStore).GetMethod("Save",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(store,new object[]{profile});
        var configuration=(GuestPouchRoomConfiguration)typeof(LocalGameUI).GetMethod("PouchRoomConfiguration",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,null);
        foreach(string milestone in new[]{"road-v1-0050","road-v1-0150"})
            Assert.AreEqual(GuestProgressionStatus.Claimed,Store.ClaimProgressionMilestone(ui.Match.Config,configuration,milestone,DateTime.UtcNow).Status);
        yield return CaseTap("Lobby cases");
        yield return CaseTap("Pouch room other rewards");
        for(int index=0;index<2;index++)
        {
            var pouch=Store.Reload().EconomyPouches[index];
            string slot="Economy pouch "+pouch.Instance.Id;
            string before=File.ReadAllText(Path.Combine(GuestDirectory,"guest-profile.json"));
            yield return CaseRoomTestGuest.Tap(Button(slot).GetComponentsInChildren<Button>().Single(b=>b.name=="Economy pouch probabilities"));
            var odds=Rect("Economy pouch odds");
            Assert.IsTrue(odds.GetComponentsInChildren<Text>(true).Any(t=>t.text.Contains("%")));
            Assert.AreEqual(before,File.ReadAllText(Path.Combine(GuestDirectory,"guest-profile.json")));
            yield return CaseRoomTestGuest.Tap(odds.GetComponentInChildren<Button>());
            yield return CaseTap(slot);
            var picture=ui.CanvasRoot.GetComponentInChildren<CasePouchGraphic>();
            var expected=Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/"+(index==0?"blue":pouch.Instance.WorldId));
            Assert.IsNotNull(expected);Assert.AreSame(expected,picture.Artwork);
            yield return CaseRoomTestGuest.AwaitSingleTap(ui);Assert.AreEqual(index+1,Store.Reload().EconomyOpenings.Count);
            Assert.IsEmpty(Store.Reload().PouchOpenings);yield return ContinueCaseReward("Close economy reward");
            Assert.IsFalse(Rect("Other case rewards").GetComponentsInChildren<Button>().Any(b=>b.name==slot));
        }
        string persisted=File.ReadAllText(Path.Combine(GuestDirectory,"guest-profile.json"));
        yield return Load(false);Assert.AreEqual(persisted,File.ReadAllText(Path.Combine(GuestDirectory,"guest-profile.json")));
    }
    [UnityTest] public IEnumerator Qa34HistoricalCharacterArtIsShownBeforeOpeningAndThenTheSlotIsInert()
    {
        yield return LoadCaseAccount();for(int i=0;i<4;i++)GrantFixturePouch("historical-case-"+i);
        var profile=Store.Reload();var old=profile.Pouches[3];
        old.Configuration=HistoricalCaseConfiguration();
        // A hidden Monster deliberately uses blue art. A public, unowned Whelp
        // exercises the historical character-specific faction artwork.
        old.Kind=GuestPouchKind.Character;old.CharacterId="flo";old.CharacterRoll=0;
        old.BasicWorldIds=Array.Empty<string>();old.CharacterOrder=Array.Empty<string>();old.EconomyPool=Array.Empty<GuestEconomyCharacter>();
        typeof(LocalGuestProfileStore).GetMethod("Save",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(Store,new object[]{profile});
        yield return CaseTap("Lobby cases");yield return CaseTap("Case probabilities 3");
        Assert.IsTrue(Rect("Selected case odds character").GetComponentsInChildren<Text>().Any(t=>t.text=="30%"));
        yield return CaseTap("Close case probabilities");yield return CaseTap("Pouch room slot 3");
        Assert.AreSame(Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/"+BriefCollectionFilter.FactionOf("flo")),ui.CanvasRoot.GetComponentInChildren<CasePouchGraphic>().Artwork);
        yield return CaseRoomTestGuest.AwaitSingleTap(ui);Assert.IsTrue(Store.Reload().OwnsCharacter("flo"));
        yield return ContinueCaseReward();
        string before=File.ReadAllText(Path.Combine(GuestDirectory,"guest-profile.json"));
        CheckInert(3,true);
        Assert.AreEqual("flo",Store.Reload().PouchOpenings.Single().CharacterId);
        Assert.AreEqual(before,File.ReadAllText(Path.Combine(GuestDirectory,"guest-profile.json")));
    }
    static GuestPouchRoomConfiguration HistoricalCaseConfiguration()=>new GuestPouchRoomConfiguration{
        ApprovalId="historical-case-fixture",ResourceTableId="historical-47",Resources=new[]{
            new GuestPouchResourceReward{Currency=PermanentCurrency.Earthcoins,Amount=47,Chances=10000}}};
    [UnityTest] public IEnumerator Qa34HistoricalOpenedCaseKeepsItsCommittedAmountWithoutAnEntryPoint()
    {
        yield return LoadCaseAccount();var profile=Store.Reload();profile.PouchRoomDay="";
        typeof(LocalGuestProfileStore).GetMethod("Save",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(Store,new object[]{profile});
        var frozen=HistoricalCaseConfiguration();
        var yesterday=DateTime.UtcNow.AddDays(-1);
        var acquired=AcquireCase("historic-acquisition",frozen,yesterday,maximum=>0);
        Assert.AreEqual(GuestPouchRoomStatus.Granted,acquired.Status);
        Assert.AreEqual(GuestPouchRoomStatus.Opened,Store.OpenPouch(ui.Match.Config,frozen,acquired.VictoryReceipt.PouchId,"historic-open",yesterday).Status);
        yield return CaseTap("Lobby cases");
        string primary=Path.Combine(GuestDirectory,"guest-profile.json"),before=File.ReadAllText(primary);
        CheckInert(0,false);
        Assert.AreEqual(47L,Store.Reload().PouchOpenings.Single().Amounts.Single().Amount);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="Pouch room reward"));
        Assert.AreEqual(before,File.ReadAllText(primary));
    }
    GuestPouchRoomResult AcquireCase(string id,GuestPouchRoomConfiguration config,DateTime utc,Func<int,int> sample)
    {
        var request=new GuestPouchVictoryRequest{MatchId=id,SourceModeId="bot",Completed=true,Won=true,CompletedUtc=utc};
        return (GuestPouchRoomResult)typeof(LocalGuestProfileStore).GetMethods(BindingFlags.Instance|BindingFlags.NonPublic)
            .Single(m=>m.Name=="RecordPouchVictoryCore"&&m.GetParameters().Length==5)
            .Invoke(Store,new object[]{ui.Match.Config,config,request,utc,sample});
    }
    void GrantFixturePouch(string id,bool historicalFaction=false)
    {
        var config=historicalFaction?HistoricalCaseConfiguration():GuestEconomyConfig.LoadDefault().CreatePouchConfiguration();
        int calls=0;
        int Sample(int maximum)=>historicalFaction&&calls++==0?7500:0;
        Assert.AreEqual(GuestPouchRoomStatus.Granted,AcquireCase(id,config,DateTime.UtcNow,Sample).Status);
    }
    [UnityTest] public IEnumerator AccountSummaryUsesTrophiesAndKeepsLargeAmountsInsideHeaderInBothLanguages()
    {
        yield return Load();
        for(int i=0;i<52;i++)RecordTrophyFixture(true);
        Assert.IsTrue((bool)typeof(LocalGameUI).GetMethod("ReloadGuestAvailability",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,null));
        Assert.Throws<ArgumentException>(()=>ui.SetLobbyAccountSummary(new LobbyAccountSummary(Guid.NewGuid().ToString("N"),1,1,1)));
        foreach(bool language in new[]{true,false})
        {
            GameText.SetLanguage(language);ui.SetLobbyAccountSummary(new LobbyAccountSummary(identity,18140,18140,1546));yield return Resize(320,568);
            Assert.AreEqual("1 560",Rect("Lobby trophy amount").GetComponent<Text>().text,"Copas use the persisted account, never the presentation override.");
            Assert.AreEqual("18 140",Rect("Lobby amount Earthkens").GetComponent<Text>().text);
            Assert.IsFalse(Rect("Lobby trophies").GetComponentsInChildren<Text>().Any(t=>t.text.Contains("NIVEL")||t.text.Contains("LEVEL")));
            yield return null;Canvas.ForceUpdateCanvases();
            foreach(string name in new[]{"Lobby trophy amount","Lobby amount Earthkens","Lobby amount Sunkens"})
            {var text=Rect(name).GetComponent<Text>();Assert.AreEqual(1,text.cachedTextGenerator.lineCount,name);Assert.GreaterOrEqual(text.cachedTextGenerator.characterCountVisible,text.text.Length,name);}
        }
        ui.SetLobbyAccountSummary(null);GameText.SetLanguage(true);ui.RenderPage();
    }

    void RecordTrophyFixture(bool won)
    {
        var result=Store.RecordTrophyResult(new GuestTrophyResultRequest {
            MatchId=Guid.NewGuid().ToString("N"),OpponentId="ui-test-peer",SourceModeId="online",
            PlayerWins=won?3:0,OpponentWins=won?0:3,VerifiedDigest=new string('A',64)
        });
        Assert.AreEqual(GuestTrophyResultStatus.Applied,result.Status);
    }
    [UnityTest] public IEnumerator AccountTrophiesUnlockUnifiedRoyalSelectionAndRelockItAfterDemotion()
    {
        yield return Load();ui.ShowMapSkins();yield return null;
        Assert.IsFalse(MapGalleryTestAccess.Inspect(ui,TableStyle.CampoReal).interactable);
        Assert.IsTrue(MapGalleryTestAccess.Inspect(ui,TableStyle.GrandCasaHotel).interactable);
        ui.SelectTableSkin(TableStyle.CampoReal);Assert.AreEqual(TableStyle.Naturalis,CardTableTheme.Current);
        long royal=GuestTrophyLadder.CreatePolicy().Stages.Single(s=>s.BoardId=="royal").MinimumTrophies;
        while(Store.Reload().Trophies<royal)RecordTrophyFixture(true);
        ui.ShowMapSkins();yield return null;Assert.AreEqual(royal,ui.AccountTrophies);
        var use=MapGalleryTestAccess.Inspect(ui,TableStyle.CampoReal);Assert.IsTrue(use.interactable);use.onClick.Invoke();
        yield return new WaitForSecondsRealtime(MapIrisTransition.Duration+.2f);
        Assert.AreEqual(TableStyle.CampoReal,CardTableTheme.Current);Assert.AreEqual(CardTableTheme.Current,CardTableTheme.Lobby);
        RecordTrophyFixture(false);ui.ShowMapSkins();yield return null;
        Assert.Less(ui.AccountTrophies,royal);Assert.IsFalse(MapGalleryTestAccess.Inspect(ui,TableStyle.CampoReal).interactable);
        Assert.AreEqual(royal,Store.Reload().HighestTrophies,"Current trophies control access, not the record.");
        Assert.AreEqual(CardTableTheme.Current,CardTableTheme.Lobby);yield return Capture("maps-unified-royal-relocked",true);
    }
    [UnityTest] public IEnumerator MapGalleryUsesAllSixCurrentRealmThresholdsAndKeepsCosmeticAccess()
    {
        yield return Load();var stages=GuestTrophyLadder.CreatePolicy().Stages.OrderBy(s=>s.MinimumTrophies).ToArray();Assert.AreEqual(6,stages.Length);
        foreach(var stage in stages)
        {
            while(Store.Reload().Trophies<stage.MinimumTrophies)RecordTrophyFixture(true);
            ui.ShowMapSkins();yield return null;Assert.AreEqual(stage.MinimumTrophies,ui.AccountTrophies);
            foreach(var candidate in stages)Assert.AreEqual(candidate.MinimumTrophies<=ui.AccountTrophies,ui.CanSelectTrophyBoard(CardTableTheme.FromMapId(candidate.BoardId)));
            Assert.IsTrue(ui.CanSelectTrophyBoard(TableStyle.Default));Assert.IsTrue(ui.CanSelectTrophyBoard(TableStyle.GrandCasaHotel));
            Assert.AreEqual(ui.CanSelectTrophyBoard(TableStyle.GrandCasaHotel),ui.CanSelectTrophyBoard(TableStyle.CasinoNight));
            var next=stages.FirstOrDefault(s=>s.MinimumTrophies>stage.MinimumTrophies);
            if(next!=null){var current=CardTableTheme.Current;ui.SelectLobbyStyle(next.BoardId);Assert.AreEqual(current,CardTableTheme.Current);Assert.AreEqual(current,CardTableTheme.Lobby);}
            var state=(MonsterPouch.Local.Boards.BoardScreenState)typeof(LocalGameUI).GetMethod("TrophyBoardState",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,null);
            Assert.AreEqual(stage.BoardId,state.CurrentBoardId);Assert.AreEqual(next?.MinimumTrophies,state.NextStageAt);Assert.AreEqual(stages.Length+3,state.Options.Length);
            Assert.IsNotNull(ui.CanvasRoot.GetComponentsInChildren<ScrollRect>().Single(s=>s.name=="Map gallery viewport"));
        }
        RecordTrophyFixture(true);ui.ShowMapSkins();yield return null;
        Assert.Greater(ui.AccountTrophies,stages.Last().MinimumTrophies);yield return Capture("maps-six-realms-policy",true);
    }
}
