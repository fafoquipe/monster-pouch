using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Tests.EditMode
{
    // Native Unity geometry with controlled presentation events. No damage is
    // emitted by a renderer, no AI/Android/capture result is inferred from this fixture.
    public sealed class PersonalContactVisiblePositionTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;
        BoardManager board;
        BoardWorldMapper mapper;
        MatchController match;
        DocumentedBattleEffects effects;
        MonsterUnit source,target;
        UnitPresentation sourceView,targetView;
        KazuruRingOrbit orbit;
        Texture2D texture;
        Sprite sprite;
        float now;
        readonly List<GameObject> planes=new List<GameObject>();
        static readonly Type CastType=typeof(DocumentedBattleEffects).GetNestedType("BoardStrike",BindingFlags.NonPublic);
        static readonly Type GroundType=typeof(DocumentedBattleEffects).GetNestedType("BoardStrikeGround",BindingFlags.NonPublic);

        static object Call(object receiver,string name,params object[] args)=>receiver.GetType().GetMethod(name,Hidden).Invoke(receiver,args);
        static void Set(object receiver,string name,object value)=>receiver.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).SetValue(receiver,value);
        static T Get<T>(object receiver,string name)=>(T)receiver.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(receiver);
        static void Property(object receiver,string name,object value)=>receiver.GetType().GetProperty(name).SetValue(receiver,value);
        static void Near(Vector3 expected,Vector3 actual,string message="")=>Assert.Less(Vector3.Distance(expected,actual),.0001f,message);

        void Setup(BoardSide side)
        {
            root=new GameObject("personal-contact-fixture");
            board=root.AddComponent<BoardManager>();board.BuildBoard();mapper=root.AddComponent<BoardWorldMapper>();
            mapper.Configure(board,root.transform,new Vector2(1.4f,-.8f),Vector2.zero);
            texture=new Texture2D(4,4);sprite=Sprite.Create(texture,new Rect(0,0,4,4),new Vector2(.5f,0),4);
            source=Actor("kazuru",side,1,4,out sourceView);
            target=Actor("target",side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue,3,5,out targetView);
            match=root.AddComponent<MatchController>();match.enabled=false;
            Property(match,"Board",board);Property(match,"Mapper",mapper);Property(match,"Phase",MatchPhase.Combat);
            Property(match,"Simulation",new CombatSimulation(board));
            effects=root.AddComponent<DocumentedBattleEffects>();Set(effects,"match",match);
            orbit=source.gameObject.AddComponent<KazuruRingOrbit>();orbit.Configure(source,match);orbit.enabled=false;
        }
        MonsterUnit Actor(string id,BoardSide side,int x,int y,out UnitPresentation view)
        {
            var obj=new GameObject(id);obj.transform.SetParent(root.transform,false);
            var actor=obj.AddComponent<MonsterUnit>();actor.Initialize(id,side,new UnitStats(100,10));
            Assert.True(board.TryOccupyCell(actor,board.GetCell(x,y)));
            var art=new UnitArt{Id=id,Portrait=sprite,ReferencePixelWidth=4,VitalsHeadAnchor=Vector2.up,
                TravelMotion=UnitTravelMotion.WholeBodyHop,WholeBodyHopUsesPoses=true};
            for(int i=0;i<8;i++)art.DirectionalAnimations[i]=new UnitDirectionalAnimation{
                Idle=new[]{sprite},HopLeft=new[]{sprite,sprite,sprite},OpeningJump=new[]{sprite,sprite,sprite}};
            view=obj.AddComponent<UnitPresentation>();view.Configure(actor,mapper,art);view.SnapToCell();view.enabled=false;
            view.BindDisplacementClock(()=>now,()=>now);return actor;
        }
        void Hold(MonsterUnit actor,UnitPresentation view,float progress,string control)
        {
            var origin=actor.CurrentCell;var destination=board.GetCell(origin.X+1,origin.Y);
            Assert.True(board.TryReserveCell(actor,destination));
            view.Move(mapper.GetWorldPosition(origin),mapper.GetWorldPosition(destination),1);
            // Progress is within flight, not the anticipation hold before takeoff.
            var profile=TileHopProfile.For(actor.UnitId);float sample=profile.Prepare+profile.Air*progress;
            now+=sample;view.AdvancePresentation(sample);
            Property(actor,control,true);board.CancelReservation(actor);view.AdvancePresentation(0);
            var heldGround=view.VisibleGroundWorldPosition;
            now+=.2f;view.AdvancePresentation(.2f);
            Near(heldGround,view.VisibleGroundWorldPosition,"Control holds the ground position while the visible body can settle or tilt.");
            Assert.Greater(Vector3.Distance(view.VisibleGroundWorldPosition,mapper.GetWorldPosition(origin)),.01f);
        }
        object Cast(string id)
        {
            var catalog=Resources.Load<BoardWeaponStrikeVisuals>("MonsterPouch/BoardWeaponStrikes/BoardWeaponStrikeVisuals");
            Assert.NotNull(catalog);var art=catalog.Get(id);Assert.NotNull(art?.Sprite);
            var emission=typeof(CombatAttackPresentationSnapshot).GetConstructors(Hidden).Single().Invoke(
                new object[]{source,target,id,false,777L,0f,null,null});
            var cast=Activator.CreateInstance(CastType,true);
            Set(cast,"Emission",emission);Set(cast,"Simulation",match.Simulation);Set(cast,"Art",art);
            Set(cast,"Phase",new BoardWeaponStrikePhase(0,.08f,.06f));Set(cast,"AttackReset",source.AttackResetVersion);
            Set(cast,"SourceGround",Activator.CreateInstance(GroundType,new object[]{source}));
            Set(cast,"TargetGround",Activator.CreateInstance(GroundType,new object[]{target}));
            ((IList)Get<object>(effects,"boardStrikes")).Add(cast);
            Call(effects,"ContactBoardWeaponStrike",source,target);
            Assert.True(Get<BoardWeaponStrikePhase>(cast,"Phase").Contact,"Only the explicit contact callback confirms this fixture's strike.");
            planes.Add(Get<Transform>(cast,"Plane").gameObject);return cast;
        }
        void Draw(object cast)=>Call(effects,"DrawBoardWeaponStrike",cast);
        void AssertGroundContact(object cast)
        {
            Near(sourceView.VisibleGroundWorldPosition,Get<Vector3>(cast,"Source"));
            Near(targetView.VisibleGroundWorldPosition,Get<Vector3>(cast,"Target"));
            var renderer=Get<SpriteRenderer>(cast,"Renderer");var art=Get<BoardWeaponStrikeVisual>(cast,"Art");
            float progress=Get<BoardWeaponStrikePhase>(cast,"Phase").Progress;
            Near(Vector3.Lerp(Get<Vector3>(cast,"Source"),Get<Vector3>(cast,"Target"),progress),
                renderer.transform.TransformPoint(Vector3.right*art.TipPixels/art.Sprite.pixelsPerUnit),"Actual ground-plane tip follows the visible actors.");
        }
        void StrikeAtContact()
        {
            orbit.enabled=true;orbit.Strike(target);Set(orbit,"strikeTime",CombatSimulation.GetAttackWindup(source));
            Call(orbit,"AdvanceOrbit",0f);
        }

        [TestCase(BoardSide.Blue,.3f,"IsStunned")][TestCase(BoardSide.Blue,.7f,"IsStunned")]
        [TestCase(BoardSide.Blue,.3f,"IsRooted")][TestCase(BoardSide.Blue,.7f,"IsRooted")]
        [TestCase(BoardSide.Red,.3f,"IsStunned")][TestCase(BoardSide.Red,.7f,"IsStunned")]
        [TestCase(BoardSide.Red,.3f,"IsRooted")][TestCase(BoardSide.Red,.7f,"IsRooted")]
        public void HeldBodyAndGroundContactsUseVisiblePositionForBothTeams(BoardSide side,float progress,string control)
        {
            Setup(side);Hold(target,targetView,progress,control);Hold(source,sourceView,.4f,"IsRooted");
            int sourceHealth=source.CurrentHealth,targetHealth=target.CurrentHealth;
            Call(orbit,"AdvanceOrbit",.05f);
            var body=sourceView.Renderer;float height=body.bounds.size.y*.78f;
            var ring=Get<SpriteRenderer[]>(orbit,"rings")[1];float angle=Get<float>(orbit,"time")*2.6f+Mathf.PI*2/3;
            Near(new Vector3(body.bounds.center.x,sourceView.VisualRoot.position.y+height*.48f,body.transform.position.z)+
                new Vector3(Mathf.Cos(angle)*body.bounds.size.x*.68f*.65f,Mathf.Sin(angle)*height*.16f,0),ring.transform.position);
            StrikeAtContact();
            // Personal contact rotates with the visible body; ground-plane strikes below
            // remain on the held floor position. The offset is already in world units.
            Near((targetView.VisualRoot.position+targetView.VisibleHeadWorldPosition)*.5f,
                Get<SpriteRenderer[]>(orbit,"rings")[0].transform.position,"The ring contacts the tilted body, not the upright HUD axis.");
            foreach(string id in new[]{"cael","palista"}){var cast=Cast(id);AssertGroundContact(cast);}
            Assert.AreEqual(sourceHealth,source.CurrentHealth);Assert.AreEqual(targetHealth,target.CurrentHealth);
        }

        [TestCase(BoardSide.Blue,"cael")][TestCase(BoardSide.Red,"cael")]
        [TestCase(BoardSide.Blue,"palista")][TestCase(BoardSide.Red,"palista")]
        public void ContactTailTracksLethalPushAndKeepsLastSampleAfterRetirement(BoardSide side,string id)
        {
            Setup(side);var cast=Cast(id);var origin=target.CurrentCell;var destination=board.GetCell(4,5);
            Assert.True(board.TryRepositionUnit(target,destination));target.BeginPush(.6f);
            targetView.PresentDisplacement(new CombatDisplacementSnapshot(target,origin,destination,CombatDisplacementKind.ForcedPush,1,0,6,false));
            now=.2f;targetView.AdvancePresentation(0);StrikeAtContact();
            target.ApplyDamage(1000);board.ReleaseUnit(target);targetView.Die();
            Assert.True(targetView.IsFinishingLethalPush);Assert.False(target.IsAlive);
            var phase=Get<BoardWeaponStrikePhase>(cast,"Phase");
            now=.22f;targetView.AdvancePresentation(0);phase.Advance(.02f,0,.1f);Draw(cast);AssertGroundContact(cast);
            Call(orbit,"AdvanceOrbit",0f);
            var tracker=Get<ProjectileVisualTarget>(orbit,"strikeTarget");
            Near(tracker.Sample(),Get<SpriteRenderer[]>(orbit,"rings")[0].transform.position);
            now=.24f;targetView.AdvancePresentation(0);phase.Advance(.02f,0,.1f);Draw(cast);AssertGroundContact(cast);
            phase.Advance(.021f,0,.1f);
            Assert.False((bool)Call(effects,"BoardStrikeValid",cast),"Contact tail ends with its original duration, before the longer push.");
            // Inspect the sampler independently after the short accent has ended.
            // The effect must not remain alive for the entire death animation.
            now=.6f;targetView.AdvancePresentation(0);Call(effects,"SampleBoardWeaponStrike",cast);
            Assert.False(targetView.IsFinishingLethalPush);Assert.False(targetView.DeathFinished);
            now=1.3f;targetView.AdvancePresentation(.7f);Call(effects,"SampleBoardWeaponStrike",cast);Assert.True(targetView.DeathFinished);
            var last=Get<Vector3>(cast,"Target");target.gameObject.SetActive(false);target.transform.position+=Vector3.one*30;
            Call(effects,"SampleBoardWeaponStrike",cast);Near(last,Get<Vector3>(cast,"Target"),"No logical/root fallback after the visible figure retires.");
        }

        [TestCase(BoardSide.Blue)][TestCase(BoardSide.Red)]
        public void PauseResetDisableAndDeathDoNotReviveAnOldStrike(BoardSide side)
        {
            Setup(side);StrikeAtContact();var rings=Get<SpriteRenderer[]>(orbit,"rings");var position=rings[0].transform.position;
            float elapsed=Get<float>(orbit,"strikeTime");Property(match,"Paused",true);Call(orbit,"AdvanceOrbit",10f);
            Near(position,rings[0].transform.position);Assert.AreEqual(elapsed,Get<float>(orbit,"strikeTime"));
            var cast=Cast("cael");var phase=Get<BoardWeaponStrikePhase>(cast,"Phase");phase.Advance(0,0,.1f);
            Assert.AreEqual(0,phase.Returning);Property(match,"Paused",false);
            target.ResetForCombat();Call(orbit,"AdvanceOrbit",0f);Assert.Less(Get<float>(orbit,"strikeTime"),0);
            Assert.False((bool)Call(effects,"BoardStrikeValid",cast));
            StrikeAtContact();orbit.runInEditMode=true;orbit.enabled=false;orbit.enabled=true;Call(orbit,"AdvanceOrbit",0f);
            Assert.Less(Get<float>(orbit,"strikeTime"),0,"Disable/re-enable cannot replay a previous strike.");
            StrikeAtContact();source.ResetForCombat();Call(orbit,"AdvanceOrbit",0f);Assert.Less(Get<float>(orbit,"strikeTime"),0);
            source.ResetForCombat();StrikeAtContact();Assert.GreaterOrEqual(Get<float>(orbit,"strikeTime"),0,"A new-generation strike before its first LateUpdate is not stale.");
            StrikeAtContact();source.ApplyDamage(1000);board.ReleaseUnit(source);sourceView.Die();Call(orbit,"AdvanceOrbit",0f);
            Assert.Less(Get<float>(orbit,"strikeTime"),0);Assert.True(rings.All(r=>r.enabled),"Idle rings follow the visible death tail.");
            now=1;sourceView.AdvancePresentation(1);Call(orbit,"AdvanceOrbit",0f);Assert.True(rings.All(r=>!r.enabled));
        }
        [TearDown] public void Cleanup()
        {
            foreach(var plane in planes)if(plane!=null)Object.DestroyImmediate(plane);planes.Clear();
            if(root!=null)Object.DestroyImmediate(root);if(sprite!=null)Object.DestroyImmediate(sprite);if(texture!=null)Object.DestroyImmediate(texture);
            now=0;
        }
    }
}
