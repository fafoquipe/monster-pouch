using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.ServerParity;
using NUnit.Framework;
using UnityEngine;

// NEW fixture. Compiling this file is not native execution. Chief imports and runs it.
public sealed class Bo5BootstrapNativeTests
{
    MatchConfig config;
    readonly List<MatchController> matches=new List<MatchController>();
    [SetUp] public void Setup(){var asset=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");Assert.NotNull(asset);config=asset.CreateRuntimeConfig();}
    [TearDown] public void Cleanup(){foreach(var m in matches){m.Menu();UnityEngine.Object.DestroyImmediate(m.gameObject);}matches.Clear();UnityEngine.Object.DestroyImmediate(config);}
    MatchController Native(string blue,string red,string[] pieces,int seed)
    {
        var go=new GameObject("bo5-native");var board=go.AddComponent<BoardManager>();var mapper=go.AddComponent<BoardWorldMapper>();mapper.Configure(board,go.transform,new Vector2(1,-1),Vector2.zero);
        var match=go.AddComponent<MatchController>();match.Configure(config,board,mapper);matches.Add(match);
        Assert.IsTrue(match.StartOnlineMatch(BoardSide.Blue,blue,pieces.Reverse().ToArray(),red,pieces,seed,localAccess:AbilityAccessSnapshot.Unrestricted,rivalAccess:AbilityAccessSnapshot.Unrestricted));return match;
    }
    Bo5MatchReplay Replay(string blue,string red,string[] pieces,int seed)=>new Bo5MatchReplay(config,seed,
        new Bo5Loadout{Monster=blue,Whelps=pieces.Reverse().ToArray(),Access=AbilityAccessSnapshot.Unrestricted},
        new Bo5Loadout{Monster=red,Whelps=pieces,Access=AbilityAccessSnapshot.Unrestricted},"native-fixture",EronyaMechanics.Version,EronyaAbilityParameters.Signature,CanonicalGraph.Digest(ConfigData.Export(config)),"fixture-protocol","fixture-epoch");
    static string PouchGraph(PouchState p)=>Bo5NativeState.PouchGraph(p);
    static string ActorState(IEnumerable<BattleUnit> units)=>string.Join("|",units.OrderBy(a=>a.UnitId,StringComparer.Ordinal).Select(a=>a.UnitId+":"+a.CombatTeamSlot+":"+a.PreciseHealth.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+a.CurrentCell?.X+","+a.CurrentCell?.Y+":"+a.IsCombatSummon));
    Bo5CommandAt[] Plan(PouchState p,BoardManager board,int round,bool economy)
    {
        var commands=new List<Bo5CommandAt>();
        void Apply(PreparationCommand c){if(PreparationCommandRules.Apply(p,c,board,config))commands.Add(new Bo5CommandAt{Command=c});}
        if(economy)
        {
            if(round==1){Apply(new PreparationCommand{kind="buy-place",slot=0,x=0,y=p.Side==BoardSide.Blue?9:0});Apply(new PreparationCommand{kind="trick",unit="blotan",index=2,slot=1});Apply(new PreparationCommand{kind="trick",unit="blotan",index=0,slot=2});}
        }
        else
        {
            Apply(new PreparationCommand{kind="upgrade",index=p.Monster.Definition.Id=="tauris"?1:p.Monster.Definition.Id=="sepora"?2:round%3});
            for(int slot=0;slot<p.Offers.Count;slot++)Apply(new PreparationCommand{kind="buy-place",slot=slot,x=slot,y=p.Side==BoardSide.Blue?7:2});
            var brol=p.FindOwned("arboreo",false);
            if(round>1&&brol?.Location==UnitLocation.Field)Apply(new PreparationCommand{kind="place",unit="arboreo",x=5,y=p.Side==BoardSide.Blue?(round%2==0?8:9):(round%2==0?1:0)});
        }
        return commands.ToArray();
    }
    [TestCase("bugaloo","sepora",417,false)]
    [TestCase("tauris","sepora",417,false)]
    [TestCase("bugaloo","bugaloo",417,true)]
    [TestCase("cael","serya",433,false)]
    public void RealBootstrapAndFullMatchEqualHeadlessWithFixedClock(string blue,string red,int seed,bool economy)
    {
        var pieces=blue=="cael"?new[]{"miko","bugui"}:economy?new[]{"blotan"}:new[]{"arboreo","blotan","jazar","legionario","tsu"};var native=Native(blue,red,pieces,seed);
        using(var replay=Replay(blue,red,pieces,seed))
        {
            SaveInitialEvidence(blue+"-"+red+"-"+economy,native.Player,replay.Blue);
            Assert.AreEqual(PouchGraph(native.Player),PouchGraph(replay.Blue),"Initial blue seed/order/offers");Assert.AreEqual(PouchGraph(native.Bot),PouchGraph(replay.Red),"Initial red XOR seed/offers");
            var golden=new Bo5NativeGolden{Epoch="fixture-epoch",Seed=seed,Mechanics=EronyaMechanics.Version,AbilitySignature=EronyaAbilityParameters.Signature,ClockPolicy=Bo5MatchReplay.ClockVersion,CatalogueHash=CanonicalGraph.Digest(ConfigData.Export(config)),BlueHero=blue,RedHero=red,BlueWhelps=pieces.Reverse().ToArray(),RedWhelps=pieces,Config=ConfigData.Export(config),Statuses=Resources.LoadAll<MonsterPouch.Gameplay.Status.StatusEffectDefinition>("MonsterPouch/StatusEffects").OrderBy(x=>x.Id,StringComparer.Ordinal).Select(StatusData.Export).ToArray(),InitialBlueGraph=PouchGraph(native.Player),InitialRedGraph=PouchGraph(native.Bot)};
            golden.Presentation=Bo5NativeState.PresentationSamples(config.RoundUI);
            var goldenRounds=new List<Bo5NativeRound>();
            int previousDelay=0;
            for(int round=1;round<=100;round++)
            {
                // Use the same public shared preparation validator; the MatchController still
                // performs its actual EndPreparation/SyncActors/bootstrap/callbacks/EndRound.
                var bc=Plan(native.Player,native.Board,round,economy);var rc=Plan(native.Bot,native.Board,round,economy);
                native.Ready();native.SetOpponentReady();Assert.IsTrue(native.RevealOpponent(Array.Empty<PreparationCommand>(),round));Assert.IsTrue(native.StartOnlineCombat(round));
                int steps=0;while(native.Phase==MatchPhase.Combat&&steps++<10000)native.Advance(.01f);Assert.Less(steps,10000);
                var input=new Bo5RoundInput{InputId="round-"+round,Round=round,PreviousResultTicks=previousDelay,Blue=bc,Red=rc};var receipt=replay.RunRound(input);
                Assert.AreEqual(native.PlayerWins,receipt.BlueWins);Assert.AreEqual(native.BotWins,receipt.RedWins);Assert.AreEqual(native.LastRoundWinner?.ToString()??"draw",receipt.RoundWinner);
                Assert.AreEqual(PouchGraph(native.Player),PouchGraph(replay.Blue),"blue full pouch graph round "+round);Assert.AreEqual(PouchGraph(native.Bot),PouchGraph(replay.Red),"red full pouch graph round "+round);
                Assert.AreEqual(ActorState(native.Actors.Values),ActorState(replay.Actors),"actor IDs/positions/slots/life/summons");Assert.AreEqual(native.Simulation.Reason,receipt.Reason);
                var pending=(System.Collections.IList)typeof(MatchController).GetField("moonkenDeliveries",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(native);
                Assert.AreEqual(pending.Count,replay.PendingDeliveries,"pending deliveries retained");
                string Bits(float f)=>BitConverter.ToInt32(BitConverter.GetBytes(f),0).ToString("X8",System.Globalization.CultureInfo.InvariantCulture);
                string deliveryState=string.Join("|",pending.Cast<MoonkenDelivery>().Select(d=>d.Source.UnitId+":"+d.Recipient.Side+":"+d.Amount+":"+Bits(d.Elapsed)+":"+Bits(d.ShineDuration)+":"+Bits(d.TravelDuration)));
                Assert.AreEqual(deliveryState,replay.CaptureDeliveryState(),"exact source/recipient/amount/f32 delivery clocks");
                Assert.AreSame(receipt,replay.RunRound(input),"retry cached without callbacks");
                goldenRounds.Add(new Bo5NativeRound{Input=input,Result=Bo5AuthorityResult.FromReceipt(receipt),BlueGraph=PouchGraph(native.Player),RedGraph=PouchGraph(native.Bot),Actors=ActorState(native.Actors.Values),Deliveries=deliveryState,ReplayState=receipt.State});
                var output=Environment.GetEnvironmentVariable("MOE_BO5_OUTPUT");if(!string.IsNullOrEmpty(output)){Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,blue+"-"+red+"-"+economy+"-round-"+round+".json"),ParityWire.Write(Bo5AuthorityResult.FromReceipt(receipt)));}
                if(receipt.Complete){Assert.AreEqual(MatchPhase.MatchResult,native.Phase);golden.Rounds=goldenRounds.ToArray();if(!string.IsNullOrEmpty(output))File.WriteAllText(Path.Combine(output,blue+"-"+red+"-"+economy+".native-bo5.json"),ParityWire.Write(golden));return;}
                previousDelay=Bo5MatchReplay.TransitionTicks(native.RoundTransitionDuration);Assert.AreEqual(previousDelay,replay.PreviousResultTicks);
                for(int tick=0;tick<previousDelay;tick++)native.Advance(.01f);Assert.IsTrue(native.NextOnlineRound(round));
            }
            Assert.Fail("Technical safety budget exceeded without terminal winner.");
        }
    }

