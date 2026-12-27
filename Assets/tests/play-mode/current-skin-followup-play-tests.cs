using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

public sealed class CurrentSkinFollowupPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    readonly List<GameObject> objects=new List<GameObject>();
    GameObject Make(string name){var go=new GameObject(name);objects.Add(go);return go;}
    static void Sample(UnitPresentation v,float dt)=>typeof(UnitPresentation).GetMethod("AdvancePresentation",Hidden).Invoke(v,new object[]{dt});
    [SetUp] public void Begin(){CharacterSkinRuntime.Clear();CharacterSkinArtwork.Clear();UnitVisibleGeometry.Clear();}
    [TearDown] public void Cleanup(){CharacterSkinRuntime.Clear();CharacterSkinArtwork.Clear();foreach(var go in objects)if(go!=null)Object.DestroyImmediate(go);objects.Clear();}
    [TestCase("pombu-dragon")][TestCase("bugrum-santa-claus")][TestCase("floru-christmas-tree")][TestCase("brol-decorated")][TestCase("wudo-nutcracker")]
    public void CostumeKeepsSourceMotionClipLengthsRatesAndHudBodyAnchor(string id)
    {
        var skin=CharacterSkinCatalog.Find(id);var c=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+skin.CharacterId+"/Character");
        var a=c.Visuals;var b=CharacterSkinArtwork.Resolve(a,skin);
        Assert.AreEqual(a.TravelMotion,b.TravelMotion);Assert.AreEqual(a.WholeBodyHopUsesPoses,b.WholeBodyHopUsesPoses);
        Assert.AreEqual(a.IdleMotionAmount,b.IdleMotionAmount);Assert.AreEqual(a.IdlePauseMin,b.IdlePauseMin);Assert.AreEqual(a.IdlePauseMax,b.IdlePauseMax);
        for(int i=0;i<8;i++)
        {
            var x=a.Animation((UnitFacing)i);var y=b.Animation((UnitFacing)i);if(x==null)continue;
            foreach(string name in new[]{"Idle","Move","HopLeft","HopRight","OpeningJump","Tunnel","Attack","Death","Revive","Special"})
                Assert.AreEqual(((Sprite[])typeof(UnitDirectionalAnimation).GetField(name).GetValue(x))?.Length,
                    ((Sprite[])typeof(UnitDirectionalAnimation).GetField(name).GetValue(y))?.Length,id+" "+i+" "+name);
            Assert.AreEqual(x.AttackContactFrame,y.AttackContactFrame);Assert.AreEqual(x.IdleFramesPerSecond,y.IdleFramesPerSecond);
            Assert.AreEqual(x.MoveFramesPerSecond,y.MoveFramesPerSecond);Assert.AreEqual(x.SpecialDuration,y.SpecialDuration);
        }
        var board=Make("head parity board").AddComponent<BoardManager>();board.BuildBoard();var mapper=board.gameObject.AddComponent<BoardWorldMapper>();mapper.Configure(board,board.transform,Vector2.one,Vector2.zero);
        int cellX=2;var definition=c.CreateRuntimeDefinition();UnitPresentation View(UnitArt art,string name)
        {
            var go=Make(name);BattleUnit actor=definition.IsMonster?(BattleUnit)go.AddComponent<MonsterUnit>():go.AddComponent<WhelpUnit>();
            actor.Initialize(name,BoardSide.Blue,UnitStats.FromDefinition(definition,new OwnedUnit(definition)));
            Assert.IsTrue(board.TryOccupyCell(actor,cellX++,5));
            var view=go.AddComponent<UnitPresentation>();view.enabled=false;view.Configure(actor,mapper,art);Sample(view,0);return view;
        }
        var original=View(a,"base");var costume=View(b,"skin");
        Assert.That(Vector3.Distance(original.VitalsHeadWorldPosition-original.transform.position,costume.VitalsHeadWorldPosition-costume.transform.position),Is.LessThan(.002f),id+" HUD anchor");
        Assert.IsTrue(original.TryGetPresentationAnchors(out var aa));Assert.IsTrue(costume.TryGetPresentationAnchors(out var bb));
        Assert.That(Vector2.Distance(aa.ReferenceBodyWorldSize,bb.ReferenceBodyWorldSize),Is.LessThan(.002f),id+" effect calibration");
    }
    [TestCase(false)][TestCase(true)] public void BrolTreesNeverBreatheSquashOrSwapTheirIdleBody(bool decorated)
    {
        var source=BrolTreeArtwork.Art;Assert.AreEqual(0,source.IdleMotionAmount);
        var art=decorated?CharacterSkinArtwork.Summon(source,CharacterSkinCatalog.Find("brol-decorated")):source;
        Assert.AreEqual(0,art.IdleMotionAmount);var definition=BrolReworkDefinition.TreeDefinition(40);
        var actor=Make("stationary tree").AddComponent<WhelpUnit>();actor.Initialize("stationary tree",BoardSide.Blue,UnitStats.FromDefinition(definition),true);
        var view=actor.gameObject.AddComponent<UnitPresentation>();view.enabled=false;view.Configure(actor,null,art);Sample(view,0);
        var scale=view.VisualRoot.localScale;var point=view.VisualRoot.localPosition;var sprite=view.Renderer.sprite;
        for(int i=0;i<100;i++){Sample(view,.2f);Assert.AreEqual(scale,view.VisualRoot.localScale);Assert.AreEqual(point,view.VisualRoot.localPosition);Assert.AreSame(sprite,view.Renderer.sprite);}
        Assert.AreEqual(40,actor.CurrentHealth);
    }
}

public sealed class FloruChristmasTreeSpawnPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    InteractionCaptureGameView capture;EronyaMapTestAccount account;LocalGameUI ui;
    sealed class Owner:ICharacterSkinOwnership
    {public string ProfileId=>"floru-tree-spawn-fixture";public bool OwnsCharacter(string id)=>CharacterSkinSelection.KnownCharacter(id);public bool OwnsEntitlement(string id)=>id=="skin:floru-christmas-tree";}
    sealed class Preferences:ICharacterSkinPreferences
    {readonly Dictionary<string,string> values=new Dictionary<string,string>();public string Read(string k)=>values.TryGetValue(k,out var v)?v:"";public void Write(string k,string v)=>values[k]=v;}
    [UnitySetUp] public IEnumerator Begin()
    {
        capture=new InteractionCaptureGameView();yield return capture.Open();account=new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;Assert.IsTrue(ui.Match.StartMatch("cael",new[]{"flo"}));
        ui.Match.Player.AddCombatCoins(30);
        int slot=Array.FindIndex(ui.Match.Player.Offers.ToArray(),o=>o!=null&&o.UnitId=="flo");Assert.GreaterOrEqual(slot,0);
        Assert.IsTrue(ui.Match.BuyAndPlace(slot,ui.Match.Player.Offers[slot].Token,ui.Match.Board.GetCell(0,9)));
        Assert.IsTrue(ui.Match.Player.Owned.ContainsKey("flo"));ui.Match.Ready();
        float until=Time.realtimeSinceStartup+20;while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive);ui.Match.Pause(true);
        CharacterSkinRuntime.Bind(new Owner(),new Preferences());Assert.IsTrue(CharacterSkinRuntime.Select("flo","floru-christmas-tree"));yield return null;
    }
    [UnityTearDown] public IEnumerator End()
    {CharacterSkinRuntime.Clear();if(ui!=null){ui.Match.Pause(false);ui.Match.Menu();}account?.Dispose();capture.RestoreSelection();yield return capture.WaitForRestoration();}
    object Call(string name,params object[] values)
    {
        var m=typeof(CombatSimulation).GetMethod(name,Hidden);Assert.NotNull(m);var p=m.GetParameters();var args=new object[p.Length];
        for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:p[i].DefaultValue;return m.Invoke(ui.Match.Simulation,args);
    }
    [UnityTest] public IEnumerator RealSummonEventBindsTheOwnersTreeBeforeTheFlowerEffectReconfiguresIt()
    {
        Assert.IsNull(Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt").Get("flower"),"Regression requires the real missing catalog entry.");
        var owner=ui.Match.Actors[ui.Match.Player.Owned["flo"]];Assert.AreEqual(ui.Match.LocalSide,owner.Side);
        var cell=ui.Match.Board.GetAllCells().First(c=>!c.IsBlocked&&c.OccupiedBy==null&&c.ReservedBy==null);
        var stats=JsonUtility.ToJson(owner.BaseStats);Call("Spawn",Call("Clock",owner),cell,"flower");yield return null;
        // The live editable ability has health=15; 25 is only the document default.
        // Cosmetic substitution must preserve the configured summon health.
        int expectedHealth=Mathf.RoundToInt(ui.Match.Player.Owned["flo"].Definition.BaseAbility.Parameters.Single(p=>p.Key=="health").Value);
        Assert.Greater(expectedHealth,0);
        var tree=cell.OccupiedBy as BattleUnit;Assert.NotNull(tree);Assert.IsTrue(tree.IsCombatSummon);Assert.AreEqual(expectedHealth,tree.CurrentHealth);
        var skin=CharacterSkinCatalog.Find("floru-christmas-tree");Assert.AreSame(skin,tree.GetComponent<CharacterSkinBinding>()?.Skin);
        Assert.AreSame(CharacterSkinEffects.Prop(skin,0),tree.GetComponent<UnitPresentation>().Renderer.sprite);
        Assert.AreEqual("flo",ui.Match.Simulation.SummonerCharacterId(tree));Assert.AreEqual(stats,JsonUtility.ToJson(owner.BaseStats));Assert.AreSame(tree,cell.OccupiedBy);
        var view=tree.GetComponent<UnitPresentation>();var scale=view.VisualRoot.localScale;var point=view.VisualRoot.localPosition;var sprite=view.Renderer.sprite;
        for(int i=0;i<100;i++)
        {
            typeof(UnitPresentation).GetMethod("AdvancePresentation",Hidden).Invoke(view,new object[]{.2f});
            Assert.AreEqual(scale,view.VisualRoot.localScale);Assert.AreEqual(point,view.VisualRoot.localPosition);Assert.AreSame(sprite,view.Renderer.sprite);
        }
    }
}
