using System.Collections;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class MineraTunnelPresentationPlayTests
{
    [UnityTest] public IEnumerator EntryTravelAndExitFollowTheCombatClock()
    {
        var root=new GameObject("minera-tunnel-play");var board=root.AddComponent<BoardManager>();board.BuildBoard();
        var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,Vector2.one,Vector2.zero);
        CombatSimulation sim=null;
        try
        {
            var asset=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/la-minera/Character");Assert.NotNull(asset);
            var def=asset.CreateRuntimeDefinition();
            def.PassiveAbility.Parameters=new[]{new AbilityParameter{Key="distance",Value=2}};
            def.Tricks[0].Parameters=new[]{new AbilityParameter{Key="entryDuration",Value=.2f},
                new AbilityParameter{Key="exitDuration",Value=.2f},new AbilityParameter{Key="burrowDepth",Value=.25f},
                new AbilityParameter{Key="dustSize",Value=1.5f},new AbilityParameter{Key="dustCount",Value=4}};
            def.MoveInterval=.2f;
            var owned=new OwnedUnit(def);owned.Tricks[0]=true;
            var actorObject=new GameObject("miner");actorObject.transform.SetParent(root.transform);
            var miner=actorObject.AddComponent<WhelpUnit>();miner.Initialize("miner",BoardSide.Blue,UnitStats.FromDefinition(def,owned));
            Assert.IsTrue(board.TryOccupyCell(miner,2,7));
            var enemyObject=new GameObject("enemy");enemyObject.transform.SetParent(root.transform);
            var enemy=enemyObject.AddComponent<WhelpUnit>();enemy.Initialize("enemy",BoardSide.Red,new UnitStats(1000,0));
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(enemy,true);Assert.IsTrue(board.TryOccupyCell(enemy,2,4));
            var view=actorObject.AddComponent<UnitPresentation>();view.enabled=false;view.Configure(miner,mapper,asset.Visuals);view.SnapToCell();
            var advance=typeof(UnitPresentation).GetMethod("AdvancePresentation",BindingFlags.Instance|BindingFlags.NonPublic);
            sim=new CombatSimulation(board,1,0);sim.Displaced+=snapshot=>view.PresentDisplacement(snapshot);sim.Begin(new[]{miner,enemy});
            sim.Step(.1f);advance.Invoke(view,new object[]{0f});
            Assert.Greater(miner.BurrowEntryRemaining,0f);Assert.IsTrue(view.IsPresentingDisplacement);
            Assert.IsFalse(miner.IsUnderground);Assert.IsTrue(view.Renderer.enabled);Assert.IsFalse(view.Renderer.forceRenderingOff);yield return null;
            sim.Step(.1f);advance.Invoke(view,new object[]{0f});
            Assert.IsTrue(miner.IsUnderground);Assert.IsTrue(view.IsPresentingDisplacement);
            sim.Step(.1f);advance.Invoke(view,new object[]{0f});
            foreach(var renderer in actorObject.GetComponentsInChildren<SpriteRenderer>())
                Assert.IsTrue(renderer.forceRenderingOff,renderer.name+" visible underground");
            view.SetFullyHidden(false);
            Assert.IsTrue(view.Renderer.forceRenderingOff,"An independent reveal must preserve the underground state.");
            for(int i=0;i<30&&miner.BurrowExitRemaining<=0;i++){sim.Step(.1f);advance.Invoke(view,new object[]{0f});}
            Assert.Greater(miner.BurrowExitRemaining,0f);Assert.IsFalse(miner.IsUnderground);Assert.IsTrue(view.IsPresentingDisplacement);Assert.IsFalse(view.Renderer.forceRenderingOff);
            yield return null;
            for(int i=0;i<10&&miner.BurrowExitRemaining>0;i++){sim.Step(.1f);advance.Invoke(view,new object[]{0f});}
            Assert.AreEqual(0f,miner.BurrowExitRemaining);
            Assert.IsFalse(view.IsPresentingDisplacement);Assert.AreSame(miner,miner.CurrentCell.OccupiedBy);
        }
        finally{sim?.Stop();Object.DestroyImmediate(root);}
    }
}
