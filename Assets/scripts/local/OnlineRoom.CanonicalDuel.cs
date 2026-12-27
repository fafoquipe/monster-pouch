using System;
using System.Threading;
using System.Threading.Tasks;

namespace MonsterPouch.Local
{
    public sealed partial class OnlineRoom
    {
        OnlineCanonicalDuelSession canonicalDuel;
        CancellationTokenSource canonicalLifetime;
        Task canonicalSearchTask;
        bool canonicalCancelRequested;
        readonly SemaphoreSlim canonicalPollWake=new SemaphoreSlim(0,1);
        public OnlineCanonicalEntryTrace CanonicalEntryTrace{get;private set;}
        public event Action<OnlineCanonicalEntryMark> CanonicalEntryMarked;
        OnlineCanonicalLatencyProbe menuLatency;
        public void InvalidateCanonicalEntryPreparation()
        {
            menuLatency?.Dispose();menuLatency=null;
            canonicalDuel?.InvalidatePreparedEntry();
        }
        // Single batch of unauthenticated pings. No ticket, roster or user
        // state is carried between opening the mode selector and a battle.
        internal async void PrimeDuelLatency(bool refreshForTap=false)
        {
            if(destroyed||canonicalDuel!=null||(!refreshForTap&&menuLatency!=null))return;
            // A long lobby stay can leave an expired batch in menuLatency. Reuse
            // the sampler at the tap, overlapping only PUBLIC probes with auth
            // and recovery. Its TTL, generation and single-flight guard still apply.
            var probe=menuLatency??(menuLatency=new OnlineCanonicalLatencyProbe(OnlineAuthorityRelease.Endpoint,OnlineAuthorityRelease.Protocol,
                OnlineAuthorityRelease.CatalogueSha256,OnlineAuthorityRelease.Rules));
            try {await probe.MeasurePreparedAsync();}
            catch(Exception)
            {
                if(menuLatency==probe){menuLatency=null;probe.Dispose();}
                // A failed hint cannot open admission. The session probes again.
            }
        }
        internal OnlineCanonicalLatencyProbe TakeDuelLatency()
        {
            var probe=menuLatency;menuLatency=null;return probe;
        }
        public bool CanonicalDuelPending=>canonicalSearchTask!=null&&!canonicalSearchTask.IsCompleted;
        public bool CanonicalDuelSelected{get;private set;}
        public OnlineCanonicalProfile CanonicalProfile{get;private set;}
        public event Action<OnlineCanonicalProfile> CanonicalProfileReceived;
        // Assigned by the actual application root. Tests can supply a session with
        // explicit transport doubles; the release root uses existing UGS identity.
        public Func<CancellationToken,Task<OnlineCanonicalDuelSession>> CanonicalSessionFactory{get;set;}

