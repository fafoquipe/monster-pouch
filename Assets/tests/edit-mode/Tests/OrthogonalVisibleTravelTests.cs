using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Tests.EditMode
{
    public sealed class OrthogonalVisibleTravelTests
    {
        GameObject root, actorObject;
        BoardManager board;
        BoardWorldMapper mapper;
        MonsterUnit actor;
        UnitPresentation view;
        Texture2D texture;
        Sprite sprite;
        float renderTime, tickTime;

        void Create(bool wooden, bool flipped=false)
        {
            root=new GameObject("orthogonal-visible-board");
            board=root.AddComponent<BoardManager>();board.BuildBoard();
            mapper=root.AddComponent<BoardWorldMapper>();
            mapper.Configure(board,root.transform,new Vector2(flipped?-1.4f:1.4f,flipped?1.2f:-1.2f),Vector2.zero);
            actorObject=new GameObject("orthogonal-visible-unit");
            actor=actorObject.AddComponent<MonsterUnit>();
            actor.Initialize("orthogonal-visible",BoardSide.Blue,new UnitStats(100,10),wooden);
            Assert.True(board.TryOccupyCell(actor,board.GetCell(2,5)));
            texture=new Texture2D(2,2);
            sprite=Sprite.Create(texture,new Rect(0,0,2,2),new Vector2(.5f,0),2);
            var art=new UnitArt{Id=wooden?"dummy":"visible-test",Portrait=sprite,ReferencePixelWidth=2,
                TravelMotion=UnitTravelMotion.WholeBodyHop,WholeBodyHopUsesPoses=true};
            for(int i=0;i<8;i++)art.DirectionalAnimations[i]=new UnitDirectionalAnimation{
                Idle=new[]{sprite},HopLeft=new[]{sprite,sprite,sprite}};
            view=actorObject.AddComponent<UnitPresentation>();view.enabled=false;
            view.Configure(actor,mapper,art);view.SnapToCell();
            renderTime=tickTime=0;view.BindDisplacementClock(()=>renderTime,()=>tickTime);
        }
        [TearDown] public void Cleanup()
        {
            if(actorObject)Object.DestroyImmediate(actorObject);
            if(root)Object.DestroyImmediate(root);
            if(sprite)Object.DestroyImmediate(sprite);
            if(texture)Object.DestroyImmediate(texture);
        }
        Vector3 At(int x,int y)=>mapper.GetWorldPosition(board.GetCell(x,y));
        void Sample(float time){float dt=time-renderTime;renderTime=time;view.AdvancePresentation(dt);}
        void Start(int x,int y,float start,float duration=.8f)
        {
            tickTime=start;
            var from=actor.CurrentCell;var to=board.GetCell(x,y);
            Assert.True(board.TryReserveCell(actor,to));
            view.Move(mapper.GetWorldPosition(from),mapper.GetWorldPosition(to),duration);
        }
        static void Near(Vector3 a,Vector3 b)=>Assert.That(Vector3.Distance(a,b),Is.LessThan(.0001f));
        void OnSegment(Vector3 from,Vector3 to)
        {
            var position=view.VisibleGroundWorldPosition;
            float t=Vector3.Dot(position-from,to-from)/(to-from).sqrMagnitude;
            Assert.That(t,Is.InRange(-.0001f,1.0001f));
            Near(position,Vector3.Lerp(from,to,Mathf.Clamp01(t)));
        }

        [TestCase(false,false)][TestCase(true,false)][TestCase(false,true)][TestCase(true,true)]
        public void BufferedCoreStepsPreserveEveryCornerAndPause(bool wooden,bool flipped)
        {
            Create(wooden,flipped);var initial=view.VisibleGroundWorldPosition;
            Start(3,5,0);Assert.True(board.ConfirmMove(actor));
            Start(3,4,.8f);Assert.True(board.ConfirmMove(actor));
            Start(4,4,1.6f);
            Near(initial,view.VisibleGroundWorldPosition);
            Sample(.4f);OnSegment(At(2,5),At(3,5));
            var paused=view.VisibleGroundWorldPosition;view.AdvancePresentation(20);Near(paused,view.VisibleGroundWorldPosition);
            Sample(.8f);Near(At(3,5),view.VisibleGroundWorldPosition);
            Sample(1.2f);OnSegment(At(3,5),At(3,4));
            Sample(1.6f);Near(At(3,4),view.VisibleGroundWorldPosition);
            Sample(2f);OnSegment(At(3,4),At(4,4));
            Sample(2.4f);Near(At(4,4),view.VisibleGroundWorldPosition);Assert.False(view.IsMoving);
            Assert.AreSame(board.GetCell(3,4),actor.CurrentCell,"Only Core may commit a cell.");
        }

        [TestCase("IsRooted")][TestCase("IsStunned")]
        public void ControlledDollReturnsAlongOldEdgeBeforeTurningToNewTarget(string control)
        {
            Create(true);Start(3,5,0);Sample(.4f);
            var held=view.VisibleGroundWorldPosition;
            Assert.Greater(Vector3.Distance(held,At(2,5)),.01f);
            typeof(BattleUnit).GetProperty(control).SetValue(actor,true);
            board.CancelReservation(actor);view.AdvancePresentation(0);Sample(.6f);Near(held,view.VisibleGroundWorldPosition);
            typeof(BattleUnit).GetProperty(control).SetValue(actor,false);
            Start(2,4,.6f);Near(held,view.VisibleGroundWorldPosition);
            for(int i=1;i<=40;i++)
            {
                Sample(.6f+i*.02f);var p=view.VisibleGroundWorldPosition;var corner=At(2,5);
                Assert.True(Mathf.Abs(p.x-corner.x)<.0001f||Mathf.Abs(p.y-corner.y)<.0001f,
                    "A retargeted doll must travel through the shared corner, never cut diagonally.");
            }
            Near(At(2,4),view.VisibleGroundWorldPosition);Assert.False(view.IsMoving);
        }

        [Test] public void CancelledReservationRecoversSmoothlyThenDiscardsOldDestination()
        {
            Create(true);Start(3,5,0);Sample(.4f);var held=view.VisibleGroundWorldPosition;
            board.CancelReservation(actor);view.AdvancePresentation(0);Near(held,view.VisibleGroundWorldPosition);
            Sample(.5f);OnSegment(held,At(2,5));Sample(.8f);Near(At(2,5),view.VisibleGroundWorldPosition);
            Assert.False(view.IsMoving);Sample(2);Near(At(2,5),view.VisibleGroundWorldPosition);
        }

        [Test] public void ReplanningAfterSeveralUnrenderedStepsRetainsTheirOriginalCorners()
        {
            Create(true);var initial=view.VisibleGroundWorldPosition;
            Start(3,5,0);Assert.True(board.ConfirmMove(actor));
            Start(3,4,.8f);Assert.True(board.ConfirmMove(actor));
            Start(4,4,1.6f);board.CancelReservation(actor);
            Start(3,3,1.6f);Near(initial,view.VisibleGroundWorldPosition);
            for(int i=1;i<=40;i++)
            {
                Sample(1.6f+i*.02f);var p=view.VisibleGroundWorldPosition;
                Assert.True(Mathf.Abs(p.y-At(2,5).y)<.0001f||Mathf.Abs(p.x-At(3,5).x)<.0001f,
                    "Recovery must retain A-B-C instead of inserting a diagonal A-C.");
            }
            Near(At(3,3),view.VisibleGroundWorldPosition);
        }

        [Test] public void FrenzyRetimeReachesNewDeadlineBeforeFollowingStepTurns()
        {
            Create(true);Start(3,5,0);Sample(.4f);var visible=view.VisibleGroundWorldPosition;
            tickTime=.4f;view.RetimeOrdinaryMovement(.2f);Near(visible,view.VisibleGroundWorldPosition);
            Sample(.5f);OnSegment(visible,At(3,5));
            Sample(.6f);Near(At(3,5),view.VisibleGroundWorldPosition);Assert.False(view.IsMoving);
            Assert.True(board.ConfirmMove(actor));Start(3,4,.6f,.4f);
            Sample(.8f);OnSegment(At(3,5),At(3,4));Sample(1f);Near(At(3,4),view.VisibleGroundWorldPosition);
        }
    }
}
