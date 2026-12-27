using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        BattleUnit mikoCarrier;
        float mikoPerchRows,mikoLaunchScale=1f,mikoTrailWidth;
        // Uniform scale across all rows, including the bench-to-board drop.
        // The art is slightly wider than a cell. Keep the outward ear inside
        // the rim using a child-only inset. Neither gameplay nor picking moves.
        const float MikoBoardScale=1.34f, MikoPerchedScale=1.37f;
        bool mikoTrailVisible;
        Vector3 mikoLaunchInset;
        Vector3 MikoEdgeInset()
        {
            var cell=unit?.CurrentCell;
            if(mapper==null||cell==null)return Vector3.zero;
            if(!moving&&!displacementActive&&!mikoMountedView&&cell.X>0&&cell.X<BoardManager.Width-1)return Vector3.zero;
            float width=Mathf.Abs(mapper.CellSize.x);
            if(width<.001f||!mapper.TryGetWorldPosition(cell,out var center))return Vector3.zero;
            float col=(mapper.Flipped?BoardManager.Width-1-cell.X:cell.X)+(transform.position.x-center.x)/width;
            float left=1f-Mathf.SmoothStep(0,1,Mathf.Clamp01(col/.48f));
            float right=1f-Mathf.SmoothStep(0,1,Mathf.Clamp01((BoardManager.Width-1-col)/.48f));
            return transform.InverseTransformVector(Vector3.right*((left-right)*.135f*width));
        }
        void ApplyMikoGroundSize()
        {
            if(mapper==null||unit?.CurrentCell==null)return;
            visualRoot.localScale*=MikoBoardScale;
            visualRoot.localPosition+=MikoEdgeInset();
        }
        void HideMikoFernTrail()
        {
            if(!mikoTrailVisible)return;
            if(mikoFernTrail!=null)mikoFernTrail.enabled=false;
            mikoTrailVisible=false;
        }
        Vector3 mikoDeparture;
        BattleUnit crouchTarget;
        float crouchTime;
        bool mikoGroundLeap;
        bool mikoMountedView;
        int mikoViewGeneration=-1,mikoLastImpact;
        const float MikoPalmHold=.13f, MikoPalmReturn=.10f;
        float mikoArcTime,mikoArcLength,mikoPalmRemaining;
        UnitFacing mikoViewFacing;
        SpriteRenderer mikoFernTrail;
        SmoothAttackFxCatalog mikoDrawings;

        void ClearMikoView()
        {
            HideMikoFernTrail();
            if(mikoMountedView&&shadow!=null&&!dead&&!reviving)shadow.enabled=true;
            crouchTarget=null;crouchTime=0;mikoGroundLeap=false;
            mikoCarrier=null;mikoArcTime=mikoArcLength=mikoPalmRemaining=0;mikoMountedView=false;
            mikoViewGeneration=unit!=null?unit.CombatResetVersion:-1;
            mikoLastImpact=unit!=null?unit.MikoImpactSequence:0;
        }
        void MikoGather(float dt)
        {
            var target=unit.MikoGroundTarget;
            if(target==null||unit.IsStunned||unit.MikoWindupSeconds<=0)
            {
                crouchTarget=null;crouchTime=0;
                return;
            }
            if(!ReferenceEquals(crouchTarget,target))
            {
                crouchTarget=target;crouchTime=0;
                FaceWorld(target.transform.position-transform.position);
            }
            crouchTime+=dt;
            float u=Mathf.Clamp01(crouchTime/unit.MikoWindupSeconds);
            float press=Mathf.SmoothStep(0,1,u/.72f);
            float push=Mathf.SmoothStep(0,1,(u-.72f)/.28f);
            var clip=art.Animation(facing);
            if(NativeEightFrameAnimation.Complete(clip?.HopLeft))ShowFrame(clip.HopLeft[u<.75f?0:1],clip);
            // Compress over planted feet, then extend into the launch pose.
            visualRoot.localScale=Vector3.Scale(visualRoot.localScale,
                new Vector3(1+.075f*press-.12f*push,1-.145f*press+.19f*push,1));
        }
        void ApplyMikoPose(float dt)
        {
            if(unit==null||mapper==null||dead||reviving||!unit.IsAlive)
            {ClearMikoView();return;}
            if(unit.IsBeingPulled||unit.IsBeingPushed){ClearMikoView();ApplyMikoGroundSize();return;}
            if(mikoViewGeneration!=unit.CombatResetVersion)ClearMikoView();
            var carrier=unit.MikoHost;
            bool impact=mikoLastImpact!=unit.MikoImpactSequence;
            if(impact){mikoLastImpact=unit.MikoImpactSequence;mikoPalmRemaining=MikoPalmHold+MikoPalmReturn;}
            if(!ReferenceEquals(carrier,mikoCarrier))
            {
                mikoGroundLeap=mikoCarrier==null&&carrier!=null;
                crouchTarget=null;crouchTime=0;
                mikoLaunchScale=mikoCarrier!=null?MikoPerchedScale:MikoBoardScale;
                mikoLaunchInset=mikoCarrier!=null?Vector3.zero:MikoEdgeInset();
                mikoDeparture=transform.position;mikoCarrier=carrier;mikoArcTime=0;
                // A fresh jump supersedes recovery from a previous host. Preserve
                // an impact that dismounted us on the same simulation tick.
                if(!impact)mikoPalmRemaining=0;
                mikoArcLength=Mathf.Max(.001f,unit.MikoJumpSeconds);
                if(carrier!=null)
                {
                    FaceWorld(carrier.transform.position-mikoDeparture);
                    mikoViewFacing=facing;
                    // Sample the host's neutral body once at takeoff. A swinging
                    // weapon or changing attack pose must not bob the passenger.
                    var hostView=carrier.GetComponent<UnitPresentation>();
                    var rest=hostView!=null?hostView.art?.Idle(UnitFacing.South):null;
                    float row=Mathf.Max(.001f,Mathf.Abs(mapper.CellSize.y));
                    float height=rest!=null?rest.bounds.max.y*Mathf.Abs(hostView.baseScale*carrier.transform.lossyScale.y):row;
                    mikoPerchRows=Mathf.Clamp(.75f*height/row,.56f,1.38f);
                }
                else if(unit.CurrentCell==null){ClearMikoView();return;}
                mikoMountedView=true;
            }
            if(!mikoMountedView)
            {
                ApplyMikoGroundSize();
                MikoGather(dt);
                if(hitRemaining>0&&!unit.IsStunned&&crouchTarget==null)ShowMikoReaction(art.Animation(facing));
                return;
            }
            Vector3 goal;
            float cellX=Mathf.Abs(mapper.CellSize.x),cellY=Mathf.Abs(mapper.CellSize.y);
            if(carrier==null)
            {
                if(unit.CurrentCell==null||!mapper.TryGetWorldPosition(unit.CurrentCell,out goal))
                {ClearMikoView();return;}
            }
            else
            {
                // Seat directly over the host, in either board orientation.
                goal=carrier.transform.position+Vector3.up*(mikoPerchRows*cellY);
            }
            mikoArcTime+=dt;
            float t=impact&&carrier!=null?1:Mathf.Clamp01(mikoArcTime/mikoArcLength);
            if((impact&&carrier!=null)||mikoArcTime>mikoArcLength+.05f)mikoArcTime=mikoArcLength+.05f;
            if(t>=1f)
            {
                transform.position=goal;
                HideMikoFernTrail();
                if(carrier==null){ClearMikoView();ApplyMikoGroundSize();return;}
                visualRoot.localScale*=MikoPerchedScale;
            }
            else
            {
                // Ease the lateral travel and clear the taller endpoint on the
                // first vault. A short, flatter arc keeps the fast relay readable.
                float height=mikoGroundLeap?.78f*cellY+.26f*Mathf.Abs(goal.y-mikoDeparture.y):
                    (carrier!=null?.50f:.24f)*cellY;
                float lift=height*4*t*(1-t);
                float travel=mikoGroundLeap?Mathf.Lerp(t,Mathf.SmoothStep(0,1,t),.62f):t;
                transform.position=Vector3.Lerp(mikoDeparture,goal,travel)+Vector3.up*lift;
                if(carrier!=null)RefreshMikoTrail(goal,t,cellX);else HideMikoFernTrail();
                float eased=t*t*(3-2*t);
                visualRoot.localScale*=Mathf.LerpUnclamped(mikoLaunchScale,carrier!=null?MikoPerchedScale:MikoBoardScale,eased);
                visualRoot.localPosition+=Vector3.LerpUnclamped(mikoLaunchInset,carrier!=null?Vector3.zero:MikoEdgeInset(),eased);
            }
            // The normal attack event may turn back toward the host.
            // Keep the entry bearing for the art, visible bounds and palm motion.
            facing=mikoViewFacing;
            var clip=art.Animation(facing);
            float remaining=mikoPalmRemaining;
            mikoPalmRemaining=Mathf.Max(0,remaining-dt);
            if(hitRemaining>0&&!impact&&t>=1)ShowMikoReaction(clip);
            else if(remaining>0 && (carrier!=null||remaining>MikoPalmReturn))
            {
                // Only CommitMikoImpact starts the contact drawing. Keep the
                // original hold, then settle across the three native returns.
                float recovery=remaining>MikoPalmReturn?0:Mathf.Lerp(.25f,1f,1-remaining/MikoPalmReturn);
                ShowNativeAction(clip,true,1,recovery,true,animationProfiles?.Basic);
            }
            else if(t<.68f||carrier==null)
            {
                var hop=clip?.HopLeft;
                if(NativeEightFrameAnimation.Complete(hop))
                    ShowFrame(hop[t<.16f?1:t<.40f?2:t<.54f?3:t<.68f?4:t<.85f?5:6],clip);
            }
            else if(!unit.IsStunned && (unit.MikoPalmReady||t>=.85f&&mikoArcTime<mikoArcLength+.05f))
            {
                // Keep the raised palm through the last simulation step of a jump.
                float preparation=unit.MikoPalmReady?1:Mathf.Lerp(.5f,1,Mathf.InverseLerp(.85f,1,t));
                ShowNativeAction(clip,true,preparation,0,false,animationProfiles?.Basic);
            }
            else if(NativeEightFrameAnimation.Complete(clip?.Attack))ShowFrame(clip.Attack[0],clip);
            if(carrier!=null&&t>=1)
            {
                // A sideways basic lunge is part of the drawing. Never move
                // the rider's pivot to the side while sharing the host cell.
                var offset=visualRoot.localPosition;
                offset.x=0;
                visualRoot.localPosition=offset;
            }
            if(mikoGroundLeap)
            {
                float spring=t<1?Mathf.Sin(2*Mathf.PI*t):0;
                float landing=remaining>0&&remaining<=MikoPalmHold+MikoPalmReturn?
                    Mathf.Clamp01((remaining-MikoPalmReturn)/MikoPalmHold):0;
                float flex=.075f*spring-.11f*Mathf.Sin(landing*Mathf.PI);
                visualRoot.localScale=Vector3.Scale(visualRoot.localScale,new Vector3(1-flex*.5f,1+flex,1));
            }
            CacheAnchorCellBounds();
        }
        void RefreshMikoTrail(Vector3 goal,float progress,float cell)
        {
            if(progress<=0||body==null||body.forceRenderingOff){HideMikoFernTrail();return;}
            Vector3 delta=goal-mikoDeparture;
            if(delta.sqrMagnitude<.0001f){HideMikoFernTrail();return;}
            if(mikoDrawings==null)mikoDrawings=Resources.Load<SmoothAttackFxCatalog>("MonsterPouch/SmoothAttackFxV2/miko");
            if(mikoDrawings==null||mikoDrawings.Flight==null)return;
            if(mikoFernTrail==null)
            {
                mikoFernTrail=NewRenderer("Miko fern trail",transform);
                mikoFernTrail.sprite=mikoDrawings.Flight;
                mikoTrailWidth=mikoDrawings.Flight.bounds.size.x*mikoDrawings.FlightVisible.width;
            }
            mikoDrawings.Sample("flight",progress,out var size,out var turn,out var opacity);
            float scale=.64f*cell/Mathf.Max(.001f,mikoTrailWidth*Mathf.Abs(transform.lossyScale.x));
            if(!mikoTrailVisible)
            {
                mikoFernTrail.enabled=true;mikoTrailVisible=true;
                mikoFernTrail.sortingLayerID=body.sortingLayerID;
            }
            mikoFernTrail.sortingOrder=BodySortingOrder(transform.position.y)+10;
            mikoFernTrail.transform.position=transform.position-delta.normalized*cell*.36f+Vector3.up*cell*.18f;
            mikoFernTrail.transform.rotation=Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg+turn);
            mikoFernTrail.transform.localScale=new Vector3(scale*size.x,scale*size.y,1);
            mikoFernTrail.color=new Color(1,1,1,.8f*opacity*Mathf.Sin(progress*Mathf.PI));
        }
        void ShowMikoReaction(UnitDirectionalAnimation clip)
        {
            // The first death key is the shared, upright recoil drawing.
            if(NativeEightFrameAnimation.Complete(clip?.Death))ShowFrame(clip.Death[0],clip);
        }
    }
}
