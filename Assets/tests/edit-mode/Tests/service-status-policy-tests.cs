using NUnit.Framework;
using MonsterPouch.Local;

public sealed class ServiceStatusPolicyTests
{
    sealed class Query:IServiceStatusQuery
    {
        public bool Done,Ok=true,Cancelled;public ServiceStatusSnapshot Value=Status("open");
        public bool IsDone=>Done;public bool Succeeded=>Ok;public ServiceStatusSnapshot Result=>Value;public void Cancel(){Cancelled=true;}
    }
    sealed class Provider:IServiceStatusProvider
    {
        public Query Next=new Query();public int Calls;public IServiceStatusQuery Query(){Calls++;return Next;}
    }
    static ServiceStatusSnapshot Status(string phase,int revision=1)=>new ServiceStatusSnapshot{schemaVersion=1,revision=revision,serverUnixMs=1000000,phase=phase,maintenanceId=phase=="open"?"":"test",startsAtUnixMs=phase=="open"?0:1600000,minimumAndroidVersionCode=3};
    [Test]public void InitialAndFailedChecksNeverPermitNewEntries()
    {
        var p=new Provider();var m=new ServiceStatusPolicy(p);Assert.True(m.BlocksApplication(0));Assert.False(m.CanEnter(0));m.Check(0);m.Tick(14);Assert.False(m.CanEnter(14));m.Tick(16);Assert.True(p.Next.Cancelled);Assert.False(m.CanEnter(16));Assert.True(m.Failed);
    }
    [Test]public void DrainingDeadlineUsesServerAndMonotonicTimeAndNeverAutoReopens()
    {
        var p=new Provider{Next=new Query{Done=true,Value=Status("draining")}};var m=new ServiceStatusPolicy(p);m.Check(20);m.Tick(20);
        Assert.AreEqual(600000,m.RemainingMs(20));Assert.False(m.CanEnter(20));Assert.False(m.BlocksApplication(619.999));Assert.True(m.BlocksApplication(620));Assert.True(m.BlocksApplication(999999));
    }
    [Test]public void DuplicateChecksAndPollingAreBounded()
    {
        var p=new Provider{Next=new Query{Done=true}};var m=new ServiceStatusPolicy(p);m.Check(0);m.Check(0);Assert.AreEqual(1,p.Calls);m.Tick(0);m.Tick(59.9);Assert.AreEqual(1,p.Calls);m.Tick(60);Assert.AreEqual(2,p.Calls);
    }
    [Test]public void LateCancelledOpenCannotOverrideMaintenance()
    {
        var old=new Query();var p=new Provider{Next=old};var m=new ServiceStatusPolicy(p);m.Check(0);m.Suspend();Assert.True(old.Cancelled);
        p.Next=new Query{Done=true,Value=Status("maintenance",2)};m.Check(1);m.Tick(1);old.Done=true;m.Tick(2);Assert.AreEqual("maintenance",m.Phase(2));Assert.False(m.CanEnter(2));
        p.Next=new Query{Done=true,Value=Status("open",1)};m.Check(3);m.Tick(3);Assert.AreEqual("maintenance",m.Phase(3));Assert.False(m.CanEnter(3));
    }
    [Test]public void ReopeningNeedsNewValidResponseAndCarriesMinimum()
    {
        var p=new Provider{Next=new Query{Done=true,Value=Status("maintenance")}};var m=new ServiceStatusPolicy(p);m.Check(0);m.Tick(0);
        var open=Status("open",2);open.minimumAndroidVersionCode=4;p.Next=new Query{Done=true,Value=open};m.Check(1);m.Tick(1);Assert.True(m.CanEnter(1));Assert.AreEqual(4,m.Snapshot.minimumAndroidVersionCode);
    }
    [TestCase("unknown")][TestCase("")][TestCase(null)]public void UnknownPhaseRejected(string phase){Assert.False(ServiceStatusPolicy.Valid(Status(phase)));}
    [Test]public void InvalidContractFieldsRejected()
    {
        var s=Status("open");s.schemaVersion=2;Assert.False(ServiceStatusPolicy.Valid(s));s=Status("open");s.minimumAndroidVersionCode=0;Assert.False(ServiceStatusPolicy.Valid(s));s=Status("draining");s.maintenanceId="";Assert.False(ServiceStatusPolicy.Valid(s));s=Status("draining");s.estimatedEndAtUnixMs=1;Assert.False(ServiceStatusPolicy.Valid(s));
    }
    [Test]public void FailureAfterOpenPreservesLobbyButBlocksNextEntry()
    {
        var p=new Provider{Next=new Query{Done=true}};var m=new ServiceStatusPolicy(p);m.Check(0);m.Tick(0);Assert.True(m.CanEnter(0));
        p.Next=new Query{Done=true,Ok=false};m.Check(1);m.Tick(1);Assert.False(m.BlocksApplication(1));Assert.False(m.CanEnter(1));
    }
    [Test]public void RemoteMinimumCannotBeBypassedByPlayNoUpdate()
    {
        var p=new PlayProvider();var m=new PlayUpdateGateModel(p,true);m.SetMinimumRequired(true);m.Check(0);m.Tick(0);Assert.True(m.Blocking);Assert.True(m.ImmediateUnavailable);m.Press(1);m.Tick(1);Assert.True(m.Blocking);m.SetMinimumRequired(false);m.Check(2);m.Tick(2);Assert.False(m.Blocking);
    }
    [Test]public void WireContractRejectsDuplicateMissingForeignAndWrongTypeFields()
    {
        const string json="{\"schemaVersion\":1,\"revision\":1,\"serverUnixMs\":1000,\"phase\":\"open\",\"maintenanceId\":\"\",\"startsAtUnixMs\":0,\"estimatedEndAtUnixMs\":0,\"minimumAndroidVersionCode\":3}";
        Assert.True(ServiceStatusPolicy.ExactJsonFields(json));
        Assert.False(ServiceStatusPolicy.ExactJsonFields(json.Replace("\"revision\":1,","")));
        Assert.False(ServiceStatusPolicy.ExactJsonFields(json.Replace("\"revision\":1,","\"revision\":1,\"revision\":2,")));
        Assert.False(ServiceStatusPolicy.ExactJsonFields(json.Replace("\"revision\":1","\"revision\":1.5")));
        Assert.False(ServiceStatusPolicy.ExactJsonFields(json.Replace("\"phase\":\"open\"","\"phase\":3")));
        Assert.False(ServiceStatusPolicy.ExactJsonFields(json.Replace("\"revision\":1,","\"other\":1,")));
        Assert.False(ServiceStatusPolicy.ExactJsonFields(json+"garbage"));
    }
    sealed class PlayQuery:IPlayUpdateQuery
    {
        public bool IsDone=>true;public bool Succeeded=>true;public PlayUpdateAvailability Availability=>PlayUpdateAvailability.Current;public bool ImmediateAllowed=>false;public object Ticket=>null;
    }
    sealed class PlayProvider:IPlayUpdateProvider{public IPlayUpdateQuery Query()=>new PlayQuery();public IPlayUpdateFlow StartImmediate(object ticket){Assert.Fail("No immediate Play update offered");return null;}}
}
