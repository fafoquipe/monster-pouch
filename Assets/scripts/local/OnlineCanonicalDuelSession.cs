using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MonsterPouch.Local
{
    // One account and one search intent. Keep this instance after ambiguous HTTP
    // failures; queue mutations and selection retries retain their original body.
    public sealed class OnlineCanonicalDuelSession:IDisposable
    {
        readonly OnlineCanonicalQueueClient queue;
        readonly OnlineCanonicalProfileClient profiles;
        readonly OnlineCanonicalCatalogue catalogue;
        // null keeps strict explicit selection for non-lobby clients. Empty means
        // the lobby had not received the verified inventory yet when tapped.
        internal string RosterOwner{get;set;}
        internal string ProfileAvatar {get=>queue.ProfileAvatar;set=>queue.ProfileAvatar=LobbyAvatarSelection.PublicIcon(value);}
        internal bool PreferSavedRoster{get;set;}
        OnlineCanonicalLatencyProbe latency;
        internal void AdoptReleaseProbe(OnlineCanonicalLatencyProbe probe)
        {
            if(probe==null)return;
            latency.Dispose();latency=probe;
        }
        readonly SemaphoreSlim serial=new SemaphoreSlim(1,1);
        readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        OnlineCanonicalProfile pendingSelection;
        string monster; string[] whelps; OnlineCharacterSkinChoice[] skins;
        bool cancelRequested,disposed;
        public IOnlineMatchResolverIdentity Identity{get;}
        public OnlineCanonicalProfile Profile=>profiles.Last;
        public OnlineCanonicalQueueState State=>queue.Last;
        public bool CancellationRequested=>cancelRequested;
        public bool HasPendingQueueRequest=>queue.HasPendingRequest;
        public OnlineCanonicalEntryTrace EntryTrace{get;set;}
        public bool CombinedAdmission { get=>queue.CombinedAdmission; set=>queue.CombinedAdmission=value; }
        public Func<Task<bool>> NewAdmissionGuard{get;set;}=()=>Task.FromResult(true);
        public OnlineCanonicalDuelSession(string origin,IOnlineMatchResolverIdentity identity,OnlineCanonicalCatalogue catalogue,
            string protocol,string rules,IOnlineAuthorityTransport transport=null,IOnlineLatencyTransport latencyTransport=null)
        {
            Identity=identity??throw new ArgumentNullException(nameof(identity));
            queue=new OnlineCanonicalQueueClient(origin,identity,protocol,catalogue.Sha256,rules,transport);
            this.catalogue=catalogue;
            profiles=new OnlineCanonicalProfileClient(origin,identity,catalogue,transport);
            latency=new OnlineCanonicalLatencyProbe(origin,protocol,catalogue.Sha256,rules,latencyTransport);
        }
        // Call once on a deliberate menu-entry event with an existing identity.
        // No sign-in, selection, activation, presence renewal or periodic warming.
        public async Task PrepareEntryAsync(CancellationToken cancel=default)
        {
            Guard();await Identity.AccessTokenAsync(cancel);Guard();
            await latency.MeasurePreparedAsync(cancel);
            await Identity.AccessTokenAsync(cancel);Guard();
        }
        // Application root calls on account/network change or Android resume.
        public void InvalidatePreparedEntry()=>latency.InvalidatePrepared();
        Task<T> Measure<T>(OnlineCanonicalEntryStage stage,Func<Task<T>> work)=>EntryTrace==null?work():EntryTrace.MeasureAsync(stage,work);
        public void RequestCancellation(){cancelRequested=true;}
        public async Task<OnlineCanonicalQueueState> BeginOrRecoverAsync(string selectedMonster,string[] selectedWhelps,CancellationToken cancel=default)
        {
            // Freeze caller-owned order synchronously; a retry cannot change a
            // selection whose first acknowledgement may have been lost.
            if(monster==null){monster=selectedMonster;whelps=selectedWhelps==null?null:(string[])selectedWhelps.Clone();
                skins=OnlineCharacterSkinChoices.Capture(profiles.UserId,monster,whelps);}
            using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
            {
                await serial.WaitAsync(stop.Token);
                try
                {
                    Guard();
                    var attempt=new OnlineCanonicalQueueClient.EntryAttempt();
                    var state=await Measure(OnlineCanonicalEntryStage.Recovery,()=>cancelRequested?queue.CancelAsync(stop.Token):queue.RecoverForEntryAsync(attempt,stop.Token));
                    if(state.State=="reserved")return state;
                    if(cancelRequested)return await CancelCore(stop.Token);
                    if(state.State=="waiting")return state; // Do not reselect a recovered waiting team.
                    if(!await Measure(OnlineCanonicalEntryStage.AdmissionGuard,NewAdmissionGuard))throw new InvalidOperationException("canonical-new-admission-closed");
                    stop.Token.ThrowIfCancellationRequested();
                    if(cancelRequested)return await CancelCore(stop.Token);
                    // An idle activation left by interruption still locks selection.
                    // Retire it conclusively before selecting or admitting again.
                    if(state.ActivationId!=null){state=await queue.CancelAsync(stop.Token);if(state.State=="reserved")return state;}
                    if(cancelRequested)return await CancelCore(stop.Token);
                    using(var probeStop=CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
                    {
                        // Both are read-only until a verified selection is sent.
                        // Recovery/maintenance/idle retirement still precede them.
                        var measured=Measure(OnlineCanonicalEntryStage.Probe,()=>latency.MeasurePreparedAsync(probeStop.Token));
                        try
                        {
                            if(pendingSelection==null)
                            {
                                var profile=await Measure(OnlineCanonicalEntryStage.Profile,()=>profiles.ReadProgressAsync(stop.Token));
                                if(cancelRequested)return await CancelCore(stop.Token);
                                var selected=profile.SelectedLoadout;
                                if(RosterOwner!=null)
                                {
                                    if(RosterOwner.Length!=0 && RosterOwner!=profile.UserId)
                                        throw new OnlineCanonicalProfileFault("roster_account_changed");
                                    var roster=new DuelRoster(profile,id=>catalogue.Find(id)?.IsMonster);
                                    bool restore=RosterOwner.Length==0 || (PreferSavedRoster && selected!=null);
                                    if(!restore && (string.IsNullOrEmpty(monster)||!roster.Heroes.Contains(monster)))
                                        throw new OnlineCanonicalProfileFault("unowned_or_invalid_loadout");
                                    var resolved=roster.Resolve(monster,whelps,restore);
                                    var supports=resolved.Whelps.Where(id=>!string.IsNullOrEmpty(id)).ToArray();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                                    UnityEngine.Debug.Log($"[EronyaRoster] owned={profile.CharacterIds.Count} requested={whelps?.Length??0} confirmed={supports.Length}");
#endif
                                    if(RosterOwner.Length==0 || monster!=resolved.Monster || whelps==null || !whelps.SequenceEqual(supports))
                                    {
                                        monster=resolved.Monster;
                                        whelps=supports;
                                        skins=restore&&selected!=null ? selected.Skins.ToArray() :
                                            OnlineCharacterSkinChoices.Capture(profiles.UserId,monster,whelps);
                                    }
                                }
                                if(selected==null||selected.MonsterId!=monster||whelps==null||!selected.WhelpIds.SequenceEqual(whelps)||!OnlineCharacterSkinChoices.Equal(selected.Skins,skins))pendingSelection=profile;
                            }
                            if(pendingSelection!=null)
                            {
                                await Measure(OnlineCanonicalEntryStage.Selection,()=>profiles.SelectLoadoutAsync(pendingSelection,monster,whelps,skins,stop.Token));
                                pendingSelection=null;
                            }
                            if(cancelRequested)return await CancelCore(stop.Token);
                            await measured;
                            // A slow profile/selection may outlive the menu sample;
                            // recheck its age/generation immediately before queueing.
                            double measuredLatency=await Measure(OnlineCanonicalEntryStage.Probe,()=>latency.MeasurePreparedAsync(probeStop.Token));
                            if(cancelRequested)return await CancelCore(stop.Token);
                            state=await Measure(OnlineCanonicalEntryStage.Queue,()=>queue.AdmitAsync(attempt,measuredLatency,stop.Token));
                            return cancelRequested&&state.State!="reserved"?await CancelCore(stop.Token):state;
                        }
                        finally
                        {
                            // Observe the secondary read even when selection fails.
                            // An abandoned probe cannot outlive this entry attempt.
                            probeStop.Cancel();try{await measured;}catch{}
                        }
                    }
                }
                finally{serial.Release();}
            }
        }
        public async Task<OnlineCanonicalQueueState> PollAsync(bool heartbeat,CancellationToken cancel=default)
        {
            using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
            {await serial.WaitAsync(stop.Token);try{Guard();return cancelRequested?await CancelCore(stop.Token):heartbeat?await queue.HeartbeatAsync(stop.Token):await queue.PollAsync(stop.Token);}finally{serial.Release();}}
        }
        public async Task<OnlineCanonicalQueueState> CancelAsync(CancellationToken cancel=default)
        {
            RequestCancellation();
            using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
            {await serial.WaitAsync(stop.Token);try{Guard();return await CancelCore(stop.Token);}finally{serial.Release();}}
        }
        Task<OnlineCanonicalQueueState> CancelCore(CancellationToken cancel)=>queue.CancelAsync(cancel);
        public async Task<OnlineCanonicalProfile> RefreshResultAsync(OnlineServerResult result,CancellationToken cancel)
        {
            Guard();
            if(result==null||queue.Last?.State!="reserved"||result.matchId!=queue.Last.MatchId||result.epoch!=queue.Last.Epoch)
                throw new InvalidOperationException("canonical-result-context-required");
            var profile=await profiles.ReadProgressAsync(result.matchId,result.epoch,cancel);
            var receipt=profile.Receipt;var own=result.awards;
            if(receipt==null||receipt.MatchId!=result.matchId||receipt.Epoch!=result.epoch||receipt.WinnerId!=result.winnerId||
                receipt.Reason!=result.reason||receipt.FinishedAt!=result.finishedAt||receipt.PolicyId!=result.policyId||receipt.PolicyVersion!=result.policyVersion||
                receipt.RewardPolicyId!=result.rewardPolicyId||result.users==null||!receipt.Users.SequenceEqual(result.users)||own==null||own.Length!=1||own[0]==null)
                throw new InvalidOperationException("canonical-result-receipt-mismatch");
            var a=receipt.Award;var b=own[0];
            if(a.UserId!=b.userId||a.Outcome!=b.outcome||a.Delta!=b.delta||a.Before!=b.before||a.After!=b.after||a.Revision!=b.revision||
                a.EarthkensDelta!=b.earthkensDelta||a.SunkensDelta!=b.sunkensDelta||a.EarthkensAfter!=b.earthkensAfter||a.SunkensAfter!=b.sunkensAfter)
                throw new InvalidOperationException("canonical-result-award-mismatch");
            return profile; // Complete server projection; never apply the deltas locally.
        }
        void Guard(){if(disposed)throw new ObjectDisposedException(nameof(OnlineCanonicalDuelSession));}
        public void Dispose(){if(disposed)return;disposed=true;lifetime.Cancel();latency.Dispose();queue.Dispose();profiles.Dispose();}
    }
}
