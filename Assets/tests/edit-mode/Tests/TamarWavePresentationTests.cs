using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class TamarWavePresentationTests
    {
        static AbilityAreaDefinition Cross()=>new AbilityAreaDefinition {
            Shape=AbilityAreaShape.Cross,IncludeCenter=true,
            UpWidth=1,UpDepth=1,DownWidth=1,DownDepth=1,
            LeftWidth=1,LeftDepth=1,RightWidth=1,RightDepth=3
        };

        [TestCase(-1,8)][TestCase(1,1)]
        public void CrossDamageFootprintDoesNotStretchTheVisibleCrest(int forward,int originY)
        {
            var wave=new MaestroWaveFlight(1,originY,forward,3,8,5.5f,null,Cross());
            float elapsed=.35f;
            wave.SampleColumn(1,elapsed,out var centre,out _,out _);
            for(int x=wave.MinX;x<=wave.MaxX;x++)
            {
                wave.SampleColumn(x,elapsed,out var strip,out _,out float alpha);
                Assert.AreEqual(MaestroWaveFlight.CrestDepth,strip.height,.0001f);
                Assert.AreEqual(centre.yMin,strip.yMin,.0001f);
                Assert.AreEqual(centre.yMax,strip.yMax,.0001f);
                Assert.AreEqual(1,strip.width,.0001f);
                Assert.AreEqual(1,alpha);
            }
            Assert.IsTrue(wave.ContainsPath(4,originY+forward*4),"The authored wide damage footprint is retained.");
            Assert.AreEqual(5.5f,wave.Speed);
            Assert.AreEqual(8,wave.Length);
        }

        [TestCase(false,false)][TestCase(false,true)]
        [TestCase(true,false)][TestCase(true,true)]
        public void TextureSectionsJoinContinuouslyAndRemainUpright(bool reverseX,bool reverseY)
        {
            var visible=new Rect(.1f,.2f,.8f,.6f);
            var first=DocumentedBattleEffects.MaestroUprightUv(new Rect(0,0,.25f,1),visible,reverseX,reverseY);
            var next=DocumentedBattleEffects.MaestroUprightUv(new Rect(.25f,0,.25f,1),visible,reverseX,reverseY);
            Assert.AreEqual(first.x+first.width,next.x,.0001f,"One image is sliced, never repeated per tile.");
            Assert.AreEqual(reverseX?-.2f:.2f,first.width,.0001f);
            Assert.AreEqual(reverseY?-.6f:.6f,first.height,.0001f);
            // Local board Y reverses in one viewer: signed UV restores screen-up artwork.
            float screenTop=reverseY?first.y:first.y+first.height;
            Assert.AreEqual(visible.yMax,screenTop,.0001f);
        }

        [TestCase(-180)][TestCase(-90)][TestCase(-45)][TestCase(0)]
        [TestCase(45)][TestCase(90)][TestCase(180)]
        public void WaterboltIsUprightForEveryTrajectoryButJavelinsKeepTheirHeading(float heading)
        {
            Assert.AreEqual(0,DocumentedBattleEffects.AquarionFlightRotation("maestro-de-las-mareas",heading));
            Assert.AreEqual(heading,DocumentedBattleEffects.AquarionFlightRotation("jabalinero",heading));
        }

        [Test] public void WallStillStopsOnlyTheObstructedColumn()
        {
            var wave=new MaestroWaveFlight(1,8,-1,3,8,5.5f,(x,y)=>x==0&&y==5,Cross());
            Assert.IsFalse(wave.ContainsPath(0,4));
            Assert.IsTrue(wave.ContainsPath(1,4));
            wave.SampleColumn(0,.2f,out var blocked,out _,out _);
            wave.SampleColumn(1,.2f,out var free,out _,out _);
            Assert.AreEqual(free.height,blocked.height,.0001f);
        }
    }
}
