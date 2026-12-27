#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class StarterSelectionPlayTests
{
    [Serializable] sealed class Envelope { public int Version; public string Payload,Sha256; }
    // Never downgrade a current guest by changing Version. Modern welcome and trophy
    // records did not exist in either of these formats.
    [Serializable] sealed class EarlyGuest
    {
        public int Version;
        public string ProfileKind="local-guest",ProfileId=Guid.NewGuid().ToString("N");
        public long Revision=4;
        public bool HasLegacyAccess=false;
        public StarterSelection[] StarterSelections=Array.Empty<StarterSelection>();
        public GuestOnboardingStage OnboardingStage=GuestOnboardingStage.ChooseStarter;
        public string[] CompletedTutorialModules=Array.Empty<string>();
    }

    const string Hero="cael";
    const string DeckKey="monster-pouch.decks.v1";
    const float StartupTimeout=LoadingArtworkScreen.MinimumDisplaySeconds+LoadingArtworkScreen.FadeSeconds+25f;
    static readonly string[] InitialPieces={"arboreo","guarda-veterano"};
    static readonly string[] LegacyKeys={"monster-pouch.progress.v1",DeckKey,"monster-pouch.monster","monster-pouch.whelps"};
    static readonly string[] Preferences=LegacyKeys.Concat(new[]{CardTableTheme.PreferenceKey,CardTableTheme.LobbyPreferenceKey}).ToArray();
    const BindingFlags HiddenStatic=BindingFlags.Static|BindingFlags.NonPublic;
    const BindingFlags HiddenInstance=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly PropertyInfo[] Overrides=new[]{"GuestProfileDirectoryOverride","ProgressionDirectoryOverride",
        "DeckDirectoryOverride","DevelopmentPersistentDirectoryOverride"}.Select(name=>typeof(LocalGameUI).GetProperty(name,HiddenStatic)).ToArray();
    static readonly FieldInfo DevelopmentScope=typeof(LocalAccountPreferences).GetField("DevelopmentScope",HiddenStatic);
    static readonly FieldInfo DeckField=typeof(LocalGameUI).GetField("decks",HiddenInstance);
    static readonly MethodInfo PrepareDeck=typeof(LocalGameUI).GetMethod("PrepareCurrentDeckForMatch",HiddenInstance);

    string root,previousScope,profileId;
    string[] previousDirectories,saved;
    bool[] existed;
    StartupAgeTestScope age;
    FileStream deckLock;
    LocalGameUI ui;
    MatchConfig catalogue;
    string GuestDirectory=>Path.Combine(root,"GuestProfile");
    string DeckDirectory=>Path.Combine(root,"PlayerDecks");
    string ProgressDirectory=>Path.Combine(root,"PlayerProgress");
    string GuestPrimary=>Path.Combine(GuestDirectory,"guest-profile.json");
    string GuestBackup=>Path.Combine(GuestDirectory,"guest-profile.backup.json");
    string DeckPrimary=>Path.Combine(DeckDirectory,"decks.json");
    string ProgressPrimary=>Path.Combine(ProgressDirectory,"progress.json");
    LocalGuestProfileStore Guests=>new LocalGuestProfileStore(GuestDirectory);
    DeckLibrary Decks=>(DeckLibrary)DeckField.GetValue(ui);
    LocalGuestProfile ReadGuest()
    {
        var store=Guests;
        var guest=store.Reload();
        Assert.IsFalse(store.NeedsRecovery,"The primary save must be readable in its own right.");
        return guest;
    }

    [SetUp] public void Setup()
    {
        Assert.IsNull(MonsterPouch.Local.Accounts.EronyaGoogleSelection.AccountDirectory);
        root=Path.Combine(Path.GetTempPath(),"MonsterPouchStarterPlayTests",Guid.NewGuid().ToString("N"));
        previousDirectories=Overrides.Select(property=>(string)property.GetValue(null)).ToArray();
        previousScope=(string)DevelopmentScope.GetValue(null);
        saved=Preferences.Select(PlayerPrefs.GetString).ToArray();
        existed=Preferences.Select(PlayerPrefs.HasKey).ToArray();
        Overrides[0].SetValue(null,GuestDirectory);
        Overrides[1].SetValue(null,ProgressDirectory);
        Overrides[2].SetValue(null,DeckDirectory);
        Overrides[3].SetValue(null,null);
        DevelopmentScope.SetValue(null,null);
        foreach(string key in Preferences)PlayerPrefs.DeleteKey(key);
        var asset=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");
        Assert.IsNotNull(asset);
        catalogue=asset.CreateRuntimeConfig();
        Assert.IsTrue(StarterRoster.TryBuildQuick(Hero,catalogue,out var team));
        CollectionAssert.AreEqual(InitialPieces,team.Whelps);
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        try
        {
            deckLock?.Dispose();deckLock=null;
            if(ui!=null){ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);}
            if(catalogue!=null)Object.Destroy(catalogue);
            LoadingArtworkScreen.Current?.Dismiss();
            yield return null;
            Assert.IsTrue(ui==null,"Release the scene owner before restoring directories.");
        }
        finally
        {
            age?.Dispose();age=null;
            if(saved!=null)
            {
                for(int i=0;i<Overrides.Length;i++)Overrides[i].SetValue(null,previousDirectories[i]);
                DevelopmentScope.SetValue(null,previousScope);
                for(int i=0;i<Preferences.Length;i++)
                    if(existed[i])PlayerPrefs.SetString(Preferences[i],saved[i]);else PlayerPrefs.DeleteKey(Preferences[i]);
                if(profileId!=null)PlayerPrefs.DeleteKey(ShopMachineUnlockState.PreferenceKey(profileId));
                PlayerPrefs.Save();
                saved=null;profileId=null;
                string parent=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchStarterPlayTests"));
                string target=Path.GetFullPath(root);
                Assert.AreEqual(parent,Path.GetDirectoryName(target));
                Assert.IsTrue(Guid.TryParseExact(Path.GetFileName(target),"N",out _));
                if(Directory.Exists(target))Directory.Delete(target,true);
            }
        }
    }

    enum View { FirstContact, Lobby, StarterRecovery, ProfileBlocked, NextLesson }

    IEnumerator BeginScene()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        ui=Object.FindFirstObjectByType<LocalGameUI>();
        Assert.IsNotNull(ui);
    }

    IEnumerator LoadScene(View expected=View.FirstContact)
    {
        yield return BeginScene();
        yield return WaitForView(expected);
    }

    void AssertNoChoiceControls()
    {
        Assert.IsFalse(ui.GetComponentsInChildren<Button>().Any(button=>
            button.name.StartsWith("Starter choice ",StringComparison.Ordinal)||button.name=="Confirm starter selection"),
            "No choice or confirmation should be offered, even during recovery.");
    }

    IEnumerator WaitForView(View expected)
    {
        // Awake can still be awaiting startup. The tutorial is queued after the
        // first menu render, and the loading canvas owns input until it fades.
        float deadline=Time.realtimeSinceStartup+StartupTimeout;
        while(true)
        {
            var blocked=ui.transform.Find("Profile storage unavailable");
            var canvas=ui.CanvasRoot;
            if(blocked!=null)Assert.AreEqual(View.ProfileBlocked,expected,"Unexpected profile startup failure.");
            if(canvas!=null&&expected!=View.StarterRecovery)
                Assert.IsNull(canvas.Find("Starter selection"),"An automatic grant must not display a starter modal.");
            bool ready=expected==View.ProfileBlocked?blocked!=null:
                canvas!=null&&ui.Match!=null&&!ui.MapTransitionActive&&
                (expected==View.FirstContact?ui.FirstContactTutorialActive:
                 expected==View.NextLesson?ui.GuidedTutorialActive:
                 expected==View.StarterRecovery?canvas.Find("Starter selection/Starter recovery")!=null:
                 canvas.Find("Page/Choose featured Monster")!=null);
            if(ready&&!LoadingArtworkScreen.IsBlocking)break;
            Assert.Less(Time.realtimeSinceStartup,deadline,"Startup timed out waiting for "+expected);
            yield return null;
        }
        yield return null;yield return null;
        AssertNoChoiceControls();
        if(expected==View.ProfileBlocked)
        {
            Assert.IsNull(ui.Match);Assert.IsNull(ui.CanvasRoot);
            Assert.IsNull(ui.GetComponent<OnlineRoom>());
            Assert.IsNotNull(ProfileRetry());
            yield break;
        }
        ui.Match.enabled=false;
        profileId=ReadGuest().ProfileId;
        Assert.AreEqual(expected==View.StarterRecovery,ui.CanvasRoot.Find("Starter selection")!=null);
        Assert.AreEqual(expected==View.FirstContact,ui.FirstContactTutorialActive);
        Assert.AreEqual(expected==View.NextLesson,ui.GuidedTutorialActive);
        Assert.AreEqual(expected==View.FirstContact||expected==View.NextLesson,ui.Match.IsTraining);
        if(!ui.Match.IsTraining)Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);
    }

    Button ProfileRetry()=>ui.transform.Find("Profile storage unavailable").GetComponentsInChildren<Button>().Single(b=>b.name=="Retry");
    Button ButtonNamed(string name)=>ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name==name);

    void AssertFirstContact(string hero,string[] pieces)
    {
        Assert.IsTrue(ui.FirstContactTutorialActive);
        Assert.AreEqual(TrainingLesson.FirstContact,ui.Match.CurrentTrainingLesson);
        Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);
        Assert.IsFalse(ui.Match.IsOnline);Assert.IsNull(ui.Match.SessionId);
        Assert.AreEqual(hero,ui.Match.Player.Monster.Definition.Id);
        Assert.AreEqual(UnitLocation.Brief,ui.Match.Player.Monster.Location);
        CollectionAssert.AreEquivalent(pieces,ui.Match.Player.SelectedWhelpIds);
        Assert.IsNotNull(ui.CanvasRoot.Find("Page/First contact tutorial"));
        Assert.IsTrue(ButtonNamed("Exit first contact tutorial").interactable);
    }

    LocalGuestProfile AssertQuickReceipt()
    {
        var guest=ReadGuest();
        Assert.IsFalse(guest.HasLegacyAccess);
        Assert.AreEqual(GuestCollectionMode.StarterInventory,guest.CollectionMode);
        Assert.AreEqual(GuestOnboardingStage.Tutorial,guest.OnboardingStage);
        Assert.AreEqual(GuestTutorialModules.FirstContact,guest.NextTutorialModuleId);
        Assert.IsEmpty(guest.CompletedTutorialModules);
        Assert.IsTrue(guest.QuickOnboarding);
        Assert.AreEqual(1,guest.StarterSelections.Count);
        Assert.AreEqual(StarterRoster.QuickReceiptId,guest.Starter.ReceiptId);
        Assert.AreEqual(Hero,guest.Starter.Deck.Monster);
        CollectionAssert.AreEqual(InitialPieces,guest.Starter.Deck.Whelps);
        CollectionAssert.AreEquivalent(new[]{Hero}.Concat(InitialPieces),guest.GetOwnedCharacterIds());
        Assert.IsEmpty(guest.CharacterUnlocks);
        foreach(string id in guest.GetOwnedCharacterIds())
            CollectionAssert.AreEquivalent(catalogue.Get(id).Tricks.Select(trick=>trick.Id),guest.GetOwnedAbilityIds(id));
        return guest;
    }

    void AssertApplied()
    {
        var guest=AssertQuickReceipt();
        AssertFirstContact(Hero,InitialPieces);
        Assert.AreEqual(0,Decks.Active);Assert.AreEqual(Hero,Decks.Current.Monster);
        CollectionAssert.AreEqual(InitialPieces,Decks.Current.Whelps.Where(id=>!string.IsNullOrEmpty(id)));
        Assert.IsTrue(File.Exists(DeckPrimary));
        var store=new LocalDeckStore(DeckDirectory);
        var savedDeck=store.LoadOrImport(null,catalogue,null,null);
        Assert.IsFalse(store.NeedsRecovery||store.NeedsCatalogue);
        Assert.IsTrue(store.HasConfirmedInventoryRoster(guest.ProfileId));
        Assert.AreEqual(Decks.Serialize(),savedDeck.Serialize());
        string before=File.ReadAllText(DeckPrimary);
        Assert.AreEqual(LocalDeckStore.StarterApplyResult.AlreadyApplied,
            store.ApplyStarterSelection(guest.ProfileId,guest.Starter,store.Revision,catalogue));
        Assert.AreEqual(before,File.ReadAllText(DeckPrimary));
    }

    [UnityTest] public IEnumerator ConfirmingAgeAloneGrantsCaelAndStartsFirstContactExactlyOnceAcrossReload()
    {
        age=new StartupAgeTestScope(0);
        yield return BeginScene();
        var gate=ui.GetComponentInChildren<StartupAgeGate>();
        Assert.IsNotNull(gate);
        var slider=gate.GetComponentsInChildren<Slider>().Single(s=>s.name=="Age slider");
        var confirm=gate.GetComponentsInChildren<Button>().Single(b=>b.name=="Confirm age");
        Assert.IsFalse(confirm.interactable);
        slider.value=14;
        yield return null;yield return null;
        Assert.IsTrue(confirm.IsInteractable());
        Assert.IsNull(ui.Match);Assert.IsNull(ui.CanvasRoot);
        Assert.IsFalse(File.Exists(GuestPrimary)||File.Exists(DeckPrimary)||File.Exists(ProgressPrimary));
        AssertNoChoiceControls();
        confirm.onClick.Invoke();
        yield return WaitForView(View.FirstContact);
        Assert.AreEqual(1,AdMobRewardedProvider.SavedAgeGroup);
        Assert.IsTrue(gate==null);
        AssertApplied();
        Assert.IsFalse(LegacyKeys.Any(PlayerPrefs.HasKey));
        string identity=profileId,guest=File.ReadAllText(GuestPrimary),deck=File.ReadAllText(DeckPrimary);
        string progress=File.ReadAllText(ProgressPrimary);
        yield return LoadScene();
        AssertApplied();
        Assert.AreEqual(identity,profileId);
        Assert.AreEqual(guest,File.ReadAllText(GuestPrimary));
        Assert.AreEqual(deck,File.ReadAllText(DeckPrimary));
        Assert.AreEqual(progress,File.ReadAllText(ProgressPrimary));
        Assert.IsFalse(LegacyKeys.Any(PlayerPrefs.HasKey));
    }

    [UnityTest] public IEnumerator ReloadResumesTheNextLessonWithoutGrantingCaelAgain()
    {
        yield return LoadScene();
        AssertApplied();
        Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,Guests.CompleteTutorialModule(GuestTutorialModules.FirstContact));
        string guest=File.ReadAllText(GuestPrimary),deck=File.ReadAllText(DeckPrimary);
        yield return LoadScene(View.NextLesson);
        Assert.AreEqual(TrainingLesson.SimpleCombat,ui.Match.CurrentTrainingLesson);
        Assert.AreEqual(Hero,ui.Match.Player.Monster.Definition.Id);
        CollectionAssert.AreEqual(new[]{GuestTutorialModules.FirstContact},ReadGuest().CompletedTutorialModules);
        Assert.AreEqual(guest,File.ReadAllText(GuestPrimary));
        Assert.AreEqual(deck,File.ReadAllText(DeckPrimary));
    }

    IEnumerator ExitFirstContact()
    {
        ButtonNamed("Exit first contact tutorial").onClick.Invoke();
        yield return WaitForView(View.Lobby);
        Assert.IsTrue(ButtonNamed("Resume first contact tutorial").interactable);
    }

    Button Card(string id)
    {
        var grid=ui.CanvasRoot.GetComponentsInChildren<CollectionGridWindow>().Single();
        Assert.IsTrue(grid.EnsureVisible(id),id);
        return ButtonNamed("loadout-"+id);
    }

    IEnumerator UseCard(int slot,string id)
    {
        ui.OpenCharacterPicker(slot);yield return null;
        Card(id).onClick.Invoke();yield return null;
        var use=ButtonNamed("character-preview-use");
        Assert.IsTrue(use.interactable);use.onClick.Invoke();yield return null;
    }

    [UnityTest] public IEnumerator EditedPieceOrderSurvivesReloadWhilePracticeStillUsesTheOriginalReceipt()
    {
        yield return LoadScene();yield return ExitFirstContact();
        string guest=File.ReadAllText(GuestPrimary),before=File.ReadAllText(DeckPrimary);
        yield return UseCard(0,InitialPieces[1]);
        string customized=File.ReadAllText(DeckPrimary);
        Assert.AreNotEqual(before,customized);
        yield return LoadScene();
        AssertFirstContact(Hero,InitialPieces);
        CollectionAssert.AreEqual(InitialPieces.Reverse(),Decks.Current.Whelps.Take(2));
        Assert.AreEqual(customized,File.ReadAllText(DeckPrimary));
        Assert.AreEqual(guest,File.ReadAllText(GuestPrimary));
    }

    [UnityTest] public IEnumerator LockedCardsAndRequiredPieceSlotsCannotChangeTheFirstSave()
    {
        yield return LoadScene();yield return ExitFirstContact();
        ui.OpenDecks();
        yield return WaitForDeckRoom();
        AssertRequiredCount(2);
        string deck=File.ReadAllText(DeckPrimary),guest=File.ReadAllText(GuestPrimary);
        ui.OpenCharacterPicker(0);yield return null;
        foreach(string id in new[]{"antidota","hymay"})
        {
            var card=Card(id);
            Assert.IsNotNull(card.transform.Find("Unavailable Whelp"));
            AssertLockedPresentation(card,true);
            card.onClick.Invoke();yield return null;
            Assert.AreEqual(id=="antidota",ButtonNamed("character-preview-details").interactable);
            var use=ButtonNamed("character-preview-use");
            Assert.IsFalse(use.interactable);
            use.onClick.Invoke();yield return null; // A stale callback must also reject the selection.
            Assert.AreEqual(deck,File.ReadAllText(DeckPrimary));
        }
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(button=>button.name=="REMOVE FROM BRIEF"));
        Assert.IsFalse(Decks.Remove(0,ui.Match.Config,ReadGuest().GetAvailableWhelpIds(ui.Match.Config)));
        AssertQuickReceipt();
        Assert.AreEqual(guest,File.ReadAllText(GuestPrimary));
    }

    IEnumerator WaitForDeckRoom()
    {
        yield return null;
        float deadline=Time.realtimeSinceStartup+5;
        while(ui.CanvasRoot.Find("Outgoing menu")!=null||ui.MapTransitionActive)
        {
            Assert.Less(Time.realtimeSinceStartup,deadline,"Deck navigation did not finish.");
            yield return null;
        }
        Assert.AreEqual("decks",ui.MenuPage);
    }

    void AssertRequiredCount(int count)
    {
        var label=ui.CanvasRoot.GetComponentsInChildren<Text>().Single(t=>t.name=="Brief count value");
        Assert.AreEqual(count+"/7",label.text);
        Assert.IsNotNull(label.transform.parent.GetComponent<Image>().sprite);
    }

    void AssertLockedPresentation(Button card,bool locked)
    {
        // A recycled cell's retired children are inactive until Destroy
        // runs at frame end. Search only children actually shown to players.
        var visible=card.GetComponentsInChildren<RectTransform>();
        var shade=visible.SingleOrDefault(t=>t.name=="Locked character shade");
        var padlock=visible.SingleOrDefault(t=>t.name=="Closed character lock");
        if(!locked){Assert.IsNull(shade);Assert.IsNull(padlock);return;}
        Assert.IsNotNull(shade);Assert.IsNotNull(padlock);
        Assert.IsTrue(padlock.gameObject.activeInHierarchy);
        Assert.Greater(shade.GetComponent<Image>().color.a,0f);
        Assert.IsNotNull(padlock.Find("Closed shackle"));Assert.IsNotNull(padlock.Find("Lock body/Keyhole"));
    }

    static readonly string[] ExtraPieces={"flo","gochan","trimol","atong","kayon","bugui"};
    void Unlock(string id)
    {
        Assert.AreEqual(LocalGuestProfileStore.UnlockResult.Unlocked,
            Guests.UnlockCharacter(catalogue,"play-unlock-"+id,id,GuestUnlockSource.Tutorial));
    }

    [UnityTest] public IEnumerator UnlocksFillNonemptyDecksToSevenAndTheEighthPieceRequiresAnExplicitEdit()
    {
        yield return LoadScene();yield return ExitFirstContact();
        var previous=Decks.Current.Whelps.ToArray();
        string fullDeck=null;
        foreach(string id in ExtraPieces)
        {
            Unlock(id);
            ui.OpenDecks();yield return WaitForDeckRoom();
            int required=Math.Min(7,ReadGuest().GetAvailableWhelpIds(catalogue).Count);
            AssertRequiredCount(required);
            Assert.IsTrue(Decks.Decks.Skip(3).All(deck=>deck.IsEmpty));
            foreach(var deck in Decks.Decks.Take(3))
            {
                var occupied=deck.Whelps.Where(piece=>!string.IsNullOrEmpty(piece)).ToArray();
                Assert.AreEqual(required,occupied.Length);
                Assert.AreEqual(required,occupied.Distinct().Count());
            }
            for(int slot=0;slot<previous.Length;slot++)
                if(!string.IsNullOrEmpty(previous[slot]))Assert.AreEqual(previous[slot],Decks.Current.Whelps[slot]);
            if(fullDeck==null)CollectionAssert.Contains(Decks.Current.Whelps,id);
            else
            {
                CollectionAssert.DoesNotContain(Decks.Current.Whelps,id);
                Assert.AreEqual(fullDeck,File.ReadAllText(DeckPrimary));
            }
            previous=Decks.Current.Whelps.ToArray();
            if(required==7)fullDeck=File.ReadAllText(DeckPrimary);
        }
        yield return UseCard(3,ExtraPieces.Last());
        previous[3]=ExtraPieces.Last();
        CollectionAssert.AreEqual(previous,Decks.Current.Whelps);
        string customized=File.ReadAllText(DeckPrimary),guest=File.ReadAllText(GuestPrimary);
        yield return LoadScene();
        CollectionAssert.AreEqual(previous,Decks.Current.Whelps);
        Assert.AreEqual(customized,File.ReadAllText(DeckPrimary));Assert.AreEqual(guest,File.ReadAllText(GuestPrimary));
    }

    // During incomplete onboarding the lobby button resumes training. Exercise
    // the actual pre-match validator and local room delegate without joining a room.
    void AssertTeamAccess(bool allowed)
    {
        Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);
        Assert.AreEqual(allowed,ui.GetComponent<OnlineRoom>().LocalTeamValidator(Decks.Current.Monster,ui.SelectedWhelps));
        Assert.IsNotNull(PrepareDeck);
        Assert.AreEqual(allowed,(bool)PrepareDeck.Invoke(ui,null));
        if(!allowed){Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);return;}
        Assert.IsTrue(ui.Match.StartMatch(Decks.Current.Monster,ui.SelectedWhelps));
        Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);
        Assert.IsFalse(ui.Match.IsTraining||ui.Match.IsOnline);
        Assert.AreEqual(Decks.Current.Monster,ui.Match.Player.Monster.Definition.Id);
        CollectionAssert.AreEquivalent(ui.SelectedWhelps,ui.Match.Player.SelectedWhelpIds);
    }

    [UnityTest] public IEnumerator UnlockingAnotherHeroDoesNotReplaceCaelUntilEquippedAndNeverChangesTheReceipt()
    {
        yield return LoadScene();yield return ExitFirstContact();
        string deck=File.ReadAllText(DeckPrimary),guest=File.ReadAllText(GuestPrimary);
        ui.OpenCharacterPicker(-1);yield return null;
        var card=Card("popow");
        AssertLockedPresentation(card,true);
        Assert.IsNotNull(card.transform.Find("Unavailable Monster"));
        card.onClick.Invoke();yield return null;
        Assert.IsFalse(ButtonNamed("character-preview-details").interactable);
        Assert.IsFalse(ButtonNamed("character-preview-use").interactable);
        ButtonNamed("character-preview-use").onClick.Invoke();yield return null;
        Assert.AreEqual(guest,File.ReadAllText(GuestPrimary));
        Assert.IsFalse(ui.GetComponent<OnlineRoom>().LocalTeamValidator("popow",ui.SelectedWhelps));
        ui.CloseModal();yield return null;
        Unlock("popow");
        string unlocked=File.ReadAllText(GuestPrimary);
        ui.OpenCharacterPicker(-1);yield return null;
        Assert.AreEqual(Hero,Decks.Current.Monster);Assert.AreEqual(deck,File.ReadAllText(DeckPrimary));
        card=Card("popow");AssertLockedPresentation(card,false);
        card.onClick.Invoke();yield return null;
        Assert.IsTrue(ButtonNamed("character-preview-use").interactable);
        ButtonNamed("character-preview-use").onClick.Invoke();yield return null;
        Assert.AreEqual("popow",Decks.Current.Monster);
        string edited=File.ReadAllText(DeckPrimary);
        yield return LoadScene();
        AssertFirstContact(Hero,InitialPieces);
        Assert.AreEqual(Hero,ReadGuest().Starter.Deck.Monster);
        Assert.AreEqual("popow",Decks.Current.Monster);
        Assert.AreEqual(edited,File.ReadAllText(DeckPrimary));Assert.AreEqual(unlocked,File.ReadAllText(GuestPrimary));
        yield return ExitFirstContact();
        AssertTeamAccess(true);
    }

    void WriteGuestPayload(object value)
    {
        Directory.CreateDirectory(GuestDirectory);
        string payload=JsonUtility.ToJson(value),checksum;
        using(var hash=SHA256.Create())checksum=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-","");
        File.WriteAllText(GuestPrimary,JsonUtility.ToJson(new Envelope{Version=1,Payload=payload,Sha256=checksum}));
    }

    [UnityTest] public IEnumerator ExistingV1IdentityNeverReceivesANewStarterOrTutorial()
    {
        var old=new EarlyGuest{Version=1,OnboardingStage=GuestOnboardingStage.None};
        WriteGuestPayload(old);
        string original=File.ReadAllText(GuestPrimary);
        for(int i=0;i<2;i++)
        {
            yield return LoadScene(View.Lobby);
            var guest=ReadGuest();
            Assert.AreEqual(old.ProfileId,guest.ProfileId);
            Assert.AreEqual(GuestOnboardingStage.None,guest.OnboardingStage);
            Assert.AreEqual(GuestCollectionMode.Legacy,guest.CollectionMode);
            Assert.IsEmpty(guest.StarterSelections);
        }
        Assert.AreEqual(original,File.ReadAllText(GuestPrimary+".pre-economy-v16.bak"));
    }

    string SaveCustomizedDeck()
    {
        var store=new LocalDeckStore(DeckDirectory);
        var library=store.LoadOrImport(null,catalogue,"anuik",new[]{"stein","kayon"});
        library.Active=2;
        Assert.IsTrue(library.Assign(-1,"sepora",catalogue));
        Assert.IsTrue(library.Assign(0,"hymay",catalogue));
        Assert.AreEqual(LocalDeckStore.SaveResult.Saved,store.Save(library,store.Revision,catalogue));
        Assert.Greater(store.Revision,0);
        return library.Serialize();
    }

    [UnityTest] public IEnumerator ExistingV3GuestWithCustomDecksKeepsLegacyAccessWithoutAnAutomaticGrant()
    {
        var old=new EarlyGuest{Version=3};
        WriteGuestPayload(old);
        string expected=SaveCustomizedDeck(),deck=File.ReadAllText(DeckPrimary);
        for(int i=0;i<2;i++)
        {
            yield return LoadScene(View.Lobby);
            var guest=ReadGuest();
            Assert.AreEqual(old.ProfileId,guest.ProfileId);Assert.IsFalse(guest.HasLegacyAccess);
            Assert.AreEqual(GuestCollectionMode.Legacy,guest.CollectionMode);
            Assert.IsNull(guest.Starter);Assert.IsEmpty(guest.GetOwnedCharacterIds());
            Assert.AreEqual(expected,Decks.Serialize());Assert.AreEqual(deck,File.ReadAllText(DeckPrimary));
        }
    }

    [UnityTest] public IEnumerator ImportedLegacyPreferencesRemainPlayableWithoutCreatingOwnershipReceipts()
    {
        var library=DeckLibrary.Restore(null,catalogue,"anuik",new[]{"stein","kayon"});
        library.Active=2;Assert.IsTrue(library.Assign(-1,"sepora",catalogue));
        string legacy=library.Serialize();
        PlayerPrefs.SetString(DeckKey,legacy);
        yield return LoadScene(View.Lobby);
        Assert.IsTrue(ReadGuest().HasLegacyAccess);
        Assert.IsNull(ReadGuest().Starter);
        Assert.AreEqual(legacy,Decks.Serialize());
        string beforeGuest=File.ReadAllText(GuestPrimary);
        yield return UseCard(-1,"popow");
        Assert.AreEqual("popow",Decks.Current.Monster);Assert.IsFalse(ReadGuest().OwnsCharacter("popow"));
        Assert.AreEqual(legacy,PlayerPrefs.GetString(DeckKey));
        Assert.AreEqual(beforeGuest,File.ReadAllText(GuestPrimary));
        AssertTeamAccess(true);
    }

    [UnityTest] public IEnumerator HistoricalPopowReceiptResumesWithItsSevenPiecesInsteadOfCael()
    {
        var old=new EarlyGuest{Version=3,OnboardingStage=GuestOnboardingStage.Tutorial};
        old.StarterSelections=new[]{new StarterSelection{ReceiptId=StarterRoster.LegacyReceiptId,
            TimestampUtc=DateTime.UtcNow.ToString("O"),Deck=new SavedDeck{Monster="popow",Whelps=StarterRoster.LegacyWhelps.ToArray()}}};
        WriteGuestPayload(old);
        yield return LoadScene();
        AssertFirstContact("popow",StarterRoster.LegacyWhelps.ToArray());
        Assert.AreEqual(old.ProfileId,profileId);
        Assert.AreEqual(JsonUtility.ToJson(old.StarterSelections[0]),JsonUtility.ToJson(ReadGuest().Starter));
        Assert.AreEqual("popow",Decks.Current.Monster);
        CollectionAssert.AreEqual(StarterRoster.LegacyWhelps,Decks.Current.Whelps);
        Assert.IsFalse(ReadGuest().QuickOnboarding);
    }

    [UnityTest] public IEnumerator HistoricalBugalooReceiptAndCustomDeckRemainIntactOnResume()
    {
        var guest=Guests.OpenOrCreate(false);
        Assert.IsTrue(StarterRoster.TryBuild("bugaloo",catalogue,out var team));
        guest.StarterSelections.Add(new StarterSelection{ReceiptId=StarterRoster.CurrentReceiptId,
            TimestampUtc=DateTime.UtcNow.ToString("O"),Deck=team});
        guest.OnboardingStage=GuestOnboardingStage.Tutorial;
        guest.Revision++;
        WriteGuestPayload(guest);
        var store=new LocalDeckStore(DeckDirectory);
        store.LoadOrImport(null,catalogue,"bugaloo",StarterRoster.Whelps);
        Assert.AreEqual(LocalDeckStore.StarterApplyResult.Applied,
            store.ApplyStarterSelection(guest.ProfileId,guest.Starter,store.Revision,catalogue));
        var library=store.LoadOrImport(null,catalogue,"bugaloo",StarterRoster.Whelps);
        library.Active=1;Assert.IsTrue(library.Assign(0,"bugui",catalogue));
        Assert.AreEqual(LocalDeckStore.SaveResult.Saved,store.Save(library,store.Revision,catalogue));
        string expected=library.Serialize(),deck=File.ReadAllText(DeckPrimary);
        yield return LoadScene();
        AssertFirstContact("bugaloo",StarterRoster.Whelps.ToArray());
        Assert.AreEqual(guest.ProfileId,profileId);Assert.IsFalse(ReadGuest().OwnsCharacter(Hero));
        Assert.AreEqual(JsonUtility.ToJson(guest.Starter),JsonUtility.ToJson(ReadGuest().Starter));
        Assert.AreEqual(expected,Decks.Serialize());Assert.AreEqual(deck,File.ReadAllText(DeckPrimary));
    }

    [UnityTest] public IEnumerator PendingInventoryWithExistingDeckGetsCaelWithoutImportingSavedCharacters()
    {
        var guest=Guests.OpenOrCreate(false);
        string expected=SaveCustomizedDeck(),before=File.ReadAllText(DeckPrimary);
        for(int i=0;i<2;i++)
        {
            yield return LoadScene();
            Assert.AreEqual(guest.ProfileId,AssertQuickReceipt().ProfileId);
            AssertFirstContact(Hero,InitialPieces);
            Assert.AreEqual(expected,Decks.Serialize());
            Assert.IsFalse(ReadGuest().OwnsCharacter("hymay")||ReadGuest().OwnsCharacter("sepora"));
            yield return ExitFirstContact();
            AssertTeamAccess(false);
            Assert.AreEqual(before,File.ReadAllText(DeckPrimary));
        }
    }

    IEnumerator BlockInitialDeckWrite()
    {
        var pending=Guests.OpenOrCreate(false);
        var store=new LocalDeckStore(DeckDirectory);
        store.LoadOrImport(null,catalogue,"anuik",new[]{"stein","kayon"});
        Assert.AreEqual(0,store.Revision);
        string original=File.ReadAllText(DeckPrimary);
        deckLock=new FileStream(Path.Combine(DeckDirectory,"decks.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        yield return LoadScene(View.StarterRecovery);
        Assert.AreEqual(pending.ProfileId,AssertQuickReceipt().ProfileId);
        Assert.AreEqual(original,File.ReadAllText(DeckPrimary));
        string guest=File.ReadAllText(GuestPrimary),view=Decks.Serialize();
        ButtonNamed("Retry starter selection").onClick.Invoke();
        yield return null;yield return WaitForView(View.StarterRecovery);
        Assert.AreEqual(view,Decks.Serialize());
        Assert.AreEqual(guest,File.ReadAllText(GuestPrimary));Assert.AreEqual(original,File.ReadAllText(DeckPrimary));
        deckLock.Dispose();deckLock=null;
    }

    [UnityTest] public IEnumerator FailedDeckWriteRetriesTheCommittedCaelReceiptWithoutASecondGrant()
    {
        yield return BlockInitialDeckWrite();
        var pending=ReadGuest();
        ButtonNamed("Retry starter selection").onClick.Invoke();
        yield return null;yield return WaitForView(View.FirstContact);
        AssertApplied();
        // The first successful lobby render may commit its own daily migration.
        var applied=ReadGuest();
        Assert.AreEqual(pending.ProfileId,applied.ProfileId);
        Assert.AreEqual(JsonUtility.ToJson(pending.Starter),JsonUtility.ToJson(applied.Starter));
        CollectionAssert.AreEqual(pending.QuickTutorialRewardOrder,applied.QuickTutorialRewardOrder);
        string guest=File.ReadAllText(GuestPrimary),deck=File.ReadAllText(DeckPrimary);
        yield return LoadScene();
        AssertApplied();
        Assert.AreEqual(guest,File.ReadAllText(GuestPrimary));Assert.AreEqual(deck,File.ReadAllText(DeckPrimary));
    }

    [UnityTest] public IEnumerator ConcurrentEditBeforeRetryWinsAndLeavesTheDeckMenuUsable()
    {
        yield return BlockInitialDeckWrite();
        string receipt=JsonUtility.ToJson(ReadGuest().Starter);
        string expected=SaveCustomizedDeck(),before=File.ReadAllText(DeckPrimary);
        ButtonNamed("Retry starter selection").onClick.Invoke();
        yield return null;yield return WaitForView(View.FirstContact);
        AssertFirstContact(Hero,InitialPieces);
        Assert.AreEqual(expected,Decks.Serialize());Assert.AreEqual(before,File.ReadAllText(DeckPrimary));
        Assert.AreEqual(receipt,JsonUtility.ToJson(ReadGuest().Starter));
        yield return ExitFirstContact();
        Assert.IsNotNull(ui.CanvasRoot.Find("Page/Deck storage notice"));
        ui.OpenCharacterPicker(0);yield return null;
        AssertLockedPresentation(Card("hymay"),true);
        ui.CloseModal();yield return null;
        yield return LoadScene();
        Assert.AreEqual(expected,Decks.Serialize());Assert.AreEqual(before,File.ReadAllText(DeckPrimary));
    }

    LocalGuestProfile SeedInventory()
    {
        var guest=Guests.OpenOrCreate(false);
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,Guests.ChooseStarter(catalogue,Hero));
        return guest;
    }

    void SaveConflict(Action<DeckLibrary> edit)
    {
        var store=new LocalDeckStore(DeckDirectory);
        var library=store.LoadOrImport(null,catalogue,Hero,InitialPieces);
        edit(library);
        Assert.AreEqual(LocalDeckStore.SaveResult.Saved,store.Save(library,store.Revision,catalogue));
    }

    [UnityTest] public IEnumerator UnownedHeroCannotEnterAMatchAndItsDeckRequiresAnExplicitCorrection()
    {
        SeedInventory();
        SaveConflict(library=>Assert.IsTrue(library.Assign(-1,"popow",catalogue)));
        string before=File.ReadAllText(DeckPrimary);
        yield return LoadScene();yield return ExitFirstContact();
        Assert.AreEqual("popow",Decks.Current.Monster);
        Assert.IsFalse(ReadGuest().OwnsCharacter("popow"));AssertTeamAccess(false);
        Assert.AreEqual(before,File.ReadAllText(DeckPrimary));
        yield return UseCard(-1,Hero);
        Assert.AreEqual(Hero,Decks.Current.Monster);Assert.IsFalse(ReadGuest().OwnsCharacter("popow"));
        AssertTeamAccess(true);
    }

    [UnityTest] public IEnumerator SevenOwnedPiecesRejectSixOrALockedSeventhWithoutWriting()
    {
        SeedInventory();
        foreach(string id in ExtraPieces.Take(5))Unlock(id);
        var six=InitialPieces.Concat(ExtraPieces.Take(4)).ToArray();
        SaveConflict(library=>Array.Copy(six,library.Current.Whelps,six.Length));
        for(int i=0;i<2;i++)
        {
            if(i==1)SaveConflict(library=>library.Current.Whelps[6]="hymay");
            string before=File.ReadAllText(DeckPrimary);
            yield return LoadScene();yield return ExitFirstContact();
            Assert.AreEqual(7,ReadGuest().GetAvailableWhelpIds(catalogue).Count);
            Assert.IsFalse(ReadGuest().OwnsCharacter("hymay"));
            Assert.AreEqual(6+i,ui.SelectedWhelps.Count);
            AssertTeamAccess(false);
            Assert.AreEqual(before,File.ReadAllText(DeckPrimary));
        }
    }

    [UnityTest] public IEnumerator PlayableCurrentTeamDoesNotConfirmOrOverwriteOtherConflictingDecks()
    {
        var guest=SeedInventory();
        SaveConflict(library=>library.Decks[1].Whelps[0]="hymay");
        string before=File.ReadAllText(DeckPrimary);
        yield return LoadScene();yield return ExitFirstContact();
        AssertTeamAccess(true);
        Assert.AreEqual(before,File.ReadAllText(DeckPrimary));
        var store=new LocalDeckStore(DeckDirectory);
        store.LoadOrImport(null,catalogue,Hero,InitialPieces);
        Assert.IsFalse(store.HasConfirmedInventoryRoster(guest.ProfileId));
    }

    [UnityTest] public IEnumerator DamagedIdentityNeverUsesAStaleBackupToGrantAnotherStarter()
    {
        SeedInventory();
        string valid=File.ReadAllText(GuestPrimary),backup=File.ReadAllText(GuestBackup);
        File.WriteAllText(GuestPrimary,"{}");
        var store=Guests;
        Assert.IsNull(store.Reload().Starter);Assert.IsTrue(store.NeedsRecovery);
        yield return LoadScene(View.ProfileBlocked);
        Assert.IsFalse(File.Exists(DeckPrimary)||File.Exists(ProgressPrimary));
        Assert.AreEqual("{}",File.ReadAllText(GuestPrimary));Assert.AreEqual(backup,File.ReadAllText(GuestBackup));
        File.WriteAllText(GuestPrimary,valid);
        string receipt=JsonUtility.ToJson(ReadGuest().Starter);
        ProfileRetry().onClick.Invoke();
        yield return null;yield return WaitForView(View.FirstContact);
        AssertApplied();
        Assert.AreEqual(receipt,JsonUtility.ToJson(ReadGuest().Starter));
    }

    [UnityTest] public IEnumerator UnreadablePrimaryAndBackupBlockStartupAndRetryWithoutRecreatingProgress()
    {
        yield return LoadScene();
        string deck=File.ReadAllText(DeckPrimary),progress=File.ReadAllText(ProgressPrimary);
        File.WriteAllText(GuestPrimary,"{}");File.WriteAllText(GuestBackup,"{\"Version\":1}");
        yield return LoadScene(View.ProfileBlocked);
        ProfileRetry().onClick.Invoke();yield return null;
        yield return WaitForView(View.ProfileBlocked);
        Assert.AreEqual("{}",File.ReadAllText(GuestPrimary));
        Assert.AreEqual("{\"Version\":1}",File.ReadAllText(GuestBackup));
        Assert.AreEqual(deck,File.ReadAllText(DeckPrimary));Assert.AreEqual(progress,File.ReadAllText(ProgressPrimary));
    }
}
#endif
