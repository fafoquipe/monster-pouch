using System;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using NUnit.Framework;

public sealed class OnlineCanonicalLatencyProbeTests
{
    const string Origin="https://example.test",Protocol="mp-probe-v25",Content="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",Rules="ranked-v5";
    const string Body="{\"schema\":1,\"region\":\"beta-fixed\",\"protocol\":\"mp-probe-v25\",\"content\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\",\"rules\":\"ranked-v5\"}";
    sealed class Transport:IOnlineLatencyTransport
    {
        public int Calls; public Func<int,OnlineLatencySample> Reply=index=>new OnlineLatencySample(200,"application/json",Body,new[]{950d,180d,215d}[index]);
        public Task<OnlineLatencySample> MeasureAsync(string url,CancellationToken cancel)
        {Assert.AreEqual(Origin+"/v2/match/ping",url);cancel.ThrowIfCancellationRequested();return Task.FromResult(Reply(Calls++));}
    }
    static OnlineCanonicalLatencyProbe Probe(Transport transport)=>new OnlineCanonicalLatencyProbe(Origin,Protocol,Content,Rules,transport);
    [Test] public async Task UsesThreeRealSamplesWithoutClampingOrHalving()
    {var t=new Transport();Assert.AreEqual(180d,await Probe(t).MeasureAsync());Assert.AreEqual(3,t.Calls);}
    [Test] public async Task HighLatencyIsReportedForServerToReject()
    {var t=new Transport{Reply=i=>new OnlineLatencySample(200,"application/json",Body,410+i)};Assert.AreEqual(410d,await Probe(t).MeasureAsync());}
    [TestCase("\"schema\":1","\"schema\":2")]
    [TestCase("beta-fixed","other")]
    [TestCase("mp-probe-v25","mp-old")]
    [TestCase("ranked-v5","ranked-old")]
    [TestCase("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb")]
    public void ChangedContextStopsMeasurement(string before,string after)
    {var t=new Transport{Reply=i=>new OnlineLatencySample(200,"application/json",Body.Replace(before,after),50)};Assert.ThrowsAsync<InvalidOperationException>(async()=>await Probe(t).MeasureAsync());Assert.AreEqual(1,t.Calls);}
    [TestCase(301)][TestCase(401)][TestCase(503)]public void DoesNotTreatErrorOrRedirectAsNetworkSample(int status)
    {var t=new Transport{Reply=i=>new OnlineLatencySample(status,"application/json",Body,1)};Assert.ThrowsAsync<InvalidOperationException>(async()=>await Probe(t).MeasureAsync());Assert.AreEqual(1,t.Calls);}
    [TestCase(-1d)][TestCase(double.NaN)][TestCase(double.PositiveInfinity)][TestCase(5001d)]
    public void InvalidMeasurementsFailWithoutFallback(double value)
    {var t=new Transport{Reply=i=>new OnlineLatencySample(200,"application/json",Body,value)};Assert.ThrowsAsync<InvalidOperationException>(async()=>await Probe(t).MeasureAsync());}
    [Test] public void RejectsUnknownDuplicateOrExcessivePayload()
    {foreach(var body in new[]{Body.Replace("}",",\"schema\":1}"),Body.Replace("}",",\"winner\":\"blue\"}"),new string(' ',513)}){var t=new Transport{Reply=i=>new OnlineLatencySample(200,"application/json",body,20)};Assert.ThrowsAsync<InvalidOperationException>(async()=>await Probe(t).MeasureAsync());}}
    [Test] public void CancellationDoesNotProduceDefaultLatency()
    {var t=new Transport();using(var cancel=new CancellationTokenSource()){cancel.Cancel();Assert.CatchAsync<OperationCanceledException>(async()=>await Probe(t).MeasureAsync(cancel.Token));Assert.AreEqual(0,t.Calls);}}
    [TestCase("http://example.test")][TestCase("https://user:pass@example.test")][TestCase("https://example.test/path")][TestCase("https://example.test?q=1")]
    public void RejectsUnpinnedOrigin(string origin)=>Assert.Throws<ArgumentException>(()=>new OnlineCanonicalLatencyProbe(origin,Protocol,Content,Rules));
}
