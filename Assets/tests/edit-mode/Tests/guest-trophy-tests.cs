using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Progression;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using UnityEngine;

public sealed class GuestTrophyTests
{
    string directory;
    LocalGuestProfileStore store;
    string Primary=>Path.Combine(directory,"guest-profile.json");
    string Backup=>Path.Combine(directory,"guest-profile.backup.json");
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"MonsterPouchGuestTrophyTests",Guid.NewGuid().ToString("N"));
        store=new LocalGuestProfileStore(directory);
    }
    [TearDown] public void Cleanup()
    {
        string root=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchGuestTrophyTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(root,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    [TestCase(false)] [TestCase(true)]
    public void NewAndLegacyAccountsStartAtZeroWithoutConvertingCurrencyOrProgress(bool legacy)
    {
        var profile=store.OpenOrCreate(legacy);string before=File.ReadAllText(Primary);
        Assert.AreEqual(0,profile.Trophies);Assert.AreEqual(0,profile.HighestTrophies);
        Assert.IsEmpty(profile.TrophyLadder.Matches);Assert.AreEqual(profile.ProfileId,profile.TrophyLadder.PlayerId);
        Assert.AreEqual(profile.ProfileId,new LocalGuestProfileStore(directory).Reload().ProfileId);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(legacy,profile.HasLegacyAccess);
    }
    [Test] public void FixtureHistoryPersistsCurrentThresholdHighestAndStageLossWithoutAuthorizingPeers()
    {
        store.OpenOrCreate(false);
        for(int i=0;i<10;i++)SeedFixtureHistory(Request());
        var current=new LocalGuestProfileStore(directory).Reload();Assert.AreEqual(300,current.Trophies);
        Assert.AreEqual("aquarion",GuestTrophyLadder.CreateEngine().PreviewStage(current.TrophyLadder).BoardId);
        var loss=SeedFixtureHistory(Request(false));Assert.AreEqual(-5,loss.AppliedDelta);
        current=store.Reload();Assert.AreEqual(295,current.Trophies);Assert.AreEqual(300,current.HighestTrophies);
        Assert.AreEqual("naturalis",GuestTrophyLadder.CreateEngine().PreviewStage(current.TrophyLadder).BoardId);
        Assert.AreEqual(0,SeedFixtureHistory(Request(false)).AppliedDelta);
        current=store.Reload();Assert.AreEqual(295,current.Trophies);Assert.AreEqual(300,current.HighestTrophies);
        string before=File.ReadAllText(Primary),backup=File.ReadAllText(Backup);
        var peer=store.RecordTrophyResult(Request());Assert.AreEqual(GuestTrophyResultStatus.Ineligible,peer.Status);
        Assert.AreEqual(0,peer.AppliedDelta);Assert.IsNull(peer.RecordedMatch);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(backup,File.ReadAllText(Backup));
    }
    [Test] public void ReplayedOldResultReturnsItsOriginalDeltaWithoutWritingOrRevertingLaterMatches()
    {
        store.OpenOrCreate(true);var request=Request();var first=SeedFixtureHistory(request);
        SeedFixtureHistory(Request());string before=File.ReadAllText(Primary),backup=File.ReadAllText(Backup);
        var retry=new LocalGuestProfileStore(directory).RecordTrophyResult(request);
        Assert.AreEqual(GuestTrophyResultStatus.AlreadyApplied,retry.Status);Assert.AreEqual(60,retry.Profile.Trophies);
        Assert.AreEqual(30,retry.AppliedDelta);Assert.AreEqual(JsonUtility.ToJson(first),JsonUtility.ToJson(retry.RecordedMatch));
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(backup,File.ReadAllText(Backup));
    }
    [TestCase("score")] [TestCase("outcome")] [TestCase("digest")] [TestCase("opponent")]
    public void SameMatchCannotBeReinterpreted(string change)
    {
        store.OpenOrCreate(false);var request=Request();SeedFixtureHistory(request);string before=File.ReadAllText(Primary);
        if(change=="score")request.OpponentWins=2;
        if(change=="outcome"){request.PlayerWins=1;request.OpponentWins=3;}
        if(change=="digest")request.VerifiedDigest=new string('B',64);
        if(change=="opponent")request.OpponentId="another-peer";
        Assert.AreEqual(GuestTrophyResultStatus.Conflict,store.RecordTrophyResult(request).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(30,store.Reload().Trophies);
    }
    [TestCase("bot",3,0)] [TestCase("tutorial",3,0)] [TestCase("online",1,0)]
    [TestCase("online",3,3)] [TestCase("online",3,-1)] [TestCase("online",4,0)]
    [TestCase("online",3,0)] [TestCase("online",0,3)]
    public void LegacyOnlineEntryRejectsNewPeerClaimsBotsTutorialAndInvalidScores(string mode,int player,int opponent)
    {
        store.OpenOrCreate(false);string before=File.ReadAllText(Primary);var request=Request();
        request.SourceModeId=mode;request.PlayerWins=player;request.OpponentWins=opponent;
        var result=store.RecordTrophyResult(request);Assert.AreEqual(GuestTrophyResultStatus.Ineligible,result.Status);
        Assert.AreEqual(0,result.AppliedDelta);Assert.IsNull(result.RecordedMatch);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(0,new LocalGuestProfileStore(directory).Reload().Trophies);
    }
    [TestCase("match")] [TestCase("digest")] [TestCase("self")]
    public void MissingVerificationOrIdentityCannotAward(string kind)
    {
        var profile=store.OpenOrCreate(false);string before=File.ReadAllText(Primary);var request=Request();
        if(kind=="match")request.MatchId="";if(kind=="digest")request.VerifiedDigest="unverified";
        if(kind=="self")request.OpponentId=profile.ProfileId;
        Assert.AreEqual(GuestTrophyResultStatus.InvalidRequest,store.RecordTrophyResult(request).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)] [TestCase(5)]
    [TestCase(6)] [TestCase(7)] [TestCase(8)] [TestCase(9)]
    public void HistoricalProfilesMigrateAtZeroWithoutRewritingOrGrantingAnything(int version)
    {
        var original=store.OpenOrCreate(true);var payload=JObject.Parse(JsonUtility.ToJson(original));
        payload["Version"]=version;payload.Remove("TrophyLadder");WritePayload(payload);string before=File.ReadAllText(Primary);
        var restored=new LocalGuestProfileStore(directory).Reload();Assert.AreEqual(LocalGuestProfile.CurrentVersion,restored.Version);
        Assert.AreEqual(original.ProfileId,restored.ProfileId);Assert.AreEqual(original.Revision,restored.Revision);
        Assert.AreEqual(0,restored.Trophies);Assert.AreEqual(original.CollectionMode,restored.CollectionMode);
        Assert.AreEqual(JsonUtility.ToJson(original.Starter),JsonUtility.ToJson(restored.Starter));
        Assert.AreEqual(before,File.ReadAllText(Primary));
        Assert.AreEqual(GuestTrophyResultStatus.Ineligible,store.RecordTrophyResult(Request()).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));
        SeedFixtureHistory(Request());
        Assert.AreEqual(before,File.ReadAllText(Backup));Assert.AreEqual(30,new LocalGuestProfileStore(directory).Reload().Trophies);
    }
    [Test] public void VersionNineMigrationPreservesEarnedCurrencyAndCollectionState()
    {
        store.OpenOrCreate(false);
        store.CreditFreeCurrency("existing-credit","test-only",PermanentCurrency.Earthcoins,50);
        var original=store.Reload();var payload=JObject.Parse(JsonUtility.ToJson(original));
        payload["Version"]=9;payload.Remove("TrophyLadder");WritePayload(payload);string before=File.ReadAllText(Primary);
        var restored=store.Reload();Assert.AreEqual(0,restored.Trophies);
        Assert.AreEqual(original.FreeBalance(PermanentCurrency.Earthcoins),restored.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(original.FreeBalance(PermanentCurrency.Saturncoins),restored.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(before,File.ReadAllText(Primary));
        Assert.AreEqual(GuestTrophyResultStatus.Ineligible,store.RecordTrophyResult(Request()).Status);
        SeedFixtureHistory(Request());var persisted=new LocalGuestProfileStore(directory).Reload();
        Assert.AreEqual(30,persisted.Trophies);Assert.AreEqual(before,File.ReadAllText(Backup));
        CollectionAssert.AreEqual(original.WalletEvents.Select(e=>JsonUtility.ToJson(e)).ToArray(),persisted.WalletEvents.Select(e=>JsonUtility.ToJson(e)).ToArray());
        Assert.AreEqual(original.CollectionMode,persisted.CollectionMode);
        Assert.AreEqual(JsonUtility.ToJson(original.Starter),JsonUtility.ToJson(persisted.Starter));
        Assert.AreEqual(original.FreeBalance(PermanentCurrency.Earthcoins),persisted.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(original.FreeBalance(PermanentCurrency.Saturncoins),persisted.FreeBalance(PermanentCurrency.Saturncoins));
    }
    [Test] public void OldSchemaCannotSmuggleANewTrophyStateEvenWhenItIsEmpty()
    {
        var profile=store.OpenOrCreate(true);var payload=JObject.Parse(JsonUtility.ToJson(profile));payload["Version"]=9;
        WritePayload(payload);string before=File.ReadAllText(Primary);
        Assert.Throws<InvalidDataException>(()=>store.Reload());Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [TestCase("TrophyLadder")] [TestCase("Matches")] [TestCase("CurrentTrophies")]
    [TestCase("HighestTrophies")] [TestCase("Revision")] [TestCase("PolicySignature")]
    public void CurrentSchemaRequiresEveryTrophyFieldInsteadOfAssumingZero(string field)
    {
        store.OpenOrCreate(true);var payload=JObject.Parse(JsonUtility.ToJson(store.Reload()));
        if(field=="TrophyLadder")payload.Remove(field);else ((JObject)payload["TrophyLadder"]).Remove(field);
        WritePayload(payload);Assert.Throws<InvalidDataException>(()=>store.Reload());
    }
    [TestCase("PlayerTrophiesBefore")] [TestCase("Outcome")] [TestCase("AppliedDelta")]
    public void MissingReceiptValuesCannotDeserializeAsValidZeroes(string field)
    {
        store.OpenOrCreate(true);SeedFixtureHistory(Request());
        var payload=JObject.Parse(JsonUtility.ToJson(store.Reload()));var match=(JObject)payload["TrophyLadder"]["Matches"][0];
        if(field=="AppliedDelta")match.Remove(field);else ((JObject)match["Receipt"]).Remove(field);
        WritePayload(payload);string before=File.ReadAllText(Primary),backup=File.ReadAllText(Backup);
        var rejected=store.RecordTrophyResult(Request());Assert.AreEqual(GuestTrophyResultStatus.RecoveryRequired,rejected.Status);
        Assert.IsTrue(store.NeedsRecovery);Assert.AreEqual(0,rejected.Profile.Trophies);
        Assert.AreEqual(0,rejected.AppliedDelta);Assert.IsNull(rejected.RecordedMatch);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(backup,File.ReadAllText(Backup));
    }
    [Test] public void RecoveryNeverAwardsAgainstAnOlderBalance()
    {
        store.OpenOrCreate(true);var request=Request();SeedFixtureHistory(request);string backup=File.ReadAllText(Backup);
        File.WriteAllText(Primary,"damaged");var rejected=store.RecordTrophyResult(request);
        Assert.AreEqual(GuestTrophyResultStatus.RecoveryRequired,rejected.Status);Assert.IsTrue(store.NeedsRecovery);
        Assert.AreEqual(0,rejected.Profile.Trophies);Assert.AreEqual(0,rejected.AppliedDelta);Assert.IsNull(rejected.RecordedMatch);
        Assert.AreEqual("damaged",File.ReadAllText(Primary));Assert.AreEqual(backup,File.ReadAllText(Backup));
    }
    [TestCase("CurrentTrophies","18446744073709551616")]
    [TestCase("HighestTrophies","9223372036854775808")]
    [TestCase("Revision","-9223372036854775809")]
    [TestCase("Version","4294967297")]
    public void OversizedStateIntegersAreRejectedBeforeUnityDeserialization(string field,string value)
    {
        store.OpenOrCreate(true);var payload=JObject.Parse(JsonUtility.ToJson(store.Reload()));
        payload["TrophyLadder"][field]=JToken.Parse(value);WritePayload(payload);string before=File.ReadAllText(Primary);
        Assert.Throws<InvalidDataException>(()=>store.Reload());Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [TestCase("Outcome","4294967297")]
    [TestCase("DifferenceBandIndex","4294967296")]
    public void OversizedReceiptIntegersRequireRecoveryWithoutAwarding(string field,string value)
    {
        store.OpenOrCreate(true);SeedFixtureHistory(Request());
        var payload=JObject.Parse(JsonUtility.ToJson(store.Reload()));var match=(JObject)payload["TrophyLadder"]["Matches"][0];
        if(field=="DifferenceBandIndex")match[field]=JToken.Parse(value);else match["Receipt"][field]=JToken.Parse(value);
        WritePayload(payload);string before=File.ReadAllText(Primary),backup=File.ReadAllText(Backup);
        var rejected=store.RecordTrophyResult(Request());Assert.AreEqual(GuestTrophyResultStatus.RecoveryRequired,rejected.Status);
        Assert.IsTrue(store.NeedsRecovery);Assert.AreEqual(0,rejected.Profile.Trophies);
        Assert.AreEqual(0,rejected.AppliedDelta);Assert.IsNull(rejected.RecordedMatch);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(backup,File.ReadAllText(Backup));
    }
    [Test,Platform("Win")] public void FailedAtomicFixtureSaveLeavesHistoryUntouchedAndRetryPersistsOnce()
    {
        store.OpenOrCreate(true);var request=Request();string before=File.ReadAllText(Primary);
        var candidate=store.Reload();AppendFixtureMatch(candidate,request);
        using(new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
            Assert.Throws<IOException>(()=>SaveFixture(candidate));
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(0,store.Reload().Trophies);
        SaveFixture(candidate);var persisted=new LocalGuestProfileStore(directory).Reload();
        Assert.AreEqual(30,persisted.Trophies);Assert.AreEqual(1,persisted.TrophyLadder.Matches.Length);
        Assert.AreEqual(before,File.ReadAllText(Backup));
        string committed=File.ReadAllText(Primary),backup=File.ReadAllText(Backup);
        Assert.AreEqual(GuestTrophyResultStatus.AlreadyApplied,store.RecordTrophyResult(request).Status);
        Assert.AreEqual(committed,File.ReadAllText(Primary));Assert.AreEqual(backup,File.ReadAllText(Backup));
    }
    [Test] public void ActiveConfigurationIsDetachedFromEditorTrialAndCatalogueRolesMatchApprovedBoards()
    {
        var policy=GuestTrophyLadder.CreatePolicy();Assert.AreEqual(GuestTrophyLadder.PolicyId,policy.PolicyId);
        Assert.AreNotEqual(TrophyLadderTrialConfiguration.CreatePolicy().PolicyId,policy.PolicyId);
        policy.Stages[1].MinimumTrophies=999;Assert.AreEqual(300,GuestTrophyLadder.CreatePolicy().Stages[1].MinimumTrophies);
        var catalogue=GuestTrophyLadder.CreateCatalogue();
        Assert.AreEqual(TrophyBoardRole.PaidCosmetic,catalogue.Boards.Single(b=>b.BoardId=="lounge").Role);
        Assert.AreEqual(TrophyBoardRole.OwnedCosmetic,catalogue.Boards.Single(b=>b.BoardId=="classic").Role);
    }
    // Test-only historical fixture construction. A local receipt is never server authority:
    // production RecordTrophyResult must still reject every unseen peer result.
    TrophyRecordedMatch SeedFixtureHistory(GuestTrophyResultRequest request)
    {
        var profile=store.Reload();var recorded=AppendFixtureMatch(profile,request);SaveFixture(profile);
        var persisted=new LocalGuestProfileStore(directory).Reload();
        Assert.AreEqual(JsonUtility.ToJson(profile.TrophyLadder),JsonUtility.ToJson(persisted.TrophyLadder));
        return recorded;
    }
    static TrophyRecordedMatch AppendFixtureMatch(LocalGuestProfile profile,GuestTrophyResultRequest request)
    {
        var state=profile.TrophyLadder;
        var receipt=new TrophyMatchReceipt {
            PlayerId=profile.ProfileId,OpponentPlayerId=request.OpponentId,MatchId=request.MatchId,
            SourceModeId=request.SourceModeId,PlayerTrophiesBefore=state.CurrentTrophies,OpponentTrophiesBefore=0,
            EligibilityEvidenceId="local-online:"+request.MatchId+":"+request.PlayerWins+":"+request.OpponentWins+":"+request.VerifiedDigest,
            Outcome=request.PlayerWins==3?TrophyMatchOutcome.Victory:TrophyMatchOutcome.Defeat,
            Eligibility=TrophyMatchEligibility.ApprovedCompetitive
        };
        var result=GuestTrophyLadder.CreateEngine().Record(state,receipt,state.Revision);
        Assert.AreEqual(TrophyLadderStatus.Applied,result.Status,result.Reason);
        profile.TrophyLadder=result.State;profile.Revision=checked(profile.Revision+1);
        return result.RecordedMatch;
    }
    void SaveFixture(LocalGuestProfile profile)
    {
        var save=typeof(LocalGuestProfileStore).GetMethod("Save",BindingFlags.NonPublic|BindingFlags.Instance);
        Assert.IsNotNull(save);
        try { save.Invoke(store,new object[]{profile}); }
        catch(TargetInvocationException error) when(error.InnerException!=null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();throw;
        }
    }
    static GuestTrophyResultRequest Request(bool win=true)=>new GuestTrophyResultRequest {
        MatchId=Guid.NewGuid().ToString("N"),OpponentId="online-peer:test:red",SourceModeId="online",
        PlayerWins=win?3:0,OpponentWins=win?0:3,VerifiedDigest=new string('A',64)
    };
    void WritePayload(JObject payload)
    {
        string json=payload.ToString(Newtonsoft.Json.Formatting.None),checksum;
        using(var hash=SHA256.Create())checksum=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(json))).Replace("-","");
        File.WriteAllText(Primary,new JObject { ["Version"]=1,["Payload"]=json,["Sha256"]=checksum }.ToString());
    }
}
