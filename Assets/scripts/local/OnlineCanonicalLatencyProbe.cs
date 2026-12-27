using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.Networking;

namespace MonsterPouch.Local
{
    public sealed class OnlineLatencySample
    {
        public int Status { get; }
        public string ContentType { get; }
        public string Body { get; }
        public double RoundTripMilliseconds { get; }
        public OnlineLatencySample(int status, string contentType, string body, double roundTripMilliseconds)
        { Status=status; ContentType=contentType; Body=body; RoundTripMilliseconds=roundTripMilliseconds; }
    }
    public interface IOnlineLatencyTransport
    {
        Task<OnlineLatencySample> MeasureAsync(string url, CancellationToken cancel);
    }
    // Public, non-mutating ping to the SAME coordinator. Authentication and
    // simulation are not part of this network sample. No guessed/clamped latency.
    public sealed class OnlineCanonicalLatencyProbe:IDisposable
    {
        public const int PreparedSampleMaxAgeMilliseconds=15000;
        readonly string url,protocol,content,rules;
        readonly IOnlineLatencyTransport transport;
        readonly SemaphoreSlim preparedSerial=new SemaphoreSlim(1,1);
        readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        readonly Stopwatch freshness=Stopwatch.StartNew();
        readonly Func<double> monotonicMilliseconds;
        double preparedAt,preparedValue;
        int generation,preparedGeneration=-1;
        bool disposed;
        public OnlineCanonicalLatencyProbe(string origin,string protocol,string content,string rules,IOnlineLatencyTransport transport=null,Func<double> monotonicMilliseconds=null)
        {
            if(origin==null||origin.Any(c=>c<=32||c>=127)||!Uri.TryCreate(origin,UriKind.Absolute,out var endpoint)||
                endpoint.Scheme!=Uri.UriSchemeHttps||string.IsNullOrEmpty(endpoint.Host)||!string.IsNullOrEmpty(endpoint.UserInfo)||
                endpoint.AbsolutePath!="/"||!string.IsNullOrEmpty(endpoint.Query)||!string.IsNullOrEmpty(endpoint.Fragment)||
                string.IsNullOrEmpty(protocol)||string.IsNullOrEmpty(content)||string.IsNullOrEmpty(rules))
                throw new ArgumentException("pinned-latency-endpoint-required");
            url=endpoint.GetLeftPart(UriPartial.Authority)+"/v2/match/ping";
            this.protocol=protocol;this.content=content;this.rules=rules;this.transport=transport??new NetworkTransport();
            this.monotonicMilliseconds=monotonicMilliseconds??(()=>freshness.Elapsed.TotalMilliseconds);
        }
        // Event-driven menu preparation may call this once. It caches only a
        // validated network sample, never authorization/profile/queue state.
        public async Task<double> MeasurePreparedAsync(CancellationToken cancel=default)
        {
            using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
            {
                await preparedSerial.WaitAsync(stop.Token);
                try
                {
                    Guard();double now=monotonicMilliseconds();int current=Volatile.Read(ref generation);
                    if(preparedGeneration==current&&now>=preparedAt&&now-preparedAt<PreparedSampleMaxAgeMilliseconds)return preparedValue;
                    double value=await MeasureAsync(stop.Token);
                    Guard();stop.Token.ThrowIfCancellationRequested();
                    if(current!=Volatile.Read(ref generation))throw new InvalidOperationException("coordinator-latency-context-changed");
                    // Age is measured from BEFORE the batch, not its completion.
                    preparedAt=now;preparedValue=value;preparedGeneration=current;return value;
                }
                finally{preparedSerial.Release();}
            }
        }
        public void InvalidatePrepared()=>Interlocked.Increment(ref generation);
        public async Task<double> MeasureAsync(CancellationToken cancel=default)
        {
            Guard();
            using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
            {
                deadline.CancelAfter(17000);double best=double.PositiveInfinity;
                for(int index=0;index<3;index++)
                {
                    deadline.Token.ThrowIfCancellationRequested();
                    OnlineLatencySample sample;
                    try { sample=await transport.MeasureAsync(url,deadline.Token); }
                    catch(OperationCanceledException){throw;}
                    catch {throw new InvalidOperationException("coordinator-latency-unavailable");}
                    deadline.Token.ThrowIfCancellationRequested();
                    try
                    {
                        if(sample==null||sample.Status!=200||sample.ContentType?.Split(';')[0].Trim().ToLowerInvariant()!="application/json"||
                            sample.Body==null||Encoding.UTF8.GetByteCount(sample.Body)>512||double.IsNaN(sample.RoundTripMilliseconds)||
                            double.IsInfinity(sample.RoundTripMilliseconds)||sample.RoundTripMilliseconds<0||sample.RoundTripMilliseconds>5000)
                            throw new InvalidOperationException();
                        var value=OnlineAuthorityJson.Parse(sample.Body,512);value.Keys("schema,region,protocol,content,rules");
                        if(value.Get("schema").Integer(1)!=1||value.Get("region").String()!="beta-fixed"||
                            value.Get("protocol").String()!=protocol||value.Get("content").String()!=content||value.Get("rules").String()!=rules)
                            throw new InvalidOperationException();
                        best=Math.Min(best,sample.RoundTripMilliseconds);
                    }
                    catch {throw new InvalidOperationException("coordinator-latency-response-invalid");}
                }
                return best; // Three actual RTTs; the minimum excludes cold TLS overhead.
            }
        }
        void Guard(){if(disposed)throw new ObjectDisposedException(nameof(OnlineCanonicalLatencyProbe));}
        public void Dispose(){if(disposed)return;disposed=true;InvalidatePrepared();lifetime.Cancel();}
        sealed class NetworkTransport:IOnlineLatencyTransport
        {
            public async Task<OnlineLatencySample> MeasureAsync(string url,CancellationToken cancel)
            {
                using(var body=new LimitedBody())
                using(var request=new UnityWebRequest(url,UnityWebRequest.kHttpVerbGET))
                {
                    request.downloadHandler=body;request.disposeDownloadHandlerOnDispose=false;
                    request.timeout=5;request.redirectLimit=0;
                    request.SetRequestHeader("Accept","application/json");request.SetRequestHeader("Cache-Control","no-store");
                    var clock=Stopwatch.StartNew();
                    await OnlineRequest.SendAsync(request,cancel);
                    clock.Stop();
                    if(body.Exceeded||request.result==UnityWebRequest.Result.ConnectionError||request.result==UnityWebRequest.Result.DataProcessingError)
                        throw new InvalidOperationException("coordinator-latency-unavailable");
                    return new OnlineLatencySample((int)request.responseCode,request.GetResponseHeader("Content-Type"),body.Text,clock.Elapsed.TotalMilliseconds);
                }
            }
        }
        sealed class LimitedBody:DownloadHandlerScript
        {
            readonly byte[] bytes=new byte[512];int count;
            public bool Exceeded{get;private set;}
            public LimitedBody():base(new byte[512]){}
            protected override bool ReceiveData(byte[] data,int length)
            {
                if(data==null||length<0||length>data.Length||length>bytes.Length-count){Exceeded=true;return false;}
                Buffer.BlockCopy(data,0,bytes,count,length);count+=length;return true;
            }
            public string Text=>new UTF8Encoding(false,true).GetString(bytes,0,count);
        }
    }
}
