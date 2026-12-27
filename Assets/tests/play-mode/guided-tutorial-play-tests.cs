using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed partial class GuidedTutorialPlayTests
{
    static readonly string[] OverrideNames={"GuestProfileDirectoryOverride","ProgressionDirectoryOverride","DeckDirectoryOverride"};
    static readonly PropertyInfo[] Overrides=OverrideNames.Select(name=>typeof(LocalGameUI).GetProperty(name,BindingFlags.Static|BindingFlags.NonPublic)).ToArray();
    static readonly string[] Modules={"first-contact","positioning","attacks-health","simple-combat","preparation-economy","tactical-bank"};
    readonly string[] keys={"monster-pouch.progress.v1","monster-pouch.decks.v1","monster-pouch.monster","monster-pouch.whelps"};
    string root,beforeProgress,beforeDeck;
    string[] previousDirectories,saved;
    bool[] existed;
    LocalGameUI ui;
    InteractionCaptureGameView captureView;
    string GuestDirectory=>Path.Combine(root,"GuestProfile");
    string GuestPrimary=>Path.Combine(GuestDirectory,"guest-profile.json");
    string DeckPrimary=>Path.Combine(root,"PlayerDecks","decks.json");
    string ProgressPrimary=>Path.Combine(root,"PlayerProgress","progress.json");
    LocalGuestProfile ReadGuest()=>new LocalGuestProfileStore(GuestDirectory).OpenOrCreate(false);

    [UnitySetUp] public IEnumerator Setup()
    {
        root=Path.Combine(Path.GetTempPath(),"MonsterPouchGuidedPlayTests",Guid.NewGuid().ToString("N"));
        previousDirectories=Overrides.Select(p=>(string)p.GetValue(null)).ToArray();
        Overrides[0].SetValue(null,GuestDirectory);Overrides[1].SetValue(null,Path.Combine(root,"PlayerProgress"));
        Overrides[2].SetValue(null,Path.Combine(root,"PlayerDecks"));
        saved=keys.Select(PlayerPrefs.GetString).ToArray();existed=keys.Select(PlayerPrefs.HasKey).ToArray();
        foreach(string key in keys)PlayerPrefs.DeleteKey(key);
        captureView=new InteractionCaptureGameView();yield return captureView.Open();
    }
    IEnumerator LoadScene()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;yield return null;yield return null;yield return null;
        ui=UnityEngine.Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        float readyDeadline=Time.realtimeSinceStartup+30;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<readyDeadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        yield return new WaitForSecondsRealtime(.45f);
    }
    IEnumerator LoadModule(string module)
    {
        var store=new LocalGuestProfileStore(GuestDirectory);store.OpenOrCreate(false);
        var catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        // These ordered six-module exercises belong to the valid historical v2 starter.
        // New accounts now choose Cael; do not call the current selector with a retired choice.
        var historical=store.Reload();
        Assert.IsTrue(StarterRoster.TryBuild("bugaloo",catalogue,out var historicalDeck));
        historical.StarterSelections.Add(new StarterSelection{ReceiptId=StarterRoster.CurrentReceiptId,
            TimestampUtc=DateTime.UtcNow.ToString("O"),Deck=historicalDeck});
        historical.OnboardingStage=GuestOnboardingStage.Tutorial;
        typeof(LocalGuestProfileStore).GetMethod("Save",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(store,new object[]{historical});
        UnityEngine.Object.Destroy(catalogue);
        foreach(var earlier in Modules.TakeWhile(id=>id!=module))
            Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(earlier));
        yield return LoadScene();
        Assert.IsTrue(ui.GuidedTutorialActive);Assert.AreEqual(module,ReadGuest().NextTutorialModuleId);
        Assert.IsNull(ui.Match.SessionId);Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);
        beforeProgress=File.ReadAllText(ProgressPrimary);beforeDeck=File.ReadAllText(DeckPrimary);
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        var previousUI=ui;ui=null;
        if(previousUI!=null){previousUI.CloseModal();previousUI.Match.Menu();previousUI.gameObject.SetActive(false);UnityEngine.Object.Destroy(previousUI.gameObject);}
        yield return null;Assert.IsTrue(previousUI==null,"Destroy the fixture UI before removing its isolated profile.");
        for(int i=0;i<Overrides.Length;i++)Overrides[i].SetValue(null,previousDirectories[i]);
        for(int i=0;i<keys.Length;i++){if(existed[i])PlayerPrefs.SetString(keys[i],saved[i]);else PlayerPrefs.DeleteKey(keys[i]);}
        PlayerPrefs.Save();
        string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchGuidedPlayTests"))+Path.DirectorySeparatorChar;
        string target=Path.GetFullPath(root);Assert.IsTrue(target.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(target))Directory.Delete(target,true);
        captureView?.RestoreSelection();if(captureView!=null)yield return captureView.WaitForRestoration();
    }

    [UnityTest] public IEnumerator TutorialControlsUseCurrentStyleAndExitCleanly()
    {
        var view=new InteractionCaptureGameView();bool spanish=GameText.Spanish;
        bool present=PlayerPrefs.HasKey("monster-pouch.language");string language=PlayerPrefs.GetString("monster-pouch.language");
        try {
            GameText.SetLanguage(true);yield return view.Open(540,960);yield return LoadModule("positioning");
            foreach(string name in new[]{"Exit guided tutorial","Restart guided tutorial"}) {
                var button=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name==name);
                var motion=button.GetComponent<RetroButtonMotion>();Assert.NotNull(motion,name);
                Assert.IsTrue((bool)typeof(RetroButtonMotion).GetProperty("Smooth",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(motion),name);
            }
            string folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs/local-validation/daily-gift-redesign");Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,"tutorial-current-buttons-540x960.png");yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(file);
            for(int n=0;n<45;n++){yield return null;if(n>1&&File.Exists(file)&&new FileInfo(file).Length>64)break;}
            Assert.IsTrue(File.Exists(file));
            ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Exit guided tutorial").onClick.Invoke();yield return null;
            Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);Assert.IsFalse(ui.GuidedTutorialActive);
        }
        finally {view.RestoreSelection();GameText.SetLanguage(spanish);if(present)PlayerPrefs.SetString("monster-pouch.language",language);else PlayerPrefs.DeleteKey("monster-pouch.language");PlayerPrefs.Save();}
        yield return view.WaitForRestoration();
    }

    [UnityTest] public IEnumerator PositioningRequiresRealMovesRejectedEnemyZoneAndUniqueCellExchange()
    {
        yield return LoadModule("positioning");
        Capture("positioning");
        var dummy=ui.Match.TrainingTarget;var targetCell=dummy.CurrentCell;int hp=dummy.CurrentHealth;
        Assert.IsFalse(ReadGuest().CompletedTutorialModules.Contains("positioning"));
        yield return CompletePositioning();
        AssertSaved("positioning");Assert.AreEqual(targetCell,dummy.CurrentCell);Assert.AreEqual(hp,dummy.CurrentHealth);
        Assert.AreEqual(ui.Match.Player.Owned.Values.Count(u=>u.Location==UnitLocation.Field),
            ui.Match.Player.Owned.Values.Where(u=>u.Location==UnitLocation.Field).Select(u=>u.Deployment).Distinct().Count());
        ButtonNamed("Continue guided tutorial").onClick.Invoke();yield return null;yield return null;
        Assert.IsTrue(ui.GuidedTutorialActive);Assert.AreEqual(TrainingLesson.AttacksHealth,ui.Match.CurrentTrainingLesson);
        AssertPersistentGameDataUnchanged();
    }

    [UnityTest] public IEnumerator AttacksLessonWaitsForRangeInspectionRealDamageAndAutomaticAbility()
    {
        yield return LoadModule("attacks-health");
        Assert.IsFalse(HasButton("Begin guided combat"));
        yield return PlaceMonsterFromCardDrag();
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<Transform>().Any(t=>t.name=="Attack range preview"));
        Assert.IsFalse(HasButton("Begin guided combat"),"Inspecting the ability through a field tap is still required.");
        yield return TapMonster();Assert.IsFalse(HasButton("Begin guided combat"),"One tap completes only the range instruction.");
        yield return TapMonster();Assert.IsTrue(HasButton("Begin guided combat"));
        ButtonNamed("Begin guided combat").onClick.Invoke();yield return null;
        Assert.AreEqual(MatchPhase.Combat,ui.Match.Phase);
        int initialPlayerHealth=ui.Match.Actors[ui.Match.Player.Monster].CurrentHealth;
        // The technical target's HP is derived from the real energy cycle:
        // max(existing HP, (ceil(EnergyMax/EnergyPerAttack)+2) * real damage).
        // We never inject energy or emit the ability event from this test.
        for(int i=0;i<1500&&ui.Match.TrainingAbilityCount==0;i++)
        {ui.Match.Advance(.1f);if(i%5==0)yield return null;}
        yield return null;yield return null;
        Assert.Greater(ui.Match.TrainingAttackCount,0);Assert.Greater(ui.Match.TrainingDamageDealt,0);
        Assert.Greater(ui.Match.TrainingAbilityCount,0);
        Assert.IsFalse(ui.Match.Paused,"Completing the lesson must allow the real Super animation to finish.");
        Assert.AreEqual(initialPlayerHealth,ui.Match.Actors[ui.Match.Player.Monster].CurrentHealth,"The passive target must not hurt the learner.");
        AssertSaved("attacks-health");
    }

    [UnityTest] public IEnumerator SimpleCombatRequiresPlacementAndAnActualWinAgainstTheOtherStarter()
    {
        yield return LoadModule("simple-combat");
        Assert.AreEqual("popow",ui.Match.Bot.Monster.Definition.Id);
        Assert.IsFalse(HasButton("Begin guided combat"));
        yield return PlaceMonsterFromCardDrag();ButtonNamed("Begin guided combat").onClick.Invoke();yield return null;
        for(int i=0;i<2000&&!ui.Match.TrainingCombatFinished;i++)
        {ui.Match.Advance(.1f);if(i%5==0)yield return null;}
        yield return null;yield return null;
        Assert.IsTrue(ui.Match.TrainingCombatFinished);Assert.IsTrue(ui.Match.TrainingCombatWon);
        Assert.AreEqual(0,ui.Match.PlayerWins);Assert.AreEqual(0,ui.Match.BotWins);
        AssertSaved("simple-combat");
    }

    [UnityTest] public IEnumerator FreshCaelPracticeKeepsThePaidUpgradedUnitThroughCombatAndOpensTheCaseOnce()
    {
        yield return LoadScene();
        var qa47Catalogue = new Qa47CatalogueSnapshot(ui.Match.Config);
        qa47Catalogue.Check(ui.Match.Config, "fresh-first-contact");
        Assert.IsTrue(ui.FirstContactTutorialActive);
        Assert.IsFalse(HasButton("Confirm starter selection"));
        var fresh=ReadGuest();
        Assert.AreEqual("cael",fresh.Starter.Deck.Monster);
        Assert.AreEqual(1,fresh.StarterSelections.Count);
        CollectionAssert.AreEqual(StarterRoster.QuickWhelps,fresh.Starter.Deck.Whelps);
        Assert.AreEqual(GuestTutorialModules.FirstContact,fresh.NextTutorialModuleId);
        yield return CaptureStarter("01-cael");
        yield return PlaceMonsterFromCardDrag();
        var heroCell=ui.Match.Player.Monster.Deployment;
        ButtonNamed("Finish first contact tutorial").onClick.Invoke();
        yield return WaitForBrief();
        qa47Catalogue.Check(ui.Match.Config, "starter-preparation");
        Assert.IsTrue(ui.GuidedTutorialActive);
        Assert.AreEqual(TrainingLesson.SimpleCombat,ui.Match.CurrentTrainingLesson);
        Assert.AreEqual(GuestTutorialModules.SimpleCombat,ReadGuest().NextTutorialModuleId);
        Assert.AreEqual(heroCell,ui.Match.Player.Monster.Deployment);
        Assert.IsFalse(HasButton("Begin guided combat"));
        yield return CaptureStarter("02-inspect");
        var player=ui.Match.Player;
        var original=player.Coins;
        var cost=player.GetOfferCost(0);
        var id=ui.Match.TrainingWhelpId;
        var offer=ui.CanvasRoot.GetComponentsInChildren<BriefOfferGesture>().Single(g=>g.name=="offer-0");
        var tap=PointerAt((RectTransform)offer.transform);
        offer.OnPointerDown(tap);offer.OnPointerUp(tap);
        yield return new WaitForSecondsRealtime(.45f);
        Assert.AreEqual(original,player.Coins);
        Assert.IsFalse(player.Owned.ContainsKey(id));
        Assert.IsTrue(HasButton("CERRAR"),"A single tap opens the offer sheet without purchasing.");
        yield return CaptureStarter("03-sheet");
        PressShownButton("CERRAR");yield return null;yield return null;
        yield return CaptureStarter("04-moonkens",.15f);
        yield return CaptureStarter("05-drag",1.10f);
        yield return DragOfferToField(0,FreeCell());
        var piece=player.Owned[id];
        Assert.AreEqual(original-cost,player.Coins);
        var oldToken=player.Offers.First(o=>o!=null).Token;
        int rolls=player.Rerolls;
        yield return CaptureStarter("06-reroll");
        PressShownButton("Reroll");yield return WaitForBrief();
        Assert.AreEqual(rolls-1,player.Rerolls);
        Assert.IsFalse(player.Offers.Any(o=>o!=null&&o.Token==oldToken));
        yield return CaptureStarter("07-double-tap",.44f);
        RejectReroll();RejectHeroMove();
        ui.DropOffer(0,player.Offers[0].Token,CellPoint(FreeCell()));Assert.AreEqual(1,piece.Copies);
        ui.DropWithGuidedTutorialGesture(piece,RectCenter("Bench drop"),GestureResult.Drag);Assert.AreEqual(UnitLocation.Field,piece.Location);
        offer=ui.CanvasRoot.GetComponentsInChildren<BriefOfferGesture>().First(g=>g.UnitId==id);
        tap=PointerAt((RectTransform)offer.transform);
        offer.OnPointerDown(tap);offer.OnPointerUp(tap);
        offer.OnPointerDown(tap);offer.OnPointerUp(tap);
        yield return null;yield return null;
        Assert.AreEqual(1,piece.TrickCount);
        Assert.AreEqual(2,piece.Copies);
        Assert.IsFalse(HasButton("Begin guided combat"));
        int paid=piece.SaleRefund,spent=player.Coins;
        Assert.Greater(paid,0);
        yield return CaptureStarter("08-bank-store",.72f);
        RejectReroll();RejectHeroMove();
        DragUnit(piece,RectCenter("Bench drop"));yield return null;yield return null;
        Assert.AreEqual(UnitLocation.Bench,piece.Location);
        Assert.AreEqual(spent+paid,player.Coins);
        Assert.AreEqual(paid,player.GetDeploymentCost(piece));
        Assert.IsFalse(player.Offers.Any(o=>o!=null&&o.UnitId==id));
        yield return CaptureStarter("09-bank-compact");
        RejectReroll();RejectHeroMove();
        ui.DropWithGuidedTutorialGesture(piece,CellPoint(FreeCell()),GestureResult.Drag);Assert.AreEqual(UnitLocation.Bench,piece.Location);
        var compact=ui.CanvasRoot.GetComponentsInChildren<UnitCardGesture>().Single(g=>g.name=="bank-unit-"+id);
        tap=PointerAt((RectTransform)compact.transform);
        compact.OnPointerDown(tap);compact.OnPointerUp(tap);
        yield return new WaitForSecondsRealtime(.35f);yield return null;
        Assert.IsTrue(ui.BankExpanded);
        yield return CaptureStarter("10-bank-expanded",.10f);
        RejectReroll();RejectHeroMove();
        ui.DropWithGuidedTutorialGesture(piece,RectCenter("Brief drop"),GestureResult.Drag);Assert.AreEqual(UnitLocation.Bench,piece.Location);
        var expanded=ui.CanvasRoot.GetComponentsInChildren<UnitCardGesture>().Single(g=>g.name=="bank-unit-"+id);
        tap=PointerAt((RectTransform)expanded.transform);
        expanded.OnPointerDown(tap);tap.position=CellPoint(FreeCell());expanded.OnDrag(tap);expanded.OnPointerUp(tap);
        yield return null;yield return null;
        Assert.AreEqual(spent,player.Coins);
        Assert.AreEqual(1,piece.TrickCount);
        Assert.AreSame(piece,player.Owned[id]);
        Assert.AreEqual(UnitLocation.Field,piece.Location);
        Assert.AreEqual(GuestTutorialModules.SimpleCombat,ReadGuest().NextTutorialModuleId);
        yield return CaptureStarter("11-start-combat");
        RejectReroll();RejectHeroMove();
        ui.DropWithGuidedTutorialGesture(piece,CellPoint(FreeCell()),GestureResult.Drag);Assert.AreEqual(UnitLocation.Field,piece.Location);
        ButtonNamed("Begin guided combat").onClick.Invoke();yield return null;
        qa47Catalogue.Check(ui.Match.Config, "starter-combat-begun");
        Assert.AreSame(player,ui.Match.Player);
        Assert.IsTrue(ui.Match.Actors.ContainsKey(piece));
        Assert.IsNull(ui.Match.SessionId);
        for(int i=0;i<2000&&!ui.Match.TrainingCombatFinished;i++)
        {ui.Match.Advance(.1f);if(i%5==0)yield return null;}
        yield return null;yield return null;
        Assert.IsTrue(ui.Match.TrainingCombatWon);
        qa47Catalogue.Check(ui.Match.Config, "starter-combat-won");
        Assert.AreEqual(0,ui.Match.PlayerWins);
        Assert.AreEqual(GuestTutorialModules.ProgressionCollection,ReadGuest().NextTutorialModuleId);
        Assert.IsEmpty(ReadGuest().CompletedMiniTutorialModules);
        yield return CaptureStarter("12-victory");
        ButtonNamed("Continue guided tutorial").onClick.Invoke();yield return null;yield return null;
        qa47Catalogue.Check(ui.Match.Config, "starter-returned-to-menu");
        Assert.IsFalse(ButtonNamed("Continue economy tutorial").interactable);
        yield return CaptureStarter("13-open-case");
        Assert.IsFalse(ui.CanSwipeMenu);Assert.IsFalse(ui.BeginMenuSwipe(new Vector2(300,0)));
        ButtonNamed("Continue economy tutorial").onClick.Invoke();Assert.AreEqual(GuestTutorialModules.ProgressionCollection,ReadGuest().NextTutorialModuleId);
        PressShownButton("Tutorial blue pouch");yield return null;
        // Let the Editor finish a cold shader import before evaluating pixels.
        var painting=ui.CanvasRoot.GetComponentInChildren<CasePouchGraphic>();
        Assert.IsNotNull(painting);
        Assert.IsNotNull(painting.Artwork);
        Assert.IsTrue(painting.HasContinuousMaterial);
        Assert.IsTrue(painting.HasAuthoredPoses);
        Assert.AreEqual("blue",painting.Artwork.name);
#if UNITY_EDITOR
        UnityEditor.ShaderUtil.CompilePass(painting.materialForRendering,0,true);
#endif
        Canvas.ForceUpdateCanvases();
        captureView.RepaintForCapture();yield return null;yield return null;
        yield return CaptureStarter("14-case",.65f);
        yield return CaseOpeningTestInput.Complete(ui);
        for(int i=0;i<3&&HasButton("Continue tutorial reward");i++)
        {
            var next=ButtonNamed("Continue tutorial reward");
            float deadline=Time.realtimeSinceStartup+6;
            while(!next.interactable&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.IsTrue(next.interactable);next.onClick.Invoke();yield return null;
        }
        qa47Catalogue.Check(ui.Match.Config, "starter-case-reward");
        Assert.IsTrue(ButtonNamed("Continue economy tutorial").interactable);
        yield return CaptureStarter("15-play");
        ButtonNamed("Continue economy tutorial").onClick.Invoke();yield return null;yield return null;
        var finished=ReadGuest();
        Assert.AreEqual(GuestOnboardingStage.Complete,finished.OnboardingStage);
        CollectionAssert.AreEqual(GuestTutorialModules.QuickIds,finished.CompletedTutorialModules);
        var pouch=finished.TutorialPouches.Single();
        Assert.IsFalse(string.IsNullOrEmpty(pouch.OpenedUtc));
        Assert.AreEqual(1,finished.WalletEvents.Count(r=>r.Id==pouch.Id));
        Assert.AreEqual(1,finished.CharacterUnlocks.Count(r=>r.ReceiptId==LocalGuestProfile.QuickTutorialReceipt(GuestTutorialModules.ProgressionCollection)));
        Assert.IsEmpty(finished.CompletedMiniTutorialModules);
        Assert.AreEqual(MatchPhase.Menu, ui.Match.Phase);
        Assert.IsFalse(ui.Match.IsTraining);
        qa47Catalogue.Check(ui.Match.Config, "tutorial-finished-same-session");
#if !ERONYA_BOT_BETA
        Assert.AreEqual(OnlineAuthorityRelease.CatalogueSha256,
            OnlineAuthorityRelease.CreateCatalogue(ui.Match.Config).Sha256,
            "The exact local catalogue boundary of CanonicalSessionFactory must pass before any restart.");
        // Explicit stress seam for the only global unload used by the client.
        // This is not proof that Note8 received Application.lowMemory.
        yield return Resources.UnloadUnusedAssets();
        yield return null;
        qa47Catalogue.Check(ui.Match.Config, "tutorial-after-unused-resource-unload");
        Assert.AreEqual(OnlineAuthorityRelease.CatalogueSha256,
            OnlineAuthorityRelease.CreateCatalogue(ui.Match.Config).Sha256);
#endif
        yield return LoadScene();
        Assert.IsFalse(ui.Match.IsTraining);
        var reloaded=ReadGuest();
        Assert.AreEqual(fresh.ProfileId,reloaded.ProfileId);
        Assert.AreEqual(1,reloaded.StarterSelections.Count);
        Assert.AreEqual(1,reloaded.WalletEvents.Count(r=>r.Id==pouch.Id));
    }

    [UnityTest] public IEnumerator LeavingStarterPreparationRestoresOffersWithoutCommittingTheDuelOrAnotherStarter()
    {
        yield return LoadScene();yield return PlaceMonsterFromCardDrag();
        ButtonNamed("Finish first contact tutorial").onClick.Invoke();yield return WaitForBrief();
        var first=ReadGuest();
        var initialCoins=ui.Match.Player.Coins;
        yield return DragOfferToField(0,FreeCell());
        Assert.IsFalse(HasButton("Begin guided combat"));
        ButtonNamed("Exit guided tutorial").onClick.Invoke();yield return null;yield return null;
        Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);
        Assert.IsFalse(ui.GuidedTutorialActive);
        yield return LoadScene();yield return WaitForBrief();
        Assert.AreEqual(initialCoins,ui.Match.Player.Coins);
        Assert.IsTrue(ui.GuidedTutorialActive);
        Assert.AreEqual(1,ui.Match.Player.Owned.Count);
        Assert.AreEqual(GuestTutorialModules.SimpleCombat,ReadGuest().NextTutorialModuleId);
        Assert.AreEqual(first.ProfileId,ReadGuest().ProfileId);
        Assert.AreEqual(1,ReadGuest().StarterSelections.Count);
        Assert.IsEmpty(ReadGuest().TutorialPouches);
        Assert.IsEmpty(ReadGuest().CompletedMiniTutorialModules);
    }

    IEnumerator CaptureStarter(string name,float settle=.32f)
    {
        string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(string.IsNullOrEmpty(folder))yield break;
        Directory.CreateDirectory(folder);
        yield return new WaitForSecondsRealtime(settle);
        Canvas.ForceUpdateCanvases();captureView.RepaintForCapture();yield return null;
        int width=Screen.width,height=Screen.height;
        string file=Path.Combine(folder,"tutorial-"+name+"-"+width+"x"+height+"-"+Path.GetFileName(root)+".png");
        ScreenCapture.CaptureScreenshot(file);
        for(int i=0;i<120;i++)
        {
            captureView.RepaintForCapture();yield return null;
            if(i>1&&File.Exists(file)&&new FileInfo(file).Length>64)break;
        }
        Assert.IsTrue(File.Exists(file),file);
        var png=File.ReadAllBytes(file);Assert.Greater(png.Length,64,file);
        Assert.AreEqual(width,(png[16]<<24)|(png[17]<<16)|(png[18]<<8)|png[19]);
        Assert.AreEqual(height,(png[20]<<24)|(png[21]<<16)|(png[22]<<8)|png[23]);
        if(name=="14-case")
        {
            var frame=new Texture2D(2,2,TextureFormat.RGBA32,false);
            try
            {
                Assert.IsTrue(frame.LoadImage(png));
                var pixels=frame.GetPixels32();
                // Sample both flanks of the blue Case, away from the glove,
                // highlight, counter and any text. A bare glow must fail.
                foreach(int start in new[]{130,295})
                {
                    int blue=0,area=0;
                    for(int y=height*500/960;y<height*590/960;y++)
                    for(int x=width*start/540;x<width*(start+115)/540;x++)
                    {
                        var c=pixels[(height-y-1)*width+x];
                        if(c.b>120&&c.b-c.r>65&&c.b-c.g>20)blue++;
                        area++;
                    }
                    TestContext.WriteLine("Blue artwork at "+start+" = "+blue+"/"+area);
                    Assert.Greater(blue,area*.15f,"The tutorial must show its case before a tap.");
                }
            }
            finally{UnityEngine.Object.Destroy(frame);}
        }
        TestContext.WriteLine(file);
    }

    [UnityTest] public IEnumerator EconomyUsesActualOfferPurchaseRerollAndUpgradeOfTheSameFieldUnit()
    {
        yield return LoadModule("preparation-economy");yield return WaitForBrief();
        Capture("preparation-economy");
        string id=ui.Match.TrainingWhelpId;int initialCoins=ui.Match.Player.Coins,initialRerolls=ui.Match.Player.Rerolls;
        int firstPrice=ui.Match.Player.GetOfferCost(0);
        yield return DragOfferToField(0,FreeCell());
        Assert.IsTrue(ui.Match.Player.Owned.TryGetValue(id,out var unit));Assert.AreEqual(UnitLocation.Field,unit.Location);
        Assert.AreEqual(initialCoins-firstPrice,ui.Match.Player.Coins);
        var deployed=unit.Deployment;yield return WaitForBrief();PressShownButton("Reroll");yield return WaitForBrief();
        Assert.AreEqual(initialRerolls-1,ui.Match.Player.Rerolls);
        var offer=ui.CanvasRoot.GetComponentsInChildren<BriefOfferGesture>().First(g=>g.UnitId==id);
        var pointer=PointerAt((RectTransform)offer.transform);offer.OnPointerDown(pointer);offer.OnPointerUp(pointer);
        offer.OnPointerDown(pointer);offer.OnPointerUp(pointer); // Existing copies are purchased by a double tap.
        yield return null;yield return null;
        Assert.AreSame(unit,ui.Match.Player.Owned[id]);Assert.AreEqual(deployed,unit.Deployment);
        Assert.AreEqual(2,unit.Copies);Assert.AreEqual(1,unit.TrickCount);
        Assert.AreEqual(1,ui.Match.Player.Owned.Values.Count(u=>u.Definition.Id==id));AssertSaved("preparation-economy");
    }

    [UnityTest] public IEnumerator GiftedTutorialWhelpKeepsZeroInvestmentSuppressesCopiesAndRedeploysTheSameUnit()
    {
        yield return LoadModule("tactical-bank");yield return VerifyBankPractice(false);
    }

    [UnityTest] public IEnumerator CurrentCaelMiniTutorialBankAlsoSettlesAfterCompletion()
    {
        var store=new LocalGuestProfileStore(GuestDirectory);store.OpenOrCreate(false);
        var catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        try
        {
            Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(catalogue,"cael"));
            foreach(string module in new[]{GuestTutorialModules.FirstContact,GuestTutorialModules.SimpleCombat})
                Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(module,catalogue));
            yield return LoadScene();
            float deadline=Time.realtimeSinceStartup+20;
            while(LoadingArtworkScreen.IsBlocking&&Time.realtimeSinceStartup<deadline)yield return null;
            var config=(GuestPouchRoomConfiguration)typeof(LocalGameUI).GetMethod("PouchRoomConfiguration",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,null);
            store.ClaimTutorialPouch(catalogue,config);store.OpenTutorialPouch(catalogue);
            Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(GuestTutorialModules.ProgressionCollection,catalogue));
            typeof(LocalGameUI).GetField("guestProfile",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(ui,store.Reload());
            ui.CloseModal();ui.Match.Menu();Assert.IsTrue(ui.StartGuidedTutorial("tactical-bank"));
            beforeProgress=File.ReadAllText(ProgressPrimary);beforeDeck=File.ReadAllText(DeckPrimary);
            yield return VerifyBankPractice(true);
        }
        finally{UnityEngine.Object.Destroy(catalogue);}
    }
    IEnumerator VerifyBankPractice(bool mini)
    {
        yield return WaitForBrief();
        Capture("tactical-bank");
        var unit=ui.Match.Player.Owned[ui.Match.TrainingWhelpId];int coins=ui.Match.Player.Coins,copies=unit.Copies,tricks=unit.TrickCount;
        int refund=unit.SaleRefund;
        Assert.AreEqual(0,unit.Paid,"The tutorial gift must not acquire an invented purchase history.");
        Assert.AreEqual(0,coins,"This lesson retains its existing zero budget.");
        int remaining=ui.Match.Player.RemainingCopies(unit.Definition.Id),rerolls=ui.Match.Player.Rerolls;
        Assert.Greater(remaining,0,"This practice must retain unpurchased copies to demonstrate bank suppression.");
        int staleSlot=Enumerable.Range(0,ui.Match.Player.Offers.Count).First(i=>ui.Match.Player.Offers[i]!=null);
        var stale=ui.Match.Player.Offers[staleSlot];
        DragUnit(unit,RectCenter("Bench drop"));yield return null;yield return null;
        Assert.AreEqual(UnitLocation.Bench,unit.Location);Assert.AreEqual(coins+refund,ui.Match.Player.Coins);
        int withdrawal=unit.BankRedeployCost;Assert.AreEqual(0,withdrawal);
        Assert.IsFalse(ui.Match.Player.Offers.Any(o=>o!=null&&o.UnitId==unit.Definition.Id));
        Assert.AreEqual(remaining,ui.Match.Player.RemainingCopies(unit.Definition.Id),"Banking hides offers without deleting copies from the finite pool.");
        Assert.IsFalse(ui.Match.BuyAndPlace(staleSlot,stale.Token,FreeCell()),"An offer captured before banking cannot create another copy.");
        Assert.AreEqual(1,ui.Match.Player.Owned.Values.Count(u=>u.Definition.Id==unit.Definition.Id));
        // This lesson has only one Whelp type. While it is banked there are no
        // eligible copies, so reroll must not consume a charge or reveal offers.
        Assert.IsFalse(ui.Match.Reroll(ui.Match.Player.OfferVersion));yield return null;
        Assert.AreEqual(rerolls,ui.Match.Player.Rerolls);Assert.AreEqual(coins+refund,ui.Match.Player.Coins);
        Assert.AreEqual(remaining,ui.Match.Player.RemainingCopies(unit.Definition.Id));
        Assert.IsFalse(ui.Match.Player.Offers.Any(o=>o!=null&&o.UnitId==unit.Definition.Id));
        var compactCard=ui.CanvasRoot.GetComponentsInChildren<UnitCardGesture>().Single(g=>g.name=="bank-unit-"+unit.Definition.Id);
        var openPointer=PointerAt((RectTransform)compactCard.transform);
        compactCard.OnPointerDown(openPointer);compactCard.OnPointerUp(openPointer);
        yield return new WaitForSecondsRealtime(.35f);Assert.IsTrue(ui.BankExpanded);
        var inline=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Bank contents");
        Assert.AreEqual(3,inline.Cast<Transform>().Count(t=>t.name.StartsWith("bank-")));
        Assert.IsTrue(inline.gameObject.activeInHierarchy);yield return null;yield return null;
        Capture("tactical-bank-open");
        var card=ui.CanvasRoot.GetComponentsInChildren<UnitCardGesture>().Single(g=>g.name=="bank-unit-"+unit.Definition.Id);
        var pointer=PointerAt((RectTransform)card.transform);card.OnPointerDown(pointer);
        pointer.position=CellPoint(FreeCell());card.OnDrag(pointer);card.OnPointerUp(pointer);yield return null;yield return null;
        Assert.AreEqual(UnitLocation.Field,unit.Location);Assert.AreEqual(coins+refund-withdrawal,ui.Match.Player.Coins);
        Assert.AreEqual(remaining,ui.Match.Player.RemainingCopies(unit.Definition.Id));
        Assert.AreEqual(copies,unit.Copies);Assert.AreEqual(tricks,unit.TrickCount);
        if(mini)
        {
            Assert.IsTrue(ReadGuest().CompletedMiniTutorialModules.Contains("tactical-bank"));
            Assert.IsTrue(HasButton("Continue guided tutorial"));AssertPersistentGameDataUnchanged();
        }
        else AssertSaved("tactical-bank");
        yield return new WaitForSecondsRealtime(.8f);
        Capture(mini?"tactical-bank-cael-landed":"tactical-bank-landed");
        var presentation=ui.Match.Actors[unit].GetComponent<MonsterPouch.Gameplay.Presentation.UnitPresentation>();
        Assert.IsTrue(ui.Match.Paused,"The completed lesson still stops its simulation.");
        Assert.IsFalse(presentation.IsArrivalLanding,"The completion pause must not strand the redeployed Whelp above its cell.");
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="Dragged Whelp"),"Release removes the held copy.");
    }

    [UnityTest] public IEnumerator CompletionSaveFailureKeepsTheActionsAndRetriesWithoutChangingOtherProgress()
    {
        yield return LoadModule("positioning");string before=File.ReadAllText(GuestPrimary);
        using(new FileStream(Path.Combine(GuestDirectory,"guest-profile.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        {
            yield return CompletePositioning();
            Assert.IsTrue(HasButton("Retry guided tutorial"));Assert.AreEqual(before,File.ReadAllText(GuestPrimary));
            AssertPersistentGameDataUnchanged();
        }
        ButtonNamed("Retry guided tutorial").onClick.Invoke();yield return null;yield return null;
        AssertSaved("positioning");
    }

    [UnityTest] public IEnumerator ExitResumeReloadAndReviewDoNotRepeatStarterOrCompletionReceipts()
    {
        yield return LoadModule("positioning");string before=File.ReadAllText(GuestPrimary);
        ButtonNamed("Exit guided tutorial").onClick.Invoke();yield return null;yield return null;
        Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);Assert.IsFalse(ui.GuidedTutorialActive);
        ButtonNamed("Resume tutorial").onClick.Invoke();yield return null;yield return null;
        Assert.IsTrue(ui.GuidedTutorialActive);Assert.AreEqual(TrainingLesson.Positioning,ui.Match.CurrentTrainingLesson);
        ButtonNamed("Exit guided tutorial").onClick.Invoke();yield return null;
        yield return LoadScene();Assert.IsTrue(ui.GuidedTutorialActive);
        Assert.AreEqual(before,File.ReadAllText(GuestPrimary));Assert.AreEqual(TrainingLesson.Positioning,ui.Match.CurrentTrainingLesson);
        yield return CompletePositioning();AssertSaved("positioning");string completed=File.ReadAllText(GuestPrimary);
        ButtonNamed("Exit guided tutorial").onClick.Invoke();yield return null;yield return null;
        ui.OpenHome();yield return null;yield return null;
        ButtonNamed("Lobby missions").onClick.Invoke();yield return null;
        ButtonNamed("Review tutorial positioning").onClick.Invoke();yield return null;yield return null;
        Assert.IsTrue(ui.GuidedTutorialActive);Assert.AreEqual(TrainingLesson.Positioning,ui.Match.CurrentTrainingLesson);
        yield return CompletePositioning();
        Assert.AreEqual(completed,File.ReadAllText(GuestPrimary));AssertPersistentGameDataUnchanged();
    }

    IEnumerator CompletePositioning()
    {
        var monster=ui.Match.Player.Monster;
        DragUnit(monster,CellPoint(FreeCell()));yield return null;yield return null;
        Vector2Int own=monster.Deployment;
        var enemy=ui.Match.Board.GetAllCells().First(cell=>!ui.Match.Config.IsDeploymentLegal(ui.Match.LocalSide,cell.Coordinates));
        DragUnit(monster,CellPoint(enemy));yield return null;
        Assert.AreEqual(own,monster.Deployment);
        var ally=ui.Match.Player.Owned.Values.First(unit=>!unit.Definition.IsMonster&&unit.Location==UnitLocation.Field);
        var other=ally.Deployment;DragUnit(monster,CellPoint(ui.Match.Board.GetCell(other.x,other.y)));
        yield return null;yield return null;
        Assert.AreEqual(other,monster.Deployment);Assert.AreEqual(own,ally.Deployment);
    }
    IEnumerator PlaceMonsterFromCardDrag()
    {
        var card=ui.CanvasRoot.GetComponentsInChildren<UnitCardGesture>().Single();var pointer=PointerAt((RectTransform)card.transform);
        card.OnPointerDown(pointer);pointer.position=CellPoint(FreeCell());card.OnDrag(pointer);card.OnPointerUp(pointer);
        yield return null;yield return null;yield return null;
        Assert.AreEqual(UnitLocation.Field,ui.Match.Player.Monster.Location);
    }
    IEnumerator TapMonster()
    {
        var point=UnitPoint(ui.Match.Player.Monster);Assert.IsTrue(ui.BeginBoardPointer(point));
        ui.EndBoardPointer(point);ui.CloseModal();yield return null;yield return null;
    }
    IEnumerator WaitForBrief()
    {
        // Reroll closes and reopens the real Brief; wait for its presentation to
        // finish instead of bypassing the input gate or changing offer tokens.
        yield return null;
        float timeout=Time.realtimeSinceStartup+3;
        while(!ui.BriefReady&&Time.realtimeSinceStartup<timeout)yield return null;
        Assert.IsTrue(ui.BriefReady);
    }
    IEnumerator DragOfferToField(int slot,BoardCell cell)
    {
        var gesture=ui.CanvasRoot.GetComponentsInChildren<BriefOfferGesture>().Single(g=>g.name=="offer-"+slot);
        var pointer=PointerAt((RectTransform)gesture.transform);gesture.OnPointerDown(pointer);
        pointer.position=CellPoint(cell);gesture.OnDrag(pointer);gesture.OnPointerUp(pointer);yield return null;yield return null;
    }
    void DragUnit(OwnedUnit unit,Vector2 destination)
    {Assert.IsTrue(ui.BeginBoardPointer(UnitPoint(unit)));ui.MoveBoardPointer(destination);ui.EndBoardPointer(destination);}
    BoardCell FreeCell()=>ui.Match.Board.GetAllCells().Where(cell=>ui.Match.Config.IsDeploymentLegal(ui.Match.LocalSide,cell.Coordinates)&&
        !cell.IsBlocked&&cell.OccupiedBy==null&&cell.ReservedBy==null).OrderBy(cell=>cell.Y).ThenBy(cell=>cell.X).First();
    Vector2 UnitPoint(OwnedUnit unit)=>ui.GameCamera.WorldToScreenPoint(ui.Match.Actors[unit].transform.position+Vector3.up*.45f);
    Vector2 CellPoint(BoardCell cell)=>ui.GameCamera.WorldToScreenPoint(ui.Match.Mapper.GetWorldPosition(cell));
    Vector2 RectCenter(string name)
    {var rect=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(item=>item.name==name);return RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));}
    static PointerEventData PointerAt(RectTransform rect)=>new PointerEventData(EventSystem.current)
        {position=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center))};
    void PressShownButton(string name)
    {
        Canvas.ForceUpdateCanvases();
        var button=ButtonNamed(name);
        Assert.IsTrue(button.IsInteractable(),name);
        var pointer=PointerAt((RectTransform)button.transform);
        Assert.IsTrue(button.GetComponent<TutorialControlGate>().IsRaycastLocationValid(pointer.position,null),
            "The tutorial gate rejected the indicated button "+name);
        pointer.button=PointerEventData.InputButton.Left;
        var hits=new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer,hits);
        var top=hits.Count==0?null:hits[0].gameObject;
        Assert.AreSame(button.gameObject,top==null?null:ExecuteEvents.GetEventHandler<IPointerClickHandler>(top),
            "Unexpected target for "+name+" at "+pointer.position+": "+(top==null?"none":top.name));
        ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerDownHandler);
        ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler);
    }
    Button ButtonNamed(string name)=>ui.CanvasRoot.GetComponentsInChildren<Button>().Single(button=>button.name==name);
    bool HasButton(string name)=>ui.CanvasRoot.GetComponentsInChildren<Button>().Any(button=>button.name==name);
    void AssertSaved(string module)
    {
        Assert.IsTrue(ReadGuest().CompletedTutorialModules.Contains(module));Assert.IsTrue(HasButton("Continue guided tutorial"));
        Assert.IsNull(ui.Match.SessionId);Assert.AreEqual(GuestOnboardingStage.Tutorial,ReadGuest().OnboardingStage);
        AssertPersistentGameDataUnchanged();
    }
    void AssertPersistentGameDataUnchanged()
    {Assert.AreEqual(beforeProgress,File.ReadAllText(ProgressPrimary));Assert.AreEqual(beforeDeck,File.ReadAllText(DeckPrimary));}
    void Capture(string module)
    {
        var camera=ui.GameCamera;var canvas=ui.CanvasRoot.GetComponentInParent<Canvas>();
        var mode=canvas.renderMode;var oldCamera=canvas.worldCamera;var order=canvas.sortingOrder;var distance=canvas.planeDistance;
        var oldTarget=camera.targetTexture;var active=RenderTexture.active;
        var target=new RenderTexture(Screen.width,Screen.height,24);var image=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
        try
        {
            canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;canvas.sortingOrder=short.MaxValue;
            camera.targetTexture=target;Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;
            image.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0);image.Apply();
            string folder=Path.GetFullPath("Logs/roadmap-v1.2");Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder,"tutorial-"+module+".png"),image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture=oldTarget;RenderTexture.active=active;canvas.renderMode=mode;canvas.worldCamera=oldCamera;
            canvas.planeDistance=distance;canvas.sortingOrder=order;UnityEngine.Object.Destroy(image);UnityEngine.Object.Destroy(target);
        }
    }
}
