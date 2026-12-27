using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

public sealed class MinraOpeningVisualPlayTests
{
    [UnityTest] public IEnumerator OpeningPassesThroughEnemiesAndLandingOccupantHopsOnTheCombatClock()
    {
        var root=new GameObject("Minra flash and occupant hop");CombatSimulation sim=null;
        try
        {
            var board=root.AddComponent<BoardManager>();board.BuildBoard();
            var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,Vector2.one,Vector2.zero);
            var minraArt=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/la-minera/Character");
            var victimArt=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/bugaloo/Character");Assert.NotNull(minraArt);Assert.NotNull(victimArt);
            var def=minraArt.CreateRuntimeDefinition();
            def.PassiveAbility.Parameters=new[]{new AbilityParameter{Key="distance",Value=5},new AbilityParameter{Key="initialStepSeconds",Value=.3f}};
            BattleUnit Spawn(string name,BoardSide side,int x,int y,UnitStats stats)
            {
                var go=new GameObject(name);go.transform.SetParent(root.transform);var unit=go.AddComponent<WhelpUnit>();unit.Initialize(name,side,stats);
                typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(unit,true);Assert.IsTrue(board.TryOccupyCell(unit,x,y));return unit;
            }
            var minra=Spawn("minra",BoardSide.Blue,2,7,UnitStats.FromDefinition(def));
            var blocker=Spawn("intermediate enemy",BoardSide.Red,2,5,new UnitStats(1000,0));
            var victim=Spawn("landing occupant",BoardSide.Red,2,2,new UnitStats(1000,0));
            var minraView=minra.gameObject.AddComponent<UnitPresentation>();minraView.Configure(minra,mapper,minraArt.Visuals);minraView.enabled=false;
            var victimView=victim.gameObject.AddComponent<UnitPresentation>();victimView.Configure(victim,mapper,victimArt.Visuals);victimView.enabled=false;
            var advance=typeof(UnitPresentation).GetMethod("AdvancePresentation",BindingFlags.Instance|BindingFlags.NonPublic);
            sim=new CombatSimulation(board,101,0);minraView.BindDisplacementClock(()=>sim.PresentationElapsed,()=>sim.Elapsed);victimView.BindDisplacementClock(()=>sim.PresentationElapsed,()=>sim.Elapsed);
            CombatDisplacementSnapshot? hop=null;var steps=new List<CombatDisplacementSnapshot>();
            sim.Displaced+=s=>{
                if(s.Unit==minra){minraView.PresentDisplacement(s);if(s.From!=s.To&&s.Kind==CombatDisplacementKind.Tunnel)steps.Add(s);}
                if(s.Unit==victim){victimView.PresentDisplacement(s);if(s.Kind==CombatDisplacementKind.QuickHop)hop=s;}
            };
            sim.Begin(new[]{minra,blocker,victim});
            bool hidden=false,travelling=false;
            for(int i=0;i<100&&hop==null;i++)
            {
                sim.Step(.05f);advance.Invoke(minraView,new object[]{0f});
                if(minra.IsUnderground)
                {
                    hidden|=minraView.Renderer.forceRenderingOff;
                    travelling|=minraView.IsPresentingDisplacement;
                }
                yield return null;
            }
            Assert.NotNull(hop,"The landing occupant must be displaced, not Minra.");
            Assert.AreEqual(5,steps.Count);Assert.IsTrue(hidden);Assert.IsTrue(travelling);
            foreach(var step in steps)Assert.That((step.EndTick-step.StartTick)*CombatSimulation.TickDuration,Is.EqualTo(.3f).Within(.0001));
            Assert.AreSame(board.GetCell(2,2),minra.CurrentCell);Assert.AreSame(minra,minra.CurrentCell.OccupiedBy);
            Assert.AreSame(board.GetCell(2,5),blocker.CurrentCell);Assert.AreEqual(1000,victim.CurrentHealth);
            Assert.That((hop.Value.EndTick-hop.Value.StartTick)*CombatSimulation.TickDuration,Is.EqualTo(.2f).Within(.0001));
            Assert.IsTrue(victimView.IsPresentingDisplacement);
            sim.Step(.1f);advance.Invoke(victimView,new object[]{0f});
            Assert.IsTrue(victimView.TryGetPresentationAnchors(out var anchors));
            Assert.Greater(anchors.FootPivotWorldPosition.y-anchors.GroundWorldPosition.y,.03f,"The displaced occupant must visibly hop above the floor.");
            var foot=anchors.FootPivotWorldPosition;advance.Invoke(victimView,new object[]{1f});
            Assert.IsTrue(victimView.TryGetPresentationAnchors(out var paused));
            Assert.Less(Vector3.Distance(foot,paused.FootPivotWorldPosition),.0001f,"Rendering time cannot advance a paused combat hop.");
            float hopEnd=hop.Value.EndTick*CombatSimulation.TickDuration;
            sim.Step(hopEnd-sim.PresentationElapsed-.001f);advance.Invoke(victimView,new object[]{0f});
            Assert.IsTrue(victimView.IsPresentingDisplacement,"The hop must still be active 1 ms before its authored tick deadline.");
            sim.Step(.001f);advance.Invoke(victimView,new object[]{0f});
            Assert.That(sim.PresentationElapsed,Is.EqualTo(hopEnd).Within(.000001f));
            Assert.IsFalse(victimView.IsPresentingDisplacement);
            Assert.AreSame(victim,victim.CurrentCell.OccupiedBy);Assert.IsNull(victim.ReservedCell);
            Assert.IsFalse(victim.IsStunned);Assert.IsFalse(victim.IsBeingPushed);
        }
        finally {sim?.Stop();Object.DestroyImmediate(root);}
    }
}
