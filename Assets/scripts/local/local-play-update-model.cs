using System;

namespace MonsterPouch.Local
{
    public enum PlayUpdateAvailability { Unknown, Current, Available, InProgress }
    public enum PlayUpdateGateState { Checking, Required, Updating, Error, Allowed, Bypassed }
    public interface IPlayUpdateQuery
    {
        bool IsDone { get; }
        bool Succeeded { get; }
        PlayUpdateAvailability Availability { get; }
        bool ImmediateAllowed { get; }
        object Ticket { get; }
    }
    public interface IPlayUpdateFlow { bool IsDone { get; } }
    public interface IPlayUpdateProvider
    {
        IPlayUpdateQuery Query();
        IPlayUpdateFlow StartImmediate(object singleUseTicket);
    }

    // Only Play's per-account availability is authoritative. No semver or remote minimum.
    // Polling instead of callbacks makes abandoned/timed-out query results inert.
    public sealed class PlayUpdateGateModel
    {
        public const string ProductionPackage = "monsters_of_eronya.moe";
        public static bool Applies(bool androidPlayer, string packageId) => androidPlayer && packageId == ProductionPackage;
        readonly IPlayUpdateProvider provider;
        readonly double queryTimeout, flowTimeout;
        IPlayUpdateQuery query;
        IPlayUpdateFlow flow;
        double deadline, flowDeadline;
        bool launchAfterQuery, resumeAfterQuery;
        public PlayUpdateGateState State { get; private set; }
        public bool KnownRequired { get; private set; }
        public bool MinimumRequired { get; private set; }
        public bool ImmediateUnavailable { get; private set; }
        public void SetMinimumRequired(bool required)
        {
            MinimumRequired=required;
            if(required){KnownRequired=true;if(State==PlayUpdateGateState.Allowed)State=PlayUpdateGateState.Required;}
        }
        public bool Blocking => State != PlayUpdateGateState.Allowed && State != PlayUpdateGateState.Bypassed;
        public bool QueryPending => query != null;
        public bool NativeFlowPending => flow != null;
        public bool CanPress => Blocking && query == null && (flow == null || State == PlayUpdateGateState.Error);

        public PlayUpdateGateModel(IPlayUpdateProvider provider, bool applies, double queryTimeout = 20, double flowTimeout = 300)
        {
            this.provider=provider;this.queryTimeout=queryTimeout;this.flowTimeout=flowTimeout;
            State=applies?PlayUpdateGateState.Checking:PlayUpdateGateState.Bypassed;
        }
        public void Check(double now, bool userRequestsUpdate=false, bool resume=false)
        {
            if(State==PlayUpdateGateState.Bypassed || query!=null)return;
            // A pending native flow cannot be cancelled by the app. Never launch another.
            launchAfterQuery=userRequestsUpdate;resumeAfterQuery=resume;
            State=PlayUpdateGateState.Checking;deadline=now+queryTimeout;
            try { query=provider.Query();if(query==null)Fail(); }
            catch { Fail(); }
        }
        public void Suspend()
        {
            if(State==PlayUpdateGateState.Bypassed)return;
            query=null;launchAfterQuery=false;resumeAfterQuery=false;
            State=flow!=null?PlayUpdateGateState.Updating:PlayUpdateGateState.Checking;
        }
        public void Press(double now)
        {
            if(CanPress)Check(now,KnownRequired);
        }
        public void Tick(double now)
        {
            try
            {
                if(flow!=null && flow.IsDone)
                {
                    flow=null;
                    // Cancellation/error/success callback never admits the player.
                    // A successful immediate installation normally restarts the process.
                    if(query==null)Check(now);
                }
                if(flow!=null && now>=flowDeadline && query==null)State=PlayUpdateGateState.Error;
                if(query==null)return;
                if(!query.IsDone){if(now>=deadline)Fail();return;}
                var completed=query;query=null;
                if(!completed.Succeeded){Fail();return;}
                var availability=completed.Availability;
                if(availability==PlayUpdateAvailability.Current)
                {
                    if(MinimumRequired){KnownRequired=true;ImmediateUnavailable=true;State=PlayUpdateGateState.Required;return;}
                    // Only an explicit, valid Play response clears the latch.
                    KnownRequired=false;State=PlayUpdateGateState.Allowed;return;
                }
                if(availability!=PlayUpdateAvailability.Available && availability!=PlayUpdateAvailability.InProgress){Fail();return;}
                KnownRequired=true;State=PlayUpdateGateState.Required;
                ImmediateUnavailable=!completed.ImmediateAllowed;
                bool start=launchAfterQuery || (resumeAfterQuery && availability==PlayUpdateAvailability.InProgress);
                launchAfterQuery=false;resumeAfterQuery=false;
                if(!start)return;
                if(flow!=null){State=PlayUpdateGateState.Updating;return;}
                if(!completed.ImmediateAllowed || completed.Ticket==null){Fail();return;}
                flow=provider.StartImmediate(completed.Ticket);
                if(flow==null){Fail();return;}
                State=PlayUpdateGateState.Updating;flowDeadline=now+flowTimeout;
            }
            catch { Fail(); }
        }
        void Fail(){query=null;launchAfterQuery=false;resumeAfterQuery=false;State=PlayUpdateGateState.Error;}
    }
}
