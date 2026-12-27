using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Machines;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class CanonicalCasesPlayTests
{
    const string CaseId = "1234567890abcdef1234567890abcdef";
    static readonly string Hash = new string('a', 64);

    // Reuse the isolated guest scene and inject only in-memory account data.
    LobbyHeaderStatusPlayTests scene;
    LocalGameUI ui;
    CaseAccount account;
    string path, saved;
    static T Create<T>(params object[] args) => (T)Activator.CreateInstance(typeof(T),
        BindingFlags.Instance | BindingFlags.NonPublic, null, args, null);

    sealed class CaseAccount : ICanonicalLobbyProfileBinding, ICanonicalCasesBinding
#if UNITY_EDITOR && !ERONYA_BOT_BETA
        , ICaseResetTrial
#endif
    {
#if UNITY_EDITOR && !ERONYA_BOT_BETA
        internal int Prepared, Completed;
        internal string PreparedId;
        public Task<(string status,int remaining)> TrialResetAsync(string action,string id,CancellationToken cancel)
        {
            if(action=="status")return Task.FromResult(("AVAILABLE",10));
            if(action=="prepare"){Prepared++;PreparedId=id;return Task.FromResult(("READY",10));}
            if(action!="complete"||id!=PreparedId)throw new InvalidOperationException();
            Completed++;return Task.FromResult(("COMMITTED",9));
        }
#endif
        public string UserId => "ugs:CasesFixture";
        public bool IsCurrent { get; private set; } = true;
        public event Action Revoked;
        internal int Reads, Opens;
        internal bool Opened, ListFailure, ShortDay;
        internal TaskCompletionSource<CanonicalCaseClaim> Pending = new TaskCompletionSource<CanonicalCaseClaim>();
        internal OnlineCanonicalProfile Profile;

        internal CaseAccount() { Profile = Ledger(9, 33); }
        OnlineCanonicalProfile Ledger(long revision, long sun) => Create<OnlineCanonicalProfile>(
            new object(), "fixture:" + revision, UserId, Hash, revision, 65L, 350L, 25L, sun, 0L,
            new[] { "cael" }, Array.Empty<OnlineCanonicalAbilityAccess>(), 3, 19, Array.Empty<string>(),
            Array.Empty<string>(), null, new string('b', 64), null);

        public Task<OnlineCanonicalProfile> ReadAsync(CancellationToken cancel) => Task.FromResult(Profile);
        public Task<CanonicalCasesState> ReadCasesAsync(CancellationToken cancel)
        {
            Reads++;
            if (ListFailure) return Task.FromException<CanonicalCasesState>(new IOException());
            var slots = new[] { Create<CanonicalCaseSlot>(CaseId, 0, Opened) };
#if UNITY_EDITOR && !ERONYA_BOT_BETA
            if(Completed>0)slots=Array.Empty<CanonicalCaseSlot>();
#endif
            return Task.FromResult(Create<CanonicalCasesState>(UserId, Profile.Revision,
                ShortDay ? 86399800L : 80L, 86400000L, slots));
        }
        public Task<CanonicalCaseClaim> OpenCaseAsync(string id, CancellationToken cancel)
        {
            if (id != CaseId) throw new ArgumentException("Wrong case");
            Opens++; return Pending.Task;
        }
        internal void Complete(bool first)
        {
            Opened = true; Profile = Ledger(10, 58);
            Pending.SetResult(Create<CanonicalCaseClaim>(Profile, CaseId, null, 0L, 25L, first));
        }
#if !ERONYA_BOT_BETA
        internal void CompleteMonster(bool fresh)
        {
            Opened=true;
            Profile=Create<OnlineCanonicalProfile>(new object(),"fixture:10",UserId,Hash,10L,65L,350L,25L,33L,0L,
                new[]{"cael","kazuru"},Array.Empty<OnlineCanonicalAbilityAccess>(),3,19,Array.Empty<string>(),
                Array.Empty<string>(),null,new string('b',64),null);
            Pending.SetResult(Create<CanonicalCaseClaim>(Profile,CaseId,"kazuru",0L,0L,fresh));
        }
#endif
        internal void SignOut() { IsCurrent = false; Revoked?.Invoke(); }
        public void Dispose() { IsCurrent = false; }
    }

    [UnitySetUp] public IEnumerator SetUp()
    {
        scene = new LobbyHeaderStatusPlayTests();
        yield return scene.SetUp();
        ui = Object.FindFirstObjectByType<LocalGameUI>();
        string directory = (string)typeof(LocalGameUI).GetProperty("GuestProfileDirectoryOverride",
            BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        path = Path.Combine(directory, "guest-profile.json");
        saved = File.ReadAllText(path);
        account = new CaseAccount();
        ui.ConfigureCanonicalLobbyProjection(Hash, _ => Task.FromResult<ICanonicalLobbyProfileBinding>(account));
        yield return null; yield return null;
    }

    [UnityTearDown] public IEnumerator TearDown()
    {
        if (scene != null) yield return scene.TearDown();
    }

    Button ButtonNamed(string name) => ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b => b.name == name);
    Text TextNamed(string name) => ui.CanvasRoot.GetComponentsInChildren<Text>().Single(t => t.name == name);
    bool Visible(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t => t.name == name);

    void CheckSpent()
    {
        Assert.IsTrue(Visible("Pouch room spent 0"));
        Assert.IsFalse(Visible("Pouch room artwork 0"));
        Assert.IsFalse(Visible("Case probabilities 0"));
        Assert.IsFalse(Visible("Pouch room reward"));
        Assert.IsFalse(Visible("Claimed case opening"));
        var slot = ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t => t.name == "Pouch room slot 0");
        Assert.IsEmpty(slot.GetComponentsInChildren<Button>(true));
        Assert.IsEmpty(slot.GetComponentsInChildren<Text>(true));
        Assert.AreEqual("0 / 5", TextNamed("Pouch room capacity").text);
    }

