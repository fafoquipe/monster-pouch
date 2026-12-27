using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Isolated actors/canvas: no account, PlayerPrefs, save, scene or balance mutations.
public sealed class ProjectileArrivalRegressionPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    readonly List<GameObject> objects=new List<GameObject>();
    MatchController match; CombatSimulation simulation; BoardManager board; BoardWorldMapper mapper;
    CombatStatusEffects contacts; DocumentedBattleEffects documented; RectTransform canvas;
    BattleUnit source,target;
    GameObject Make(string name,params Type[] types){var go=new GameObject(name,types);objects.Add(go);return go;}
    void Set(string name,object value)=>typeof(MatchController).GetProperty(name).SetValue(match,value);
    void Tick(int value)=>typeof(CombatSimulation).GetField("tick",Hidden).SetValue(simulation,value);
    void ContactUpdate()=>typeof(CombatStatusEffects).GetMethod("LateUpdate",Hidden).Invoke(contacts,null);
    IList Active=>(IList)typeof(CombatStatusEffects).GetField("active",Hidden).GetValue(contacts);
    BattleUnit Unit(string id,BoardSide side,int range)
    {
        var stats=new UnitStats(100,1,range:range,attackInterval:100,moveInterval:100);
        typeof(UnitStats).GetField("definitionId",Hidden).SetValue(stats,id);
        typeof(UnitStats).GetField("usesDocumentedRules",Hidden).SetValue(stats,true);
        var unit=Make(id).AddComponent<WhelpUnit>();unit.Initialize(id,side,stats);return unit;
    }
    CombatAttackPresentationSnapshot Emission(bool ability)
        =>(CombatAttackPresentationSnapshot)typeof(CombatAttackPresentationSnapshot).GetConstructors(Hidden).Single()
          .Invoke(new object[]{source,target,ability?"drayven-marea-del-norte":"basic",ability,1L,.5f,null,null});
    void Attack(bool ability,bool projectile)
    {
        var property=typeof(CombatSimulation).GetProperty("CurrentAttackPresentation");property.SetValue(simulation,Emission(ability));
        try{((Delegate)typeof(MatchController).GetField("Attacked",Hidden).GetValue(match)).DynamicInvoke(source,target,projectile);}
        finally{property.SetValue(simulation,null);}
    }
    void Hit()
    {
        var hit=(CombatImpactPresentationSnapshot)typeof(CombatSimulation).GetMethod("CaptureImpactPresentation",Hidden)
            .Invoke(simulation,new object[]{source,target,"basic",false,false,true,true});
        if(contacts.ObserveContact(source,target,1,hit))contacts.PresentContact(source,target,hit,null);
        Assert.IsFalse(contacts.ObserveContact(source,target,1,hit),"Replayed receipts are ignored.");
    }
    void Expire()
    {foreach(var fx in Active)fx.GetType().GetField("Age").SetValue(fx,10f);ContactUpdate();}
    [SetUp] public void Setup()
    {
        board=Make("arrival-board").AddComponent<BoardManager>();board.BuildBoard();
        mapper=Make("arrival-mapper").AddComponent<BoardWorldMapper>();mapper.Configure(board,null,new Vector2(1.4f,-1.17f),Vector2.zero);
        simulation=new CombatSimulation(board);match=Make("arrival-match").AddComponent<MatchController>();match.enabled=false;
        Set("Board",board);Set("Mapper",mapper);Set("Simulation",simulation);Set("Phase",MatchPhase.Combat);
        canvas=Make("arrival-canvas",typeof(RectTransform)).GetComponent<RectTransform>();canvas.sizeDelta=new Vector2(540,960);
        var camera=Make("arrival-camera").AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.transform.position=new Vector3(0,0,-10);
        var owner=Make("arrival-presenters");contacts=owner.AddComponent<CombatStatusEffects>();contacts.Configure(match,canvas,camera);
        documented=owner.AddComponent<DocumentedBattleEffects>();documented.Configure(match,canvas,camera);
        source=Unit("drayven",BoardSide.Blue,1);target=Unit("target",BoardSide.Red,1);
        source.transform.position=Vector3.left;target.transform.position=new Vector3(1,1,0);
    }
    [TearDown] public void Cleanup()
    {simulation?.Stop();for(int i=objects.Count-1;i>=0;i--)if(objects[i]!=null)Object.DestroyImmediate(objects[i]);objects.Clear();}
    [UnityTest] public IEnumerator MeleeDrayvenSuperStillShowsItsCapturedFlightAndDoesNotApplyDamage()
    {
        Assert.IsFalse(DocumentedBattleEffects.HandlesProjectile(source));
        Attack(true,false);yield return null;
        var flight=canvas.GetComponentsInChildren<Image>().Single(x=>x.name=="aquarion-flight");
        Assert.IsNotNull(flight.sprite);Assert.Greater(flight.rectTransform.sizeDelta.x,0);
        Vector2 initial=flight.rectTransform.anchoredPosition;
        Set("Paused",true);yield return null;Assert.AreEqual(initial,flight.rectTransform.anchoredPosition);
        Set("Paused",false);Tick(2);yield return null;
        Assert.Greater(Vector2.Distance(initial,flight.rectTransform.anchoredPosition),.01f);
        Assert.AreEqual(100,target.CurrentHealth);Assert.IsNull(simulation.CurrentAttackPresentation);
        Tick(7);yield return null;yield return null;
        Assert.IsFalse(canvas.GetComponentsInChildren<Image>().Any(x=>x.name=="aquarion-flight"));
        Assert.AreEqual(100,target.CurrentHealth);
    }
    [Test] public void DrayvenBasicStaysMeleeAndItsContactDoesNotDisappearAtHalfPhase()
    {
        Attack(false,false);Assert.IsFalse(canvas.GetComponentsInChildren<Image>().Any(x=>x.name=="aquarion-flight"));
        Hit();Assert.AreEqual(1,contacts.ActiveContactCount);Set("Paused",true);
        var fx=Active.Cast<object>().Single(x=>x.GetType().GetField("Contact").GetValue(x)!=null);
        float duration=(float)fx.GetType().GetField("Duration").GetValue(fx);fx.GetType().GetField("Age").SetValue(fx,duration*.5f);
        typeof(CombatStatusEffects).GetMethod("DrawContact",Hidden).Invoke(contacts,new object[]{fx});
        var dome=canvas.GetComponentsInChildren<Image>().Single(x=>x.name=="torso-dome"&&x.isActiveAndEnabled);
        Assert.Greater(dome.color.a,.5f);Assert.AreEqual(100,target.CurrentHealth);
        Assert.AreEqual(1,source.BaseStats.AttackRange);
    }
    [Test] public void TamarKeepsItsArtAndFollowsAllEightProjectedHeadingsOnBothSides()
    {
        var rotation=typeof(DocumentedBattleEffects).GetMethod("AquarionFlightRotation",BindingFlags.Static|BindingFlags.NonPublic);
        var sprite=Resources.Load<Sprite>("MonsterPouch/Eronya/Aquarion/VFX/water-bolt");Assert.IsNotNull(sprite);
        foreach(int side in new[]{1,-1})for(int facing=0;facing<8;facing++)
        {
            float angle=facing*45f;var direction=new Vector2(Mathf.Cos(angle*Mathf.Deg2Rad),Mathf.Sin(angle*Mathf.Deg2Rad))*side;
            float projected=Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg;
            float result=(float)rotation.Invoke(null,new object[]{"maestro-de-las-mareas",projected});
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(projected,result)),Is.LessThan(.001f));
            var pose=AquarionFlightRendering.Sample(sprite,null,60,.42f,result);
            Assert.AreSame(sprite,pose.Sprite);Assert.AreEqual(result,pose.Rotation);
        }
    }
    [Test] public void TexturedPlanetRuptureUsesEveryOriginalFrameAndOneTileEnvelope()
    {
        var art=Resources.Load<MonsterPouch.Gameplay.Presentation.MartioVisualAssets>("MonsterPouch/Martio/MartioVisualAssets");Assert.IsNotNull(art);
        foreach(bool moon in new[]{false,true})
        {
            var frames=moon?art.Moon.Impact:art.Mars.Impact;Assert.AreEqual(4,frames.Length);
            for(int i=0;i<4;i++)
            {
                var pose=ProjectileFlightRendering.CelestialContact(frames,(i+.5f)/4*ProjectileFlightRendering.CelestialContactDuration,60,moon);
                Assert.AreSame(frames[i],pose.Sprite);Assert.IsTrue(pose.PreserveAspect);
                Assert.That(pose.Size.x*(moon?145f:144f)/222/60,Is.EqualTo(1).Within(.01f));
            }
            Assert.IsFalse(art.SampleShockwave(false,!moon,.1f,out _,out _,out _));
            Assert.IsTrue(art.SampleShockwave(true,!moon,.2f,out _,out float upgradedDiameter,out _));Assert.Greater(upgradedDiameter,1);
        }
    }
    [Test] public void DrayvenWaterAtlasHasEightDistinctFramesAndRespectsTheVisualExtent()
    {
        Assert.IsTrue(DrayvenWaterVisuals.Available);
        var flights=new HashSet<Sprite>();var impacts=new HashSet<Sprite>();var textures=new HashSet<Texture>();
        for(int i=0;i<4;i++)
        {
            var flight=DrayvenWaterVisuals.Sample(false,(i+.2f)/12,60,.6f,45);
            var impact=DrayvenWaterVisuals.Sample(true,(i+.2f)/4*.38f,60,.7f);
            flights.Add(flight.Sprite);impacts.Add(impact.Sprite);textures.Add(flight.Sprite.texture);textures.Add(impact.Sprite.texture);
            Assert.IsTrue(ProjectileVisualSizing.TryVisibleRect(null,flight.Sprite,out var bounds));
            Assert.That(Mathf.Max(flight.Size.x*bounds.width,flight.Size.y*bounds.height),Is.EqualTo(36).Within(.001f));
            Assert.AreEqual(45,flight.Rotation);Assert.Greater(impact.Color.a,0);
            Assert.AreEqual(Vector2.zero,DrayvenWaterVisuals.Sample(false,i,60,0).Size);
        }
        Assert.AreEqual(4,flights.Count);Assert.AreEqual(4,impacts.Count);Assert.AreEqual(1,textures.Count);
    }
    [Test] public void RepeatedContactBatchesReuseTheWarmedPoolAndLeaveHealthUnchanged()
    {
        for(int i=0;i<24;i++)Hit();Assert.AreEqual(24,contacts.ActiveContactCount);Expire();
        int warm=contacts.CreatedEffectCount;long before=GC.GetTotalMemory(false);
        for(int batch=0;batch<8;batch++){for(int i=0;i<24;i++)Hit();Assert.AreEqual(24,contacts.ActiveContactCount);Expire();}
        long after=GC.GetTotalMemory(false);
        Assert.AreEqual(warm,contacts.CreatedEffectCount);Assert.AreEqual(100,target.CurrentHealth);
        TestContext.WriteLine("Contact concurrency=24; reused batches=8; created="+warm+"; managed heap delta="+(after-before)+" bytes (not a per-frame GC allocation measurement)");
    }
    [TestCase("kazuru",false,false)]
    [TestCase("kazuru",true,false)]
    [TestCase("kayon",false,false)]
    [TestCase("kayon",true,false)]
    [TestCase("anuik",false,false)]
    [TestCase("anuik",true,false)]
    [TestCase("rosie",false,false)]
    [TestCase("rosie",true,false)]
    [TestCase("bugui",false,false)]
    [TestCase("bugui",true,false)]
    [TestCase("gochan",false,false)]
    [TestCase("gochan",true,false)]
    [TestCase("kayon",false,true)]
    [TestCase("kayon",true,true)]
    public void ActualFlightTracksTheVisibleCurveAcrossTurnsAndPauses(string id,bool red,bool nutcracker)
    {
        var actor=Unit(id,red?BoardSide.Red:BoardSide.Blue,6);
        if(nutcracker)actor.gameObject.AddComponent<CharacterSkinBinding>().Bind(CharacterSkinCatalog.Find("wudo-nutcracker"));
        actor.transform.position=Vector3.down*.5f;
        target.transform.position=Vector3.right*2;
        var flight=(IEnumerator)typeof(DocumentedBattleEffects).GetMethod("Flight",Hidden)
            .Invoke(documented,new object[]{actor,target,0,1f,0f,null,null});
        Assert.IsTrue(flight.MoveNext());
        var image=canvas.GetComponentsInChildren<Image>().Single(x=>x.name=="documented-projectile-"+id);
        Assert.IsNotNull(image.sprite,id);
        var rect=image.rectTransform;
        for(int i=0;i<8;i++)
        {
            var before=rect.anchoredPosition;
            target.transform.position=Quaternion.Euler(0,0,45*i)*Vector3.right*2;
            Tick(1+i);
            Assert.IsTrue(flight.MoveNext());
            var delta=rect.anchoredPosition-before;
            Assert.Greater(delta.sqrMagnitude,.001f);
            // Read the calibrated artwork axis, rather than assuming every source faces +X.
            var artworkAxis=id=="anuik"||id=="kayon"?Vector3.left:Vector3.right;
            var forward=(Vector2)(rect.localRotation*artworkAxis);
            Assert.Less(Vector2.Angle(delta,forward),.2f,id+" turn "+i);
            var rotation=rect.localRotation;
            Assert.IsTrue(flight.MoveNext());
            Assert.Less(Quaternion.Angle(rotation,rect.localRotation),.1f,"stationary "+i);
        }
        Assert.AreEqual(100,target.CurrentHealth);
    }
    [Test] public void IndependentOrientationsKeepAuthoredAxesAndLastNonzeroDirection()
    {
        var shots=new ProjectileFlightHeading[2];
        Assert.AreEqual(0,shots[0].Sample(Vector2.zero,Vector2.up,90),.01f);
        Assert.AreEqual(-90,shots[1].Sample(Vector2.zero,Vector2.down),.01f);
        Assert.AreEqual(90,shots[0].Sample(Vector2.left,Vector2.zero,90),.01f);
        Assert.AreEqual(90,shots[0].Sample(Vector2.left,Vector2.right,90),.01f);
        Assert.That(shots[1].Direction,Is.EqualTo(Vector2.down));
        Assert.AreEqual(45,shots[1].Sample(Vector2.one,Vector2.left),.01f);
    }
    [TestCase(true)]
    [TestCase(false)]
    public void BugrumReflectionsUseTheActorsFrozenCostumeAndStillFollowTheSameArc(bool santa)
    {
        var actor=Unit("bugaloo",BoardSide.Blue,1);
        var skin=CharacterSkinCatalog.Find("bugrum-santa-claus");
        if(santa)actor.gameObject.AddComponent<CharacterSkinBinding>().Bind(skin);
        var flight=(IEnumerator)typeof(DocumentedBattleEffects).GetMethod("ReflectedMoonFlight",Hidden)
            .Invoke(documented,new object[]{actor,target,1f});
        Assert.True(flight.MoveNext());
        var shot=canvas.GetComponentsInChildren<Image>().Single(i=>i.name=="Reflected moon projectile");
        Assert.NotNull(shot.sprite);
        Assert.AreEqual(santa,shot.sprite==CharacterSkinEffects.ReflectedProjectile(skin));
        if(santa)Assert.AreEqual("gift-flight",shot.sprite.name);
        Assert.True(shot.preserveAspect);
        Assert.False(shot.raycastTarget);
        Tick(10);Assert.False(flight.MoveNext());
        Assert.AreEqual(100,target.CurrentHealth);
    }
}
