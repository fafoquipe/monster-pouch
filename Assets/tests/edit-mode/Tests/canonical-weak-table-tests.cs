using System;
using System.Runtime.CompilerServices;
using MonsterPouch.ServerParity;
using NUnit.Framework;

public sealed class CanonicalWeakTableTests
{
    sealed class Key { public string Label; }
    sealed class Value { public int Count; }
    sealed class Holder { public Key[] Actors; public ConditionalWeakTable<Key,Value> Table; }
    static Holder Build(bool reverse, bool swap=false)
    {
        var a=new Key{Label="same-target"};var b=new Key{Label="same-target"};
        var t=new ConditionalWeakTable<Key,Value>();
        if(reverse){t.Add(b,new Value{Count=swap?1:2});t.Add(a,new Value{Count=swap?2:1});}
        else{t.Add(a,new Value{Count=swap?2:1});t.Add(b,new Value{Count=swap?1:2});}
        return new Holder{Actors=new[]{a,b},Table=t};
    }
    [Test] public void LookupInsertionOrderDoesNotChangeGraph()=>
        Assert.That(CanonicalGraph.Capture(Build(false)),Is.EqualTo(CanonicalGraph.Capture(Build(true))));
    [Test] public void EqualLookingKeysRetainDifferentValueAssociations()=>
        Assert.That(CanonicalGraph.Capture(Build(false)),Is.Not.EqualTo(CanonicalGraph.Capture(Build(true,true))));
    [Test] public void UncapturedWeakKeysFailExplicitly()
    {
        var table=new ConditionalWeakTable<Key,Value>();table.Add(new Key{Label="x"},new Value{Count=1});
        Assert.Throws<NotSupportedException>(()=>CanonicalGraph.Capture(table));
    }
}
