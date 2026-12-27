using System;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local.Boards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class FactionTrophyRouteTests
    {
        [TestCase(0,"naturalis","aquarion",300)] [TestCase(299,"naturalis","aquarion",1)]
        [TestCase(300,"aquarion","geothar",300)] [TestCase(600,"geothar","volkanar",300)]
        [TestCase(900,"volkanar","aireola",300)] [TestCase(1200,"aireola","royal",300)]
        [TestCase(1499,"aireola","royal",1)] [TestCase(1500,"royal",null,0)] [TestCase(999999,"royal",null,0)]
        public void FactionProgressUsesTheApprovedPolicyAtEveryBoundary(long trophies,string current,string next,long remaining)
        {var state=FactionTrophyProgress.For(trophies);Assert.AreEqual(current,state.Current);Assert.AreEqual(next,state.Next);Assert.AreEqual(remaining,state.Remaining);Assert.That(state.Fraction,Is.InRange(0f,1f));}
        [Test] public void EveryApprovedFactionHasFutureAndGoldenAuthoredPlatforms()
        {
            foreach(var stage in GuestTrophyLadder.CreatePolicy().Stages)foreach(bool reached in new[]{false,true})
            {
                string expected="MonsterPouch/UI/TrophyPlatforms/"+stage.BoardId+(reached?"-gold":"-future");Assert.AreEqual(expected,TrophyPlatformArtwork.Resource(stage.BoardId,reached));
                Assert.NotNull(TrophyPlatformArtwork.Get(stage.BoardId,reached),expected);
            }
        }
        [Test] public void AireolaUsesItsOwnTrophyOrItsApprovedGoldenWingPlatform()
        {
            var own=Resources.Load<Sprite>("MonsterPouch/UI/Progression/Trophies/aireola");
            var expected=own??TrophyPlatformArtwork.Get("aireola",true);Assert.NotNull(expected);
            Assert.AreSame(expected,TrophyPlatformArtwork.Trophy("aireola"));Assert.AreNotSame(TrophyPlatformArtwork.Trophy("royal"),TrophyPlatformArtwork.Trophy("aireola"));
        }
        public static ProgressionRoadState Snapshot(long trophies)=>new ProgressionRoadState{
            Spanish=true,Trophies=trophies,
            Worlds=GuestProgressionCatalogue.RoadWorlds.Select(w=>new RoadWorld{BoardId=w.BoardId,Name=w.Id,StartsAt=w.StartTrophies}).ToArray(),
            Rewards=GuestProgressionCatalogue.Milestones.Select(m=>new RoadReward{Id=m.Id,Trophies=m.RequiredTrophies,Title="CASE",IconResource="MonsterPouch/UI/Lobby/Header/daily-pouch",Status=RoadRewardStatus.Locked}).ToArray()};
        [TestCase(0)] [TestCase(300)] [TestCase(1500)]
        public void RealRoadColorsEveryReachedStepGoldRegardlessOfClaimAndFocusesCurrentFaction(long trophies)
        {
            var events=EventSystem.current==null?new GameObject("Faction route fixture events",typeof(EventSystem)):null;
            var screen=ProgressionRoadScreen.Open(Snapshot(trophies),_=>{},()=>{});
            try
            {
                var platforms=screen.GetComponentsInChildren<Image>(true).Where(i=>i.name=="Step platform").ToArray();Assert.AreEqual(36,platforms.Length);
                foreach(var image in platforms)
                {
                    long threshold=long.Parse(image.transform.parent.name.Substring("Milestone ".Length));
                    int index=(int)((threshold-1)/300);var world=screen.State.Worlds[index];Assert.AreSame(TrophyPlatformArtwork.Get(world.BoardId,threshold<=trophies),image.sprite);
                    Assert.IsTrue(image.preserveAspect);Assert.IsFalse(image.raycastTarget);
                }
                var progress=FactionTrophyProgress.For(trophies);Assert.AreEqual(progress.Current=="royal"?"Campo Real":screen.State.Worlds.Single(w=>w.BoardId==progress.Current).Name,screen.GetComponentsInChildren<Text>().Single(t=>t.name=="Current faction").text);
                var target=screen.GetComponentsInChildren<RectTransform>().Single(t=>t.name==("Arena "+progress.Current));
                var point=target.TransformPoint(new Vector3(target.rect.width*.5f,-150,0));var local=screen.RoadScroll.viewport.InverseTransformPoint(point);
                Assert.That(local.y,Is.InRange(-screen.RoadScroll.viewport.rect.height,0));
            }
            finally{Object.DestroyImmediate(screen.gameObject);if(events!=null)Object.DestroyImmediate(events);}
        }
    }
}
