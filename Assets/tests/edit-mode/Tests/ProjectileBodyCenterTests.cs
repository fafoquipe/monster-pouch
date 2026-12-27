using System;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Tests.EditMode
{
    public sealed class ProjectileBodyCenterTests
    {
        GameObject root;
        BoardManager board;
        BoardWorldMapper mapper;
        MonsterUnit target;
        UnitPresentation view;
        Texture2D texture;
        Sprite body,padded;
        float now;
        static void Near(Vector3 a,Vector3 b)=>Assert.Less(Vector3.Distance(a,b),.0001f);
        Vector3 Center()
        {
            Assert.True(view.TryGetPresentationAnchors(out var anchors));
            return Vector3.Lerp(anchors.FootPivotWorldPosition,anchors.HeadWorldPosition,.5f);
        }
        void Setup(BoardSide side)
        {
            root=new GameObject("projectile-body-center");
            board=root.AddComponent<BoardManager>();board.BuildBoard();
            mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,new Vector2(1.4f,-.8f),Vector2.zero);
            texture=new Texture2D(32,32);
            body=Sprite.Create(texture,new Rect(0,0,4,4),new Vector2(.5f,0),4);
            padded=Sprite.Create(texture,new Rect(0,0,32,32),new Vector2(.05f,.1f),4);
            var obj=new GameObject("victim");obj.transform.SetParent(root.transform,false);
            target=obj.AddComponent<MonsterUnit>();target.Initialize("target",side,new UnitStats(100,10));
            Assert.True(board.TryOccupyCell(target,board.GetCell(2,5)));
            var art=new UnitArt{Id="target",Portrait=body,ReferencePixelWidth=4,VitalsHeadAnchor=new Vector2(.1f,1),
                TravelMotion=UnitTravelMotion.WholeBodyHop,WholeBodyHopUsesPoses=true};
            for(int i=0;i<8;i++)art.DirectionalAnimations[i]=new UnitDirectionalAnimation{
                Idle=new[]{body},HopLeft=new[]{body,body,body},OpeningJump=new[]{body,body,body}};
            view=obj.AddComponent<UnitPresentation>();view.Configure(target,mapper,art);view.SnapToCell();view.enabled=false;
            view.BindDisplacementClock(()=>now,()=>now);
        }
        [TestCase(BoardSide.Blue,"IsStunned",.3f)] [TestCase(BoardSide.Blue,"IsStunned",.7f)]
        [TestCase(BoardSide.Red,"IsStunned",.3f)] [TestCase(BoardSide.Red,"IsStunned",.7f)]
        [TestCase(BoardSide.Blue,"IsRooted",.3f)] [TestCase(BoardSide.Red,"IsRooted",.7f)]
        public void FlightAndAttachedContactFollowHeldBodyBetweenCells(BoardSide side,string control,float progress)
        {
            Setup(side);var sample=ProjectileVisualTarget.Center(target);var original=target.CurrentCell;
            var destination=board.GetCell(3,5);Assert.True(board.TryReserveCell(target,destination));
            view.Move(mapper.GetWorldPosition(original),mapper.GetWorldPosition(destination),1);
            var hop=TileHopProfile.For(target.UnitId);float delta=hop.Prepare+hop.Air*progress;
            now+=delta;view.AdvancePresentation(delta);Near(Center(),sample.Sample());
            typeof(BattleUnit).GetProperty(control).SetValue(target,true);board.CancelReservation(target);
            now+=.2f;view.AdvancePresentation(.2f);Near(Center(),sample.Sample());
            Assert.Greater(Vector3.Distance(view.VisibleGroundWorldPosition,mapper.GetWorldPosition(original)),.01f);
            Assert.AreSame(original,target.CurrentCell,"Visual sampling cannot change occupancy.");
            view.VisualRoot.rotation=Quaternion.Euler(0,0,65);Near(Center(),sample.Sample());
            Assert.AreEqual(100,target.CurrentHealth,"No damage is emitted by visual sampling.");
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void WeaponPaddingAndPivotsCannotMoveBodyCenterOrEmissionSocket(BoardSide side)
        {
            Setup(side);var sample=ProjectileVisualTarget.Center(target);var center=sample.Sample();
            var hand=new ProjectileVisualTarget(target,Vector3.up*.42f);var oldHand=hand.Sample();
            view.Renderer.sprite=padded;
            Near(center,sample.Sample());Near(oldHand,hand.Sample());
            Assert.Greater(Vector3.Distance(view.Renderer.bounds.center,center),.1f,"Fixture must have an off-axis weapon/padding bound.");
            view.VisualRoot.localScale=Vector3.Scale(view.VisualRoot.localScale,new Vector3(.65f,1.4f,1));
            Near(Center(),sample.Sample());Near(oldHand,hand.Sample());
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void DeathTailRetirementAndResetRetainLastVisualSample(BoardSide side)
        {
            Setup(side);var sample=ProjectileVisualTarget.Center(target);
            target.ApplyDamage(1000);board.ReleaseUnit(target);view.Die();
            now=.15f;view.AdvancePresentation(.15f);Near(Center(),sample.Sample());
            var retained=sample.Sample();view.Renderer.enabled=false;
            target.transform.position+=Vector3.one*50;Near(retained,sample.Sample());
            target.ResetForCombat();Assert.False(sample.IsCurrent);Near(retained,sample.Sample());
        }
        [TearDown] public void Cleanup()
        {
            if(root!=null)Object.DestroyImmediate(root);if(body!=null)Object.DestroyImmediate(body);
            if(padded!=null)Object.DestroyImmediate(padded);if(texture!=null)Object.DestroyImmediate(texture);now=0;
        }
    }
}
