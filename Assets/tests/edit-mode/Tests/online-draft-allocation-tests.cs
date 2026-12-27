using System;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;

public sealed class OnlineDraftAllocationTests
{
    const BindingFlags HiddenStatic=BindingFlags.Static|BindingFlags.NonPublic;
    static readonly MethodInfo Append=typeof(OnlineRoom).GetMethod("AppendConfirmedDraft",HiddenStatic);
    static void Set(object target,string name,object value)
    {
        var property=target.GetType().GetProperty(name);
        if(property!=null){property.SetValue(target,value);return;}
        target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(target,value);
    }
    static OnlineAuthorityDraft Draft(int count=2)
    {
        var d=new OnlineAuthorityDraft();
        Set(d,"Round",2);Set(d,"Side",1);Set(d,"RoundOpenedAt",(long?)12345);
        Set(d,"LastSequence",(long)count);
        Set(d,"Commands",Enumerable.Range(0,count).Select(i=>new PreparationCommand{kind="place",unit="bugaloo",x=i%6,y=i%10}).ToArray());
        Set(d,"Sequences",Enumerable.Range(1,count).Select(i=>(long)i).ToArray());
        Set(d,"CommandTicks",Enumerable.Range(0,count).ToArray());
        Set(d,"CommandJson",Enumerable.Range(0,count).Select(i=>"exact-server-text-"+i).ToArray());
        return d;
    }
    static OnlineAuthorityCommandReceipt Receipt(int count=2,int tick=300)
    {
        var r=new OnlineAuthorityCommandReceipt();Set(r,"RawIndex",count);Set(r,"Sequence",(long)count+1);Set(r,"Tick",tick);return r;
    }
    static OnlineAuthorityDraft Apply(OnlineAuthorityDraft d,OnlineAuthorityCommandReceipt r,PreparationCommand c=null,int seat=1,int round=2)
    {
        Assert.IsNotNull(Append);
        return (OnlineAuthorityDraft)Append.Invoke(null,new object[]{d,seat,round,c??new PreparationCommand{kind="reroll"},r});
    }
    static string[] Json(OnlineAuthorityDraft d)=>(string[])typeof(OnlineAuthorityDraft).GetField("CommandJson",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(d);

    [TestCase(0)] [TestCase(1)] [TestCase(31)] [TestCase(255)]
    public void ConfirmedActionPreservesEveryPrefixAndAllocatesIndependentColumns(int count)
    {
        var prior=Draft(count);var command=new PreparationCommand{kind="place",unit="bugaloo",x=2,y=7,sourceBench=true};
        var next=Apply(prior,Receipt(count),command);
        Assert.IsNotNull(next);Assert.AreEqual(2,next.Round);Assert.AreEqual(1,next.Side);Assert.AreEqual(prior.RoundOpenedAt,next.RoundOpenedAt);
        Assert.AreEqual(count+1,next.LastSequence);Assert.AreEqual(count+1,next.Commands.Length);Assert.IsFalse(next.Sealed);
        CollectionAssert.AreEqual(prior.Commands,next.Commands.Take(count));
        CollectionAssert.AreEqual(prior.Sequences,next.Sequences.Take(count));
        CollectionAssert.AreEqual(prior.CommandTicks,next.CommandTicks.Take(count));
        CollectionAssert.AreEqual(Json(prior),Json(next).Take(count));
        Assert.AreSame(command,next.Commands[count]);Assert.AreEqual(300,next.CommandTicks[count]);Assert.AreEqual(count+1,next.Sequences[count]);
        StringAssert.Contains("\"sourceBench\":true",Json(next)[count]);
        Assert.AreNotSame(prior.Commands,next.Commands);Assert.AreNotSame(prior.Sequences,next.Sequences);
        Assert.AreNotSame(prior.CommandTicks,next.CommandTicks);Assert.AreNotSame(Json(prior),Json(next));
        if(count==0)return;
        next.Commands[0]=null;next.Sequences[0]=-1;next.CommandTicks[0]=-1;Json(next)[0]="changed";
        Assert.IsNotNull(prior.Commands[0]);Assert.AreEqual(1,prior.Sequences[0]);Assert.AreEqual(0,prior.CommandTicks[0]);Assert.AreEqual("exact-server-text-0",Json(prior)[0]);
    }
    [TestCase("sealed")] [TestCase("seat")] [TestCase("round")] [TestCase("gap")]
    [TestCase("duplicate")] [TestCase("negative-tick")] [TestCase("closed-tick")] [TestCase("earlier-tick")]
    [TestCase("missing-commands")] [TestCase("missing-sequences")] [TestCase("missing-ticks")] [TestCase("missing-json")]
    [TestCase("length-commands")] [TestCase("length-sequences")] [TestCase("length-ticks")] [TestCase("length-json")]
    public void InvalidAcknowledgementStillFallsBackToRecoveryWithoutMutatingPrior(string change)
    {
        var prior=Draft();var ack=Receipt();int side=1,round=2;
        switch(change)
        {
            case "sealed":Set(prior,"Sealed",true);break;
            case "seat":side=0;break;
            case "round":round=3;break;
            case "gap":Set(ack,"RawIndex",3);break;
            case "duplicate":Set(ack,"Sequence",2L);break;
            case "negative-tick":Set(ack,"Tick",-1);break;
            case "closed-tick":Set(ack,"Tick",4000);break;
            case "earlier-tick":Set(ack,"Tick",0);break;
            case "missing-commands":Set(prior,"Commands",null);break;
            case "missing-sequences":Set(prior,"Sequences",null);break;
            case "missing-ticks":Set(prior,"CommandTicks",null);break;
            case "missing-json":Set(prior,"CommandJson",null);break;
            case "length-commands":Set(prior,"Commands",new PreparationCommand[1]);break;
            case "length-sequences":Set(prior,"Sequences",new long[1]);break;
            case "length-ticks":Set(prior,"CommandTicks",new int[1]);break;
            case "length-json":Set(prior,"CommandJson",new string[1]);break;
        }
        var commands=prior.Commands;var ticks=prior.CommandTicks;var sequences=prior.Sequences;var json=Json(prior);
        Assert.IsNull(Apply(prior,ack,seat:side,round:round));
        Assert.AreSame(commands,prior.Commands);Assert.AreSame(ticks,prior.CommandTicks);Assert.AreSame(sequences,prior.Sequences);Assert.AreSame(json,Json(prior));
    }
}
