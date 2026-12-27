using NUnit.Framework;
using MonsterPouch.Local;

public sealed class PlayUpdateGateTests
{
    sealed class Query : IPlayUpdateQuery
    {
        public bool Done,Ok=true,Allowed=true;
        public PlayUpdateAvailability Value=PlayUpdateAvailability.Available;
        public bool IsDone=>Done;
        public bool Succeeded=>Ok;
        public PlayUpdateAvailability Availability=>Value;
        public bool ImmediateAllowed=>Allowed;
        public object Ticket{get;}=new object();
    }
    sealed class Flow : IPlayUpdateFlow{public bool Done;public bool IsDone=>Done;}
    sealed class Provider : IPlayUpdateProvider
    {
        public Query Next=new Query();public Flow Active=new Flow();public int Queries,Starts;public object LastTicket;
        public IPlayUpdateQuery Query(){Queries++;return Next;}
        public IPlayUpdateFlow StartImmediate(object ticket){Starts++;LastTicket=ticket;return Active;}
    }
    [TestCase(false,"monsters_of_eronya.moe",false)]
    [TestCase(true,"monsters_of_eronya.moe",true)]
    [TestCase(true,"monsters_of_eronya.moe.devbuild",false)]
    [TestCase(true,"monsters_of_eronya.moe.perfqa",false)]
    [TestCase(true,"other.app",false)]
    public void AppliesOnlyToAndroidProduction(bool android,string id,bool expected)=>Assert.AreEqual(expected,PlayUpdateGateModel.Applies(android,id));
    [Test] public void BypassNeverQueries(){var p=new Provider();var m=new PlayUpdateGateModel(p,false);m.Check(0);m.Tick(100);Assert.False(m.Blocking);Assert.AreEqual(0,p.Queries);}
    [Test] public void PendingAndTimeoutNeverAdmitAndLateResultIsIgnored()
    {
        var p=new Provider();var m=new PlayUpdateGateModel(p,true,2);m.Check(0);m.Tick(1);Assert.True(m.Blocking);
        m.Tick(3);Assert.AreEqual(PlayUpdateGateState.Error,m.State);p.Next.Done=true;p.Next.Value=PlayUpdateAvailability.Current;
        m.Tick(4);Assert.True(m.Blocking);p.Next=new Query{Done=true,Value=PlayUpdateAvailability.Current};m.Press(4);m.Tick(4);Assert.False(m.Blocking);
    }
    [Test] public void QueryFailureAndUnknownAreClosed()
    {
        foreach(var unknown in new[]{false,true}){var p=new Provider{Next=new Query{Done=true,Ok=unknown,Value=PlayUpdateAvailability.Unknown}};var m=new PlayUpdateGateModel(p,true);m.Check(0);m.Tick(0);Assert.True(m.Blocking);Assert.AreEqual(PlayUpdateGateState.Error,m.State);}
    }
    [Test] public void ClickRequeriesAndUsesFreshSingleUseTicketOnlyOnce()
    {
        var p=new Provider{Next=new Query{Done=true}};var m=new PlayUpdateGateModel(p,true);m.Check(0);m.Tick(0);
        var fresh=new Query{Done=true};p.Next=fresh;m.Press(1);m.Press(1);m.Tick(1);m.Press(2);m.Tick(2);
        Assert.AreEqual(2,p.Queries);Assert.AreSame(fresh.Ticket,p.LastTicket);Assert.AreEqual(1,p.Starts);Assert.True(m.Blocking);
    }
    [Test] public void CancelDoesNotAdmitOrAutoPromptAgain()
    {
        var p=new Provider{Next=new Query{Done=true}};var m=new PlayUpdateGateModel(p,true);m.Check(0);m.Tick(0);m.Press(1);m.Tick(1);
        p.Active.Done=true;p.Next=new Query{Done=true};m.Tick(2);m.Tick(3);
        Assert.True(m.KnownRequired);Assert.True(m.Blocking);Assert.AreEqual(1,p.Starts);Assert.AreEqual(PlayUpdateGateState.Required,m.State);
    }
    [Test] public void KnownRequiredSurvivesFailureAndClearsOnlyOnValidCurrent()
    {
        var p=new Provider{Next=new Query{Done=true}};var m=new PlayUpdateGateModel(p,true);m.Check(0);m.Tick(0);
        p.Next=new Query{Done=true,Ok=false};m.Check(1);m.Tick(1);Assert.True(m.KnownRequired);Assert.True(m.Blocking);
        p.Next=new Query{Done=true,Value=PlayUpdateAvailability.Current};m.Check(2);m.Tick(2);Assert.False(m.KnownRequired);Assert.False(m.Blocking);
    }
    [Test] public void ImmediateNotAllowedStaysClosed()
    {
        var p=new Provider{Next=new Query{Done=true,Allowed=false}};var m=new PlayUpdateGateModel(p,true);m.Check(0,true);m.Tick(0);Assert.True(m.Blocking);Assert.AreEqual(0,p.Starts);Assert.True(m.KnownRequired);
    }
    [Test] public void ResumeInProgressStartsOnceAndDuplicateResumeCannotPromptTwice()
    {
        var p=new Provider{Next=new Query{Done=true,Value=PlayUpdateAvailability.InProgress}};var m=new PlayUpdateGateModel(p,true);
        m.Check(0,resume:true);m.Tick(0);m.Suspend();p.Next=new Query{Done=true,Value=PlayUpdateAvailability.InProgress};m.Check(1,resume:true);m.Check(1,resume:true);m.Tick(1);
        Assert.AreEqual(1,p.Starts);Assert.True(m.Blocking);
    }
    [Test] public void NativeTimeoutCanRecheckButCannotDuplicatePendingFlow()
    {
        var p=new Provider{Next=new Query{Done=true}};var m=new PlayUpdateGateModel(p,true,2,3);m.Check(0,true);m.Tick(0);m.Tick(4);
        Assert.True(m.CanPress);p.Next=new Query{Done=true};m.Press(4);m.Tick(4);Assert.AreEqual(1,p.Starts);Assert.True(m.Blocking);
    }
    [Test] public void SuspensionInvalidatesPreviouslyAllowedAndLateQueries()
    {
        var old=new Query();var p=new Provider{Next=old};var m=new PlayUpdateGateModel(p,true);m.Check(0);m.Suspend();old.Done=true;old.Value=PlayUpdateAvailability.Current;m.Tick(1);Assert.True(m.Blocking);
        p.Next=new Query{Done=true,Value=PlayUpdateAvailability.Current};m.Check(2,resume:true);m.Tick(2);Assert.False(m.Blocking);
        m.Suspend();Assert.True(m.Blocking);
    }
}