#if UNITY_EDITOR && !ERONYA_BOT_BETA
    sealed class TrialVideo : IPouchRewardedAdProvider
    {
        public bool IsAvailable=>true;
        public int Shows;
        public Action<GuestPouchResetAdResult> Finish;
        public string Request;
        public void Show(string id,Action<GuestPouchResetAdResult> done){Request=id;Finish=done;Shows++;}
        public void End(GuestPouchResetAdOutcome result)=>Finish(new GuestPouchResetAdResult{
            RequestId=Request,ProviderId="admob-rewarded",Outcome=result,RewardReceiptId="admob:"+Request});
    }
    [UnityTest] public IEnumerator Qa34VideoOnlyClearsSpentSpacesAfterEarnedAndConfirmed()
    {
        var read=typeof(AdMobRewardedProvider).GetProperty("AgeGroupReadOverride",BindingFlags.Static|BindingFlags.NonPublic);
        var write=typeof(AdMobRewardedProvider).GetProperty("AgeGroupWriteOverride",BindingFlags.Static|BindingFlags.NonPublic);
        var oldRead=read.GetValue(null);var oldWrite=write.GetValue(null);
        var prior=PouchRewardedAdService.Provider;var provider=new TrialVideo();
        const string reset="Pouch room rewarded reset";
        try
        {
            read.SetValue(null,(Func<int>)(()=>2));write.SetValue(null,(Action<int>)(_=>{}));
            PouchRewardedAdService.Register(provider);
            account.Opened=true;
            ButtonNamed("Lobby cases").onClick.Invoke();yield return null;
            CheckSpent();Assert.IsTrue(ButtonNamed(reset).interactable);
            ButtonNamed(reset).onClick.Invoke();ButtonNamed(reset).onClick.Invoke();
            Assert.AreEqual(1,provider.Shows);Assert.AreEqual(account.PreparedId,provider.Request);
            Assert.AreEqual(0,account.Completed);
            provider.End(GuestPouchResetAdOutcome.Dismissed);
            provider.End(GuestPouchResetAdOutcome.RewardEarned);
            for(int i=0;i<12;i++)yield return null;
            CheckSpent();Assert.AreEqual(0,account.Completed);
            ButtonNamed(reset).onClick.Invoke();Assert.AreEqual(2,provider.Shows);
            provider.End(GuestPouchResetAdOutcome.RewardEarned);
            provider.End(GuestPouchResetAdOutcome.RewardEarned);
            for(int i=0;i<12;i++)yield return null;
            Assert.AreEqual(1,account.Completed);Assert.AreEqual(2,account.Prepared);
            Assert.IsTrue(Visible("Pouch room empty 0"));
            Assert.IsFalse(Visible(reset));Assert.AreEqual(0,account.Opens);
            Assert.AreEqual(saved,File.ReadAllText(path));
        }
        finally
        {
            PouchRewardedAdService.Register(prior);read.SetValue(null,oldRead);write.SetValue(null,oldWrite);
        }
    }
