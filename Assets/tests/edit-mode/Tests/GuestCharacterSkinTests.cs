using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Progression;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public sealed class GuestCharacterSkinTests
{
    string directory;
    LocalGuestProfileStore store;
    const string Brol="skin:brol-decorated",Pombu="skin:pombu-dragon",Floru="skin:floru-christmas-tree";
    const string Request="skin_request_0001";
    [Serializable] sealed class Envelope { public int Version=1;public string Payload,Sha256; }
    string Primary=>Path.Combine(directory,"guest-profile.json");
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"GuestCharacterSkinTests",Guid.NewGuid().ToString("N"));
        store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);
    }
    [TearDown] public void Cleanup()
    {
        string root=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"GuestCharacterSkinTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(root,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    void WritePayload(string payload)
    {
        using(var hash=SHA256.Create())File.WriteAllText(Primary,JsonUtility.ToJson(new Envelope{Payload=payload,
            Sha256=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-","")}));
    }
    void Persist(LocalGuestProfile p) {p.Validate();WritePayload(JsonUtility.ToJson(p));}
    LocalGuestProfile Seed(long saturn=200,bool ownCharacters=true,int wins=0,bool lose=false)
    {
        // Historical fixture only. Neither this test nor the skin API adds a production currency grant path.
        var p=store.Reload();string time=DateTime.UtcNow.ToString("O");
        if(ownCharacters)
        {
            p.StarterSelections.Add(new StarterSelection{ReceiptId=StarterRoster.LegacyReceiptId,TimestampUtc=time,
                Deck=new SavedDeck{Monster="popow",Whelps=StarterRoster.LegacyWhelps.ToArray()}});
            p.OnboardingStage=GuestOnboardingStage.Tutorial;
            foreach(string id in new[]{"arboreo","bugaloo","kayon"})p.CharacterUnlocks.Add(new GuestCharacterUnlockReceipt{
                ReceiptId="fixture-character:"+id,CharacterId=id,TimestampUtc=time,Source=GuestUnlockSource.Tutorial});
        }
        if(saturn>0)p.WalletEvents.Add(new GuestWalletEvent{Id="historical-skin-balance",SourceId="historical-fixture-only",
            TimestampUtc=time,Kind=GuestWalletEventKind.FreeCredit,
            Amounts=new[]{new PlayerMachineAmount{Currency=PermanentCurrency.Saturncoins,Amount=saturn}}});
        for(int i=0;i<wins+(lose?1:0);i++)AppendFixtureMatch(p,i<wins);
        p.Revision++;Persist(p);return store.Reload();
    }
    static void AppendFixtureMatch(LocalGuestProfile p,bool win)
    {
        string match=Guid.NewGuid().ToString("N");
        var receipt=new TrophyMatchReceipt{PlayerId=p.ProfileId,OpponentPlayerId="online-peer:skin-fixture",MatchId=match,
            SourceModeId="online",PlayerTrophiesBefore=p.Trophies,OpponentTrophiesBefore=0,
            EligibilityEvidenceId="local-online:"+match+":"+(win?"3:0":"0:3")+":"+new string('A',64),
            Outcome=win?TrophyMatchOutcome.Victory:TrophyMatchOutcome.Defeat,Eligibility=TrophyMatchEligibility.ApprovedCompetitive};
        var result=GuestTrophyLadder.CreateEngine().Record(p.TrophyLadder,receipt,p.TrophyLadder.Revision);
        Assert.AreEqual(TrophyLadderStatus.Applied,result.Status,result.Reason);p.TrophyLadder=result.State;
    }
    GuestCharacterSkinPurchaseResult Buy(string profileId,string id=Brol,string request=Request,PermanentCurrency currency=PermanentCurrency.Saturncoins)=>
        store.PurchaseCharacterSkin(profileId,request,id,currency);

    [Test] public void PurePolicyIsClosedAndUsesHistoricalFinalMilestone()
    {
        CollectionAssert.AreEqual(new long[]{60,40,40,40,60},GuestCharacterSkins.All.Select(s=>s.Price));Assert.AreEqual(1800,GuestProgressionCatalogue.FinalTrophies);
        CollectionAssert.AreEquivalent(new[]{Pombu,"skin:bugrum-santa-claus",Floru,Brol,"skin:wudo-nutcracker"},GuestCharacterSkins.All.Select(d=>d.EntitlementId));
        CollectionAssert.AreEquivalent(new[]{"popow","bugaloo","flo","arboreo","kayon"},GuestCharacterSkins.All.Select(d=>d.CharacterId));
        Assert.AreEqual(GuestCharacterSkinEligibility.CharacterRequired,GuestCharacterSkins.Evaluate(Brol,false,1800));
        Assert.AreEqual(GuestCharacterSkinEligibility.TrophyMilestoneRequired,GuestCharacterSkins.Evaluate(Pombu,true,1799));
        Assert.AreEqual(GuestCharacterSkinEligibility.Eligible,GuestCharacterSkins.Evaluate(Pombu,true,1800));
        Assert.AreEqual(GuestCharacterSkinEligibility.Eligible,GuestCharacterSkins.Evaluate("skin:wudo-nutcracker",true,0));
        Assert.AreEqual(GuestCharacterSkinEligibility.CharacterRequired,GuestCharacterSkins.Evaluate("skin:wudo-nutcracker",false,1800));
        Assert.AreEqual(GuestCharacterSkinEligibility.UnknownSkin,GuestCharacterSkins.Evaluate("invented",true,1800));
        Assert.IsFalse(GuestCharacterSkins.ValidRequestId("skin-buy:skin_request_0001"));
    }
    [Test] public void DebitOwnershipAndIdempotencyPersistAcrossRestart()
    {
        var p=Seed();long revision=p.Revision;string before=File.ReadAllText(Primary);
        Assert.IsFalse(p.OwnsCharacterSkin(Brol));GuestCharacterSkins.Evaluate(Brol,true,p.HighestTrophies);
        Assert.AreEqual(before,File.ReadAllText(Primary));
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.Purchased,Buy(p.ProfileId).Status);
        store=new LocalGuestProfileStore(directory);p=store.Reload();Assert.IsTrue(p.OwnsCharacterSkin(Brol));
        Assert.IsFalse(p.OwnsCharacterSkin(Floru));Assert.AreEqual(160,p.FreeBalance(PermanentCurrency.Saturncoins));Assert.AreEqual(revision+1,p.Revision);
        string committed=File.ReadAllText(Primary);
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.AlreadyApplied,Buy(p.ProfileId).Status);
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.AlreadyOwned,Buy(p.ProfileId,request:"skin_request_0002").Status);
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.Conflict,Buy(p.ProfileId,Floru).Status);
        Assert.AreEqual(committed,File.ReadAllText(Primary));
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.Purchased,Buy(p.ProfileId,Floru,"skin_request_0003").Status);
        Assert.AreEqual(120,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
    }
    [TestCase(PermanentCurrency.Earthcoins)] [TestCase(PermanentCurrency.Suncoins)] [TestCase((PermanentCurrency)999)]
    public void WrongCurrencyNeverWrites(PermanentCurrency currency)
    {
        var p=Seed();string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.InvalidRequest,Buy(p.ProfileId,currency:currency).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.IsFalse(store.Reload().OwnsCharacterSkin(Brol));
    }
    [Test] public void FiveIndependentSkinsDebitExactly240AndDoNotChangeCharacterInventory()
    {
        var p=Seed(saturn:240,wins:60);var characters=p.GetOwnedCharacterIds().ToArray();
        for(int i=0;i<GuestCharacterSkins.All.Count;i++)
            Assert.AreEqual(GuestCharacterSkinPurchaseStatus.Purchased,Buy(p.ProfileId,GuestCharacterSkins.All[i].EntitlementId,"skin_request_"+i.ToString("D4")).Status);
        p=store.Reload();Assert.AreEqual(0,p.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(5,p.WalletEvents.Count(e=>e.Kind==GuestWalletEventKind.CharacterSkinPurchase));
        CollectionAssert.AreEqual(characters,p.GetOwnedCharacterIds());Assert.IsTrue(GuestCharacterSkins.All.All(s=>p.OwnsCharacterSkin(s.EntitlementId)));
    }
    [Test] public void MissingCharacterInsufficientBalanceAndChangedProfileNeverGrantSkin()
    {
        var p=Seed(39);string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.InsufficientFunds,Buy(p.ProfileId).Status);
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.ProfileMismatch,Buy(Guid.NewGuid().ToString("N")).Status);
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.InvalidRequest,Buy(p.ProfileId,"skin:unknown").Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));
        p.CharacterUnlocks.RemoveAll(c=>c.CharacterId=="arboreo");Persist(p);before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.CharacterRequired,Buy(p.ProfileId).Status);Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void AccountSwitchClearsOwnershipAndRejectsOldConfirmationWithoutSpending()
    {
        var original=Seed();Assert.AreEqual(GuestCharacterSkinPurchaseStatus.Purchased,Buy(original.ProfileId).Status);
        store=new LocalGuestProfileStore(Path.Combine(directory,"other-profile"));var other=store.OpenOrCreate(false);
        Assert.IsFalse(other.OwnsCharacterSkin(Brol));
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.ProfileMismatch,Buy(original.ProfileId).Status);
        Assert.IsFalse(store.Reload().OwnsCharacterSkin(Brol));Assert.AreEqual(other.Revision,store.Reload().Revision);
        store=new LocalGuestProfileStore(directory);Assert.IsTrue(store.Reload().OwnsCharacterSkin(Brol));
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.AlreadyApplied,Buy(original.ProfileId).Status);
    }
    [Test] public void PombuRequiresHistorical1800AndRemainsOwnedAfterTrophyLoss()
    {
        var p=Seed(wins:59);Assert.AreEqual(1770,p.HighestTrophies);
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.TrophyMilestoneRequired,Buy(p.ProfileId,Pombu).Status);
        // All totals are replayed from historical fixtures, never assigned directly.
        foreach(bool win in new[]{true,false})AppendFixtureMatch(p,win);
        Persist(p);Assert.AreEqual(1800,p.HighestTrophies);Assert.Less(p.Trophies,1800);
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.Purchased,Buy(p.ProfileId,Pombu).Status);
        p=store.Reload();AppendFixtureMatch(p,false);Persist(p);Assert.AreEqual(1800,p.HighestTrophies);
        store=new LocalGuestProfileStore(directory);Assert.IsTrue(store.Reload().OwnsCharacterSkin(Pombu));
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.AlreadyApplied,Buy(p.ProfileId,Pombu).Status);
    }
    [Test] public void Version16WithoutSkinFieldsUpgradesConservativelyAndKeepsOldWalletKinds()
    {
        var p=Seed();Assert.AreEqual(GuestMapPurchaseStatus.Purchased,store.PurchasePremiumMap("historical-map","lounge",PermanentCurrency.Saturncoins).Status);
        p=store.Reload();string id=p.ProfileId;long revision=p.Revision;
        var root=JObject.Parse(JsonUtility.ToJson(p));root["Version"]=16;
        foreach(var e in root["WalletEvents"].OfType<JObject>()){e.Remove("SkinId");e.Remove("SkinProfileId");}
        WritePayload(root.ToString());string original=File.ReadAllText(Primary);
        p=new LocalGuestProfileStore(directory).Reload();Assert.AreEqual(17,p.Version);Assert.AreEqual(id,p.ProfileId);
        Assert.AreEqual(revision,p.Revision);Assert.AreEqual(180,p.FreeBalance(PermanentCurrency.Saturncoins));Assert.IsTrue(p.OwnsPremiumMap("lounge"));
        Assert.IsFalse(p.OwnsCharacterSkin(Brol));Assert.AreEqual(original,File.ReadAllText(Primary));
        CollectionAssert.AreEqual(Enumerable.Range(0,8),Enum.GetValues(typeof(GuestWalletEventKind)).Cast<GuestWalletEventKind>().Select(k=>(int)k).ToArray());
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.Purchased,Buy(id).Status);Assert.AreEqual(17,store.Reload().Version);
        Assert.IsTrue(store.Reload().OwnsPremiumMap("lounge"));Assert.AreEqual(140,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
    }
    [Test] public void OlderVersionCannotSmuggleNewSkinReceiptOrReservedMetadata()
    {
        var p=Seed();Assert.AreEqual(GuestCharacterSkinPurchaseStatus.Purchased,Buy(p.ProfileId).Status);p=store.Reload();p.Version=16;
        Assert.Throws<InvalidDataException>(()=>p.UpgradeSchema());
        p=store.Reload();p.WalletEvents.RemoveAll(e=>e.Kind==GuestWalletEventKind.CharacterSkinPurchase);p.Version=16;
        p.WalletEvents[0].SkinId=Brol;Assert.Throws<InvalidDataException>(()=>p.UpgradeSchema());
        p.WalletEvents[0].SkinId=null;p.WalletEvents[0].Id=GuestCharacterSkins.Prefix+Request;
        Assert.Throws<InvalidDataException>(()=>p.UpgradeSchema());
    }
    [Test] public void InvalidPriceCurrencyProfileCharacterPayloadAndDuplicateReceiptsFailValidation()
    {
        var p=Seed();Buy(p.ProfileId);
        Action<Action<GuestWalletEvent>> rejects=mutate=>{var candidate=store.Reload();mutate(candidate.WalletEvents.Last());Assert.Throws<InvalidDataException>(()=>candidate.Validate());};
        rejects(e=>e.Amounts[0].Amount=-20);rejects(e=>e.Amounts[0].Currency=PermanentCurrency.Suncoins);
        rejects(e=>e.SkinProfileId=Guid.NewGuid().ToString("N"));rejects(e=>e.CharacterId="flo");
        rejects(e=>e.MapId="lounge");rejects(e=>e.AbilityId="invented");rejects(e=>e.SourceId="reward");
        p=store.Reload();var duplicate=JsonUtility.FromJson<GuestWalletEvent>(JsonUtility.ToJson(p.WalletEvents.Last()));
        duplicate.Id=GuestCharacterSkins.Prefix+"skin_request_0002";p.WalletEvents.Add(duplicate);Assert.Throws<InvalidDataException>(()=>p.Validate());
        p=store.Reload();p.WalletEvents[0].SkinId=Brol;Assert.Throws<InvalidDataException>(()=>p.Validate());
    }
    [Test] public void BlockedAtomicReplaceKeepsBalanceAndRetryCommitsOnce()
    {
        var p=Seed(40);string before=File.ReadAllText(Primary);
        using(new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))Assert.Throws<IOException>(()=>Buy(p.ProfileId));
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.IsFalse(store.Reload().OwnsCharacterSkin(Brol));
        Assert.AreEqual(40,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));Assert.IsEmpty(Directory.GetFiles(directory,"*.tmp"));
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.Purchased,Buy(p.ProfileId).Status);store=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.AlreadyApplied,Buy(p.ProfileId).Status);
        Assert.AreEqual(0,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(1,store.Reload().WalletEvents.Count(e=>e.Kind==GuestWalletEventKind.CharacterSkinPurchase));
    }
    [Test] public void RevisionOverflowNeverWritesAndCorruptPrimaryRequiresRecovery()
    {
        var p=Seed();p.Revision=long.MaxValue;Persist(p);string before=File.ReadAllText(Primary);
        Assert.Throws<OverflowException>(()=>Buy(p.ProfileId));Assert.AreEqual(before,File.ReadAllText(Primary));
        p.Revision=10;Persist(p);Buy(p.ProfileId);
        File.WriteAllText(Primary,"corrupt");
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.RecoveryRequired,Buy(p.ProfileId).Status);
        Assert.AreEqual("corrupt",File.ReadAllText(Primary));
    }
    [TestCase("skin:pombu-dragon")][TestCase("skin:wudo-nutcracker")]
    public void HigherPriceDoesNotRewriteOrChargeHistoricalFortyReceipt(string id)
    {
        var profile=Seed(saturn:60,wins:60);
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.Purchased,Buy(profile.ProfileId,id).Status);
        profile=store.Reload();var receipt=profile.WalletEvents.Last();
        Assert.AreEqual(-60,receipt.Amounts[0].Amount);
        receipt.SourceId=GuestCharacterSkins.LegacyApproval;receipt.Amounts[0].Amount=-40;
        Persist(profile); // Explicit historical fixture, not a production migration.
        store=new LocalGuestProfileStore(directory);profile=store.Reload();
        Assert.IsTrue(profile.OwnsCharacterSkin(id));Assert.AreEqual(20,profile.FreeBalance(PermanentCurrency.Saturncoins));
        string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestCharacterSkinPurchaseStatus.AlreadyApplied,Buy(profile.ProfileId,id).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));
        receipt=profile.WalletEvents.Last();receipt.SourceId=GuestCharacterSkins.Approval;
        Assert.Throws<InvalidDataException>(()=>profile.Validate(),"Current policy may not debit only 40 for the premium pair.");
    }

}
