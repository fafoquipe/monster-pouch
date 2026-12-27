using System;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace MonsterPouch.Local
{
    public sealed partial class OnlineRoom
    {
        OnlineAuthorityClient authority;
        OnlineAuthorityReplay authorityReplay;
        // Character is already resolved through Match.SummonerCharacterId by the UI.
        // Both local and rival use the same frozen server snapshot, including base.
        public CharacterSkin VerifiedCharacterSkin(BoardSide side,string ownerCharacterId) =>
            authorityReplay?.CharacterSkins.ForBoardSide(side,ownerCharacterId);
        OnlineAuthorityDraft authorityDraft;
        OnlineMatchReservation authorityReservation;
        PreparationCommand authorityProposal;
        int authorityProposalRound,authorityPendingRound;
        bool authoritySealRequested,authorityWithdrawRequested;
        string authorityBlueMap="classic",authorityRedMap="classic";
        float authorityNextRefresh;
        readonly SemaphoreSlim commandWake=new SemaphoreSlim(0,1);
        void WakeCommandLoop()
        {
            try{commandWake.Release();}catch(SemaphoreFullException){}
        }
        // Root supplies the build's frozen catalogue fingerprint and canonical
        // progress reload. Missing integration keeps competitive admission closed.
        public Func<MatchConfig,string> AuthorityCatalogueHashProvider {get;set;}
        public Func<OnlineServerResult,CancellationToken,Task> CanonicalProgressRefresher {get;set;}
        public Task AuthoritySessionTask {get;private set;}
        public bool AuthorityConfigured=>AuthorityCatalogueHashProvider!=null&&CanonicalProgressRefresher!=null;

        // Explicit entry point for canonical matchmaking/resume. Does not require a
        // Relay peer; reservation and identity come from root's existing providers.
        // The returned task owns and awaits the entire lifecycle, until completion/cancel.
        public Task RunAuthoritativeMatchAsync(OnlineMatchReservation reservation,IOnlineMatchResolverIdentity identity,
            string blueMap="classic",string redMap="classic",CancellationToken cancel=default)
        {
            if(destroyed||admissionPending||authority!=null||match==null||match.IsOnline||!AuthorityConfigured||
                !MatchController.ValidOnlineMap(blueMap)||!MatchController.ValidOnlineMap(redMap)||
                identity==null||reservation==null||AuthorityCatalogueHashProvider(match.Config)!=reservation.Content)
                throw new InvalidOperationException("authority-integration-unavailable");
            Mode=OnlineRoomMode.Authoritative;admissionPending=true;Busy=true;LastServerResult=null;
            authorityReservation=reservation;authorityBlueMap=blueMap;authorityRedMap=redMap;
            admissionCancel=CancellationTokenSource.CreateLinkedTokenSource(cancel);
            authority=new OnlineAuthorityClient(reservation,identity);
            authorityPlayerId=identity.PlayerId;
            MatchEntryLoadingScreen.Show(OnlineMatchAdmission.Text("Preparando la partida con el servidor…","Preparing the match with the server…"));
            AuthoritySessionTask=RunAuthoritySessionAsync(admissionCancel.Token);return AuthoritySessionTask;
        }
        async Task RunAuthoritySessionAsync(CancellationToken cancel)
        {
            var ownedSession=authority;
            bool needConnection=true,viewPrepared=false,readySent=false;
            try {
            while(!cancel.IsCancellationRequested&&!destroyed&&authority!=null)
            {
                try
                {
                    if(applicationSuspended){await Task.Delay(250,cancel);continue;}
                    if(needConnection||(!authority.HasSettledPlayback&&!authority.Connected))
                    {
                        CanonicalEntryTrace?.Mark(OnlineCanonicalEntryStage.Socket,OnlineCanonicalEntryMarkKind.Started);
                        try{await authority.ConnectAsync(cancel);}
                        catch{CanonicalEntryTrace?.Mark(OnlineCanonicalEntryStage.Socket,OnlineCanonicalEntryMarkKind.Failed);throw;}
                        CanonicalEntryTrace?.Mark(OnlineCanonicalEntryStage.Socket,OnlineCanonicalEntryMarkKind.Completed);
                        needConnection=false;
                        if(authority.HasPending)
                        {
                            if(authorityPendingRound>0)await authority.RecoverDraftAsync(authorityPendingRound,cancel);
                            if(authority.HasPending)await authority.RetryPendingAsync(cancel);
                        }
                        if(authorityPendingRound>0&&authorityReplay!=null)
                        {await RecoverAuthorityDraftAsync(authorityPendingRound,cancel);authorityPendingRound=0;}
                        else if(match.AuthorityControlled&&match.Phase==MatchPhase.Preparation)authorityDraft=null;
                        // Account/generation is revalidated by the transport after
                        // every await. A new WSS gets fresh authenticated presence.
                        if(authority.Last.Phase=="active"||authority.Last.Phase=="recovering")await authority.ReconnectPresenceAsync(cancel);
                        authorityNextRefresh=0;
                    }
                    var state=authority.Last;
                    if(state.ArchivedReceipt)
                    {
                        if(await TryPresentAuthorityResultAsync(cancel))return;
                        await Task.Delay(1000,cancel);continue;
                    }
                    if(authorityReplay==null)
                    {
                        var bootstrap=await authority.ReadBootstrapAsync(cancel);
                        authorityReplay=new OnlineAuthorityReplay(match.Config,authorityReservation,bootstrap,AuthorityCatalogueHashProvider(match.Config));
                        Require(authorityReplay.Users[state.LocalSeat]=="ugs:"+authorityIdentityId());
                        sharedMatchId=authorityReservation.MatchId;SharedMatchSeed=authorityReplay.Seed;publishedMatchId=null;
                    }
                    if(!viewPrepared)
                    {
                        Require(match.InstallAuthorityPreparation(authorityReplay.EmptyPreparation(),0,0,authorityReplay.Seed,
                            state.LocalBoardSide,sharedMatchId,authorityBlueMap,authorityRedMap,true));
                        viewPrepared=true;
                        // Admission placeholder only; the real draft is recovered after server activation.
                        int frame=Time.frameCount;
                        while(Time.frameCount<frame+2){await Task.Delay(15,cancel);}
                        Canvas.ForceUpdateCanvases();
                    }
                    if(state.Phase=="loading"&&state.Available&&!readySent)
                    {await authority.ReadyAsync(cancel);readySent=true;state=authority.Last;}
                    if(state.Phase=="armed"&&state.Available)
                    {startAckSent=true;await authority.AcknowledgeAsync(cancel);state=authority.Last;}
                    if(state.Phase=="active"||state.Phase=="finished")
                    {
                        authorityStarted=true;admissionPending=false;Busy=false;
                        await SynchronizeAuthorityPlaybackAsync(cancel);
                        TickAuthorityView();
                        if(await TryPresentAuthorityResultAsync(cancel))return;
                        if(state.Phase=="active"&&state.Available)
                        {
                            await CompleteAuthorityIntroductionIfPresentedAsync(cancel);
                            if(authorityProposal!=null)
                            {
                                var command=authorityProposal;int round=authorityProposalRound;authorityProposal=null;
                                authorityPendingRound=round;
#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
                                double qa14Receipt=UnityEngine.Time.realtimeSinceStartupAsDouble;
#endif
                                var receipt=await authority.SubmitCommandAsync(round,command,cancel);
#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
                                UnityEngine.Debug.LogFormat(UnityEngine.LogType.Log,UnityEngine.LogOption.NoStacktrace,null,"[EronyaQA] Receipt {0}ms",
                                    (int)((UnityEngine.Time.realtimeSinceStartupAsDouble-qa14Receipt)*1000));
#endif
                                // A verified sequence and tick are enough to project one
                                // contiguous command. Fetch the journal only on a gap.
                                var next=AppendConfirmedDraft(authorityDraft,authority.Last.LocalSeat,round,command,receipt);
                                if(next==null)await RecoverAuthorityDraftAsync(round,cancel);
                                else await ApplyAuthorityDraftAsync(next,cancel);
                                authorityPendingRound=0;
                            }
                            if(authorityWithdrawRequested && match.Phase==MatchPhase.Preparation &&
                                authorityDraft?.Sealed==true && authorityDraft.Round==match.Round && state.Round==match.Round)
                            {
                                authorityPendingRound=match.Round;
                                await authority.WithdrawJournalAsync(match.Round,cancel);
                                authorityWithdrawRequested=false;
                                await RecoverAuthorityDraftAsync(match.Round,cancel);
                                authorityPendingRound=0;authorityNextRefresh=0;
                            }
                            if((authoritySealRequested||match.AuthorityControlled&&match.Phase==MatchPhase.Preparation&&match.OnlinePhaseTicks>=4000)&&
                                authorityDraft!=null&&!authorityDraft.Sealed&&authorityDraft.Round==match.Round&&!authority.HasPending&&authorityProposal==null)
                            {
                                authorityPendingRound=authorityDraft.Round;
                                await authority.SealJournalAsync(authorityDraft.Round,cancel);
                                await RecoverAuthorityDraftAsync(authorityDraft.Round,cancel);
                                authorityPendingRound=0;authoritySealRequested=false;authorityNextRefresh=0;
                            }
                        }
                    }
                    // Keep the presentation and canonical refresh barriers above.
                    // A settled match has no remaining presence or status deadline.
                    if(authority.HasSettledPlayback){await commandWake.WaitAsync(100,cancel);continue;}
                    // WSS ping owns presence (25 s), status normally 20 s. Only
                    // bounded preparation/start/verification barriers poll faster.
                    await authority.PumpAsync(cancel);
                    bool introBarrier=state.Phase=="active"&&state.Round>1&&!state.RoundOpenedAt.HasValue;
                    bool barrier=introBarrier||!authorityStarted||authorityDraft?.Sealed==true||match.Phase==MatchPhase.RoundResult||match.Phase==MatchPhase.MatchResult||state.Phase=="recovering";
                    if(barrier&&Time.realtimeSinceStartup>=authorityNextRefresh)
                    {await authority.RefreshAsync(cancel);authorityNextRefresh=Time.realtimeSinceStartup+(introBarrier ? .5f : 1f);}
                    await commandWake.WaitAsync(100,cancel);
                }
                catch(OperationCanceledException) when(cancel.IsCancellationRequested){return;}
                catch(OperationCanceledException)
                {needConnection=true;await Task.Delay(250,cancel);}
                catch(OnlineAuthorityFault error) when(!authority.HasPending&&(error.Code=="preparation_commands_closed"||error.Code=="preparation_not_open"||error.Code=="journal_already_sealed"||error.Code=="preparation_committed"||error.Code=="journal_not_sealed"||error.Code=="stale_round"||error.Status==400||error.Status==413||error.Status==422))
                {
                    // Explicit rejection before mutation is recoverable. Do not
                    // manufacture an acknowledgement or consume a new sequence.
                    authorityProposal=null;authorityWithdrawRequested=false;authoritySealRequested=false;
                    if(authorityPendingRound>0)
                    {
                        try {await RecoverAuthorityDraftAsync(authorityPendingRound,cancel);authorityPendingRound=0;}
                        catch(OperationCanceledException) when(cancel.IsCancellationRequested){return;}
                        catch {needConnection=true;}
                    }
                    authorityNextRefresh=0;await Task.Delay(250,cancel);
                }
                catch(Exception)
                {
                    // Fail closed on unavailable, identity change or mismatch. The
                    // same match remains reserved; no client loss/reward/new search.
                    awaitingAuthority=true;needConnection=true;
                    if(match.AuthorityControlled)match.SetAuthorityAvailability(true,false,match.OnlinePhaseTicks);
                    MatchEntryLoadingScreen.Show(OnlineMatchAdmission.Text("Comprobando la continuidad de la partida con el servidor…","Checking match continuity with the server…"));
                    await Task.Delay(1000,cancel);
                }
            }
            }
            finally
            {
                if(ReferenceEquals(authority,ownedSession)&&cancel.IsCancellationRequested)
                {CancelMatchAdmission();if(match!=null&&match.IsOnline)match.Menu();}
            }
        }
        // Shared by the live session and its native integration regression.
        // The UI releases RoundIntroductionPending only after the banner exits.
        async Task CompleteAuthorityIntroductionIfPresentedAsync(CancellationToken cancel)
        {
            if(authority==null||authority.Last==null||authority.Last.Phase!="active"||!authority.Last.Available||
                match.Phase!=MatchPhase.Preparation||match.Round<=1||match.RoundIntroductionPending||match.RoundTransitionPending||
                authorityDraft==null||authorityDraft.Round!=match.Round||authorityDraft.Sealed||
                authority.Last.RoundOpenedAt.HasValue||authority.RoundIntroductionConfirmed(match.Round)||authority.HasPending)return;
            authorityPendingRound=match.Round;
            await authority.CompleteRoundIntroductionAsync(match.Round,cancel);
            authorityPendingRound=0;authorityNextRefresh=0;TickAuthorityView();
        }
        OnlineCanonicalEntryTrace authorityPresentedTrace;
        void FadeAuthorityPreparedView()
        {
            var screen=MatchEntryLoadingScreen.Current;
            if(screen==null)return;
            var trace=CanonicalEntryTrace;
            if(trace!=null&&!ReferenceEquals(trace,authorityPresentedTrace))
            {
                authorityPresentedTrace=trace;
                // Mark the visible board after the fade, never the EmptyPreparation placeholder.
                screen.PreparedViewPresented+=()=>trace.Mark(OnlineCanonicalEntryStage.BoardReady);
            }
            screen.BeginFadeToPreparedMatch();
        }
        // The frozen resolver identity is recorded independently from peer/Relay.
        string authorityPlayerId;
        string authorityIdentityId()=>authorityPlayerId;
        // Keep the Unity board and actors on the main thread. The stopwatch only
        // schedules rendering opportunities, never combat steps or server deadlines.
        async Task<Bo5PreparationView> VerifyAuthorityRoundAsync(OnlineAuthorityRound material,bool requireResult,
            OnlineAuthorityState snapshot,CancellationToken cancel,double budgetMs=5)
        {
            var session=authority;var verifying=authorityReplay;
            long budget=(long)(Stopwatch.Frequency*budgetMs/1000),start=Stopwatch.GetTimestamp();
#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
            long began=start,active=0,peak=0;int slices=0;
#endif
            try
            {
                cancel.ThrowIfCancellationRequested();
                session.VerifyPlaybackSession(snapshot);
                foreach(var view in verifying.AcceptBatches(material,requireResult,cancel))
                {
                    long end=Stopwatch.GetTimestamp(),ticks=end-start;
                    if(view==null&&ticks<budget)continue;
#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
                    active+=ticks;peak=Math.Max(peak,ticks);slices++;
                    if(view!=null)
                        Debug.LogFormat(LogType.Log,LogOption.NoStacktrace,null,
                            "[EronyaQA] RoundReplay {0}ms active={1:F1}ms peak={2:F1}ms slices={3}",
                            (end-began)*1000/Stopwatch.Frequency,active*1000d/Stopwatch.Frequency,peak*1000d/Stopwatch.Frequency,slices);
#endif
                    if(view!=null)return view;
#if UNITY_EDITOR
                    // EditMode has no running player clock.
                    if(!Application.isPlaying)await Task.Yield();
                    else
#endif
                        await Awaitable.NextFrameAsync();
                    cancel.ThrowIfCancellationRequested();
                    if(destroyed||applicationSuspended||!ReferenceEquals(session,authority)||!ReferenceEquals(verifying,authorityReplay))
                        throw new OperationCanceledException("authority-session-retired");
                    session.VerifyPlaybackSession(snapshot);
                    start=Stopwatch.GetTimestamp();
                }
                throw new InvalidOperationException("authority-view-required");
            }
            catch
            {
                // A failed or retired iterator cannot be reused. Reconnect must
                // reauthenticate, load the bootstrap and verify the sealed prefix.
                if(!cancel.IsCancellationRequested&&ReferenceEquals(session,authority)&&ReferenceEquals(verifying,authorityReplay))
                {
                    awaitingAuthority=true;authorityReplay=null;authorityDraft=null;
                    if(match.AuthorityControlled)match.SetAuthorityAvailability(true,false,match.OnlinePhaseTicks);
                    verifying.Dispose();
                }
                throw;
            }
        }
        async Task SynchronizeAuthorityPlaybackAsync(CancellationToken cancel)
        {
            var state=authority.Last;int last=state.RoundResult?.Round??0;
            RestoreVerifiedPlaybackConnection(state);
            while(authorityReplay.NextRound<=last)
            {
                int round=authorityReplay.NextRound,bw=authorityReplay.BlueWins,rw=authorityReplay.RedWins;
                if(match.AuthorityControlled&&match.IsOnline&&round>match.Round&&
                    (match.Phase==MatchPhase.Combat||(match.Phase==MatchPhase.RoundResult||match.Phase==MatchPhase.MatchResult)&&!match.AuthorityPresentationComplete||match.RoundTransitionPending))return;
                var material=await authority.ReadRoundAsync(round,cancel);
                var view=await VerifyAuthorityRoundAsync(material,round==last,state,cancel);
                cancel.ThrowIfCancellationRequested();
                if(round==last)
                {
                    LastVerifiedRound=round;LastVerifiedDigest=authorityReplay.LastReceipt.ReceiptHash;
                    bool elapsed=state.LastTiming!=null&&authority.EstimatedServerNow>=state.LastTiming.OpensAt;
                    // Cold recovery may skip an already elapsed historical visual,
                    // after replaying it canonically. Terminal/live presentation stays.
                    bool play=state.Result!=null||!elapsed||match.IsOnline&&match.Round==round;
                    if(play)
                    {
                        Require(await match.TransitionAuthorityPreparationAsync(view,bw,rw,authorityReplay.Seed,state.LocalBoardSide,sharedMatchId,authorityBlueMap,authorityRedMap,cancel));
                        Require(match.StartAuthorityCombat(round));
                        authorityDraft=null;authorityWithdrawRequested=authoritySealRequested=false;authorityProposal=null;
                        awaitingAuthority=false;FadeAuthorityPreparedView();return;
                    }
                }
                await Task.Yield();cancel.ThrowIfCancellationRequested();
            }
            if(authorityReplay.Complete)return;
            int current=state.Round??1;
            if(authorityReplay.NextRound!=current)return;
            if(match.IsOnline&&(match.Phase==MatchPhase.Combat||
                (match.Phase==MatchPhase.RoundResult||match.Phase==MatchPhase.MatchResult)&&!match.AuthorityPresentationComplete))return;
            if(authorityDraft==null||authorityDraft.Round!=current)
            {
                // Recover even an empty draft BEFORE the first proposal. Lost old
                // round pending is resolved first by the connection branch.
                await RecoverAuthorityDraftAsync(current,cancel);
            }
            if(match.OnlineAdmissionPrepared)Require(match.CommitPreparedOnlineMatch());
            awaitingAuthority=false;FadeAuthorityPreparedView();
        }
        void RestoreVerifiedPlaybackConnection(OnlineAuthorityState state)
        {
            // Called after Connect/reconnect has authenticated a fresh snapshot.
            // Resume the visual of an ALREADY accepted round before the barriers
            // below return for an ongoing combat or a complete BO5 replay.
            if(!awaitingAuthority||applicationSuspended||state==null||authorityReservation==null||
                state.MatchId!=authorityReservation.MatchId||state.Epoch!=authorityReservation.Epoch||
                state.Phase!="active"&&state.Phase!="finished"||!state.Available&&state.Phase!="finished"||
                !match.AuthorityControlled||!match.IsOnline||LastVerifiedRound!=match.Round||string.IsNullOrEmpty(LastVerifiedDigest)||
                match.Phase!=MatchPhase.Combat&&match.Phase!=MatchPhase.RoundResult&&match.Phase!=MatchPhase.MatchResult)return;
            awaitingAuthority=false;
            match.SetAuthorityAvailability(false,false,match.OnlinePhaseTicks);
            FadeAuthorityPreparedView();
        }
        int AuthorityDraftTicks(OnlineAuthorityDraft draft)
        {
            if(draft.Sealed)return draft.PreparationTicks.Value;
            long opened=draft.RoundOpenedAt??authority.Last.RoundOpenedAt??authority.EstimatedServerNow;
            return (int)Math.Max(0,Math.Min(12000,(authority.EstimatedServerNow-opened)/10));
        }
        async Task RecoverAuthorityDraftAsync(int round,CancellationToken cancel)
        {
            var draft=await authority.RecoverDraftAsync(round,cancel);
            await ApplyAuthorityDraftAsync(draft,cancel);
        }
        // The server receipt is for this exact immutable request. This copy is
        // exclusively for the local view. SealJournal still uses the client's
        // acknowledged command log and final play uses the two verified journals.
        static OnlineAuthorityDraft AppendConfirmedDraft(OnlineAuthorityDraft prior,int seat,int round,
            PreparationCommand command,OnlineAuthorityCommandReceipt ack)
        {
            if(prior==null||ack==null||command==null||prior.Sealed||round!=prior.Round||seat!=prior.Side||
                prior.Commands==null||prior.Sequences==null||prior.CommandTicks==null||prior.CommandJson==null||
                ack.RawIndex!=prior.Commands.Length||ack.RawIndex!=prior.CommandTicks.Length||
                ack.RawIndex!=prior.Sequences.Length||ack.RawIndex!=prior.CommandJson.Length||
                ack.Sequence<=prior.LastSequence||ack.Tick<0||ack.Tick>=4000||
                ack.RawIndex>0&&ack.Tick<prior.CommandTicks[ack.RawIndex-1])return null;
            return new OnlineAuthorityDraft{Round=round,Side=seat,RoundOpenedAt=prior.RoundOpenedAt,
                LastSequence=ack.Sequence,Commands=AppendDraftValue(prior.Commands,command),
                Sequences=AppendDraftValue(prior.Sequences,ack.Sequence),
                CommandTicks=AppendDraftValue(prior.CommandTicks,ack.Tick),
                CommandJson=AppendDraftValue(prior.CommandJson,OnlineAuthorityProtocol.Command(command))};
        }
        // Keep the previous acknowledged projection immutable, without allocating
        // a singleton array and a Concat iterator for each of its four columns.
        static T[] AppendDraftValue<T>(T[] prior,T value)
        {
            var next=new T[prior.Length+1];
            Array.Copy(prior,next,prior.Length);next[prior.Length]=value;return next;
        }
        async Task ApplyAuthorityDraftAsync(OnlineAuthorityDraft draft,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            int round=draft.Round;
            // A recovered previous sealed journal only resolves delivery. It never
            // overwrites current combat or reconstructs a later round with old input.
            if(round!=authorityReplay.NextRound)return;
            authorityDraft=draft;
#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
            double qa14Draft=UnityEngine.Time.realtimeSinceStartupAsDouble;
#endif
            var view=authorityReplay.Draft(draft,AuthorityDraftTicks(draft),cancel);
#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
            UnityEngine.Debug.LogFormat(UnityEngine.LogType.Log,UnityEngine.LogOption.NoStacktrace,null,"[EronyaQA] Draft {0}ms",
                (int)((UnityEngine.Time.realtimeSinceStartupAsDouble-qa14Draft)*1000));
#endif
            if(!match.RefreshAuthorityDraft(view,authority.Last.LocalBoardSide,sharedMatchId,authorityReplay.Seed))
                Require(await match.TransitionAuthorityPreparationAsync(view,authorityReplay.BlueWins,authorityReplay.RedWins,authorityReplay.Seed,
                    authority.Last.LocalBoardSide,sharedMatchId,authorityBlueMap,authorityRedMap,cancel));
            if(round>1&&authority.Last.Round==round&&!authority.Last.RoundOpenedAt.HasValue&&!draft.Sealed&&
                !authority.RoundIntroductionConfirmed(round)&&!authority.HasPending)
                match.EnsureRoundIntroduction();
            if(draft.Sealed)authoritySealRequested=false;else authorityWithdrawRequested=false;
            match.SetAuthorityJournalSealed(draft.Sealed);match.SetAuthorityCommandPending(false);TickAuthorityView();
        }
        void TickAuthorityView()
        {
            if(authority==null||!match.AuthorityControlled)return;
            var state=authority.Last;if(state==null)return;
            bool frozen=applicationSuspended||awaitingAuthority||state.Phase=="recovering"||!state.Available&&state.Phase!="finished";
            bool open=!frozen&&authority.PreparationOpen&&authorityDraft!=null&&authorityDraft.Round==match.Round&&state.Round==match.Round;
            int ticks=authorityDraft!=null&&authorityDraft.Round==match.Round?AuthorityDraftTicks(authorityDraft):match.OnlinePhaseTicks;
            match.SetAuthorityAvailability(frozen,open,ticks);
            // HUD clock follows server time; sealed economy stays at receipt ticks.
            if(match.Phase!=MatchPhase.Preparation||state.Round!=match.Round||authorityDraft?.Round!=match.Round)return;
            long? opened=authorityDraft.RoundOpenedAt??state.RoundOpenedAt;
            int visible=opened.HasValue?(int)Math.Max(0,Math.Min(4000,(authority.EstimatedServerNow-opened.Value)/10)):0;
            if(!frozen)match.SetAuthorityPreparationCountdown(visible);
        }
        void ProposeAuthorityCommand(PreparationCommand command)
        {
            if(authority==null||authorityProposal!=null||authorityDraft==null||authorityDraft.Sealed)return;
            // Freeze before the lifecycle's next await.
            authorityProposal=new PreparationCommand {kind=command.kind,unit=command.unit,slot=command.slot,index=command.index,x=command.x,y=command.y,bench=command.bench,sourceBench=command.sourceBench};
            authorityProposalRound=match.Round;WakeCommandLoop();
        }
        async Task<bool> TryPresentAuthorityResultAsync(CancellationToken cancel)
        {
            var state=authority.Last;
            if(state.Result==null||!authority.CanPresentResult)return false;
            if(!state.ArchivedReceipt)
            {
                if(state.RoundResult!=null&&(authorityReplay?.LastReceipt==null||authorityReplay.LastReceipt.Round<state.RoundResult.Round))return false;
                if(match.IsOnline&&match.Phase==MatchPhase.Combat)return false;
                if(match.IsOnline&&(match.Phase==MatchPhase.RoundResult||match.Phase==MatchPhase.MatchResult)&&!match.AuthorityPresentationComplete)return false;
            }
            // Baseline comes from the canonical provider. Do not add award deltas to
            // local cups/currency; an old duplicate receipt is safe to refresh again.
            await CanonicalProgressRefresher(state.Result,cancel);cancel.ThrowIfCancellationRequested();
            PresentServerResult(state.Result);return true;
        }
    }
}
