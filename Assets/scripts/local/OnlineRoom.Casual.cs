using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    public enum OnlineRoomMode { CasualBeta, Authoritative }

    public sealed partial class OnlineRoom
    {
        internal const string CasualContract="relay-casual-no-rewards-ready-start-ack-v1";
        public OnlineRoomMode Mode {get;private set;}=OnlineRoomMode.CasualBeta;
        public static string CasualLabel=>OnlineMatchAdmission.Text("Invita a un amigo","Invite a friend");
        CancellationTokenSource casualCancel;
        OnlineCasualBarrier casualBarrier;
        bool casualPending;
        readonly Queue<Packet> casualPackets=new Queue<Packet>();
        int casualPacketBytes;

        void BeginCasualRoom()
        {
            if(!IsHost||!HasOpponent||Busy||match.IsOnline||casualPending)return;
            BeginCasualPreparation(Guid.NewGuid().ToString("N"),UnityEngine.Random.Range(1,int.MaxValue));
            Send(new Packet{kind="beta-offer",protocol=Protocol,preparationProtocol=OnlinePreparationCommit.Version,
                balance=balance,matchId=sharedMatchId,seed=SharedMatchSeed,monster=monster,whelps=whelps,map=selectedMap,
                playerName=LocalName,profileAvatar=friendlyProfileAvatar,abilityAccess=localAbilityAccess.ToData(),skinSchema=FriendlySkinSchema,characterSkins=FriendlySkinWire()});
            _=PrepareCasualViewAsync(generation,casualCancel.Token);
        }
        void BeginCasualPreparation(string id,int seed)
        {
            Require(Mode==OnlineRoomMode.CasualBeta&&!casualPending&&!match.IsOnline&&Guid.TryParseExact(id,"N",out _)&&seed>0);
            sharedMatchId=id;SharedMatchSeed=seed;publishedMatchId=null;LastServerResult=null;
            casualBarrier=new OnlineCasualBarrier(IsHost,id,generation);
            casualCancel=new CancellationTokenSource();casualPending=true;Busy=true;
            deadline=Time.realtimeSinceStartup+35;
            MatchEntryLoadingScreen.Show(OnlineMatchAdmission.Text("Preparando partida…","Preparing match…"));
        }
        async Task PrepareCasualViewAsync(int attempt,CancellationToken cancel)
        {
            try
            {
                await Task.Yield();cancel.ThrowIfCancellationRequested();
                Require(casualBarrier!=null&&casualBarrier.Current(attempt,sharedMatchId)&&attempt==generation);
                Require(LocalTeamValidator==null||LocalTeamValidator(monster,whelps));
                ValidateTeam(opponent);
                Require(match.PrepareOnlineMatch(IsHost?BoardSide.Blue:BoardSide.Red,monster,whelps,opponent.monster,opponent.whelps,
                    SharedMatchSeed,selectedMap,opponent.map,localAbilityAccess,AbilityAccessSnapshot.FromData(match.Config,opponent.abilityAccess)));
                int frame=Time.frameCount;
                while(Time.frameCount<frame+2){await Task.Delay(15,cancel);cancel.ThrowIfCancellationRequested();}
                Require(attempt==generation&&casualBarrier!=null&&casualBarrier.Current(attempt,sharedMatchId));
                Canvas.ForceUpdateCanvases();
                casualBarrier.Prepared();
                if(IsHost)TryStartCasualHost();
                else Send(new Packet{kind="beta-ready",matchId=sharedMatchId});
                MatchEntryLoadingScreen.Current?.SetStatus(OnlineMatchAdmission.Text("Esperando la preparación de ambos jugadores…","Waiting for both players to prepare…"));
            }
            catch(OperationCanceledException) { }
            catch(Exception error)
            {
                if(cancel.IsCancellationRequested||attempt!=generation||destroyed)return;
                Debug.LogWarning("Casual beta preparation failed: "+error.GetType().Name);
                Fail(OnlineMatchAdmission.Text("No se pudo preparar la partida. Vuelve a intentarlo.","Could not prepare the match. Please try again."));
            }
        }
        bool ProcessCasualPacket(Packet packet)
        {
            if(packet.kind==null||!packet.kind.StartsWith("beta-",StringComparison.Ordinal))return false;
            Require(Mode==OnlineRoomMode.CasualBeta);
            if(packet.kind=="beta-offer")
            {
                Require(!IsHost&&opponent!=null&&packet.protocol==Protocol&&packet.balance==balance&&AcceptsPreparationProtocol(packet.preparationProtocol));
                if(casualBarrier!=null&&casualBarrier.Current(generation,packet.matchId))return true;
                if(match.IsOnline||casualPending)return true; // A retired offer cannot replace this activation.
                Require(!match.IsOnline&&!casualPending);ValidateTeam(packet);Require(SameTeam(opponent,packet)&&SameFriendlySkins(opponent,packet));
                // The original handshake owns the portrait, not a subsequent offer.
                packet.profileAvatar=opponent.profileAvatar;
                _=AcceptCasualOfferAfterServiceCheck(packet,generation);return true;
            }
            // Retired activations are inert during loading and after completion.
            if(casualBarrier==null||!casualBarrier.Current(generation,packet.matchId))return true;
            switch(packet.kind)
            {
                case "beta-ready":
                    Require(IsHost);casualBarrier.PeerPrepared();TryStartCasualHost();break;
                case "beta-start":
                    Require(!IsHost);
                    if(casualBarrier.Started)return true;
                    casualBarrier.Start();Require(match.CommitPreparedOnlineMatch());
                    Send(new Packet{kind="beta-ack",matchId=sharedMatchId});
                    casualBarrier.Acknowledge();Started();FinishCasualStart();break;
                case "beta-ack":
                    Require(IsHost);
                    if(casualBarrier.Complete)return true;
                    casualBarrier.Acknowledge();FinishCasualStart();break;
                default:throw new InvalidOperationException("Unknown casual packet.");
            }
            return true;
        }
        void TryStartCasualHost()
        {
            if(!IsHost||casualBarrier==null||!casualBarrier.CanStart)return;
            casualBarrier.Start();Require(match.CommitPreparedOnlineMatch());
            Send(new Packet{kind="beta-start",matchId=sharedMatchId});
            Started();Busy=true;deadline=Time.realtimeSinceStartup+20;
            // Keep the loading shield until the prepared guest confirms its commit.
        }
        void FinishCasualStart()
        {
            Require(casualBarrier!=null&&casualBarrier.Complete&&match.IsOnline);
            casualPending=false;Busy=false;deadline=0;
            while(casualPackets.Count>0&&match.IsOnline&&casualBarrier!=null&&casualBarrier.Complete)
                ProcessPacket(casualPackets.Dequeue());
            casualPacketBytes=0;MatchEntryLoadingScreen.Current?.Dismiss();Changed?.Invoke();
        }
        bool TryQueueCasualPacket(Packet packet,int bytes)
        {
            if(Mode!=OnlineRoomMode.CasualBeta||match.IsOnline&&!casualPending)return false;
            switch(packet.kind)
            {
                case "ready":case "lock":case "unlock":case "locked":case "commit":case "reveal":case "start":case "result":case "next":break;
                default:return false;
            }
            if(!casualPending||packet.matchId!=sharedMatchId||packet.round!=1)return true;
            Require(CanQueueCasualPacket(casualPackets.Count,casualPacketBytes,bytes));
            casualPackets.Enqueue(packet);casualPacketBytes+=bytes;return true;
        }
        internal static bool CanQueueCasualPacket(int count,int total,int bytes)=>bytes>0&&count<16&&total<=128*1024-bytes;
        void CancelCasualRoom()
        {
            casualCancel?.Cancel();casualCancel?.Dispose();casualCancel=null;
            casualBarrier?.Cancel();casualBarrier=null;casualPending=false;
            casualPackets.Clear();casualPacketBytes=0;
        }
    }

    // Pure barrier shared by the runtime and focused protocol tests.
    internal sealed class OnlineCasualBarrier
    {
        readonly bool host;
        readonly string id;
        readonly int generation;
        bool prepared,peerPrepared,cancelled;
        internal bool Started {get;private set;}
        internal bool Complete {get;private set;}
        internal bool CanStart=>host&&prepared&&peerPrepared&&!Started&&!cancelled;
        internal OnlineCasualBarrier(bool host,string id,int generation)
        {if(!Guid.TryParseExact(id,"N",out _))throw new ArgumentException();this.host=host;this.id=id;this.generation=generation;}
        internal bool Current(int value,string matchId)=>!cancelled&&generation==value&&id==matchId;
        internal void Prepared(){Check(!Started);prepared=true;}
        internal void PeerPrepared(){Check(host);peerPrepared=true;}
        internal void Start(){Check(prepared&&!Started&&(!host||peerPrepared));Started=true;}
        internal void Acknowledge(){Check(Started);Complete=true;}
        internal void Cancel(){cancelled=true;}
        void Check(bool valid){if(cancelled||!valid)throw new InvalidOperationException("Casual startup barrier rejected.");}
    }
}
