#if !ERONYA_BOT_BETA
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
using UnityEngine.TestTools;
using UnityEngine.UI;

// Extends the existing isolated fixture and uses the real store, lesson inputs,
// completion callback, CaseOpeningController and unscaled presentation clock.
public sealed partial class GuidedTutorialPlayTests
{
    const BindingFlags Qa47Private = BindingFlags.Instance | BindingFlags.NonPublic;

    void Qa47SeedTutorial(bool monsterFirst, bool completedIntro)
    {
        var store = new LocalGuestProfileStore(GuestDirectory);
        store.OpenOrCreate(false);
        var config = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        try
        {
            Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected, store.ChooseStarter(config, "cael"));
            var profile = store.Reload();
            // Valid test-only permutation. No actual account or build data is touched.
            profile.QuickTutorialRewardOrder = monsterFirst
                ? new List<string> { "anuik", "flo", "antidota", "rosie", "kayon" }
                : new List<string> { "flo", "anuik", "antidota", "rosie", "kayon" };
            typeof(LocalGuestProfileStore).GetMethod("Save", Qa47Private).Invoke(store, new object[] { profile });
            foreach (var id in new[] { GuestTutorialModules.FirstContact, GuestTutorialModules.SimpleCombat })
                Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed, store.CompleteTutorialModule(id, config));
            if (!completedIntro) return;
            store.ClaimTutorialPouch(config, GuestEconomyConfig.LoadDefault().CreatePouchConfiguration("general"));
            store.OpenTutorialPouch(config);
            Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,
                store.CompleteTutorialModule(GuestTutorialModules.ProgressionCollection, config));
        }
        finally { UnityEngine.Object.Destroy(config); }
    }

    CharacterUnlockFlourish Qa47Intro() => ui.CanvasRoot.GetComponentInChildren<CharacterUnlockFlourish>();

    IEnumerator Qa47CheckAnikuReveal(string nextName)
    {
        var intro = Qa47Intro();
        Assert.IsNotNull(intro, "The real new-grant callback must create the introduction.");
        Assert.AreEqual("anuik", intro.CharacterId);
        var art = ui.CanvasRoot.GetComponentsInChildren<CaseRewardArrival>().Single(a => a.isActiveAndEnabled);
        var opacity = art.GetComponent<CanvasGroup>();
        var next = ButtonNamed(nextName);
        var age = typeof(CaseRewardArrival).GetField("age", Qa47Private);
        Assert.IsNotNull(intro.transform.Find("Hidden monster").GetComponent<Image>().sprite);
        Assert.AreEqual(0, opacity.alpha, "The actual character must wait behind the darkness/eyes.");
        Assert.IsFalse(next.interactable);
        // A click that slips through the native event queue cannot skip the hint.
        next.onClick.Invoke();
        Assert.IsTrue(intro.isActiveAndEnabled);
        bool eyesObserved = false;
        float deadline = Time.realtimeSinceStartup + 15;
        while (!next.interactable && Time.realtimeSinceStartup < deadline)
        {
            yield return null;
            float elapsed = (float)age.GetValue(art);
            if (elapsed < intro.Length)
            {
                Assert.AreEqual(0, opacity.alpha, "No body before the clue is finished.");
                Assert.IsFalse(next.interactable);
            }
            if (!eyesObserved && elapsed >= .85f && elapsed < intro.Length)
            {
                Canvas.ForceUpdateCanvases();
                var clues = intro.transform.Find("Monster signs").GetComponent<MonsterNightGraphic>();
                var mesh = clues.canvasRenderer.GetMesh();
                Assert.IsNotNull(mesh);
                Assert.Greater(mesh.vertexCount, 100, "The eye pass must submit its actual native mesh.");
                Assert.IsFalse(clues.canvasRenderer.cull);
                eyesObserved = true;
            }
        }
        Assert.IsTrue(eyesObserved, "Observe the clue while the live clock is inside its interval.");
        Assert.IsTrue(next.interactable);
        Assert.IsFalse(intro.isActiveAndEnabled);
        Assert.AreEqual(1, opacity.alpha);
        Assert.AreEqual(ui.Match.Config.Get("anuik").DisplayName,
            art.GetComponentsInChildren<Text>().Single(t => t.name == "Pouch room reward character").text);
    }

    [UnityTest] public IEnumerator Qa47FirstAnikuFromMiniTutorialPlaysThenReplayAndReloadStayQuiet()
    {
        Qa47SeedTutorial(false, true); // The starter Case awarded Floru; Aniku remains unowned.
        yield return LoadScene();
        Assert.IsFalse(ReadGuest().OwnsCharacter("anuik"));
        Assert.IsNull(Qa47Intro());
        Assert.IsTrue(ui.StartGuidedTutorial(GuestTutorialModules.Positioning));
        yield return null;
        yield return CompletePositioning(); // Actual permitted move / rejected move / exchange.
        var earned = ReadGuest();
        Assert.AreEqual("anuik", earned.CharacterUnlocks.Single(r =>
            r.ReceiptId == LocalGuestProfile.QuickTutorialReceipt(GuestTutorialModules.Positioning)).CharacterId);
        string committed = File.ReadAllText(GuestPrimary);
        ButtonNamed("Continue guided tutorial").onClick.Invoke();
        yield return Qa47CheckAnikuReveal("Continue mini tutorial reward");
        Assert.AreEqual(committed, File.ReadAllText(GuestPrimary), "The sequence is visual only.");
        ButtonNamed("Continue mini tutorial reward").onClick.Invoke();
        yield return null;
        Assert.IsTrue(ui.StartGuidedTutorial(GuestTutorialModules.Positioning));
        yield return null;
        yield return CompletePositioning();
        ButtonNamed("Continue guided tutorial").onClick.Invoke();
        yield return null;
        Assert.IsNull(Qa47Intro(), "AlreadyCompleted cannot celebrate the old grant.");
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(x=>x.name=="Continue mini tutorial reward"));
        Assert.AreEqual(OnlineAuthorityRelease.CatalogueSha256,OnlineAuthorityRelease.VerifyCatalogue(ui.Match.Config));
        Assert.AreEqual(committed, File.ReadAllText(GuestPrimary));
        ui.CloseModal(); ui.Match.Menu();
        yield return LoadScene();
        Assert.IsNull(Qa47Intro(), "Loading a profile must not replay its old Monster receipts.");
        Assert.AreEqual(committed, File.ReadAllText(GuestPrimary));
        Assert.AreEqual(1, ReadGuest().CharacterUnlocks.Count(r => r.CharacterId == "anuik"));
    }

    [UnityTest] public IEnumerator Qa47FirstAnikuFromStarterCaseWaitsForEyesAndDoesNotReopen()
    {
        Qa47SeedTutorial(true, false);
        yield return LoadScene();
        Assert.IsFalse(ReadGuest().OwnsCharacter("anuik"));
        ButtonNamed("Tutorial blue pouch").onClick.Invoke();
        yield return null;
        yield return CaseOpeningTestInput.Complete(ui); // Real full-screen event/raycast path.
        Assert.IsTrue(ReadGuest().OwnsCharacter("anuik"));
        string committed = File.ReadAllText(GuestPrimary);
        yield return Qa47CheckAnikuReveal("Continue tutorial reward");
        // Close/review and relaunch cannot manufacture another fresh acquisition.
        ui.CloseModal(); ui.Match.Menu();
        yield return LoadScene();
        Assert.IsNull(Qa47Intro());
        Assert.IsFalse(HasButton("Continue tutorial reward"));
        Assert.AreEqual(committed, File.ReadAllText(GuestPrimary));
        Assert.AreEqual(1, ReadGuest().CharacterUnlocks.Count(r => r.CharacterId == "anuik"));
    }

    [UnityTest] public IEnumerator Qa47SessionNoticeInterceptsInputUntilExplicitReload()
    {
        Qa47SeedTutorial(false, true);
        yield return LoadScene();
        var field=typeof(OnlineAuthorityTransport).GetField("lease", BindingFlags.Static|BindingFlags.NonPublic);
        Assert.IsNull(field.GetValue(null));
        var session=Activator.CreateInstance(field.FieldType,true);
        string profile=File.ReadAllText(GuestPrimary);
        try
        {
            ui.Match.enabled=true;
            field.SetValue(null,session);
            field.FieldType.GetMethod("Observe",Qa47Private).Invoke(session,new object[]{new OnlineAuthorityResponse {
                Status=409, ContentType="application/json", Body="{\"error\":\"session_replaced\"}" }});
            yield return null;yield return null;
            var root=ui.transform.Find("Account active elsewhere");
            Assert.IsNotNull(root);
            Assert.IsFalse(ui.Match.enabled);
            Assert.Greater(root.GetComponent<Canvas>().sortingOrder,100);
            var button=root.GetComponentsInChildren<Button>().Single();
            Assert.AreEqual("Reload account",button.name);
            Assert.IsTrue(button.interactable);
            Assert.AreSame(session,field.GetValue(null));
            Assert.AreEqual(profile,File.ReadAllText(GuestPrimary));
            var screen=UnityEngine.EventSystems.EventSystem.current;
            var data=new UnityEngine.EventSystems.PointerEventData(screen){position=new Vector2(Screen.width*.5f,Screen.height*.1f)};
            var hits=new List<UnityEngine.EventSystems.RaycastResult>();
            screen.RaycastAll(data,hits);
            Assert.IsTrue(hits.Count>0 && hits[0].gameObject.transform.IsChildOf(root));
            var hooks=BindingFlags.NonPublic|BindingFlags.Static;
            typeof(OnlineAuthorityTransport).GetMethod("BeginScene",hooks).Invoke(null,null);
            Assert.AreSame(session,field.GetValue(null),"An implicit scene load must not reclaim the account.");
            typeof(OnlineAuthorityTransport).GetMethod("RequestReload",hooks).Invoke(null,null);
            typeof(OnlineAuthorityTransport).GetMethod("BeginScene",hooks).Invoke(null,null);
            Assert.IsNull(field.GetValue(null));
        }
        finally { field.SetValue(null,null); }
    }

    [UnityTest] public IEnumerator Qa47FreshWhelpMiniTutorialGetsNoMonsterSequence()
    {
        Qa47SeedTutorial(true, true); // The Case awarded Aniku; the next reward is Floru.
        yield return LoadScene();
        Assert.IsTrue(ui.StartGuidedTutorial(GuestTutorialModules.Positioning));
        yield return null;
        yield return CompletePositioning();
        Assert.AreEqual("flo", ReadGuest().CharacterUnlocks.Single(r =>
            r.ReceiptId == LocalGuestProfile.QuickTutorialReceipt(GuestTutorialModules.Positioning)).CharacterId);
        ButtonNamed("Continue guided tutorial").onClick.Invoke();
        yield return null;
        Assert.IsNull(Qa47Intro(), "A new Whelp never receives the Monster darkness/eyes sequence.");
        Assert.IsNotNull(ui.CanvasRoot.GetComponentInChildren<CaseRewardArrival>());
    }
}
#endif
