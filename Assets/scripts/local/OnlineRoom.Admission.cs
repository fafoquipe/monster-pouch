using System;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Local
{
    public sealed partial class OnlineRoom
    {
        CancellationTokenSource admissionCancel;
        OnlineAuthorityState admitted=>authority?.Last;
        bool admissionPending,authorityStarted,applicationSuspended,awaitingAuthority,startAckSent,transportUnusable;
        public bool AdmissionPending=>admissionPending||casualPending;
        public bool AdmissionAwaitingServer=>startAckSent&&!authorityStarted;
        public OnlineServerResult LastServerResult {get;private set;}
        public int LastServerLocalSeat {get;private set;}
        public event Action<OnlineServerResult> ServerResultReceived;

        async Task BeginMatchAdmission(bool notifyPeer,CancellationToken cancel=default)
        {
            if(Mode!=OnlineRoomMode.Authoritative||admissionPending||authority!=null||match.IsOnline||!Active||!HasOpponent)return;
            cancel.ThrowIfCancellationRequested();int attempt=generation;
            if(!await ServiceEntryGuard.VerifyAsync()||destroyed||attempt!=generation)return;
            var source=OnlineMatchAdmission.ReservationSource;
            if(source==null||!AuthorityConfigured)
            {SetErrorStatus(OnlineMatchAdmission.Text("Las partidas online esperan la conexión con el servidor de partidas.","Online matches are awaiting a connection to the match server."),false);return;}
            var identity=await Accounts.EronyaOnlineUgsSession.OpenAsync(cancel);
            var reservation=await source.ResolveAsync(Code,Protocol,AuthorityCatalogueHashProvider(match.Config),cancel);
            cancel.ThrowIfCancellationRequested();if(attempt!=generation||destroyed)return;
            if(notifyPeer)Send(new Packet{kind="admission",protocol=Protocol,balance=balance,preparationProtocol=OnlinePreparationCommit.Version});
            AuthoritySessionTask=RunAuthoritativeMatchAsync(reservation,identity,IsHost?selectedMap:opponent.map,IsHost?opponent.map:selectedMap,cancel);
        }
        // Relay welcome/reveal/result are presentation compatibility only.
        void ReceiveAdmissionWelcome(Packet packet) { }
        bool TryQueueAdmissionPacket(Packet packet,int bytes)=>authority!=null;
        void FlushAdmissionPackets() { }
        public bool AwaitingResultDismissal {get;private set;}
        public void DismissServerResult()
        {
            if(!AwaitingResultDismissal)return;
            AwaitingResultDismissal=false;
            DisconnectRoom();
        }
        void PresentServerResult(OnlineServerResult result)
        {
            LastServerResult=result;LastServerLocalSeat=admitted?.LocalSeat??-1;
            // Keep the final board and both immutable appearance sets mounted.
            // A finished reservation needs neither presence nor more requests.
            if(match!=null&&match.IsOnline&&match.AuthorityControlled&&match.Phase==MatchPhase.MatchResult&&
                authorityReservation!=null&&authorityReservation.MatchId==result.matchId&&
                authorityReservation.Epoch==result.epoch&&ServerResultReceived!=null)
            {
                AwaitingResultDismissal=true;
                authority?.Suspend();
                MatchEntryLoadingScreen.Current?.Dismiss();
                ServerResultReceived.Invoke(result);
                return;
            }
            CancelMatchAdmission();Leave();
            SetStatus(result.winnerId==null?OnlineMatchAdmission.Text("Partida finalizada sin resultado competitivo.","Match finished with no competitive result."):
                OnlineMatchAdmission.Text("Partida finalizada. El servidor ha registrado el resultado.","Match finished. The server has recorded the result."));
            ServerResultReceived?.Invoke(result);
        }
        bool AwaitServerAfterConnectionFailure()
        {
            // Relay is optional after admission; peer failure cannot stop WSS.
            if(authority==null)return false;
            deadline=0;return true;
        }
        void StopLocalAuthorityPresence()
        {
            if(authority!=null){deadline=0;return;}
            transportUnusable=true;
        }
        void CancelMatchAdmission()
        {
            AwaitingResultDismissal=false;
            admissionCancel?.Cancel();admissionCancel?.Dispose();admissionCancel=null;
            authority?.Dispose();authority=null;
            authorityReplay?.Dispose();authorityReplay=null;authorityDraft=null;
            authorityReservation=null;authorityProposal=null;authorityPlayerId=null;
            authorityProposalRound=authorityPendingRound=0;authorityWithdrawRequested=authoritySealRequested=false;
            if(match!=null&&match.OnlineAdmissionPrepared)match.DiscardPreparedOnlineMatch();
            admissionPending=authorityStarted=awaitingAuthority=startAckSent=transportUnusable=false;Busy=false;
            MatchEntryLoadingScreen.Current?.Dismiss();
        }
    }
}