#endif
    IEnumerator WaitForReward()
    {
        float deadline = Time.realtimeSinceStartup + 8;
        while (!Visible("Pouch room reward") && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsTrue(Visible("Pouch room reward"), "A fresh server confirmation should animate and reveal without another tap.");
    }

    [UnityTest] public IEnumerator Qa34OddsAreReadOnlyAndOnlyAvailableBeforeOpening()
    {
        ButtonNamed("Lobby cases").onClick.Invoke(); yield return null;
        var row = ButtonNamed("Pouch room slot 0");
        Assert.IsEmpty(row.GetComponentsInChildren<Text>(true));
        Assert.IsTrue(row.GetComponentsInChildren<Image>().Any(i => i.sprite != null && i.preserveAspect &&
            i.rectTransform.rect.width > 140));
        ButtonNamed("Case probabilities 0").onClick.Invoke(); yield return null;
        Assert.IsTrue(Visible("Selected case probabilities")); Assert.AreEqual(0, account.Opens);
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(t => t.text.Contains("1.4% / 1.4%")));
        ButtonNamed("Close case probabilities").onClick.Invoke(); yield return null;
        Assert.IsTrue(Visible("Pouch room artwork 0")); Assert.AreEqual(0, account.Opens);
        Assert.AreEqual(saved, File.ReadAllText(path));
    }

    [UnityTest] public IEnumerator Qa34SignOutDuringAnimationCancelsPresentation()
    {
        ButtonNamed("Lobby cases").onClick.Invoke(); yield return null;
        ButtonNamed("Pouch room slot 0").onClick.Invoke();
        account.Complete(true); yield return null; yield return null;
        Assert.IsTrue(Visible("Claimed case opening"));
        account.SignOut(); yield return null;
        Assert.IsFalse(Visible("Claimed case opening"));
        Assert.IsFalse(Visible("Pouch room reward")); Assert.AreEqual(saved, File.ReadAllText(path));
    }

