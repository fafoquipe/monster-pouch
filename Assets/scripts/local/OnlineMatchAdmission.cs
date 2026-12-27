using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace MonsterPouch.Local
{
    // Server reservation adapter intentionally has NO default. UGS peer lobbies cannot
    // supply authority. Root must connect the canonical account/coordinator service.
    public interface IOnlineMatchReservationSource
    {
        Task<OnlineMatchReservation> ResolveAsync(string relayCode,string protocol,string content,CancellationToken cancel);
    }
    public sealed class OnlineMatchReservation
    {
        public string Endpoint,MatchId,Epoch,Protocol,Content,Rules;
        internal string RivalProfileAvatar {get;set;}
        internal string RivalName {get;set;}
        public Func<CancellationToken,Task<string>> AccessToken;
    }
    [Serializable] public sealed class OnlineServerAward
    {
        public string userId,outcome;
        public long delta,before,after,revision;
        public long earthkensDelta,sunkensDelta,earthkensAfter,sunkensAfter;
    }
    [Serializable] public sealed class OnlineServerResult
    {
        public string contract,matchId,epoch,reason,winnerId,policyId,rewardPolicyId;
        public string[] users;
        public int policyVersion;
        public long finishedAt;
        public OnlineServerAward[] awards;
    }
    [Serializable] public sealed class OnlineAdmissionState
    {
        public string contract,matchId,epoch,protocol,content,rules,phase,startToken;
        public int seed,localSeat;
        public long serverTime,nextSequence;
        public bool available,bothReady;
        public OnlineServerResult result;
    }
    public sealed class OnlineMatchAdmission : IDisposable
    {
        public const string Contract="eronya-match-admission-1";
        internal static string Text(string spanish,string english)=>GameText.Spanish?spanish:english;
        public static IOnlineMatchReservationSource ReservationSource { get; set; }
        public static bool Configured=>ReservationSource!=null;
        readonly OnlineMatchReservation reservation;
        readonly SemaphoreSlim serial=new SemaphoreSlim(1,1);
        long sequence=1;
        public OnlineAdmissionState Last { get; private set; }
        [Serializable] sealed class Context {public string matchId,epoch;}
        [Serializable] sealed class Pulse {public string matchId,epoch;public long seq;}
        [Serializable] sealed class Ready {public string matchId,epoch,protocol,content,rules;public long seq;}
        [Serializable] sealed class Ack {public string matchId,epoch,startToken;public long seq;}
        OnlineMatchAdmission(OnlineMatchReservation value)
        {
            if(value==null||value.AccessToken==null||!Uri.TryCreate(value.Endpoint,UriKind.Absolute,out var uri)||
                uri.Scheme!=Uri.UriSchemeHttps||!string.IsNullOrEmpty(uri.UserInfo)||!string.IsNullOrEmpty(uri.Query)||
                !string.IsNullOrEmpty(uri.Fragment)||string.IsNullOrEmpty(value.MatchId)||string.IsNullOrEmpty(value.Epoch))
                throw new InvalidOperationException(OnlineMatchAdmission.Text("No hay una reserva segura disponible.","No secure reservation is available."));
            reservation=value;
        }
        public static async Task<OnlineMatchAdmission> OpenAsync(string code,string protocol,string content,CancellationToken cancel)
        {
            var source=ReservationSource;
            if(source==null)throw new InvalidOperationException(OnlineMatchAdmission.Text("Las partidas online esperan la conexión con el servidor de partidas.","Online matches are awaiting a connection to the match server."));
            var r=await source.ResolveAsync(code,protocol,content,cancel);cancel.ThrowIfCancellationRequested();
            if(r==null||r.Protocol!=protocol||r.Content!=content)throw new InvalidOperationException(OnlineMatchAdmission.Text("La reserva no coincide con esta versión.","The reservation does not match this version."));
            var session=new OnlineMatchAdmission(r);
            try{await session.CallAsync("status",cancel);return session;}
            catch{session.Dispose();throw;}
        }
        public async Task<OnlineAdmissionState> CallAsync(string action,CancellationToken cancel)
        {
            await serial.WaitAsync(cancel);
            try
            {
                object body;
                switch(action)
                {
                    case "status": body=new Context{matchId=reservation.MatchId,epoch=reservation.Epoch};break;
                    case "ready": body=new Ready{matchId=reservation.MatchId,epoch=reservation.Epoch,seq=sequence,
                        protocol=reservation.Protocol,content=reservation.Content,rules=reservation.Rules};break;
                    case "ack": body=new Ack{matchId=reservation.MatchId,epoch=reservation.Epoch,seq=sequence,startToken=Last?.startToken};break;
                    case "heartbeat":case "reconnect": body=new Pulse{matchId=reservation.MatchId,epoch=reservation.Epoch,seq=sequence};break;
                    default:throw new ArgumentOutOfRangeException(nameof(action));
                }
                string token=await reservation.AccessToken(cancel);cancel.ThrowIfCancellationRequested();
                if(string.IsNullOrWhiteSpace(token)||token.Length>8192||token.IndexOfAny(new[]{'\r','\n',' '})>=0)
                    throw new InvalidOperationException(OnlineMatchAdmission.Text("No se pudo autenticar la sesión.","The session could not be authenticated."));
                string url=reservation.Endpoint.TrimEnd('/')+"/v2/match/"+action;
                OnlineRequest.CheckDestination(url,false);
                using(var response=new OnlineResponseBody(16384))
                using(var request=new UnityWebRequest(url,"POST"))
                {
                    request.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(body)));
                    request.downloadHandler=response;request.disposeDownloadHandlerOnDispose=false;request.timeout=8;
                    request.redirectLimit=0; // Never forward the token to a redirected origin.
                    request.SetRequestHeader("Content-Type","application/json");request.SetRequestHeader("Authorization","Bearer "+token);
                    await OnlineRequest.SendAsync(request,cancel);
                    if(response.Exceeded)throw new InvalidOperationException(OnlineMatchAdmission.Text("Respuesta de partida demasiado grande.","The match response is too large."));
                    // A 503 may contain a valid unavailable state, but never grants start.
                    if(request.result==UnityWebRequest.Result.ConnectionError||request.result==UnityWebRequest.Result.DataProcessingError||
                        (request.responseCode!=200&&request.responseCode!=503))throw new InvalidOperationException(OnlineMatchAdmission.Text("El servidor no pudo confirmar la partida.","The server could not confirm the match."));
                    var state=JsonUtility.FromJson<OnlineAdmissionState>(response.Text);
                    if(state==null||state.contract!=Contract||state.matchId!=reservation.MatchId||state.epoch!=reservation.Epoch||
                        state.protocol!=reservation.Protocol||state.content!=reservation.Content||state.rules!=reservation.Rules||
                        state.localSeat<0||state.localSeat>1||state.seed==0||state.nextSequence<1)
                        throw new InvalidOperationException(OnlineMatchAdmission.Text("La respuesta no pertenece a esta partida.","The response does not belong to this match."));
                    if(state.result!=null&&(state.result.contract!=Contract||state.result.matchId!=state.matchId||state.result.epoch!=state.epoch))
                        throw new InvalidOperationException(OnlineMatchAdmission.Text("Resultado ajeno a esta partida.","The result does not belong to this match."));
                    if(request.responseCode!=200)state.available=false;
                    sequence=Math.Max(sequence,state.nextSequence);Last=state;return state;
                }
            }
            finally{serial.Release();}
        }
        // The server retains results; this object never applies deltas to local profiles.
        public void Dispose() { }
    }
}
