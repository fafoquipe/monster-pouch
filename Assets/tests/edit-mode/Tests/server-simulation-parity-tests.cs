using System;
using System.IO;
using System.Linq;
using System.Text;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Status;
using MonsterPouch.ServerParity;
using NUnit.Framework;
using UnityEngine;

public sealed class ServerSimulationParityTests
{
    static string Destination => Environment.GetEnvironmentVariable("MOE_PARITY_OUTPUT") ?? Path.GetFullPath("Logs/simulation-parity");
    [Test, Timeout(1200000)]
    public void ExportRealCatalogueAndGenerateNativeGolden()=>GenerateGolden(false);
    [Test]
    public void GenerateDiagnosticSubsetGolden()=>GenerateGolden(true);
    [Test]
    public void ExportRealCatalogueLosslessOnly()=>GenerateGolden(true,true);
    static void GenerateGolden(bool diagnostic,bool exportOnly=false)
    {
        var asset=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");
        Assert.That(asset,Is.Not.Null);
        var runtime=asset.CreateRuntimeConfig();
        try
        {
            var statuses=Resources.LoadAll<StatusEffectDefinition>("MonsterPouch/StatusEffects").OrderBy(s=>s.Id,StringComparer.Ordinal).ToArray();
            MonsterPouch.Local.OnlineAuthorityRelease.VerifyCatalogue(runtime);
            runtime.Units=MonsterPouch.Local.OnlineAuthorityRelease.PublishedUnits(runtime);
            Assert.That(runtime.Units.Length,Is.EqualTo(45));Assert.That(statuses.Length,Is.GreaterThan(0));
            var bundle=new ParityBundle{Provenance="Unity real Resources/MonsterPouch/MatchConfig.CreateRuntimeConfig + StatusEffects; "+Application.unityVersion,Config=ConfigData.Export(runtime),Statuses=statuses.Select(StatusData.Export).ToArray(),Cases=ServerParityRunner.CreateCases(runtime)};
            if(diagnostic)
            {
                var ids=new[]{"catalogue/aky/base","catalogue/aky/trick1","catalogue/alboguera/trick1","catalogue/blotan/trick1","catalogue/bugaloo/trick1","catalogue/cael/trick1","catalogue/hymay/trick1","catalogue/jabalinero/trick1","catalogue/kayon/trick1","catalogue/pokrak/trick1","catalogue/popow/trick1","catalogue/rosie/trick1","catalogue/trimol/trick1","catalogue/tsu/trick1"};
                bundle.Cases=ids.Select(id=>bundle.Cases.Single(c=>c.Id==id)).ToArray();
            }
            Directory.CreateDirectory(Destination);
            File.WriteAllText(Path.Combine(Destination,"bundle.json"),ParityWire.Write(bundle),new UTF8Encoding(false));
            var wire=ParityWire.Read<ParityBundle>(File.ReadAllText(Path.Combine(Destination,"bundle.json")));
            var sourceHash=CanonicalGraph.Digest(bundle.Config);var wireHash=CanonicalGraph.Digest(wire.Config);
            File.WriteAllText(Path.Combine(Destination,"export-integrity.txt"),"source="+sourceHash+"\nwire="+wireHash+"\nstatuses="+statuses.Length+"\n");
            Assert.That(wireHash,Is.EqualTo(sourceHash),"Export wire changed null/default/components: export is not lossless. Do not approve server simulation.");
            Assert.That(CanonicalGraph.Digest(wire.Statuses),Is.EqualTo(CanonicalGraph.Digest(bundle.Statuses)),"Status export is not lossless.");
            if(exportOnly)return;
            var report=ServerParityRunner.Run(wire,null,diagnostic?Path.Combine(Destination,"unity-traces"):null);
            File.WriteAllText(Path.Combine(Destination,"unity-golden.json"),ParityWire.Write(report),new UTF8Encoding(false));
            Assert.That(report.Cases.All(c=>c.Finished),Is.True);
            if(!diagnostic)
            {
                Assert.That(report.Cases.Any(c=>c.Summons>0),Is.True,"No summons actually exercised.");
                Assert.That(report.Cases.Any(c=>c.SubTickEvents>0),Is.True,"No 100 Hz event exercised.");
                Assert.That(report.Cases.Any(c=>c.FrenzySamples>0&&c.TimedOut),Is.True,"No frenzy + timeout exercised.");
            }
        }
        finally{UnityEngine.Object.DestroyImmediate(runtime);}
    }
    [Test]
    public void NativeReportMatchesHeadlessWhenCandidateExists()
    {
        string headless=Path.Combine(Destination,"headless-report.json");
        if(!File.Exists(headless))Assert.Ignore("Headless candidate not generated yet; comparison is PENDING.");
        var native=ParityWire.Read<ParityReport>(File.ReadAllText(Path.Combine(Destination,"unity-golden.json")));
        var candidate=ParityWire.Read<ParityReport>(File.ReadAllText(headless));
        ServerParityRunner.AssertEqual(native,candidate);
    }
}