#if !ERONYA_BOT_BETA
    [UnityTest] public IEnumerator Qa34ClosedWhileOpeningNeverReplaysTheMonster()
    {
        ButtonNamed("Lobby cases").onClick.Invoke(); yield return null;
        ButtonNamed("Pouch room slot 0").onClick.Invoke();
        ui.CloseModal();
        account.CompleteMonster(true); yield return null; yield return null;
        ButtonNamed("Lobby cases").onClick.Invoke(); yield return null;
        CheckSpent();
        Assert.IsFalse(Visible("Monster discovery kazuru"));
        Assert.IsTrue(ui.CanonicalLobbyProjection.Profile.CharacterIds.Contains("kazuru"));
        Assert.AreEqual(1, account.Opens); Assert.AreEqual(saved, File.ReadAllText(path));
    }

    [UnityTest] public IEnumerator Qa34FreshMonsterStillCelebratesAndCannotBeReopened()
    {
        ButtonNamed("Lobby cases").onClick.Invoke(); yield return null;
        ButtonNamed("Pouch room slot 0").onClick.Invoke();
        account.CompleteMonster(true); yield return WaitForReward();
        Assert.IsTrue(Visible("Monster discovery kazuru"));
        Assert.IsTrue(Visible("Pouch room reward character"));
        ui.CloseModal(); yield return null;
        ButtonNamed("Lobby cases").onClick.Invoke(); yield return null;
        CheckSpent(); Assert.IsFalse(Visible("Monster discovery kazuru"));
        Assert.AreEqual(1, account.Opens); Assert.AreEqual(saved, File.ReadAllText(path));
    }

    [UnityTest] public IEnumerator Qa34PreviouslyAppliedMonsterRefreshesOnlyTheProfile()
    {
        ButtonNamed("Lobby cases").onClick.Invoke(); yield return null;
        ButtonNamed("Pouch room slot 0").onClick.Invoke();
        account.CompleteMonster(false); yield return null; yield return null;
        CheckSpent();
        Assert.IsFalse(Visible("Monster discovery kazuru"));
        Assert.IsTrue(ui.CanonicalLobbyProjection.Profile.CharacterIds.Contains("kazuru"));
        Assert.AreEqual(1, account.Opens); Assert.AreEqual(saved, File.ReadAllText(path));
    }
