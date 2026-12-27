using MonsterPouch.Local;
using NUnit.Framework;
public sealed class AuthoritativeResultDisplayTests
{
    static OnlineServerResult Receipt(int seat,string outcome)=>new OnlineServerResult {users=new[]{"ugs:Blue","ugs:Red"},awards=new[]{new OnlineServerAward{userId=seat==0?"ugs:Blue":"ugs:Red",outcome=outcome,delta=outcome=="victory"?30:outcome=="defeat"?-5:0,earthkensDelta=outcome=="victory"?20:0,sunkensDelta=outcome=="victory"?20:0}}};
    [TestCase(0)][TestCase(1)]public void DisplaysPrivateSingletonAwardForEitherSeat(int seat)
    {var result=Receipt(seat,"victory");Assert.True(LocalGameUI.TryDescribeAuthoritativeResult(result,seat,out var title,out var detail));Assert.That(title,Is.EqualTo("VICTORIA").Or.EqualTo("VICTORY"));Assert.That(detail,Does.Contain("+30").And.Contain("Earthkens: +20").And.Contain("Sunkens: +20"));Assert.AreEqual(1,result.awards.Length);Assert.AreEqual(20,result.awards[0].earthkensDelta);}
    [TestCase(0)][TestCase(1)]public void ForeignAwardIsNeverDisplayed(int seat)=>Assert.False(LocalGameUI.TryDescribeAuthoritativeResult(Receipt(1-seat,"victory"),seat,out _,out _));
    [TestCase("defeat")][TestCase("no_contest")]public void DoesNotInventVictoryCurrency(string outcome)
    {Assert.True(LocalGameUI.TryDescribeAuthoritativeResult(Receipt(1,outcome),1,out _,out var detail));Assert.That(detail,Does.Not.Contain("Earthkens").And.Not.Contain("Sunkens"));}
    [Test]public void RejectsLegacyUnfilteredBalancesOrMissingSeat()
    {var result=Receipt(0,"victory");Assert.False(LocalGameUI.TryDescribeAuthoritativeResult(result,-1,out _,out _));result.awards=new[]{result.awards[0],Receipt(1,"defeat").awards[0]};Assert.False(LocalGameUI.TryDescribeAuthoritativeResult(result,0,out _,out _));}
}
