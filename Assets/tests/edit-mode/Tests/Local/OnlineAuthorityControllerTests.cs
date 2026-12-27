using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
#if UNITY_5_3_OR_NEWER
using MonsterPouch.Gameplay.Board;
using UnityEngine;
#endif
namespace MonsterPouch.Tests
{
 public sealed class OnlineAuthorityControllerTests
 {
  const string Match="1234567890abcdef1234567890abcdef",Epoch="fixture-epoch";
  static readonly string Content=new string('a',64);
  sealed class Identity : IOnlineMatchResolverIdentity
  {public string PlayerId=>"Blue";public Task<string> AccessTokenAsync(CancellationToken cancel)=>Task.FromResult("explicit-bootstrap-double");}
  sealed class Transport : IOnlineAuthorityTransport
  {
   public string Body,Url;public int Limit;public string Response;
   public Task<OnlineAuthorityResponse> PostAsync(string url,string bearer,string json,int max,CancellationToken cancel)
   {Url=url;Body=json;Limit=max;return Task.FromResult(new OnlineAuthorityResponse{Status=200,ContentType="application/json",Body=Response});}
   public Task<IOnlineAuthoritySocket> ConnectAsync(string u,string b,CancellationToken c)=>throw new NotSupportedException("Explicit HTTP bootstrap double only");
  }
  static OnlineMatchReservation Reservation()=>new OnlineMatchReservation{Endpoint="https://fixture.invalid",MatchId=Match,Epoch=Epoch,Protocol="mp-test-v2",Content=Content,Rules="rules-v1"};
  static string Bootstrap()
  {
   string load(string user)=>"{\"userId\":\"ugs:"+user+"\",\"monsterId\":\"bugaloo\",\"whelpIds\":[\"tsu\"],\"abilityAccess\":{\"unrestricted\":false,\"entries\":[]}}";
   return "{\"schema\":1,\"matchId\":\""+Match+"\",\"epoch\":\""+Epoch+"\",\"reservation\":{\"matchId\":\""+Match+"\",\"epoch\":\""+Epoch+"\",\"users\":[\"ugs:Blue\",\"ugs:Red\"],\"protocol\":\"mp-test-v2\",\"content\":\""+Content+"\",\"rules\":\"rules-v1\",\"seed\":-42},\"preparation\":{\"schema\":1,\"loadouts\":["+load("Blue")+","+load("Red")+"],\"mechanicsVersion\":\"eronya-1.17\",\"catalogueSha256\":\""+Content+"\",\"abilitySignature\":\"fixture\",\"clockPolicy\":\"bo5-clock-10ms-v1\"}}";
  }
  [Test] public async Task BootstrapBeforeReadyDoesNotConsumeSequenceOrRequireRelay()
  {
   var t=new Transport{Response=Bootstrap()};using(var c=new OnlineAuthorityClient(Reservation(),new Identity(),t))
   {var b=await c.ReadBootstrapAsync();Assert.That(b.ReservationJson,Does.Contain("ugs:Blue"));Assert.That(b.PreparationJson,Does.Contain("loadouts"));Assert.That(c.Last,Is.Null);Assert.False(c.HasPending);Assert.That(t.Url,Does.EndWith("/v2/match/bootstrap"));Assert.That(t.Body,Does.Not.Contain("seq"));Assert.That(t.Limit,Is.EqualTo(98304));}
  }
  [TestCase("user")][TestCase("protocol")][TestCase("unrestricted")][TestCase("schema")]
  public void BootstrapRejectsUnboundOrUntrustedMaterial(string kind)
  {
   string json=Bootstrap();if(kind=="user")json=json.Replace("ugs:Blue","ugs:Intruder");if(kind=="protocol")json=json.Replace("mp-test-v2","mp-other-v2");if(kind=="unrestricted")json=json.Replace("\"unrestricted\":false","\"unrestricted\":true");if(kind=="schema")json=json.Replace("\"schema\":1","\"schema\":2");
   var t=new Transport{Response=json};using(var c=new OnlineAuthorityClient(Reservation(),new Identity(),t))Assert.ThrowsAsync<InvalidOperationException>(async()=>await c.ReadBootstrapAsync());
  }
#if UNITY_5_3_OR_NEWER
  MatchConfig config;readonly List<MatchController> matches=new List<MatchController>();
  [SetUp]public void Setup(){config=MatchConfig.CreateDocumented();config.OpeningAbilityWindowSeconds=0;config.RoundIncome=new[]{0};}
  [TearDown]public void Cleanup(){foreach(var m in matches){m.Menu();UnityEngine.Object.DestroyImmediate(m.gameObject);}matches.Clear();UnityEngine.Object.DestroyImmediate(config);}
  Bo5MatchReplay Replay()=>new Bo5MatchReplay(config,417,new Bo5Loadout{Monster="bugaloo",Whelps=new[]{"tsu"},Access=AbilityAccessSnapshot.Unrestricted},new Bo5Loadout{Monster="sepora",Whelps=new[]{"tsu"},Access=AbilityAccessSnapshot.Unrestricted},Match,EronyaMechanics.Version,EronyaAbilityParameters.Signature,Content,"mp-test-v2",Epoch);
  MatchController Native()
  {
   var go=new GameObject("authority-controller-native");var board=go.AddComponent<BoardManager>();var mapper=go.AddComponent<BoardWorldMapper>();mapper.Configure(board,go.transform,new Vector2(1,-1),Vector2.zero);var m=go.AddComponent<MatchController>();m.Configure(config,board,mapper);matches.Add(m);return m;
  }
  static Bo5RoundInput Input(int round=1,int previous=0)=>new Bo5RoundInput{InputId="fixture-round-"+round,Round=round,PreviousResultTicks=previous,PreparationTicks=0};
  [Test]public void Qa19BatchedReplayKeepsReceiptChainAndIgnoresRenderRandomness()
  {
   var saved=UnityEngine.Random.state;
   try
   {
    using(var direct=Replay())using(var batched=Replay())
    {
     for(int round=1;round<=3;round++)
     {
      var input=Input(round,direct.PreviousResultTicks);input.PreparationTicks=4000;
      if(round==1)
      {
       input.Blue=new[]{new Bo5CommandAt{Tick=30,Command=new PreparationCommand{kind="buy-place",slot=0,x=0,y=7}}};
       input.Red=new[]{new Bo5CommandAt{Tick=30,Command=new PreparationCommand{kind="buy-place",slot=0,x=0,y=2}}};
       input=direct.FilterRoundCommands(input,out _,out _);
      }
      var expected=direct.RunRound(input);Bo5RoundReceipt actual=null;int checkpoints=0;
      foreach(var receipt in batched.RunRoundBatches(input))
      {
       Assert.IsNull(actual,"No steps after the receipt.");
       if(receipt!=null){actual=receipt;continue;}
       checkpoints++;Assert.AreEqual(round,batched.Round);
       // Random cosmetic work between frames cannot drive the seeded combat.
       _=UnityEngine.Random.value;
      }
      Assert.NotNull(actual);Assert.AreEqual((expected.CombatSteps+9)/10,checkpoints);
      Assert.AreEqual(expected.ReceiptHash,actual.ReceiptHash);Assert.AreEqual(expected.State,actual.State);
      Assert.AreEqual(expected.CombatSteps,actual.CombatSteps);Assert.AreEqual(expected.ResultTicks,actual.ResultTicks);
      Assert.AreEqual(direct.CaptureDeliveryState(),batched.CaptureDeliveryState());
      Assert.AreSame(actual,batched.RunRound(input),"A retry may not run combat again.");
     }
    }
   }
   finally{UnityEngine.Random.state=saved;}
  }
  [TestCase("cancel")][TestCase("dispose")][TestCase("abandon")]
  public void Qa19InterruptedCombatCannotCommitOrReuseAPartialRound(string action)
  {
   using(var replay=Replay())using(var cts=new CancellationTokenSource())
   using(var batches=replay.RunRoundBatches(Input(),cts.Token).GetEnumerator())
   {
    Assert.True(batches.MoveNext());Assert.IsNull(batches.Current);
    Assert.True(batches.MoveNext());Assert.IsNull(batches.Current);
    Assert.Greater(replay.Simulation.Elapsed,0f);Assert.Throws<InvalidOperationException>(()=>replay.RunRound(Input()));
    if(action=="cancel"){cts.Cancel();Assert.Throws<OperationCanceledException>(()=>batches.MoveNext());}
    else if(action=="dispose"){replay.Dispose();Assert.Throws<ObjectDisposedException>(()=>batches.MoveNext());}
    else batches.Dispose();
    Assert.AreEqual(1,replay.Round);Assert.AreEqual(0,replay.BlueWins+replay.RedWins);
    Assert.Throws<InvalidOperationException>(()=>replay.RunRound(Input()));
   }
  }
  [TestCase("valid")][TestCase("mask")][TestCase("digest")][TestCase("suspend")][TestCase("cancel")][TestCase("identity")]
  public async Task Qa19OnlyACompleteVerifiedReplayStartsTheNativeBoard(string mode)
  {
   string bootstrap=Bootstrap().Replace("eronya-1.17",EronyaMechanics.Version)
    .Replace("\"abilitySignature\":\"fixture\"","\"abilitySignature\":\""+EronyaAbilityParameters.Signature+"\"");
   var transport=new Transport{Response=bootstrap};var seat=new SeatIdentity{PlayerId="Blue"};var client=new OnlineAuthorityClient(Reservation(),seat,transport);
   var replay=new OnlineAuthorityReplay(config,Reservation(),await client.ReadBootstrapAsync(),Content);
   var m=Native();var room=m.gameObject.AddComponent<OnlineRoom>();room.Configure(m);
   Field(room,"authority",client);Field(room,"authorityReplay",replay);Field(room,"authorityReservation",Reservation());Field(room,"sharedMatchId",Match);
   Assert.True(m.InstallAuthorityPreparation(replay.EmptyPreparation(),0,0,replay.Seed,BoardSide.Blue,Match,"classic","classic"));
   var id=new string('c',64);
   string Journal(int side)=>Newtonsoft.Json.JsonConvert.SerializeObject(new Bo5JournalEnvelope{
    schema=1,matchId=Match,epoch=Epoch,clockPolicy=Bo5MatchReplay.ClockVersion,side=side,round=1,preparationTicks=4000,
    commands=new[]{new PreparationCommand{kind="buy",slot=55}},commandTicks=new[]{21}});
   var wire=Newtonsoft.Json.Linq.JObject.Parse(bootstrap);wire["round"]=1;wire["inputId"]=id;
   wire["blue"]=Newtonsoft.Json.Linq.JObject.Parse(Journal(0));wire["red"]=Newtonsoft.Json.Linq.JObject.Parse(Journal(1));
   Bo5RoundReceipt expected;
   using(var model=new Bo5MatchReplay(config,replay.Seed,replay.Blue,replay.Red,Match,EronyaMechanics.Version,EronyaAbilityParameters.Signature,Content,"mp-test-v2",Epoch))
   {
    var input=Bo5JournalEnvelope.Bind(Journal(0),Journal(1),Match,Epoch,id,1,0);
    var filtered=model.FilterRoundCommands(input,out var blue,out var red);Assert.IsEmpty(blue);Assert.IsEmpty(red);
    expected=model.RunRound(filtered);
   }
   var result=Newtonsoft.Json.Linq.JObject.FromObject(Bo5AuthorityResult.FromReceipt(expected));
   result["acceptedBlue"]=mode=="mask"?new Newtonsoft.Json.Linq.JArray(0):new Newtonsoft.Json.Linq.JArray();
   result["acceptedRed"]=new Newtonsoft.Json.Linq.JArray();
   if(mode=="digest")result["receiptHash"]=new string('0',64);
   wire["roundResult"]=result;transport.Response=wire.ToString(Newtonsoft.Json.Formatting.None);
   var material=await client.ReadRoundAsync(1);var state=new OnlineAuthorityState();
   Property(state,"MatchId",Match);Property(state,"Epoch",Epoch);Property(state,"Phase","active");Property(state,"Available",true);
   Property(state,"Round",(int?)2);Property(state,"RoundResult",material.Result);Property(client,"Last",state);
   var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
   if(mode=="suspend"||mode=="cancel"||mode=="identity")
   {
    using(var cts=new CancellationTokenSource())
    {
     // A zero budget makes the first yield deterministic on fast editor machines.
     var task=(Task)typeof(OnlineRoom).GetMethod("VerifyAuthorityRoundAsync",flags)
      .Invoke(room,new object[]{material,true,state,cts.Token,0d});
     Assert.False(task.IsCompleted);Assert.IsNull(replay.LastReceipt);
     if(mode=="suspend")client.Suspend();else if(mode=="identity")seat.PlayerId="Red";else cts.Cancel();
     try{await task;Assert.Fail("Retired replay completed.");}
     catch(OperationCanceledException)when(mode!="identity"){}
     catch(InvalidOperationException error)when(mode=="identity"){Assert.AreEqual("authority-identity-changed",error.Message);seat.PlayerId="Blue";}
     if(mode=="suspend")Assert.IsNull(typeof(OnlineRoom).GetField("authorityReplay",flags).GetValue(room),"Reconnect must rebuild from the sealed prefix.");
    }
   }
   else
   {
    var task=(Task)typeof(OnlineRoom).GetMethod("SynchronizeAuthorityPlaybackAsync",flags).Invoke(room,new object[]{CancellationToken.None});
    if(mode=="valid")
    {
     await task;Assert.AreEqual(MatchPhase.Combat,m.Phase);Assert.AreEqual(1,room.LastVerifiedRound);
     Assert.AreEqual(expected.ReceiptHash,room.LastVerifiedDigest);Assert.AreEqual(expected.State,replay.LastReceipt.State);
     Assert.AreEqual(0,m.OnlinePhaseTicks,"Replay time must not become visual simulation debt.");return;
    }
    try{await task;Assert.Fail("Invalid replay accepted.");}
    catch(InvalidOperationException error){Assert.AreEqual(mode=="mask"?"authority-accepted-mask-mismatch":"authority-receipt-mismatch",error.Message);}
   }
   if(mode!="cancel")Assert.IsNull(typeof(OnlineRoom).GetField("authorityReplay",flags).GetValue(room),"Discard failed replay before re-authentication.");
   Assert.AreEqual(MatchPhase.Preparation,m.Phase);Assert.IsNull(replay.LastReceipt);Assert.AreEqual(0,room.LastVerifiedRound);
  }
  [Test]public void PreparationProjectionDoesNotChangeReplayOrLaterReceipt()
  {
   using(var a=Replay())using(var b=Replay())
   {var first=a.CreatePreparationView(Input());first.Blue.AddCombatCoins(1000);var second=a.CreatePreparationView(Input());Assert.AreEqual(b.Blue.Coins,second.Blue.Coins);Assert.AreEqual(1,a.Round);Assert.AreEqual(b.RunRound(Input()).ReceiptHash,a.RunRound(Input()).ReceiptHash,"A client view may not change RNG, economy, gameplay or receipt");}
  }
  [TestCase(BoardSide.Blue)][TestCase(BoardSide.Red)]
  public void StablePreparationKeepsPouchBoardActorAndUnchangedCardsWhileWaitingAndAfterRefresh(BoardSide side)
  {
   using(var replay=Replay())
   {
    var m=Native();var initial=replay.CreatePreparationView(Input());
    Assert.True(m.InstallAuthorityPreparation(initial,0,0,417,side,Match,"classic","classic"));
    var pouch=m.Player;var hero=pouch.Monster;var actor=m.Actors[hero];var cell=actor.CurrentCell;
    var cards=new List<PouchOffer>(pouch.Offers);
    var version=pouch.OfferVersion;
    m.SetAuthorityAvailability(false,true,0);m.AuthorityCommandProposed+=command=>{};
    Assert.True(m.Reroll(version));
    for(int frame=0;frame<90;frame++)
    {
     m.SetAuthorityAvailability(false,true,frame);
     m.Advance(.016f);
     Assert.IsTrue(m.PreparationLocked);Assert.AreSame(pouch,m.Player);
     for(int i=0;i<cards.Count;i++)Assert.AreSame(cards[i],m.Player.Offers[i]);
    }
    var recovered=Input();recovered.PreparationTicks=100;
    var snapshot=replay.CreatePreparationView(recovered);
    Assert.False(m.RefreshAuthorityDraft(snapshot,side,"different",417));
    Assert.True(m.RefreshAuthorityDraft(snapshot,side,Match,417));
    Assert.AreSame(pouch,m.Player);Assert.AreSame(hero,m.Player.Monster);
    Assert.AreSame(actor,m.Actors[hero]);Assert.AreSame(cell,m.Board.GetCell(cell.X,cell.Y));
    Assert.AreEqual(version,m.Player.OfferVersion);
    for(int i=0;i<cards.Count;i++)Assert.AreSame(cards[i],m.Player.Offers[i]);
    Assert.AreEqual(100,m.OnlinePhaseTicks);
    m.SetAuthorityCommandPending(false);
    Assert.False(m.PreparationLocked);
   }
  }
  [TestCase(BoardSide.Blue)][TestCase(BoardSide.Red)]
  public void InstantPlacementIsPrivateAndUpgradePreservesActorAndCell(BoardSide seat)
  {
   using(var replay=Replay())
   {
    var m=Native();
    PouchState Seat(Bo5PreparationView v)=>seat==BoardSide.Blue?v.Blue:v.Red;
    Bo5PreparationView View(){var view=replay.CreatePreparationView(Input());Seat(view).AddCombatCoins(50);return view;}
    Assert.True(m.InstallAuthorityPreparation(View(),0,0,417,seat,Match,"classic","classic"));
    m.SetAuthorityAvailability(false,true,0);
    int requests=0;m.AuthorityCommandProposed+=_=>requests++;
    var p=m.Player;var offer=p.Offers[0];var cell=m.Board.GetCell(0,seat==BoardSide.Blue?7:2);
    var coins=p.Coins;var actorCount=m.Actors.Count;
    Assert.True(m.BuyAndPlace(0,offer.Token,cell));
    Assert.NotNull(m.AuthorityPlacementPreview);
    Assert.AreEqual(cell.Coordinates,m.AuthorityPlacementPreview.Owned[offer.UnitId].Deployment);
    Assert.IsNull(m.AuthorityPlacementPreview.Offers[0]);
    Assert.AreSame(offer,p.Offers[0]);Assert.AreEqual(coins,p.Coins);Assert.AreEqual(actorCount,m.Actors.Count);
    Assert.IsNull(cell.OccupiedBy);Assert.False(m.BuyAndPlace(0,offer.Token,cell));Assert.AreEqual(1,requests);
    m.SetAuthorityCommandPending(false);
    Assert.IsNull(m.AuthorityPlacementPreview);Assert.AreSame(offer,p.Offers[0]);Assert.AreEqual(coins,p.Coins);
    Assert.True(m.BuyAndPlace(0,offer.Token,cell));
    var accepted=View();var seatCopy=Seat(accepted);
    Assert.True(seatCopy.TryBuyAndPlace(0,seatCopy.Offers[0].Token,UnitLocation.Field,cell.Coordinates,out string reason),reason);
    Assert.True(m.RefreshAuthorityDraft(accepted,seat,Match,417));m.SetAuthorityCommandPending(false);
    var troop=p.Owned[offer.UnitId];var actor=m.Actors[troop];var position=actor.transform.position;
    Assert.AreSame(actor,cell.OccupiedBy);Assert.AreEqual(1,troop.Copies);
    Assert.True(m.BuyAndPlace(1,p.Offers[1].Token,cell));
    Assert.AreEqual(1,troop.Copies);Assert.AreSame(actor,m.Actors[troop]);
    Assert.True(seatCopy.TryBuy(1,seatCopy.Offers[1].Token,out reason),reason);
    Assert.True(m.RefreshAuthorityDraft(accepted,seat,Match,417));m.SetAuthorityCommandPending(false);
    Assert.AreEqual(2,troop.Copies);Assert.AreEqual(1,troop.TrickCount);
    Assert.AreSame(actor,m.Actors[troop]);Assert.AreSame(actor,cell.OccupiedBy);
    Assert.AreSame(cell,actor.CurrentCell);Assert.AreEqual(position,actor.transform.position);
    Assert.AreEqual(seatCopy.Coins,p.Coins);Assert.AreEqual(3,requests);
   }
  }
  [Test]public void SameRoundRerollReplacesOnlyCardsWithoutClearingBoard()
  {
   using(var replay=Replay())
   {
    var m=Native();Assert.True(m.InstallAuthorityPreparation(replay.CreatePreparationView(Input()),0,0,417,BoardSide.Blue,Match,"classic","classic"));
    var pouch=m.Player;var actor=m.Actors[pouch.Monster];
    var changed=replay.CreatePreparationView(Input());
    Assert.True(changed.Blue.TryReroll(changed.Blue.OfferVersion,out var reason),reason);
    int version=pouch.OfferVersion;
    Assert.True(m.RefreshAuthorityDraft(changed,BoardSide.Blue,Match,417));
    Assert.AreSame(pouch,m.Player);Assert.AreSame(actor,m.Actors[pouch.Monster]);Assert.AreNotEqual(version,pouch.OfferVersion);
    Assert.AreEqual(changed.Blue.Rerolls,pouch.Rerolls);
    for(int i=0;i<pouch.Offers.Count;i++)Assert.AreEqual(changed.Blue.Offers[i]?.UnitId,pouch.Offers[i]?.UnitId);
   }
  }
  [TestCase(0,false)][TestCase(1,false)][TestCase(0,true)][TestCase(1,true)]
  public async Task DraftSinglePassMatchesFilteredAuthorityAndPreservesBaseline(int seat,bool illegal)
  {
   string bootstrap=Bootstrap().Replace("eronya-1.17",EronyaMechanics.Version).Replace("\"abilitySignature\":\"fixture\"","\"abilitySignature\":\""+EronyaAbilityParameters.Signature+"\"");
   using(var client=new OnlineAuthorityClient(Reservation(),new Identity(),new Transport{Response=bootstrap}))
   using(var replay=new OnlineAuthorityReplay(config,Reservation(),await client.ReadBootstrapAsync(),Content))
   {
    var model=(Bo5MatchReplay)typeof(OnlineAuthorityReplay).GetField("replay",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(replay);
    var d=new OnlineAuthorityDraft();
    var commands=new[]{new PreparationCommand{kind="reroll"},new PreparationCommand{kind=illegal?"buy":"reroll",slot=55},new PreparationCommand{kind="reroll"}};
    Property(d,"Round",1);Property(d,"Side",seat);
    Property(d,"Commands",commands);Property(d,"CommandTicks",new[]{4,10,22});
    var at=new Bo5CommandAt[3];for(int i=0;i<3;i++)at[i]=new Bo5CommandAt{Tick=d.CommandTicks[i],Command=commands[i]};
    var input=new Bo5RoundInput{InputId="expected",Round=1,PreparationTicks=29,Blue=seat==0?at:Array.Empty<Bo5CommandAt>(),Red=seat==1?at:Array.Empty<Bo5CommandAt>()};
    var valid=model.FilterRoundCommands(input,out var left,out var right);
    Assert.AreEqual(illegal?2:3,(seat==0?left:right).Length);
    var expected=model.CreatePreparationView(valid);
    var before=replay.EmptyPreparation();
    void Same(PouchState a,PouchState b)
    {
     // The global anti-stale counters differ between independently allocated offers.
     Assert.AreEqual(a.Coins,b.Coins);Assert.AreEqual(a.Rerolls,b.Rerolls);
     Assert.AreEqual(a.Owned.Count,b.Owned.Count);
     for(int i=0;i<a.Offers.Count;i++)
     {Assert.AreEqual(a.Offers[i]?.UnitId,b.Offers[i]?.UnitId);Assert.AreEqual(a.GetOfferCost(i),b.GetOfferCost(i));}
    }
    for(int i=0;i<2;i++)
    {
     var view=replay.Draft(d,29);Same(expected.Blue,view.Blue);Same(expected.Red,view.Red);
     var unchanged=replay.EmptyPreparation();Same(before.Blue,unchanged.Blue);Same(before.Red,unchanged.Red);
    }
    Assert.Throws<OperationCanceledException>(()=>replay.Draft(d,29,new CancellationToken(true)));
   }
  }
  [Test]public void ReceiptProjectionDoesNotInventCommandsOnMissingIndexOrWrongSide()
  {
   var d=new OnlineAuthorityDraft();
   Property(d,"Round",1);Property(d,"Side",0);Property(d,"LastSequence",3L);
   Property(d,"Commands",new PreparationCommand[0]);Property(d,"Sequences",new long[0]);Property(d,"CommandTicks",new int[0]);
   Field(d,"CommandJson",new string[0]);
   var c=new PreparationCommand{kind="reroll"};
   var receipt=new OnlineAuthorityCommandReceipt();Property(receipt,"Tick",44);Property(receipt,"Sequence",4L);
   var apply=typeof(OnlineRoom).GetMethod("AppendConfirmedDraft",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
   object Run(int side)=>apply.Invoke(null,new object[]{d,side,1,c,receipt});
   var result=(OnlineAuthorityDraft)Run(0);
   Assert.AreEqual(44,result.CommandTicks[0]);Assert.AreEqual(4L,result.Sequences[0]);Assert.IsEmpty(d.Commands);
   Assert.IsNull(Run(1));Property(receipt,"RawIndex",1);Assert.IsNull(Run(0));
  }

  [Test]public void UserProposalCannotMutateEconomyAndBlocksSecondProposal()
  {
   using(var replay=Replay())
   {
    var m=Native();Assert.True(m.InstallAuthorityPreparation(replay.CreatePreparationView(Input()),0,0,417,BoardSide.Blue,Match,"classic","classic"));m.SetAuthorityAvailability(false,true,0);
    int coins=m.Player.Coins,version=m.Player.OfferVersion,count=0;PreparationCommand proposed=null;m.AuthorityCommandProposed+=c=>{proposed=c;count++;};
    Assert.True(m.Reroll(version));Assert.AreEqual("reroll",proposed.kind);Assert.AreEqual(coins,m.Player.Coins);Assert.AreEqual(version,m.Player.OfferVersion);Assert.False(m.Reroll(version));Assert.AreEqual(1,count);
   }
  }
  [Test]public void PreparationWaitUsesServerTicksAndFreezesAtItsTarget()
  {
   using(var replay=Replay())
   {var m=Native();Assert.True(m.InstallAuthorityPreparation(replay.CreatePreparationView(Input()),0,0,417,BoardSide.Blue,Match,"classic","classic"));m.SetAuthorityAvailability(false,true,7);m.Advance(2);Assert.AreEqual(7,m.OnlinePhaseTicks);m.Advance(2);Assert.AreEqual(7,m.OnlinePhaseTicks);m.SetAuthorityAvailability(true,false,80);m.Advance(2);Assert.AreEqual(7,m.OnlinePhaseTicks);}
  }
  static void Field(object owner,string name,object value)=>owner.GetType().GetField(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(owner,value);
  static void Property(object owner,string name,object value)=>owner.GetType().GetProperty(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic).SetValue(owner,value);
  [TestCase("active",true,true)][TestCase("finished",false,true)][TestCase("recovering",false,false)][TestCase("active",false,false)]
  public async Task AcceptedCombatResumesAfterAuthenticatedReconnectBeforePlaybackBarrier(string phase,bool available,bool resumes)
  {
   // Real GameObjects, replay and the same synchronization method as the session.
   // Only the already-authenticated network snapshot is an explicit fixture.
   string bootstrap=Bootstrap().Replace("eronya-1.17",EronyaMechanics.Version).Replace("\"abilitySignature\":\"fixture\"","\"abilitySignature\":\""+EronyaAbilityParameters.Signature+"\"");
   var client=new OnlineAuthorityClient(Reservation(),new Identity(),new Transport{Response=bootstrap});
   var replay=new OnlineAuthorityReplay(config,Reservation(),await client.ReadBootstrapAsync(),Content);
   var m=Native();var room=m.gameObject.AddComponent<OnlineRoom>();room.Configure(m);
   Field(room,"authority",client);Field(room,"authorityReplay",replay);Field(room,"authorityReservation",Reservation());
   var view=replay.EmptyPreparation();Assert.True(m.InstallAuthorityPreparation(view,0,0,replay.Seed,BoardSide.Blue,Match,"classic","classic"));Assert.True(m.StartAuthorityCombat(1));
   var model=(Bo5MatchReplay)typeof(OnlineAuthorityReplay).GetField("replay",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(replay);
   var accepted=model.RunRound(Input());Property(replay,"LastReceipt",accepted);Property(room,"LastVerifiedRound",1);Property(room,"LastVerifiedDigest",accepted.ReceiptHash);
   var state=new OnlineAuthorityState();Property(state,"MatchId",Match);Property(state,"Epoch",Epoch);Property(state,"Phase",phase);Property(state,"Available",available);Property(state,"Round",(int?)2);
   var result=new OnlineAuthorityRoundResult();Property(result,"Round",1);Property(state,"RoundResult",result);Property(client,"Last",state);
   var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
   var pause=typeof(OnlineRoom).GetMethod("OnApplicationPause",flags);
   Assert.IsTrue(MatchEntryLoadingScreen.Current==null);
   try
   {
   pause.Invoke(room,new object[]{true});
   Assert.True((bool)typeof(OnlineRoom).GetField("awaitingAuthority",flags).GetValue(room));
   int before=m.OnlinePhaseTicks;m.Advance(.1f);Assert.AreEqual(before,m.OnlinePhaseTicks);
   pause.Invoke(room,new object[]{false});
   // Emulate authenticated reconnect of this fixture after Android resume.
   Field(client,"suspended",false);
   await (Task)typeof(OnlineRoom).GetMethod("SynchronizeAuthorityPlaybackAsync",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(room,new object[]{CancellationToken.None});
   m.Advance(.1f);Assert.AreEqual(resumes,m.OnlinePhaseTicks>before,"Accepted playback must resume without replaying its round; unhealthy state must remain frozen");Assert.AreEqual(1,m.Round);Assert.AreEqual(2,replay.NextRound);
   Assert.AreEqual(!resumes,MatchEntryLoadingScreen.Current.GetComponent<CanvasGroup>().blocksRaycasts);
   }
   finally
   {
    var screen=MatchEntryLoadingScreen.Current;
    if(screen!=null)
    {
     // EditMode does not deliver the MonoBehaviour OnDisable lifecycle on DestroyImmediate.
     typeof(MatchEntryLoadingScreen).GetMethod("OnDisable",flags).Invoke(screen,null);
     UnityEngine.Object.DestroyImmediate(screen.gameObject);
    }
   }
  }
  [Test]public void Qa19SettledPlaybackRequiresClockReceiptAndSameActiveSession()
  {
   var seat=new SeatIdentity{PlayerId="Blue"};
   using(var client=new OnlineAuthorityClient(Reservation(),seat,new Transport()))
   {
    var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
    bool Settled()=>(bool)typeof(OnlineAuthorityClient).GetProperty("HasSettledPlayback",flags).GetValue(client);
    var state=new OnlineAuthorityState();Property(client,"Last",state);Property(state,"Phase","finished");
    Assert.False(Settled());Field(client,"hasClock",true);Assert.False(Settled());
    Property(state,"Result",new OnlineServerResult());Assert.False(Settled());
    Property(state,"ResultVisibleAt",(long?)long.MaxValue);Assert.True(Settled());
    Assert.False(client.CanPresentResult,"A settled result may still have a future presentation barrier.");
    Property(state,"SettlementPending",true);Assert.False(Settled());
    Property(state,"SettlementPending",false);Assert.True(Settled());
    seat.PlayerId="Red";var error=Assert.Throws<System.Reflection.TargetInvocationException>(()=>Settled());
    Assert.IsInstanceOf<InvalidOperationException>(error.InnerException);
    seat.PlayerId="Blue";client.Suspend();Assert.False(Settled());
   }
  }
  sealed class SeatIdentity:IOnlineMatchResolverIdentity
  {public string PlayerId{get;set;}public Task<string> AccessTokenAsync(CancellationToken cancel)=>Task.FromResult("explicit-seat-fixture");}
  [TestCase(0,"bugaloo","bugrum-santa-claus",false)]
  [TestCase(1,"popow","pombu-dragon",true)]
  public async Task RealDraftRecoveryInstallsAuthenticatedOwnersHeroSideAndSkin(int seat,string hero,string skin,bool flipped)
  {
   string bootstrap=Bootstrap().Replace("eronya-1.17",EronyaMechanics.Version)
    .Replace("\"abilitySignature\":\"fixture\"","\"abilitySignature\":\""+EronyaAbilityParameters.Signature+"\"")
    .Replace("\"userId\":\"ugs:Red\",\"monsterId\":\"bugaloo\"","\"userId\":\"ugs:Red\",\"monsterId\":\"popow\"");
   bootstrap=bootstrap.Substring(0,bootstrap.Length-1)+",\"cosmetics\":{\"schema\":1,\"seats\":[{\"skins\":[{\"characterId\":\"bugaloo\",\"skinId\":\"bugrum-santa-claus\"}]},{\"skins\":[{\"characterId\":\"popow\",\"skinId\":\"pombu-dragon\"}]}]}}";
   var transport=new Transport{Response=bootstrap};var client=new OnlineAuthorityClient(Reservation(),new SeatIdentity{PlayerId=seat==0?"Blue":"Red"},transport);
   var replay=new OnlineAuthorityReplay(config,Reservation(),await client.ReadBootstrapAsync(),Content);
   var m=Native();var room=m.gameObject.AddComponent<OnlineRoom>();room.Configure(m);
   Field(room,"authority",client);Field(room,"authorityReplay",replay);Field(room,"authorityReservation",Reservation());Field(room,"sharedMatchId",Match);
   var state=new OnlineAuthorityState();Property(state,"MatchId",Match);Property(state,"Epoch",Epoch);Property(state,"Phase","active");
   Property(state,"Available",true);Property(state,"Round",(int?)1);Property(state,"LocalSeat",seat);Property(client,"Last",state);
   transport.Response="{\"schema\":1,\"matchId\":\""+Match+"\",\"epoch\":\""+Epoch+"\",\"round\":1,\"side\":"+seat+",\"commands\":[],\"commandTicks\":[],\"sequences\":[],\"lastSequence\":0,\"roundOpenedAt\":null,\"sealed\":false,\"journalSeq\":null,\"inputId\":null,\"preparationTicks\":null}";
   await (Task)typeof(OnlineRoom).GetMethod("RecoverAuthorityDraftAsync",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(room,new object[]{1,CancellationToken.None});
   Assert.AreEqual(hero,m.Player.Monster.Definition.Id,"A recovered draft must control the authenticated owner's actual loadout.");
   Assert.AreEqual(seat==0?"popow":"bugaloo",m.Bot.Monster.Definition.Id);
   Assert.AreEqual(seat==0?BoardSide.Blue:BoardSide.Red,m.LocalSide);Assert.AreEqual(flipped,m.Mapper.Flipped);
   Assert.AreEqual(skin,room.VerifiedCharacterSkin(m.LocalSide,hero)?.Id);
   Assert.IsNull(room.VerifiedCharacterSkin(m.LocalSide,seat==0?"popow":"bugaloo"));
   Assert.AreEqual(40f,m.Remaining);Assert.AreEqual(1,m.Round);
  }
  sealed class IntroductionTransport:IOnlineAuthorityTransport,IOnlineAuthoritySocket
  {
   internal string BootstrapJson;internal int Next=1;internal bool Opened;internal long ServerTime=1000000;
   internal readonly List<string> Frames=new List<string>();public bool Connected{get;private set;}=true;
   string State()=>"{\"contract\":\"eronya-match-admission-1\",\"matchId\":\""+Match+"\",\"epoch\":\""+Epoch+"\",\"protocol\":\"mp-test-v2\",\"content\":\""+Content+"\",\"rules\":\"rules-v1\",\"seed\":-42,\"localSeat\":0,\"phase\":\"active\",\"serverTime\":"+ServerTime+",\"available\":true,\"nextSequence\":"+Next+",\"bothReady\":true,\"startToken\":null,\"startedAt\":900000,\"result\":null,\"round\":2,\"roundOpenedAt\":"+(Opened?"1000000":"null")+",\"combatStartedAt\":null,\"lastTiming\":null,\"roundResult\":null}";
   string Draft()=>"{\"schema\":1,\"matchId\":\""+Match+"\",\"epoch\":\""+Epoch+"\",\"round\":2,\"side\":0,\"commands\":[],\"commandTicks\":[],\"sequences\":[],\"lastSequence\":"+(Next-1)+",\"roundOpenedAt\":null,\"sealed\":false,\"journalSeq\":null,\"inputId\":null,\"preparationTicks\":null}";
   public Task<OnlineAuthorityResponse> PostAsync(string url,string bearer,string body,int max,CancellationToken cancel)=>Task.FromResult(new OnlineAuthorityResponse{Status=200,ContentType="application/json",Body=url.EndsWith("bootstrap")?BootstrapJson:url.EndsWith("draft")?Draft():State()});
   public Task<IOnlineAuthoritySocket> ConnectAsync(string u,string b,CancellationToken c)=>Task.FromResult<IOnlineAuthoritySocket>(this);
   public Task<string> ExchangeAsync(string frame,int max,CancellationToken cancel)
   {Frames.Add(frame);if(frame.Contains("\"action\":\"round-ready\""))Next=2;return Task.FromResult("{\"ok\":true,\"result\":"+State()+"}");}
   public Task PingAsync(CancellationToken cancel)=>Task.CompletedTask;public void Dispose(){Connected=false;}
  }
  [Test]public async Task ActualSessionIntroductionGateWaitsForBannerExitThenForBothServerAcknowledgements()
  {
   var t=new IntroductionTransport{BootstrapJson=Bootstrap().Replace("eronya-1.17",EronyaMechanics.Version)
    .Replace("\"abilitySignature\":\"fixture\"","\"abilitySignature\":\""+EronyaAbilityParameters.Signature+"\"")};
   var client=new OnlineAuthorityClient(Reservation(),new Identity(),t);
   var replay=new OnlineAuthorityReplay(config,Reservation(),await client.ReadBootstrapAsync(),Content);
   var model=(Bo5MatchReplay)typeof(OnlineAuthorityReplay).GetField("replay",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(replay);
   model.RunRound(Input());Assert.AreEqual(2,replay.NextRound);await client.ConnectAsync();
   var m=Native();var room=m.gameObject.AddComponent<OnlineRoom>();room.Configure(m);
   Field(room,"authority",client);Field(room,"authorityReplay",replay);Field(room,"authorityReservation",Reservation());Field(room,"sharedMatchId",Match);
   var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
   int introductionRequests=0;m.RoundIntroductionRequested+=()=>introductionRequests++;
   await (Task)typeof(OnlineRoom).GetMethod("RecoverAuthorityDraftAsync",flags).Invoke(room,new object[]{2,CancellationToken.None});
   Assert.True(m.RoundIntroductionPending,"A cold closed round must enqueue its own visual barrier.");Assert.AreEqual(1,introductionRequests);
   await (Task)typeof(OnlineRoom).GetMethod("RecoverAuthorityDraftAsync",flags).Invoke(room,new object[]{2,CancellationToken.None});
   Assert.AreEqual(1,introductionRequests,"Rebuilding the same pending view must not duplicate its banner.");
   Func<Task> acknowledge=()=>(Task)typeof(OnlineRoom).GetMethod("CompleteAuthorityIntroductionIfPresentedAsync",flags).Invoke(room,new object[]{CancellationToken.None});
   await acknowledge();Assert.AreEqual(0,t.Frames.Count);m.Advance(2f);m.Ready();Assert.AreEqual(40f,m.Remaining);Assert.False(m.OnlineReady);
   m.ReleaseRoundIntroduction(m.SessionId,1);await acknowledge();Assert.AreEqual(0,t.Frames.Count,"An old ROUND callback must not release this round.");
   m.ReleaseRoundIntroduction(m.SessionId,2);await acknowledge();Assert.AreEqual(1,t.Frames.Count);Assert.That(t.Frames[0],Does.Contain("\"action\":\"round-ready\""));
   Assert.False(m.AuthorityPreparationOpen,"Our banner ending cannot consume time while the opponent is still presenting.");m.Advance(2f);Assert.AreEqual(40f,m.Remaining);
   await acknowledge();Assert.AreEqual(1,t.Frames.Count,"The session must not send another sequence after a confirmed acknowledgement.");
   t.Opened=true;t.ServerTime=1001000;await client.RefreshAsync();typeof(OnlineRoom).GetMethod("TickAuthorityView",flags).Invoke(room,null);
   Assert.True(m.AuthorityPreparationOpen);m.Advance(.1f);Assert.Less(m.Remaining,40f);Assert.AreEqual(2,m.Round);
  }
  [Test]public async Task NextPreparationWaitsForCurtainAndIgnoresDuplicateCallback()
  {
   using(var replay=Replay())
   {
    var m=Native();Assert.True(m.InstallAuthorityPreparation(replay.CreatePreparationView(Input()),0,0,417,BoardSide.Blue,Match,"classic","classic"));Assert.True(m.StartAuthorityCombat(1));
    for(int i=0;i<1000&&m.Phase==MatchPhase.Combat;i++)m.Advance(.1f);Assert.AreEqual(MatchPhase.RoundResult,m.Phase);
    var receipt=replay.RunRound(Input());var view=replay.CreatePreparationView(Input(2,receipt.ResultTicks));
    Assert.False(await m.TransitionAuthorityPreparationAsync(view,receipt.BlueWins,receipt.RedWins,417,BoardSide.Blue,Match,"classic","classic"),"Incomplete round presentation is a barrier");
    for(int i=0;i<200&&!m.AuthorityPresentationComplete;i++)m.Advance(.1f);Assert.True(m.AuthorityPresentationComplete);
    Action curtain=null;int calls=0;m.RoundTransitionRequested+=callback=>{curtain=callback;calls++;};
    var pending=m.TransitionAuthorityPreparationAsync(view,receipt.BlueWins,receipt.RedWins,417,BoardSide.Blue,Match,"classic","classic");Assert.False(pending.IsCompleted);Assert.AreEqual(1,m.Round);Assert.True(m.RoundTransitionPending);curtain();Assert.True(await pending);Assert.AreEqual(2,m.Round);curtain();Assert.AreEqual(2,m.Round);Assert.AreEqual(1,calls);
   }
  }
#endif
 }
}