#endif
    [UnityTest] public IEnumerator Qa20OneTapRevealsSunUpdatesTheHeaderAndNeverCreditsTheGuest()
    {
        var cases = ButtonNamed("Lobby cases");
        Assert.AreEqual(new Color32(111, 216, 124, 255), (Color32)cases.GetComponent<LobbyControlFace>().Fill);
        cases.onClick.Invoke(); yield return null;
        Assert.IsTrue(TextNamed("Pouch room capacity").text.StartsWith("1 / 5"));
        Assert.IsTrue(Visible("Pouch room artwork 0")); Assert.IsTrue(Visible("Pouch room empty 4"));
        var tap = ButtonNamed("Pouch room slot 0");
        tap.onClick.Invoke(); tap.onClick.Invoke();
        Assert.AreEqual(1, account.Opens); Assert.AreEqual(33L, ui.CanonicalLobbyProjection.Profile.Sunkens);
        account.Complete(true);
        yield return WaitForReward();
        Assert.AreEqual("+25", TextNamed("Pouch room reward amount").text);
        Assert.AreEqual("58", TextNamed("Lobby amount Sunkens").text);
        Assert.IsTrue(Visible("Case balance sunken")); Assert.IsFalse(Visible("Case balance earthken"));
        Assert.IsFalse(Visible("Tap selected case"));
        bool flew = false;
        for (int i = 0; i < 180; i++)
        {
            flew |= Visible("Case flight sunken");
            if (flew && !Visible("Case flight sunken")) break;
            yield return null;
        }
        Assert.IsTrue(flew);
        yield return new WaitForSecondsRealtime(.4f);
        Assert.AreEqual("58", TextNamed("Case counter sunken").text);
        Assert.AreEqual(saved, File.ReadAllText(path)); Assert.AreEqual(1, account.Opens);
        ui.CloseModal();
        ButtonNamed("Lobby cases").onClick.Invoke(); yield return null;
        CheckSpent();
        Assert.AreEqual(1, account.Opens);
        Assert.AreEqual(58L, ui.CanonicalLobbyProjection.Profile.Sunkens);
        Assert.IsFalse(Visible("Case balance sunken")); Assert.AreEqual(saved, File.ReadAllText(path));
    }

    [UnityTest] public IEnumerator Qa20ShopResourceMovesOnlyOnANewReceipt()
    {
        var wallet = new GuestWalletEvent { ShopReceipt = new GuestShopReceipt {
            Offer = new GuestShopOffer { Kind = GuestShopOfferKind.ResourcePack },
            RewardAmounts = new[] { new PlayerMachineAmount { Currency = PermanentCurrency.Earthcoins, Amount = 20 } }
        }};
        var show = typeof(LocalGameUI).GetMethod("PresentPaidShopReward", BindingFlags.Instance | BindingFlags.NonPublic);
        void Present(string status)
        {
            var purchase = Create<OnlineGeneralShopPurchase>(status, "shop_1", account.Profile, JsonUtility.ToJson(wallet));
            show.Invoke(ui, new object[] { purchase, wallet });
        }
        Present("COMMITTED");
        Assert.AreEqual("5", TextNamed("Case counter earthken").text);
        yield return new WaitForSecondsRealtime(1.1f);
        Assert.AreEqual("25", TextNamed("Case counter earthken").text);
        Assert.AreEqual(25L, ui.CanonicalLobbyProjection.Profile.Earthkens);
        Assert.IsFalse(Visible("Case balance sunken"));
        ui.CloseModal();
        yield return null;
        Present("ALREADY_APPLIED");
        Assert.IsFalse(Visible("Case balance earthken"));
        Assert.AreEqual(saved, File.ReadAllText(path));
    }

    [UnityTest] public IEnumerator Qa20FailedReadAndUncertainOpeningNeverFabricateAReward()
    {
        account.ListFailure = true;
        ButtonNamed("Lobby cases").onClick.Invoke(); yield return null;
        Assert.IsTrue(Visible("Cases unavailable"));
        Assert.IsFalse(Visible("Pouch room capacity")); Assert.IsFalse(Visible("Pouch room slot 0"));
        account.ListFailure = false;
        ButtonNamed("Retry pouch room").onClick.Invoke(); yield return null;
        ButtonNamed("Pouch room slot 0").onClick.Invoke();
        account.Pending.SetException(new IOException()); yield return null; yield return null;
        Assert.IsTrue(Visible("Cases unavailable")); Assert.IsFalse(Visible("Pouch room reward"));
        Assert.AreEqual(33L, ui.CanonicalLobbyProjection.Profile.Sunkens);
        account.Pending = new TaskCompletionSource<CanonicalCaseClaim>();
        ButtonNamed("Retry pouch room").onClick.Invoke(); account.Complete(false);
        yield return null; yield return null;
        Assert.AreEqual(2, account.Opens); Assert.AreEqual(58L, ui.CanonicalLobbyProjection.Profile.Sunkens);
        CheckSpent(); Assert.IsFalse(Visible("Case balance sunken"));
        Assert.AreEqual(saved, File.ReadAllText(path));
    }

    [UnityTest] public IEnumerator Qa20RolloverOnlyRefreshesSlots()
    {
        account.ShortDay = true;
        ButtonNamed("Lobby cases").onClick.Invoke(); yield return null;
        var previous = account.Reads;
        account.ShortDay = false;
        yield return new WaitForSecondsRealtime(1.3f);
        Assert.Greater(account.Reads, previous); Assert.AreEqual(0, account.Opens);
        Assert.IsTrue(Visible("Pouch room artwork 0")); Assert.AreEqual(saved, File.ReadAllText(path));
    }

    [UnityTest] public IEnumerator Qa20SignOutClosesTheSheetAndIgnoresALateReceipt()
    {
        ButtonNamed("Lobby cases").onClick.Invoke(); yield return null;
        ButtonNamed("Pouch room slot 0").onClick.Invoke();
        Assert.IsTrue(Visible("Opening online case"));
        account.SignOut(); Assert.IsFalse(Visible("Opening online case"));
        account.Complete(true); yield return null; yield return null;
        Assert.IsNull(ui.CanonicalLobbyProjection.Profile);
        Assert.IsFalse(Visible("Pouch room reward")); Assert.AreEqual(saved, File.ReadAllText(path));
    }
}
