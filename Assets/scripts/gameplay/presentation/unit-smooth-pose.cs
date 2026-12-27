using UnityEngine;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        Mesh smoothPoseMesh;
        MeshRenderer smoothPoseRenderer;
        MeshFilter smoothFilter;
        MaterialPropertyBlock smoothPoseProperties;
        static Material smoothPoseMaterial;
        static readonly int SmoothSource=Shader.PropertyToID("_MainTex"),SmoothDestination=Shader.PropertyToID("_NextTex"),
            SmoothBlend=Shader.PropertyToID("_Blend"),SmoothTint=Shader.PropertyToID("_Tint"),SmoothCutoff=Shader.PropertyToID("_AlphaCutoff");
        Sprite smoothFrom,smoothTo;
        Vector3[] smoothVertices,smoothA,smoothB;
        Vector2[] smoothUVa,smoothUVb;
        bool smoothFlip,smoothFlipY,smoothFaceCompatible,smoothNormalize,smoothMoving,smoothOwnsForceOff,smoothNativeForceOff;
        Matrix4x4 smoothBodyMatrix;
        UnitFacing smoothFacing;
        uint smoothRevision=uint.MaxValue;
        public bool IsInterpolatingPose=>smoothPoseRenderer!=null&&smoothPoseRenderer.enabled;

        void RestoreSmoothPose()
        {
            if(smoothPoseRenderer!=null)smoothPoseRenderer.enabled=false;
            if(body!=null&&smoothOwnsForceOff)body.forceRenderingOff=smoothNativeForceOff||explicitlyHidden||undergroundHidden;
            smoothOwnsForceOff=false;
            attackDrawing=null;
        }
        void DisposeSmoothPose()
        {
            RestoreSmoothPose();
            if(attackMesh!=null){if(Application.isPlaying)Destroy(attackMesh);else DestroyImmediate(attackMesh);}
            if(smoothPoseMesh!=null){if(Application.isPlaying)Destroy(smoothPoseMesh);else DestroyImmediate(smoothPoseMesh);}
        }
        void ApplySmoothPose()
        {
            // Original renderer remains authoritative for visibility, tint, anchors and sorting.
            // A missing bake/shader, a rig or a custom unregistered pose keeps that renderer intact.
            if(art==null||body==null||!body.enabled||body.sprite==null||body.color.a<=0||
                torso.enabled||leftFoot.enabled||rightFoot.enabled||UsesIllustratedMotion||
                explicitlyHidden||undergroundHidden||body.forceRenderingOff||backflipMotion||pullMotion||dashMotion||flightMotion)return;
            if (attackDrawing != null && attackDrawing == body.sprite)
            {
                DrawAttackMotion();
                return;
            }
            if(IsNativeDrawing())return;
            var sample=SmoothPoseSample();
            if(sample.From==null||sample.To==null||sample.From==sample.To&&sample.From==body.sprite)return;
            // Exact native endpoints preserve Unity's original sprite, geometry and texture sampling.
            var endpoint=UnitPoseInterpolation.NativeEndpoint(sample);
            if(endpoint!=null){body.sprite=endpoint;return;}
            if(!UnitPoseInterpolation.TryCoordinates(art.Id,sample.From,out var a)||
                !UnitPoseInterpolation.TryCoordinates(art.Id,sample.To,out var b))return;
            if(!EnsurePoseRenderer())return;
            if(smoothPoseMesh==null)
            {
                smoothPoseMesh=new Mesh{name="Single registered unit silhouette"};smoothPoseMesh.MarkDynamic();
                int grid=UnitPoseInterpolation.Grid,n=grid*grid;
                smoothVertices=new Vector3[n];smoothA=new Vector3[n];smoothB=new Vector3[n];
                smoothUVa=new Vector2[n];smoothUVb=new Vector2[n];
                var triangles=new int[(grid-1)*(grid-1)*6];int t=0;
                for(int y=0;y<grid-1;y++)for(int x=0;x<grid-1;x++)
                {int i=y*grid+x;triangles[t++]=i;triangles[t++]=i+grid;triangles[t++]=i+1;triangles[t++]=i+1;triangles[t++]=i+grid;triangles[t++]=i+grid+1;}
                smoothPoseMesh.vertices=smoothVertices;smoothPoseMesh.triangles=triangles;
            }
            bool normalize=!dead&&!reviving&&!attacking&&!specialActive&&!previewActionActive&&authoredReaction==null&&
                actionPreparation.Source==null&&!displacementActive;
            // Pose-local geometry normalization otherwise changes scale/foot offset on a discrete frame.
            // Recompute both endpoints independently, then interpolate their registered vertices.
            var bodyMatrix=Matrix4x4.TRS(body.transform.localPosition,body.transform.localRotation,body.transform.localScale);
            if(smoothFrom!=sample.From||smoothTo!=sample.To||smoothFlip!=body.flipX||smoothFlipY!=body.flipY||smoothBodyMatrix!=bodyMatrix||smoothNormalize!=normalize||smoothMoving!=moving||smoothFacing!=facing||smoothRevision!=UnitPoseInterpolation.Revision)
            {
                smoothFrom=sample.From;smoothTo=sample.To;smoothFlip=body.flipX;smoothNormalize=normalize;
                smoothFlipY=body.flipY;smoothBodyMatrix=bodyMatrix;
                smoothMoving=moving;smoothFacing=facing;
                smoothRevision=UnitPoseInterpolation.Revision;
                FillSmoothPose(sample.From,a,smoothA,smoothUVa,normalize);
                FillSmoothPose(sample.To,b,smoothB,smoothUVb,normalize);
                bool faceA=UnitPoseInterpolation.HasProtectedFace(art.Id,sample.From),faceB=UnitPoseInterpolation.HasProtectedFace(art.Id,sample.To);
                smoothFaceCompatible=faceA==faceB&&(!faceA||sample.From.pixelsPerUnit==sample.To.pixelsPerUnit&&UnitPoseInterpolation.RigidFaces(smoothA,smoothB));
                smoothPoseMesh.uv=smoothUVa;smoothPoseMesh.uv2=smoothUVb;
                smoothPoseProperties.SetTexture(SmoothSource,sample.From.texture);smoothPoseProperties.SetTexture(SmoothDestination,sample.To.texture);
            }
            // Occlusions, different PPUs and changing native normalizations keep their native drawing.
            // A face may move, but no local stretch, squash or rotation is introduced by this mesh.
            if(!smoothFaceCompatible)return;
            for(int i=0;i<smoothVertices.Length;i++)smoothVertices[i]=Vector3.LerpUnclamped(smoothA[i],smoothB[i],sample.Blend);
            smoothPoseMesh.vertices=smoothVertices;smoothPoseMesh.RecalculateBounds();
            ShowPoseMesh(smoothPoseMesh, sample.Blend);
        }

        bool EnsurePoseRenderer()
        {
            if(smoothPoseMaterial==null)
            {
                var shader=Resources.Load<Shader>("MonsterPouch/UnitPoseInterpolation");
                if(shader==null||!shader.isSupported)return false;
                smoothPoseMaterial=new Material(shader){name="Registered unit poses",hideFlags=HideFlags.HideAndDontSave};
            }
            if(smoothPoseRenderer==null)
            {
                var go=new GameObject("continuous-pose");go.transform.SetParent(visualRoot,false);
                go.layer=body.gameObject.layer;
                smoothPoseRenderer=go.AddComponent<MeshRenderer>();smoothPoseRenderer.enabled=false;
                smoothPoseRenderer.sharedMaterial=smoothPoseMaterial;
                smoothFilter=go.AddComponent<MeshFilter>();
                smoothPoseProperties=new MaterialPropertyBlock();
            }
            return true;
        }

        void ShowPoseMesh(Mesh mesh, float blend)
        {
            if(smoothFilter.sharedMesh!=mesh)smoothFilter.sharedMesh=mesh;
            smoothPoseProperties.SetFloat(SmoothBlend,blend);smoothPoseProperties.SetColor(SmoothTint,body.color);
            smoothPoseProperties.SetFloat(SmoothCutoff,art.Id=="anuik"?.5f:0);
            smoothPoseRenderer.SetPropertyBlock(smoothPoseProperties);
            if(placementLightCount>0)
                ApplyStatusMaterial(smoothPoseRenderer,CanShowSharedTint);
            smoothPoseRenderer.sortingLayerID=body.sortingLayerID;smoothPoseRenderer.sortingOrder=body.sortingOrder;
            smoothNativeForceOff=body.forceRenderingOff;smoothOwnsForceOff=true;
            smoothPoseRenderer.enabled=true;body.forceRenderingOff=true;
        }
        void FillSmoothPose(Sprite sprite,Vector2[] points,Vector3[] positions,Vector2[] uvs,bool normalize)
        {
            // Capture Unity properties once per endpoint, never once per vertex/frame.
            var r=sprite.rect;var pivot=sprite.pivot;float ppu=sprite.pixelsPerUnit;var texture=sprite.texture;
            float width=texture.width,height=texture.height;bool flipX=body.flipX,flipY=body.flipY;
            var matrix=Matrix4x4.TRS(body.transform.localPosition,body.transform.localRotation,body.transform.localScale);
            if(normalize&&VisibleReference(out var target)&&UnitVisibleGeometry.TryBounds(art.Id,art.Idle(facing),facing,out var reference)&&
                UnitVisibleGeometry.TryBounds(art.Id,sprite,facing,out var current))
            {
                float scale=target.size.y/Mathf.Max(.001f,reference.size.y);
                if(moving)scale=Mathf.Min(scale,target.size.y*1.025f/Mathf.Max(.001f,current.size.y));
                matrix=Matrix4x4.TRS(Vector3.up*(target.min.y-current.min.y*scale),Quaternion.identity,Vector3.one*scale);
            }
            for(int i=0;i<points.Length;i++)
            {
                var point=points[i];
                var position=new Vector3((point.x*r.width-pivot.x)/ppu,(point.y*r.height-pivot.y)/ppu,0);
                if(flipX)position.x=-position.x;if(flipY)position.y=-position.y;
                positions[i]=matrix.MultiplyPoint3x4(position);
                uvs[i]=new Vector2((r.x+point.x*r.width)/width,(r.y+point.y*r.height)/height);
            }
        }
        UnitPoseInterpolation.Sample SmoothPoseSample()
        {
            var clip=art.Animation(facing);if(clip==null)return default;
            Sprite idle=art.Idle(facing);
            if(reviving)return UnitPoseInterpolation.Sequence(clip.Revive,reviveElapsed/Mathf.Max(.001f,reviveDuration));
            if(dead)return UnitPoseInterpolation.Sequence(clip.Death,Mathf.Clamp01(deathElapsed/DeathDuration/.68f));
            if(displacementActive)
            {
                if(displacementTimedDagata&&dagataJump.Active)
                {
                    var timing=dagataJump.Timing;float tick=dagataJump.Tick;
                    if(!float.IsNaN(dagataLastElapsed)&&!float.IsInfinity(dagataLastElapsed))
                        tick=Mathf.Clamp(dagataLastElapsed/CombatSimulation.TickDuration,tick,tick+1);
                    var frames=clip.OpeningJump?.Length>=3?clip.OpeningJump:clip.HopLeft;
                    if(frames==null||frames.Length<3)return default;
                    if(tick<timing.Depart)return new UnitPoseInterpolation.Sample(idle,frames[0],(tick-timing.Start)/Mathf.Max(1,timing.Depart-timing.Start));
                    if(tick<timing.Land)
                    {
                        float flight=timing.TravelProgress(tick);
                        if(flight<.25f)return new UnitPoseInterpolation.Sample(frames[0],frames[1],flight/.25f);
                        if(flight<.65f)return new UnitPoseInterpolation.Sample(frames[1],frames[1],0);
                        return new UnitPoseInterpolation.Sample(frames[1],frames[2],(flight-.65f)/.35f);
                    }
                    if(tick<timing.Recover)return new UnitPoseInterpolation.Sample(frames[2],frames[2],0);
                    return new UnitPoseInterpolation.Sample(frames[2],idle,(tick-timing.Recover)/Mathf.Max(1,timing.End-timing.Recover));
                }
                // Tunnel visibility and dive/emerge states stay under their existing lifecycle.
                if(displacementKind!=CombatDisplacementKind.OpeningJump)return default;
                var hop=TileHopProfile.For(art.Id);
                return UnitPoseInterpolation.Hop(clip.OpeningJump?.Length>=3?clip.OpeningJump:clip.HopLeft,idle,
                    displacementElapsed/Mathf.Max(.001f,displacementDuration),hop.Prepare,hop.Air);
            }
            if(previewActionActive||authoredReaction!=null&&!attacking&&!specialActive&&!moving&&actionPreparation.Source==null)
            {
                var profile=authoredReaction;if(profile==null)return default;
                var frames=profile.Frames(facing);if(frames==null||frames.Length==0)frames=reactionBasic?clip.Attack:clip.Special;
                return UnitPoseInterpolation.Sequence(frames,reactionElapsed/Mathf.Max(.001f,reactionDuration),idle);
            }
            if(actionPreparation.Source!=null)
            {
                var profile=actionPreparation.IsSuper?animationProfiles?.Main:animationProfiles?.Basic;
                var frames=profile?.Frames(facing);
                if(frames!=null&&frames.Length>0)return UnitPoseInterpolation.Sequence(frames,.45f*profile.Phase(actionPreparation.Progress,profile.PreparationSpeed));
                if(actionPreparation.IsSuper)
                {
                    if(clip.Special==null||clip.Special.Length==0)return default;
                    // Windup reaches its preparation drawing before release; the release drawing begins only at the event.
                    return SmoothSuperPreparation(clip,idle,actionPreparation.Progress);
                }
                return UnitPoseInterpolation.Attack(clip.Attack,clip.AttackContactFrame,actionPreparation.Progress,0,false,idle);
            }
            if(specialActive)
            {
                if(flowerPreparing)return default;
                float release=Mathf.Clamp(clip.SpecialReleasePoint,.15f,.85f);
                float progress=specialElapsed/Mathf.Max(.001f,specialDuration);
                bool released=releasedEronyaSpecial||(phasedSpecial?specialElapsed>=specialCast:progress>=release);
                float recovery=phasedSpecial?Mathf.Clamp01((specialElapsed-specialCast-specialHold)/Mathf.Max(.001f,specialReturn)):
                    releasedEronyaSpecial?progress:Mathf.Clamp01((progress-release)/(1-release));
                var profile=authoredMain??animationProfiles?.Main;var frames=profile?.Frames(facing);
                if(frames!=null&&frames.Length>0)return UnitPoseInterpolation.Sequence(frames,released?.55f+.45f*recovery:.45f*progress/release,idle);
                if(clip.Special==null||clip.Special.Length==0)return default;
                if(!released)return SmoothSuperPreparation(clip,idle,phasedSpecial?specialElapsed/Mathf.Max(.001f,specialCast):progress/release);
                if(art.AuthoredBodyMotion&&(art.Id=="hymay"||art.Id=="tokoro"))
                    return new UnitPoseInterpolation.Sample(art.Id=="hymay"?art.Attack(facing):clip.Idle.Length>1?clip.Idle[1]:idle,idle,recovery);
                return UnitPoseInterpolation.Attack(clip.Special,Mathf.Min(1,clip.Special.Length-1),1,recovery,true,idle);
            }
            if(attacking)
            {
                bool contact=attackElapsed+.00001f>=attackContactDelay;
                float windup=attackElapsed/Mathf.Max(.001f,attackContactDelay);
                float recovery=Mathf.Clamp01((attackElapsed-attackContactDelay-attackHoldDuration)/Mathf.Max(.0001f,attackRecoveryDuration));
                var frames=animationProfiles?.Basic?.Frames(facing);
                if(frames!=null&&frames.Length>0)return UnitPoseInterpolation.Sequence(frames,contact?.55f+.45f*recovery:.45f*windup,idle);
                return UnitPoseInterpolation.Attack(clip.Attack,clip.AttackContactFrame,windup,recovery,contact,idle);
            }
            if(moving)
            {
                var hop=TileHopProfile.For(art.Id);
                if(hop.Walk||art.TravelMotion==UnitTravelMotion.Flying)
                {
                    float phase=walkElapsed*Mathf.Max(.1f,clip.MoveFramesPerSecond);
                    if(clip.Move==null||clip.Move.Length==0)return default;
                    int i=(int)phase%clip.Move.Length;
                    return new UnitPoseInterpolation.Sample(clip.Move[i],clip.Move[(i+1)%clip.Move.Length],phase-Mathf.Floor(phase));
                }
                var poses=art.TravelMotion==UnitTravelMotion.WholeBodyHop?art.WholeBodyHopUsesPoses?clip.HopLeft:null:leftFootHop?clip.HopLeft:clip.HopRight;
                return UnitPoseInterpolation.Hop(poses,idle,moveElapsed/Mathf.Max(.001f,moveDuration),hop.Prepare,hop.Air);
            }
            if(LunarGuard||unit!=null&&(unit.IsStunned||unit.IsEnergyLocked)||!ContainsPose(clip.Idle,body.sprite))return default;
            var cadence=IdlePose;
            if(!cadence.IsGesturing)return default;
            return UnitPoseInterpolation.Sequence(clip.Idle,cadence.Progress,idle);
        }
        static bool ContainsPose(Sprite[] frames,Sprite sprite)
        {if(frames==null)return false;foreach(var frame in frames)if(frame==sprite)return true;return false;}
        static UnitPoseInterpolation.Sample SmoothSuperPreparation(UnitDirectionalAnimation clip,Sprite idle,float progress)
        {
            float p=Mathf.Clamp01(progress);
            return new UnitPoseInterpolation.Sample(idle,clip.Special[0],Mathf.Clamp01(p/.65f));
        }
    }
}