        public Task SearchCanonicalDuel(string selectedMonster,string[] selectedWhelps,string rosterOwner=null,bool preferSaved=false)
        {
            if(CanonicalDuelPending)return canonicalSearchTask;
            if(destroyed||Active||Busy||(DuelPending&&!CanonicalDuelSelected)||match==null||match.IsOnline||match.Phase!=MonsterPouch.Gameplay.Match.MatchPhase.Menu)return Task.CompletedTask;
            if(CanonicalSessionFactory==null||!AuthorityConfigured)throw new InvalidOperationException("canonical-entry-unconfigured");
            CanonicalDuelSelected=true;AutomaticDuel=true;DuelPending=true;Busy=true;DuelState=AutomaticDuelState.Searching;
            DuelFailureCode=null;
            if(canonicalLifetime==null)canonicalLifetime=new CancellationTokenSource();
            var frozen=selectedWhelps==null?null:(string[])selectedWhelps.Clone();
            CanonicalEntryTrace=new OnlineCanonicalEntryTrace();
            CanonicalEntryTrace.Marked+=mark=>CanonicalEntryMarked?.Invoke(mark);
            CanonicalEntryTrace.Mark(OnlineCanonicalEntryStage.Tap);
            canonicalSearchTask=RunCanonicalSearch(selectedMonster,frozen,rosterOwner,preferSaved,canonicalLifetime.Token);
            return canonicalSearchTask;
        }
        async Task RunCanonicalSearch(string selectedMonster,string[] selectedWhelps,string rosterOwner,bool preferSaved,CancellationToken cancel)
        {
            bool completed=false;
            try
            {
                SetStatus(OnlineMatchAdmission.Text("Comprobando tu partida…","Checking your match…"));
                if(canonicalDuel==null)
                {
                    cancel.ThrowIfCancellationRequested();
                    canonicalDuel=await CanonicalEntryTrace.MeasureAsync(OnlineCanonicalEntryStage.Authentication,()=>CanonicalSessionFactory(cancel));
                    canonicalDuel.RosterOwner=rosterOwner;
                    canonicalDuel.ProfileAvatar=ProfileAvatarProvider?.Invoke();
                    canonicalDuel.PreferSavedRoster=preferSaved;
                    cancel.ThrowIfCancellationRequested();
                }
                canonicalDuel.EntryTrace=CanonicalEntryTrace;
                if(canonicalCancelRequested)canonicalDuel.RequestCancellation();
                var state=await canonicalDuel.BeginOrRecoverAsync(selectedMonster,selectedWhelps,cancel);
                ObserveCanonicalProfile();
                float pulseAt=UnityEngine.Time.realtimeSinceStartup+20;
                int polls=0;
                bool observedWaiting=false;
                while(!destroyed)
                {
                    cancel.ThrowIfCancellationRequested();
                    if(state.State=="reserved")
                    {
                        CanonicalEntryTrace.Mark(OnlineCanonicalEntryStage.Reservation);
                        DuelState=AutomaticDuelState.Matched;DuelPending=false;Busy=false;
                        SetStatus(OnlineMatchAdmission.Text("Rival encontrado. Preparando partida…","Opponent found. Preparing match…"));
                        // Cosmetic maps are fixed until a canonical map entitlement
                        // is supplied. No local paid entitlement becomes authority.
                        await RunAuthoritativeMatchAsync(state.Reservation,canonicalDuel.Identity,"classic","classic",cancel);
                        completed=true;return;
                    }
                    if(state.State=="left"&&canonicalDuel.CancellationRequested){completed=true;return;}
                    if(state.State!="waiting")throw new InvalidOperationException("canonical-search-expired");
                    DuelState=canonicalDuel.CancellationRequested?AutomaticDuelState.Cancelling:AutomaticDuelState.Searching;
                    SetStatus(OnlineMatchAdmission.Text("Esperando rival…","Waiting for an opponent…"));
                    if(!observedWaiting){observedWaiting=true;CanonicalEntryTrace.Mark(OnlineCanonicalEntryStage.Waiting);}
                    await OnlineCanonicalSearchCadence.WaitAsync(polls,canonicalPollWake,cancel);
                    bool heartbeat=UnityEngine.Time.realtimeSinceStartup>=pulseAt;
                    state=await canonicalDuel.PollAsync(heartbeat,cancel);
                    polls++;
                    if(heartbeat)pulseAt=UnityEngine.Time.realtimeSinceStartup+20;
                }
            }
            catch(OperationCanceledException) when(cancel.IsCancellationRequested){}
            catch(Exception error)
            {
                // Keep the same session and pending requests for retry. Never
                // infer that a timeout cancelled a search or lost a match.
                DuelFailureCode=CanonicalFailureCode(error);
                if(RequiresPlayGamesLink(DuelFailureCode))
                {
                    // A rejected initial challenge created no ticket. Do not switch identity
                    // when a previous activation, reservation or write still needs recovery.
                    if(CanOfferPlayGamesLink(DuelFailureCode,canonicalDuel?.HasPendingQueueRequest==true,canonicalDuel?.State))
                    {
                        canonicalDuel?.Dispose();canonicalDuel=null;
                        canonicalCancelRequested=false;
                    }
                    else DuelFailureCode="account-unavailable";
                }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                // No tokens, player IDs, response bodies or exception messages.
                UnityEngine.Debug.LogWarning("[EronyaEntry] "+error.GetType().Name+" "+DuelFailureCode);
#endif
                if(canonicalDuel!=null&&!canonicalDuel.HasPendingQueueRequest&&
                    (RequiresProgressTransfer(DuelFailureCode)||RequiresTeamReview(DuelFailureCode)))
                {canonicalDuel.Dispose();canonicalDuel=null;}
                DuelState=AutomaticDuelState.Failed;DuelPending=canonicalDuel!=null;Busy=false;
                SetErrorStatus(CanonicalFailureText(DuelFailureCode),false);
            }
            finally
            {
                if(completed||destroyed)
                {
                    canonicalDuel?.Dispose();canonicalDuel=null;
                    canonicalLifetime?.Dispose();canonicalLifetime=null;
                    canonicalCancelRequested=false;
                    DuelState=AutomaticDuelState.Idle;DuelPending=false;Busy=false;
                }
                if(!destroyed)Changed?.Invoke();
            }
        }
        public void CancelCanonicalDuel()
        {
            if(!CanonicalDuelSelected)return;
            if(canonicalDuel==null&&!CanonicalDuelPending)
            {canonicalCancelRequested=false;DuelState=AutomaticDuelState.Idle;DuelPending=false;Busy=false;Changed?.Invoke();return;}
            canonicalCancelRequested=true;canonicalDuel?.RequestCancellation();
            try{canonicalPollWake.Release();}catch(SemaphoreFullException){} // Coalesce simultaneous cancel taps.
            if(authority!=null)return; // A committed match cannot be erased by a search cancel.
            if(CanonicalDuelPending){DuelState=AutomaticDuelState.Cancelling;SetStatus(OnlineMatchAdmission.Text("Confirmando cancelación…","Confirming cancellation…"));return;}
            if(canonicalDuel!=null)
            {
                // Retry performs exact pending mutations before a confirmed leave.
                _=SearchCanonicalDuel(null,null);
            }
        }
        public async Task RefreshCanonicalResult(OnlineServerResult result,CancellationToken cancel)
        {
            if(canonicalDuel==null)throw new InvalidOperationException("canonical-session-required");
            await canonicalDuel.RefreshResultAsync(result,cancel);
            ObserveCanonicalProfile();
        }
        void ObserveCanonicalProfile()
        {
            if(canonicalDuel?.Profile==null)return;
            CanonicalProfile=canonicalDuel.Profile;CanonicalProfileReceived?.Invoke(CanonicalProfile);
        }
        static string CanonicalFailureCode(Exception error)=>error is OnlineCanonicalProfileFault p?p.Code:
            error is OnlineCanonicalQueueFault q?q.Code:
            error is ArgumentException && error.Message=="owned-complete-canonical-loadout-required"?"unowned_or_invalid_loadout":
            error is InvalidOperationException && (error.Message=="authoritative-catalogue-mismatch"||error.Message=="authoritative-status-catalogue-mismatch")?"catalogue-unavailable":
            error is Accounts.EronyaAccountException a&&a.Code=="online-authentication-required"?"play_games_link_required":
            error is Accounts.EronyaAccountException?"account-unavailable":"connection-unavailable";
        internal static bool RequiresPlayGamesLink(string code)=>code=="play_games_link_required";
        internal static bool CanOfferPlayGamesLink(string code,bool pending,OnlineCanonicalQueueState state)=>
            RequiresPlayGamesLink(code)&&!pending&&(state==null||(state.State=="left"&&state.ActivationId==null&&state.MatchId==null));
        internal static bool RequiresTeamReview(string code)=>
            code=="incomplete_loadout"||code=="unowned_or_invalid_loadout"||code=="canonical_loadout_required"||
            code=="invalid_skin_selection"||code=="skin_not_owned"||code=="roster_account_changed";
        public static bool RequiresProgressTransfer(string code) =>
            code == "canonical_migration_required" || code == "canonical_profile_migration_required";
        public static string CanonicalFailureText(string code)
        {
            if(RequiresPlayGamesLink(code))return OnlineMatchAdmission.Text(
                "Vincula Play Juegos. Tu progreso de invitado queda aparte.","Link Play Games to play. Guest progress stays separate.");
            if(RequiresProgressTransfer(code))return OnlineMatchAdmission.Text(
                "Para jugar duelos, falta transferir tu progreso. Tu partida sigue guardada en este dispositivo.","Duels require a progress transfer. Your game is still saved on this device.");
            if(code=="catalogue-unavailable")return OnlineMatchAdmission.Text(
                "Las reglas de esta versión no coinciden con las de Duelo. Reinicia el juego y comprueba las actualizaciones.",
                "This version does not match the Duel rules. Restart the game and check for updates.");
            if(code=="account-unavailable")return OnlineMatchAdmission.Text(
                "No se pudo recuperar tu sesión. Revisa tu cuenta antes de entrar en Duelo.","Could not restore your session. Check your account before entering Duel.");
            if(code=="skin_not_owned"||code=="invalid_skin_selection")return OnlineMatchAdmission.Text(
                "Elige un aspecto de tu colección online.","Select a skin from your online collection.");
            if(RequiresTeamReview(code))return OnlineMatchAdmission.Text(
                "Revisa tu equipo: debe estar disponible en tu colección del servidor.","Check your team: it must be available in your server collection.");
            if(code=="invalid_latency")return OnlineMatchAdmission.Text("La conexión tiene demasiado retraso. Intenta con otra red.","The connection is too slow. Try another network.");
            return OnlineMatchAdmission.Text("No se pudo confirmar la conexión. Reintenta para recuperar la búsqueda o confirmar su cancelación.",
                "The connection could not be confirmed. Retry to recover the search or confirm its cancellation.");
        }
        void DisposeCanonicalDuel()
        {InvalidateCanonicalEntryPreparation();canonicalLifetime?.Cancel();canonicalDuel?.Dispose();canonicalDuel=null;CanonicalProfile=null;}
    }
}
