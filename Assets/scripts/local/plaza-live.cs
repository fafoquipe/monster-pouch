using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MonsterPouch.Local
{
    // The wait carries no conversation. A wake-up only asks the normal authenticated view for new rows.
    public interface IPlazaWatchBinding
    {
        Task<bool> WatchPlazaAsync(string room,string cursor,CancellationToken cancel);
    }
    public sealed partial class ExistingCanonicalLobbyProfileBinding:IPlazaWatchBinding
    {
        public Task<bool> WatchPlazaAsync(string room,string cursor,CancellationToken cancel)
        {
            if(!IsCurrent)throw new OperationCanceledException();
            return reader.WatchPlazaAsync(room,cursor,cancel);
        }
    }
    public sealed partial class OnlineCanonicalProfileClient:IPlazaWatchBinding
    {
        IOnlineAuthorityTransport watchTransport;
        public async Task<bool> WatchPlazaAsync(string room,string cursor,CancellationToken cancel)
        {
            if(!PlazaWire.Room(room)||cursor==null||cursor.Length!=0&&!PlazaWire.Id(cursor))
                throw new ArgumentException("invalid-plaza-cursor");
            // Never hold the wallet / mutation semaphore during a wait. Keep the usual 8s timeout elsewhere.
            Guard();cancel.ThrowIfCancellationRequested();
            var body="{\"action\":\"watch\",\"requestId\":"+Q(Guid.NewGuid().ToString("N"))+
                ",\"room\":"+Q(room)+",\"name\":\"\",\"avatar\":\"profile-neutral\",\"text\":"+Q(cursor)+
                ",\"target\":\"\",\"flag\":0,\"revision\":0}";
            using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
            {
                stop.CancelAfter(23000);
                var token=await TokenAsync(stop.Token);
                if(watchTransport==null)watchTransport=transport is OnlineAuthorityTransport?new OnlineAuthorityTransport(22):transport;
                var reply=await watchTransport.PostAsync(endpoint+"/v2/match/plaza",token,body,PlazaMaxResponseBytes,stop.Token);
                stop.Token.ThrowIfCancellationRequested();Guard();
                if(reply==null||reply.Status!=200||reply.ContentType==null||
                    !reply.ContentType.Split(';')[0].Trim().Equals("application/json",StringComparison.OrdinalIgnoreCase)||
                    reply.Body==null||Encoding.UTF8.GetByteCount(reply.Body)>128)
                    throw new OnlineCanonicalProfileFault("unavailable-watch",reply?.Status??0);
                var node=OnlineAuthorityJson.Parse(reply.Body,1024);
                node.Keys("changed");
                return node.Get("changed").Boolean();
            }
        }
    }

    public sealed partial class LocalGameUI
    {
        CancellationTokenSource plazaListening;
        string plazaWatchedRoom,plazaLastMessage="";
        float plazaListenAt;
        bool plazaWakePending;
        byte plazaListenFailures;
        void StopPlazaListener()
        {
            var stop=plazaListening;
            plazaListening=null;plazaWatchedRoom=null;plazaWakePending=false;plazaListenAt=0;plazaListenFailures=0;
            stop?.Cancel();
        }
        void TrackPlazaCursor(PlazaSnapshot next)
        {
            if(plazaWatchedRoom!=next.Room||!next.Accepted)
            {
                StopPlazaListener();plazaWatchedRoom=next.Room;
            }
            var rows=next.Messages;
            plazaLastMessage=rows.Length==0?"":rows[rows.Length-1].Id;
        }
        void ListenOnPlazaPage()
        {
            if(plazaListening!=null||plazaWakePending||plazaSnapshot==null||!plazaSnapshot.Accepted||
                plazaSnapshot.Room.Length==0||plazaMutation!=null||plazaRead!=null||Time.unscaledTime<plazaListenAt||
                plazaErrors!=0||plazaOwner!=CurrentCanonicalLobbyProfile?.UserId)return;
            if(!(canonicalLobby?.PlazaBinding is IPlazaWatchBinding source))return;
            plazaWatchedRoom=plazaSnapshot.Room;
            var stop=new CancellationTokenSource();
            plazaListening=stop;
            _=WaitForPlazaMessage(source,plazaWatchedRoom,plazaLastMessage,stop);
        }
        async Task WaitForPlazaMessage(IPlazaWatchBinding source,string room,string cursor,CancellationTokenSource stop)
        {
            bool Live()=>this!=null&&!stop.IsCancellationRequested&&plazaListening==stop&&plazaWatchedRoom==room&&
                ReferenceEquals(canonicalLobby?.PlazaBinding,source)&&OnPlazaPage;
            float started=Time.unscaledTime;
            try
            {
                bool changed=await source.WatchPlazaAsync(room,cursor,stop.Token);
                if(!Live())return;
                plazaListenFailures=0;
                // A concurrent send or view may already contain this message. The next wait compares
                // its cursor to the server immediately, including arrivals between successive waits.
                if(changed&&cursor==plazaLastMessage)plazaWakePending=true;
                plazaListenAt=Mathf.Max(Time.unscaledTime,started+(changed ? .12f : 2f));
            }
            catch(Exception ex)
            {
                if(!Live())return;
                if(plazaListenFailures<5)plazaListenFailures++;
                bool limited=ex is OnlineCanonicalProfileFault error&&error.Status==429;
                plazaListenAt=Time.unscaledTime+(limited?30:Mathf.Min(32,1<<plazaListenFailures));
                // Fall back to ordinary views on older servers and intermittent connections.
                plazaNextRead=Mathf.Min(plazaNextRead,Time.unscaledTime+(limited?10:2.5f));
            }
            finally
            {
                if(plazaListening==stop)plazaListening=null;
                stop.Dispose();
            }
        }
    }
}
