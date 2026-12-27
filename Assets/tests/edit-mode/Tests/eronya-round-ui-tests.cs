using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;

namespace MonsterPouch.Tests
{
    public sealed class EronyaRoundUiTests
    {
        [Test] public void LowerAbsoluteHealthCanWinTheNormalizedComparison()
        {
            var blue=new EronyaRoundScore(20,25,20,25,1,1,0,100);
            var red=new EronyaRoundScore(60,100,60,100,1,1,0,25);
            Assert.Greater(EronyaRoundRules.Compare(blue,red,out var criterion),0);
            Assert.AreEqual(EronyaRoundCriterion.ArmyHealth,criterion);
            Assert.AreEqual("20",EronyaRoundPresentation.HealthTotal(blue.Health));
        }
        [Test] public void RoundedDisplayNeverDecidesTheWinner()
        {
            var blue=new EronyaRoundScore(500000.1m,1000000,0,0,1,1,0,1);
            var red=new EronyaRoundScore(500000,1000000,0,0,1,1,0,1);
            Assert.AreEqual(EronyaRoundPresentation.HealthTotal(blue.Health),EronyaRoundPresentation.HealthTotal(red.Health));
            Assert.Greater(EronyaRoundRules.Compare(blue,red,out var criterion),0);
            Assert.AreEqual(EronyaRoundCriterion.ArmyHealth,criterion);
        }
        [Test] public void SimultaneousEliminationShowsDamageOrTokenAsTheDecidingCriterion()
        {
            var blue=new EronyaRoundScore(0,50,0,25,0,2,75,50);
            var red=new EronyaRoundScore(0,100,0,50,0,4,100,100);
            Assert.Greater(EronyaRoundRules.Compare(blue,red,out var criterion),0);
            Assert.AreEqual(EronyaRoundCriterion.Damage,criterion);
            Assert.AreEqual(0,EronyaRoundRules.Compare(blue,blue,out criterion));
            Assert.AreEqual(EronyaRoundCriterion.Token,criterion);
        }
        [Test] public void EliminatedTeamShowsZeroHealth()
        { Assert.AreEqual("0",EronyaRoundPresentation.HealthTotal(0)); }
        [TestCase(60,100,90,200,1f,.75f)]
        [TestCase(15,100,30,200,1f,1f)]
        [TestCase(0,100,1,200,0f,1f)]
        [TestCase(0,100,0,200,0f,0f)]
        [TestCase(150,100,100,100,1f,.6666667f)]
        [TestCase(0,0,0,0,0f,0f)]
        public void LeadingPercentageDefinesFullWidth(int left,int leftMax,int right,int rightMax,float leftWidth,float rightWidth)
        {
            var a=new EronyaRoundScore(left,leftMax,0,0,0,0,0,0);
            var b=new EronyaRoundScore(right,rightMax,0,0,0,0,0,0);
            Assert.AreEqual(leftWidth,EronyaRoundPresentation.RelativeFill(a,b),.000001f);
            Assert.AreEqual(rightWidth,EronyaRoundPresentation.RelativeFill(b,a),.000001f);
        }
        [Test] public void FillStartsAtZeroGrowsThenHoldsBeforeTheComparisonEnds()
        {
            Assert.AreEqual(0,EronyaRoundPresentation.FillProgress(-.1f,5));
            Assert.AreEqual(0,EronyaRoundPresentation.FillProgress(0,5));
            Assert.AreEqual(.5f,EronyaRoundPresentation.FillProgress(2.385f,5),.00001f);
            Assert.AreEqual(1,EronyaRoundPresentation.FillProgress(4.55f,5));
            Assert.AreEqual(1,EronyaRoundPresentation.FillProgress(5,5));
            Assert.AreEqual(0,EronyaRoundPresentation.FillProgress(0,0));
            Assert.AreEqual(0,RoundHealthOrbSchedule.BarAlpha(0,5));
            Assert.AreEqual(.5f,RoundHealthOrbSchedule.BarAlpha(.11f,5),.00001f);
            Assert.AreEqual(1,RoundHealthOrbSchedule.BarAlpha(.22f,5));
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void TokenTextUsesTheLocalPlayersSide(BoardSide side)
        {
            Assert.AreEqual("Ficha: tú",EronyaRoundPresentation.TokenLabel(side,side,true));
            Assert.AreEqual("Token: you",EronyaRoundPresentation.TokenLabel(side,side,false));
            var other=side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue;
            Assert.AreEqual("Token: opponent",EronyaRoundPresentation.TokenLabel(other,side,false));
        }
    }
}
