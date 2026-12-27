#if UNITY_ANDROID && !UNITY_EDITOR
using Google.Play.AppUpdate;
using Google.Play.Common;

namespace MonsterPouch.Local
{
    // Adapter for the official Google Play SDK; never opens a browser or scrapes Store pages.
    public sealed class GooglePlayUpdateProvider : IPlayUpdateProvider
    {
        readonly AppUpdateManager manager=new AppUpdateManager();
        public IPlayUpdateQuery Query()=>new QueryOperation(manager.GetAppUpdateInfo());
        public IPlayUpdateFlow StartImmediate(object singleUseTicket)
        {
            var ticket=(Ticket)singleUseTicket;
            if(ticket.Used)throw new System.InvalidOperationException("Play update ticket already consumed");
            ticket.Used=true;
            return new Flow(manager.StartUpdate(ticket.Info,AppUpdateOptions.ImmediateAppUpdateOptions()));
        }
        sealed class Ticket
        {
            public readonly AppUpdateInfo Info;public bool Used;
            public Ticket(AppUpdateInfo info){Info=info;}
        }
        sealed class QueryOperation : IPlayUpdateQuery
        {
            readonly PlayAsyncOperation<AppUpdateInfo,AppUpdateErrorCode> operation;
            Ticket ticket;
            public QueryOperation(PlayAsyncOperation<AppUpdateInfo,AppUpdateErrorCode> operation){this.operation=operation;}
            public bool IsDone=>operation.IsDone;
            public bool Succeeded=>operation.IsSuccessful;
            AppUpdateInfo Info => (ticket??(ticket=new Ticket(operation.GetResult()))).Info;
            public PlayUpdateAvailability Availability
            {
                get
                {
                    switch(Info.UpdateAvailability)
                    {
                        case UpdateAvailability.UpdateNotAvailable:return PlayUpdateAvailability.Current;
                        case UpdateAvailability.UpdateAvailable:return PlayUpdateAvailability.Available;
                        case UpdateAvailability.DeveloperTriggeredUpdateInProgress:return PlayUpdateAvailability.InProgress;
                        default:return PlayUpdateAvailability.Unknown;
                    }
                }
            }
            public bool ImmediateAllowed=>Info.IsUpdateTypeAllowed(AppUpdateOptions.ImmediateAppUpdateOptions());
            public object Ticket=>ticket??(ticket=new Ticket(operation.GetResult()));
        }
        sealed class Flow : IPlayUpdateFlow
        {
            readonly AppUpdateRequest request;
            public Flow(AppUpdateRequest request){this.request=request;}
            public bool IsDone=>request.IsDone;
        }
    }
}
#endif
