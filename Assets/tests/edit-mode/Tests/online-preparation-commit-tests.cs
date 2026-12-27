using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;

public sealed class OnlinePreparationCommitTests
{
    [Serializable] sealed class WireJournal {public PreparationCommand[] commands;public string nonce;}
    const string MatchId="00000000000000000000000000000001", Compatibility="protocol:balance";
    const string HostNonce="AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    const string GuestNonce="BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB";
    static PreparationCommand[] Journal()=>new[]{new PreparationCommand{kind="place",unit="bugaloo",x=2,y=7,slot=1,index=2,sourceBench=true}};
    static OnlinePreparationCommit Barrier(bool host,PreparationCommand[] commands=null,string nonce=null)=>
        new OnlinePreparationCommit(MatchId,Compatibility,17,1,4,2,3,host,commands??Journal(),0,nonce??(host?HostNonce:GuestNonce));

    [Test] public void BothSidesCommitBeforeEitherCanRevealAndBothVerifyBeforeStart()
    {
        var host=Barrier(true);var guest=Barrier(false);
        Assert.Throws<InvalidOperationException>(()=>host.Reveal(1,out _));
        Assert.Throws<InvalidOperationException>(()=>guest.Reveal(1,out _));
        host.AcceptCommit(guest.Digest,1);guest.AcceptCommit(host.Digest,1);
        var own=host.Reveal(2,out string ownNonce);var peer=guest.Reveal(2,out string peerNonce);
        Assert.IsFalse(host.CanStart);Assert.IsFalse(guest.CanStart);
        host.VerifyPeer(peerNonce,peer,3);guest.VerifyPeer(ownNonce,own,3);
        Assert.IsTrue(host.CanStart);Assert.IsTrue(guest.CanStart);
    }
    [Test] public void JournalChangedAfterSeeingOpponentIsRejectedWithoutOpeningCombat()
    {
        var host=Barrier(true);var guest=Barrier(false);
        host.AcceptCommit(guest.Digest,1);guest.AcceptCommit(host.Digest,1);
        host.Reveal(2,out _);var changed=guest.Reveal(2,out string nonce);changed[0].x++;
        Assert.Throws<InvalidOperationException>(()=>host.VerifyPeer(nonce,changed,3));
        Assert.IsFalse(host.PeerVerified);Assert.IsFalse(host.CanStart);
    }
    [Test] public void SnapshotCannotBeChangedByMutatingOriginalCommandObjects()
    {
        var original=Journal();var host=Barrier(true,original);var guest=Barrier(false);
        original[0].x=5;original[0].kind="sell";
        host.AcceptCommit(guest.Digest,1);guest.AcceptCommit(host.Digest,1);
        var reveal=host.Reveal(2,out string nonce);guest.Reveal(2,out _);
        Assert.AreEqual(2,reveal[0].x);Assert.AreEqual("place",reveal[0].kind);
        guest.VerifyPeer(nonce,reveal,3);Assert.IsTrue(guest.CanStart);
    }
    [TestCase("match")] [TestCase("compatibility")] [TestCase("seed")] [TestCase("round")]
    [TestCase("lock")] [TestCase("hostRevision")] [TestCase("guestRevision")] [TestCase("side")]
    public void CommitCannotBeReplayedAcrossContextOrSenderSide(string field)
    {
        var host=Barrier(true);var guest=Barrier(false);
        var wrong=new OnlinePreparationCommit(field=="match"?"00000000000000000000000000000002":MatchId,
            field=="compatibility"?"other:balance":Compatibility,field=="seed"?18:17,field=="round"?2:1,
            field=="lock"?5:4,field=="hostRevision"?3:2,field=="guestRevision"?4:3,field=="side",Journal(),0,GuestNonce);
        host.AcceptCommit(wrong.Digest,1);guest.AcceptCommit(host.Digest,1);
        host.Reveal(2,out _);var reveal=guest.Reveal(2,out string nonce);
        Assert.Throws<InvalidOperationException>(()=>host.VerifyPeer(nonce,reveal,3));Assert.IsFalse(host.CanStart);
    }
    [Test] public void CommitIsImmutableAndDuplicatesCannotExtendDeadline()
    {
        var host=Barrier(true);var guest=Barrier(false);
        host.AcceptCommit(guest.Digest,1);host.AcceptCommit(guest.Digest,19);
        Assert.Throws<InvalidOperationException>(()=>host.AcceptCommit(new string('C',64),19));
        Assert.Throws<InvalidOperationException>(()=>host.Reveal(20,out _));
    }
    [Test] public void RepeatedRevealAndRepeatedPeerVerificationAreRejected()
    {
        var host=Barrier(true);var guest=Barrier(false);
        host.AcceptCommit(guest.Digest,1);guest.AcceptCommit(host.Digest,1);
        host.Reveal(2,out _);var reveal=guest.Reveal(2,out string nonce);
        Assert.Throws<InvalidOperationException>(()=>host.Reveal(2,out _));
        host.VerifyPeer(nonce,reveal,3);
        Assert.Throws<InvalidOperationException>(()=>host.VerifyPeer(nonce,reveal,3));
    }
    [Test] public void NonceAndEveryCommandFieldAreBoundToTheCommitment()
    {
        var changes=new Action<PreparationCommand>[] {c=>c.kind="store",c=>c.unit="popow",c=>c.slot++,c=>c.index++,c=>c.x++,c=>c.y++,c=>c.bench=!c.bench,c=>c.sourceBench=!c.sourceBench};
        foreach(var change in changes)
        {
            var host=Barrier(true);var guest=Barrier(false);host.AcceptCommit(guest.Digest,1);guest.AcceptCommit(host.Digest,1);
            host.Reveal(2,out _);var altered=guest.Reveal(2,out string nonce);change(altered[0]);
            Assert.Throws<InvalidOperationException>(()=>host.VerifyPeer(nonce,altered,3));
        }
        var a=Barrier(true);var b=Barrier(false);a.AcceptCommit(b.Digest,1);b.AcceptCommit(a.Digest,1);a.Reveal(2,out _);
        var commands=b.Reveal(2,out _);Assert.Throws<InvalidOperationException>(()=>a.VerifyPeer(HostNonce,commands,3));
    }
    [Test] public void RandomNonceHidesEvenAnEmptyPreparationAndHasNoDeterministicFallback()
    {
        var a=new OnlinePreparationCommit(MatchId,Compatibility,17,1,4,2,3,true,new PreparationCommand[0],0);
        var b=new OnlinePreparationCommit(MatchId,Compatibility,17,1,4,2,3,true,new PreparationCommand[0],0);
        Assert.AreNotEqual(a.Digest,b.Digest);a.AcceptCommit(b.Digest,1);b.AcceptCommit(a.Digest,1);
        a.Reveal(2,out string first);b.Reveal(2,out string second);
        Assert.AreEqual(64,first.Length);Assert.AreNotEqual(first,second);
    }
    [Test] public void InvalidAndOversizedJournalsAreRejectedBeforeCommit()
    {
        Assert.Throws<InvalidOperationException>(()=>Barrier(true,new[]{(PreparationCommand)null}));
        Assert.Throws<InvalidOperationException>(()=>Barrier(true,new PreparationCommand[MatchController.MaxPreparationCommands+1]));
        Assert.Throws<InvalidOperationException>(()=>Barrier(true,new[]{new PreparationCommand{kind="place",unit=new string('x',65)}}));
    }
    [Test] public void WireEnvelopeUsesFrozenRevisionsAndBothConnectionSides()
    {
        var host=Barrier(true);var guest=Barrier(false);
        Assert.IsTrue(host.AcceptsEnvelope(MatchId,1,4,3,2));Assert.IsTrue(guest.AcceptsEnvelope(MatchId,1,4,2,3));
        Assert.IsFalse(host.AcceptsEnvelope(MatchId,1,4,2,3));Assert.IsFalse(host.AcceptsEnvelope(MatchId,1,5,3,2));
        Assert.IsFalse(host.AcceptsEnvelope(MatchId,2,4,3,2));Assert.IsFalse(host.AcceptsEnvelope(new string('F',32),1,4,3,2));
        Assert.IsFalse(guest.AcceptsEnvelope(MatchId,1,4,2,4));
    }
    [TestCase(null,false)] [TestCase("",false)] [TestCase("legacy-reveal",false)]
    [TestCase(OnlinePreparationCommit.Version,true)]
    public void HandshakeRejectsPeersWithoutExplicitCommitCapability(string capability,bool expected)
    {Assert.AreEqual(expected,OnlineRoom.AcceptsPreparationProtocol(capability));}
    [TestCase("ready")] [TestCase("lock")] [TestCase("unlock")] [TestCase("locked")]
    [TestCase("commit")] [TestCase("reveal")] [TestCase("start")] [TestCase("result")] [TestCase("next")]
    public void RetiredRoundAndRoomMessagesAreInertBeforeApplyingProtocolState(string kind)
    {
        Assert.IsTrue(OnlineRoom.StaleRoundEnvelope(kind,MatchId,2,MatchId,1));
        Assert.IsTrue(OnlineRoom.StaleRoundEnvelope(kind,MatchId,2,new string('F',32),2));
        Assert.IsFalse(OnlineRoom.StaleRoundEnvelope(kind,MatchId,2,MatchId,2));
    }
    [Test] public void NewMatchResetsLockCounterButRoundTransitionPreservesIt()
    {
        var go=new UnityEngine.GameObject("commit-lock-lifecycle");
        try
        {
            var room=go.AddComponent<OnlineRoom>();room.enabled=false;
            const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var field=typeof(OnlineRoom).GetField("lockId",hidden);Assert.IsNotNull(field);
            field.SetValue(room,7);typeof(OnlineRoom).GetMethod("Started",hidden).Invoke(room,null);
            Assert.AreEqual(0,field.GetValue(room),"A former host becoming guest must accept the new host's first lock.");
            field.SetValue(room,3);typeof(OnlineRoom).GetMethod("ResetRound",hidden).Invoke(room,null);
            Assert.AreEqual(3,field.GetValue(room),"Later rounds keep a monotonically increasing lock counter.");
        }
        finally{UnityEngine.Object.DestroyImmediate(go);}
    }
    [Test] public void RealUnityJsonRoundTripKeepsCommandsWithoutUnitBoundToTheSameCommit()
    {
        var host=Barrier(true,new[]{new PreparationCommand{kind="reroll"}});var guest=Barrier(false,new PreparationCommand[0]);
        host.AcceptCommit(guest.Digest,1);guest.AcceptCommit(host.Digest,1);
        var commands=host.Reveal(2,out string nonce);guest.Reveal(2,out _);
        var json=UnityEngine.JsonUtility.ToJson(new WireJournal{commands=commands,nonce=nonce});
        var received=UnityEngine.JsonUtility.FromJson<WireJournal>(json);
        guest.VerifyPeer(received.nonce,received.commands,3);Assert.IsTrue(guest.CanStart);
        var normalized=Barrier(true,new[]{new PreparationCommand{kind="reroll",unit=""}});
        Assert.AreEqual(host.Digest,normalized.Digest,"Unused null/empty unit is one canonical wire value.");
    }
    [Test] public void CanonicalHashMustCoverTheWholePreparationCommandWireSchema()
    {
        var fields=typeof(PreparationCommand).GetFields(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance).Select(field=>field.Name).ToArray();
        CollectionAssert.AreEquivalent(new[]{"kind","unit","slot","index","x","y","bench","sourceBench"},fields,
            "A wire field addition requires explicit canonical hashing and capability review.");
    }
    [Test] public void UnrestrictedAndUnknownCatalogueClaimsAreRejectedWithoutInventingOwnershipProof()
    {
        var config=UnityEngine.ScriptableObject.CreateInstance<MatchConfig>();
        try
        {
            config.Units=DocumentedRoster.CreateAll();
            Assert.IsFalse(OnlineRoom.AcceptsOnlineAbilityAccess(config,AbilityAccessSnapshot.Unrestricted.ToData()));
            Assert.IsFalse(OnlineRoom.AcceptsOnlineAbilityAccess(config,null));
            Assert.IsTrue(OnlineRoom.AcceptsOnlineAbilityAccess(config,AbilityAccessSnapshot.Create(config,new AbilityAccessEntry[0]).ToData()));
            Assert.IsFalse(OnlineRoom.AcceptsOnlineAbilityAccess(config,new AbilityAccessData{entries=new[]{new AbilityAccessEntry{characterId="not-in-catalogue",abilityIds=new string[0]}}}));
        }
        finally{UnityEngine.Object.DestroyImmediate(config);}
    }
}