    static void SaveInitialEvidence(string label,PouchState native,PouchState replay)
    {
        var output=Environment.GetEnvironmentVariable("MOE_BO5_OUTPUT");if(string.IsNullOrEmpty(output))return;Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output,label+"-native-initial.raw.txt"),CanonicalGraph.Capture(native));
        File.WriteAllText(Path.Combine(output,label+"-replay-initial.raw.txt"),CanonicalGraph.Capture(replay));
        File.WriteAllText(Path.Combine(output,label+"-native-initial.canonical.txt"),Bo5NativeState.PouchCapture(native));
        File.WriteAllText(Path.Combine(output,label+"-replay-initial.canonical.txt"),Bo5NativeState.PouchCapture(replay));
    }
    [Test] public void IndependentReconstructionsHaveIdenticalReceiptsDespiteLocalOfferGuards()
    {
        string state,receipt;long token;int version;
        using(var first=Replay("bugaloo","sepora",new[]{"blotan"},417))
        {token=first.Blue.Offers.First(x=>x!=null).Token;version=first.Blue.OfferVersion;var r=first.RunRound(new Bo5RoundInput{InputId="same",Round=1});state=r.State;receipt=r.ReceiptHash;}
        using(var second=Replay("bugaloo","sepora",new[]{"blotan"},417))
        {Assert.AreNotEqual(token,second.Blue.Offers.First(x=>x!=null).Token);Assert.AreNotEqual(version,second.Blue.OfferVersion);var r=second.RunRound(new Bo5RoundInput{InputId="same",Round=1});Assert.AreEqual(state,r.State);Assert.AreEqual(receipt,r.ReceiptHash);}
    }
    [Test] public void CanonicalPouchStillDetectsEconomyAndOfferChanges()
    {
        using(var first=Replay("bugaloo","sepora",new[]{"blotan","jazar"},417))
        using(var second=Replay("bugaloo","sepora",new[]{"blotan","jazar"},417))
        {
            Assert.AreEqual(PouchGraph(first.Blue),PouchGraph(second.Blue));
            Assert.IsTrue(PreparationCommandRules.Apply(second.Blue,new PreparationCommand{kind="reroll"},second.Board,config));
            Assert.AreNotEqual(PouchGraph(first.Blue),PouchGraph(second.Blue));
        }
    }
    [TestCase(8.8f,881)]
    [TestCase(.01f,1)]
    [TestCase(0f,0)]
    public void TransitionClockPreservesNativeBoundary(float seconds,int ticks)=>Assert.AreEqual(ticks,Bo5MatchReplay.TransitionTicks(seconds));
    static string NativeDeliveryState(MatchController match)
    {
        var pending=(System.Collections.IList)typeof(MatchController).GetField("moonkenDeliveries",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(match);
        string Bits(float f)=>BitConverter.ToInt32(BitConverter.GetBytes(f),0).ToString("X8",System.Globalization.CultureInfo.InvariantCulture);
        return string.Join("|",pending.Cast<MoonkenDelivery>().Select(d=>d.Source.UnitId+":"+d.Recipient.Side+":"+d.Amount+":"+Bits(d.Elapsed)+":"+Bits(d.ShineDuration)+":"+Bits(d.TravelDuration)));
    }
    MatchController PlayEconomyWithFrames(float frame)
    {
        var native=Native("bugaloo","bugaloo",new[]{"blotan"},417);
        Plan(native.Player,native.Board,1,true);Plan(native.Bot,native.Board,1,true);
        native.Ready();native.SetOpponentReady();Assert.IsTrue(native.RevealOpponent(Array.Empty<PreparationCommand>(),1));Assert.IsTrue(native.StartOnlineCombat(1));
        int calls=0;while(native.Phase==MatchPhase.Combat&&calls++<10000)native.Advance(frame);Assert.Less(calls,10000);return native;
    }
    [TestCase(.0166667f)]
    [TestCase(.25f)]
    [TestCase(2f)]
    public void BatchedFramesPreserveCombatAndFiniteEconomy(float frame)
    {
        var fixedStep=PlayEconomyWithFrames(.01f);var batched=PlayEconomyWithFrames(frame);
        Assert.AreEqual(fixedStep.LastRoundWinner,batched.LastRoundWinner);
        Assert.AreEqual(PouchGraph(fixedStep.Player),PouchGraph(batched.Player));Assert.AreEqual(PouchGraph(fixedStep.Bot),PouchGraph(batched.Bot));
        Assert.AreEqual(ActorState(fixedStep.Actors.Values),ActorState(batched.Actors.Values));Assert.AreEqual(NativeDeliveryState(fixedStep),NativeDeliveryState(batched));
    }
    [Test] public void NetworkWaitAfterPresentationDoesNotAdvancePendingEconomy()
    {
        var match=PlayEconomyWithFrames(.25f);int ticks=Bo5MatchReplay.TransitionTicks(match.RoundTransitionDuration);
        match.Advance(120f);for(int i=0;i<20;i++)match.Advance(.01f);
        Assert.AreEqual(ticks,match.OnlinePhaseTicks);string before=PouchGraph(match.Player)+PouchGraph(match.Bot)+NativeDeliveryState(match);
        match.Advance(120f);Assert.AreEqual(ticks,match.OnlinePhaseTicks);Assert.AreEqual(before,PouchGraph(match.Player)+PouchGraph(match.Bot)+NativeDeliveryState(match));
        Assert.IsTrue(match.NextOnlineRound(1));Assert.AreEqual(0,match.OnlinePhaseTicks);
    }
    [Test] public void PreparationAutoReadyOccursExactlyAtServerTick4000()
    {
        var match=Native("bugaloo","bugaloo",new[]{"blotan"},417);
        for(int tick=0;tick<3999;tick++)match.Advance(.01f);
        Assert.IsFalse(match.OnlineReady);Assert.AreEqual(3999,match.OnlinePhaseTicks);
        match.Advance(.01f);Assert.IsTrue(match.OnlineReady);Assert.AreEqual(4000,match.OnlinePhaseTicks);Assert.AreEqual(0,match.Remaining);
    }
    [Test] public void AuthorityRejectsIllegalOrdersWithoutChangingValidEconomyOrRound()
    {
        var pieces=new[]{"blotan"};
        using(var planner=Replay("bugaloo","bugaloo",pieces,417))
        using(var control=Replay("bugaloo","bugaloo",pieces,417))
        using(var authority=Replay("bugaloo","bugaloo",pieces,417))
        {
            var blue=Plan(planner.Blue,planner.Board,1,true);var red=Plan(planner.Red,planner.Board,1,true);
            Assert.Greater(blue.Length,0);
            var bad=new Bo5CommandAt{Command=new PreparationCommand{kind="buy-place",slot=0,x=int.MaxValue,y=int.MinValue}};
            var proposals=new[]{bad}.Concat(blue).Concat(new[]{new Bo5CommandAt{Command=new PreparationCommand{kind="not-a-command"}}}).ToArray();
            var input=new Bo5RoundInput{InputId="same-bound-input",Round=1,PreparationTicks=30,Blue=proposals,Red=red};
            string before=PouchGraph(authority.Blue)+PouchGraph(authority.Red)+authority.CaptureDeliveryState();
            var filtered=authority.FilterRoundCommands(input,out var acceptedBlue,out var acceptedRed);
            CollectionAssert.AreEqual(Enumerable.Range(1,blue.Length).ToArray(),acceptedBlue);CollectionAssert.AreEqual(Enumerable.Range(0,red.Length).ToArray(),acceptedRed);
            Assert.AreEqual(before,PouchGraph(authority.Blue)+PouchGraph(authority.Red)+authority.CaptureDeliveryState(),"Preflight commits neither clock nor pouch.");
            var expected=control.RunRound(new Bo5RoundInput{InputId=input.InputId,Round=1,PreparationTicks=30,Blue=blue,Red=red});
            var actual=authority.RunRound(filtered);Assert.AreEqual(expected.ReceiptHash,actual.ReceiptHash);
            Assert.AreEqual(PouchGraph(control.Blue),PouchGraph(authority.Blue));Assert.AreEqual(PouchGraph(control.Red),PouchGraph(authority.Red));
            Assert.Greater(authority.PendingDeliveries,0,"Exercise deferred currency across the next preparation.");
            var next=new Bo5RoundInput{InputId="next-bound-input",Round=2,PreparationTicks=50,PreviousResultTicks=authority.PreviousResultTicks,Blue=new[]{bad},Red=new[]{bad}};
            before=PouchGraph(authority.Blue)+PouchGraph(authority.Red)+authority.CaptureDeliveryState();
            filtered=authority.FilterRoundCommands(next,out acceptedBlue,out acceptedRed);Assert.IsEmpty(acceptedBlue);Assert.IsEmpty(acceptedRed);
            Assert.AreEqual(before,PouchGraph(authority.Blue)+PouchGraph(authority.Red)+authority.CaptureDeliveryState());
            actual=authority.RunRound(filtered);expected=control.RunRound(new Bo5RoundInput{InputId=next.InputId,Round=2,PreparationTicks=50,PreviousResultTicks=control.PreviousResultTicks});
            Assert.AreEqual(expected.ReceiptHash,actual.ReceiptHash);Assert.AreEqual(control.CaptureDeliveryState(),authority.CaptureDeliveryState());
        }
    }
    [Test] public void AuthorityFilteringKeepsTheFiniteRerollBudgetAndChecksCancellation()
    {
        using(var replay=Replay("bugaloo","sepora",new[]{"blotan"},417))
        {
            var input=new Bo5RoundInput{InputId="bounded",Round=1,Blue=Enumerable.Range(0,256).Select(_=>new Bo5CommandAt{Command=new PreparationCommand{kind="reroll"}}).ToArray()};
            var filtered=replay.FilterRoundCommands(input,out var accepted,out var red);
            Assert.Greater(accepted.Length,0);Assert.Less(accepted.Length,256);CollectionAssert.AreEqual(Enumerable.Range(0,accepted.Length).ToArray(),accepted);
            using(var cancellation=new System.Threading.CancellationTokenSource())
            {
                cancellation.Cancel();string before=PouchGraph(replay.Blue)+PouchGraph(replay.Red);
                Assert.Throws<System.OperationCanceledException>(()=>replay.RunRound(filtered,cancellation.Token));
                Assert.AreEqual(before,PouchGraph(replay.Blue)+PouchGraph(replay.Red));
            }
            var receipt=replay.RunRound(filtered);Assert.AreEqual(1,receipt.Round);Assert.GreaterOrEqual(receipt.BlueCoins,0);
        }
    }
    [Test] public void EnvelopeRejectsForeignIdentityOversizeAndUnsealedClock()
    {
        string valid="{\"schema\":1,\"matchId\":\"m\",\"epoch\":\"epoch-1\",\"clockPolicy\":\"bo5-clock-10ms-v1\",\"round\":1,\"side\":0,\"commands\":[],\"commandTicks\":[],\"preparationTicks\":0}";
        Assert.IsTrue(Bo5MatchReplay.ValidEpoch("8ea763f7-59cd-4eb8-827e-a2bda73dcd72"));
        Assert.IsFalse(Bo5MatchReplay.ValidEpoch("wrong epoch"));
        var red=valid.Replace("\"side\":0","\"side\":1");Assert.NotNull(Bo5JournalEnvelope.Bind(valid,red,"m","epoch-1","i",1,0));
        Assert.Throws<ArgumentException>(()=>Bo5JournalEnvelope.Bind(valid.Replace("\"epoch\":\"epoch-1\"","\"epoch\":1"),red,"m","epoch-1","i",1,0));
        Assert.Throws<ArgumentException>(()=>Bo5JournalEnvelope.Bind(valid,red,"other","epoch-1","i",1,0));Assert.Throws<ArgumentException>(()=>Bo5JournalEnvelope.Bind(new string(' ',32769),valid,"m","epoch-1","i",1,0));
        Assert.Throws<ArgumentException>(()=>Bo5JournalEnvelope.Bind(valid.Replace("\"preparationTicks\":0","\"preparationTicks\":12001"),red,"m","epoch-1","i",1,0));
    }
}
