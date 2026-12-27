using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Tests
{
    // Replays a sealed draft and samples the independent presentation clock.
    public sealed class Qa31ReadyRevisionTests
    {
        const string Id="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",Epoch="ready-fixture";
        static readonly BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        static void Field(object owner,string key,object value)=>owner.GetType().GetField(key,Flags).SetValue(owner,value);
        static void Property(object owner,string key,object value)=>owner.GetType().GetProperty(key,Flags).SetValue(owner,value);
        sealed class Identity:IOnlineMatchResolverIdentity
        {public string PlayerId=>"ReadyA";public Task<string> AccessTokenAsync(CancellationToken c)=>Task.FromResult("explicit-local-double");}
        sealed class Transport:IOnlineAuthorityTransport
        {
            public Task<OnlineAuthorityResponse> PostAsync(string u,string b,string j,int m,CancellationToken c)=>throw new NotSupportedException("No network in this fixture");
            public Task<IOnlineAuthoritySocket> ConnectAsync(string u,string b,CancellationToken c)=>throw new NotSupportedException("No network in this fixture");
        }
        [Test]
        public void ReadyCountdownKeepsAdvancingWithoutAdvancingTheSealedEconomy()
        {
            var config=MatchConfig.CreateDocumented();var go=new GameObject("qa31-ready-countdown");
            var board=go.AddComponent<BoardManager>();var mapper=go.AddComponent<BoardWorldMapper>();
            mapper.Configure(board,go.transform,new Vector2(1,-1),Vector2.zero);
            var match=go.AddComponent<MatchController>();match.Configure(config,board,mapper);
            var room=go.AddComponent<OnlineRoom>();room.Configure(match);
            var reservation=new OnlineMatchReservation{Endpoint="https://fixture.invalid",MatchId=Id,Epoch=Epoch,Protocol="mp-ready-fixture",Content=new string('b',64),Rules="ranked-fixture"};
            var client=new OnlineAuthorityClient(reservation,new Identity(),new Transport());
            try
            {
                config.OpeningAbilityWindowSeconds=0;
                using(var replay=new Bo5MatchReplay(config,123,
                    new Bo5Loadout{Monster="bugaloo",Whelps=new[]{"tsu"},Access=AbilityAccessSnapshot.Unrestricted},
                    new Bo5Loadout{Monster="sepora",Whelps=new[]{"tsu"},Access=AbilityAccessSnapshot.Unrestricted},
                    Id,EronyaMechanics.Version,EronyaAbilityParameters.Signature,new string('b',64),"mp-ready-fixture",Epoch))
                {
                    var view=replay.CreatePreparationView(new Bo5RoundInput{InputId="qa31-sealed-1400",Round=1,PreparationTicks=1400});
                    Assert.True(match.InstallAuthorityPreparation(view,0,0,123,BoardSide.Blue,Id,"classic","classic"));
                }
                var state=new OnlineAuthorityState();Property(state,"Phase","active");Property(state,"Available",true);
                Property(state,"Round",(int?)1);Property(state,"RoundOpenedAt",(long?)1000000);Property(client,"Last",state);
                Field(client,"hasClock",true);Field(client,"sampledLocalMs",double.MaxValue);Field(client,"sampledServerTime",1014000L);
                var draft=new OnlineAuthorityDraft();Property(draft,"Round",1);Property(draft,"Side",0);
                Property(draft,"RoundOpenedAt",(long?)1000000);Property(draft,"Sealed",true);Property(draft,"PreparationTicks",(int?)1400);
                Field(room,"authority",client);Field(room,"authorityDraft",draft);match.SetAuthorityJournalSealed(true);
                Action tick=()=>typeof(OnlineRoom).GetMethod("TickAuthorityView",Flags).Invoke(room,null);
                tick();Assert.AreEqual(26f,match.PreparationCountdownRemaining,.011f);
                Assert.True(match.OnlineReady);Assert.True(match.CanTogglePreparationReady);
                Field(client,"sampledServerTime",1018000L);tick();match.Advance(.1f);
                Assert.AreEqual(22f,match.PreparationCountdownRemaining,.011f);
                Assert.AreEqual(1400,match.OnlinePhaseTicks);Assert.AreEqual(1400,match.AuthorityPreparationTargetTicks);
                Assert.AreEqual(26f,match.Remaining,.011f,"Sealed receipt is still the economy clock");
                Field(client,"sampledServerTime",1017000L);tick();
                Assert.AreEqual(22f,match.PreparationCountdownRemaining,.011f);
                Assert.True(match.ToggleReady());Assert.False(match.OnlineReady);
                Assert.True(match.PreparationLocked,"The Ready handler blocks editing until server confirmation");
                Assert.False(match.CanTogglePreparationReady,"No second request during uncertain delivery");
                Field(client,"sampledServerTime",1040000L);tick();Assert.AreEqual(0f,match.PreparationCountdownRemaining);
                Assert.False(match.CanTogglePreparationReady);
            }
            finally
            {
                Field(room,"authority",null);client.Dispose();match.Menu();UnityEngine.Object.DestroyImmediate(go);UnityEngine.Object.DestroyImmediate(config);
            }
        }
    }
}
