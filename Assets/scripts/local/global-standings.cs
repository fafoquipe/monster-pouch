using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MonsterPouch.Local
{
    public sealed class GlobalStandings
    {
        public string Self { get; }
        readonly PlazaMember[] entries;
        public PlazaMember[] Entries=>(PlazaMember[])entries.Clone();
        public GlobalStandings(string self,PlazaMember[] members)
        {Self=self;entries=(PlazaMember[])members.Clone();}
    }
    public interface IGlobalStandingsBinding
    {
        Task<GlobalStandings> ReadGlobalStandingsAsync(string name,string avatar,CancellationToken cancel);
    }
    public sealed partial class ExistingCanonicalLobbyProfileBinding:IGlobalStandingsBinding
    {
        Task<GlobalStandings> IGlobalStandingsBinding.ReadGlobalStandingsAsync(string name,string avatar,CancellationToken cancel)
        {
            if(!IsCurrent)throw new OperationCanceledException();
            return reader.GlobalStandingsAsync(name,avatar,cancel);
        }
    }
    public sealed partial class OnlineCanonicalProfileClient
    {
        public async Task<GlobalStandings> GlobalStandingsAsync(string name,string avatar,CancellationToken cancel)
        {
            await serial.WaitAsync(cancel);
            try
            {
                Guard();cancel.ThrowIfCancellationRequested();
                if(!PlazaWire.Plain(name,1,20))name="Jugador";
                if(avatar==null||!PlazaAvatar(avatar))avatar="profile-neutral";
                var body="{\"action\":\"leaderboard\",\"requestId\":"+Q(Guid.NewGuid().ToString("N"))+
                    ",\"room\":\"\",\"name\":"+Q(name)+",\"avatar\":"+Q(avatar)+",\"text\":\"\",\"target\":\"\",\"flag\":0,\"revision\":0}";
                using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
                {
                    stop.CancelAfter(8000);
                    string token=await TokenAsync(stop.Token);
                    var response=await transport.PostAsync(endpoint+"/v2/match/plaza",token,body,PlazaMaxResponseBytes,stop.Token);
                    stop.Token.ThrowIfCancellationRequested();await TokenAsync(stop.Token);Guard();
                    if(response==null||response.Status!=200||response.Body==null||response.ContentType==null||
                       !response.ContentType.Split(';')[0].Trim().Equals("application/json",StringComparison.OrdinalIgnoreCase)||
                       Encoding.UTF8.GetByteCount(response.Body)>PlazaMaxResponseBytes)
                        throw new OnlineCanonicalProfileFault("invalid-leaderboard-response");
                    var root=OnlineAuthorityJson.Parse(response.Body,PlazaMaxResponseBytes,4000,6);
                    root.Keys("self,world");
                    string self=root.Get("self").String();
                    PlazaWire.Require(PlazaWire.Id(self)&&(plazaSelf==null||plazaSelf==self));
                    var entries=PlazaWire.Members(root.Get("world"),100,true,PlazaAvatar);
                    stop.Token.ThrowIfCancellationRequested();Guard();
                    plazaSelf=self;
                    return new GlobalStandings(self,entries);
                }
            }
            catch(OperationCanceledException){throw;}
            catch(OnlineCanonicalProfileFault){throw;}
            catch(Exception){throw new OnlineCanonicalProfileFault("invalid-leaderboard-response");}
            finally{serial.Release();}
        }
    }
    public sealed partial class LocalGameUI
    {
        async Task<GlobalStandings> ReadGlobalStandings(CancellationToken cancel)
        {
            var source=canonicalLobby?.GlobalBinding;
            if(!PlazaEnabled || source==null)throw new InvalidOperationException();
            var snapshot=await source.ReadGlobalStandingsAsync(PlazaPublicName(),SelectedProfileAvatar,cancel);
            cancel.ThrowIfCancellationRequested();
            if(this==null||!ReferenceEquals(canonicalLobby?.GlobalBinding,source))throw new OperationCanceledException();
            return snapshot;
        }
    }
}
