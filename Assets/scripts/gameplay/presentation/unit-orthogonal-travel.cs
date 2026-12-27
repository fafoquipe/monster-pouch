using System.Collections.Generic;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        struct GroundLeg
        {
            public Vector3 From, To;
            public float Start, Duration, CarryLift;
            public int Sequence;
            public float End => Start + Duration;
        }
        readonly Queue<GroundLeg> groundLegs = new Queue<GroundLeg>(8);
        readonly List<Vector3> groundRoute = new List<Vector3>(8);
        GroundLeg lastGroundLeg;
        bool orthogonalTravel, groundSkipFirstSample;
        float groundClock;
        int groundSequence, sampledGroundSequence;

        void ClearOrthogonalTravel()
        {
            groundLegs.Clear();orthogonalTravel=false;groundSkipFirstSample=false;
            sampledGroundSequence=-1;
        }
        static bool SameGround(Vector3 a,Vector3 b)=>(a-b).sqrMagnitude<.000001f;
        static bool CardinalGround(Vector3 a,Vector3 b)=>Mathf.Abs(a.x-b.x)<.0001f||Mathf.Abs(a.y-b.y)<.0001f;
        float GroundEventTime(bool recovery)
        {
            float time=recovery ? (displacementClock?.Invoke()??float.NaN) :
                (displacementTickClock?.Invoke()??displacementClock?.Invoke()??float.NaN);
            return UnitVisibleMotionTiming.Finite(time)?time:groundClock;
        }
        bool TryStartOrthogonalTravel(Vector3 from,Vector3 to,float duration)
        {
            if(duration<=0 || unit==null || unit.IsFlying || unit.IsBeingPulled || dashMotion ||
                (unit.ReservedCell==null&&!orthogonalTravel&&!visibleControlHold))return false;
            StartOrthogonalTravel(from,to,duration,false);return true;
        }
        void EnqueueGroundLeg(Vector3 from,Vector3 to,float start,float duration,float lift)
        {
            lastGroundLeg=new GroundLeg{From=from,To=to,Start=start,Duration=Mathf.Max(.001f,duration),
                CarryLift=lift,Sequence=++groundSequence};
            groundLegs.Enqueue(lastGroundLeg);
        }
        void EnqueueCardinalLeg(Vector3 from,Vector3 to,float start,float duration,float lift)
        {
            if(!CardinalGround(from,to))
            {
                var corner=new Vector3(to.x,from.y,from.z);
                float a=Vector3.Distance(from,corner),b=Vector3.Distance(corner,to);
                float split=duration*a/Mathf.Max(.0001f,a+b);
                EnqueueGroundLeg(from,corner,start,split,lift);
                start+=split;duration-=split;from=corner;lift=0;
            }
            EnqueueGroundLeg(from,to,start,duration,lift);
        }
        void ScheduleGroundRoute(Vector3 from,float start,float duration,float lift)
        {
            float total=0;var previous=from;
            foreach(var point in groundRoute)
            {total+=Mathf.Abs(point.x-previous.x)+Mathf.Abs(point.y-previous.y);previous=point;}
            ClearOrthogonalTravel();groundClock=start;
            foreach(var point in groundRoute)
            {
                float distance=Mathf.Abs(point.x-from.x)+Mathf.Abs(point.y-from.y);
                if(distance<.0001f)continue;
                float part=duration*distance/Mathf.Max(.0001f,total);
                EnqueueCardinalLeg(from,point,start,part,lift);
                start+=part;from=point;lift=0;
            }
            orthogonalTravel=moving=groundLegs.Count>0;
        }
        public void RetimeOrdinaryMovement(float secondsRemaining)
        {
            if(!orthogonalTravel||!moving||dead||unit==null||unit.IsStunned||unit.IsRooted||
                unit.ReservedCell==null||!UnitVisibleMotionTiming.Finite(secondsRemaining))return;
            groundRoute.Clear();
            foreach(var leg in groundLegs)groundRoute.Add(leg.To);
            ScheduleGroundRoute(VisibleGroundWorldPosition,GroundEventTime(false),Mathf.Max(.001f,secondsRemaining),groundLift);
        }
        void StartOrthogonalTravel(Vector3 logicalFrom,Vector3 to,float duration,bool recovery)
        {
            bool replacing=moving||displacementActive||visibleControlHold;
            Vector3 visible=replacing?VisibleGroundWorldPosition:logicalFrom;
            float lift=displacementActive?displacementLift:groundLift;
            if(!replacing)transform.position=visible+Vector3.up*lift;
            bool append=!recovery&&orthogonalTravel&&groundLegs.Count>0&&SameGround(lastGroundLeg.To,logicalFrom);
            float starts=GroundEventTime(recovery);
            if(append)starts=Mathf.Max(starts,lastGroundLeg.End);
            else
            {
                groundRoute.Clear();bool retained=false;
                // If Core advanced several cells before rendering, retain all
                // already-authorized corners up to the new occupied origin.
                if(!recovery&&!SameGround(visible,logicalFrom))
                {
                    foreach(var leg in groundLegs)
                    {
                        groundRoute.Add(leg.To);
                        if(SameGround(leg.To,logicalFrom)){retained=true;break;}
                    }
                }
                if(!retained)
                {
                    groundRoute.Clear();
                    // A held figure must return along its old edge before turning.
                    if(!SameGround(visible,logicalFrom)&&!CardinalGround(visible,to))groundRoute.Add(logicalFrom);
                }
                groundRoute.Add(to);ScheduleGroundRoute(visible,starts,duration,lift);
            }
            if(append)EnqueueCardinalLeg(logicalFrom,to,starts,duration,0);
            visibleControlHold=false;ClearDisplacementPresentation();
            if(UsesActionPreparation)ClearBoundActionPresentation();
            moving=orthogonalTravel=true;attacking=flightMotion=pullMotion=backflipMotion=dashMotion=false;
            backflipLanding=0;
            groundSkipFirstSample=recovery&&!UnitVisibleMotionTiming.Finite(displacementClock?.Invoke()??float.NaN);
            TrackReservedMovement();
            // Appending a Core event never moves the drawing. Several ticks may
            // produce several events before one frame; keep every corner in order.
        }
        void AdvanceOrthogonalTravel(float dt)
        {
            float sampled=displacementClock?.Invoke()??float.NaN;
            // Even the creation frame must initialize the pose's non-zero leg
            // duration; it simply consumes no elapsed time in unbound previews.
            if(groundSkipFirstSample)groundSkipFirstSample=false;
            else groundClock=UnitVisibleMotionTiming.Finite(sampled)?Mathf.Max(groundClock,sampled):groundClock+dt;
            while(groundLegs.Count>0&&groundClock+.00001f>=groundLegs.Peek().End)
            {
                var finished=groundLegs.Dequeue();transform.position=finished.To;groundLift=0;
            }
            if(groundLegs.Count==0){moving=false;ClearOrthogonalTravel();return;}
            var leg=groundLegs.Peek();
            if(sampledGroundSequence!=leg.Sequence)
            {
                sampledGroundSequence=leg.Sequence;
                FaceWorld(leg.To-leg.From);moveFacing=facing;
                if(art.TravelMotion==UnitTravelMotion.AlternatingHop)leftFootHop=!leftFootHop;
                if(woodenDummy)dummyHopSide=-dummyHopSide;
            }
            moveFrom=leg.From;moveTo=leg.To;moveDuration=leg.Duration;
            moveElapsed=Mathf.Clamp(groundClock-leg.Start,0,leg.Duration);walkElapsed+=dt;
            float raw=moveElapsed/leg.Duration;
            var profile=TileHopProfile.For(art.Id);
            bool hop=!profile.Walk&&art.TravelMotion!=UnitTravelMotion.Flying;
            float air=profile.Flight(raw);
            float eased=hop?Mathf.SmoothStep(0,1,air):Mathf.Lerp(raw,Mathf.SmoothStep(0,1,raw),Mathf.Clamp01(art.MoveEase));
            groundLift=(hop?Mathf.Sin(air*Mathf.PI)*Mathf.Abs(mapper!=null?mapper.CellSize.y:1f)*profile.Height:0)+
                UnitVisibleMotionTiming.RemainingLift(leg.CarryLift,moveElapsed);
            transform.position=Vector3.Lerp(leg.From,leg.To,eased)+Vector3.up*groundLift;
        }
    }
}
