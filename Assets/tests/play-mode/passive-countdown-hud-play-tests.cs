using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Status;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class PassiveCountdownHudPlayTests
{
    GameObject root;
    UnitStatusBadges hud;
    [SetUp]public void Setup()
    {
        root=new GameObject("Passive countdown fixture",typeof(RectTransform));
        ((RectTransform)root.transform).sizeDelta=new Vector2(52,28);
        hud=root.AddComponent<UnitStatusBadges>();
    }
    [TearDown]public void Cleanup(){if(root!=null)Object.DestroyImmediate(root);}
    Transform Passive(string id)=>root.transform.Find("passive-"+id);
    void Present(int attacks,float clock,string id="trimol-boulder",int every=3)
        =>hud.Present(Array.Empty<ActiveStatus>(),new[]{new PassiveProgress(id,attacks,every)},clock);
    void Count(string id,string expected)
    {
        var passive=Passive(id);Assert.NotNull(passive);
        Assert.AreEqual(expected,passive.GetComponentInChildren<Text>().text);
        Assert.AreEqual(expected=="",passive.GetComponentInChildren<Image>().enabled);
    }

    [Test]public void InitialTwoOneProcAndExpiryPreserveTheSameCircle()
    {
        Present(0,0);Count("trimol-boulder","3");var ring=Passive("trimol-boulder").GetComponent<CombatBadgeRing>();
        Present(1,.1f);Count("trimol-boulder","2");
        Present(2,.2f);Count("trimol-boulder","1");Assert.IsTrue(ring.IsReady);
        Present(3,.3f);Count("trimol-boulder","");
        Assert.AreSame(ring,Passive("trimol-boulder").GetComponent<CombatBadgeRing>());
        Assert.AreSame(RuleEffectHudIcons.Small(RuleEffectId.Stun),Passive("trimol-boulder").GetComponentInChildren<Image>().sprite);
        Assert.AreEqual(1,ring.RemainingFraction,"The proc notice is not a buff-duration wedge.");
        Present(3,.76f);Count("trimol-boulder","3");Assert.IsFalse(ring.IsReady);
    }

    [Test]public void PausedClockSkippedCyclesAndRecreatedHudNeverReplayAnOldProc()
    {
        Present(30,10);Count("trimol-boulder","3"); // First binding baselines ten historical cycles.
        Present(42,10.1f);Count("trimol-boulder",""); // Four skipped procs produce one notice.
        for(int i=0;i<20;i++)Present(42,10.1f);Count("trimol-boulder",""); // Paused.
        Present(42,10.56f);Count("trimol-boulder","3");
        Present(42,11);Count("trimol-boulder","3"); // Same sequence cannot extend/replay.
        Present(45,11.1f);Count("trimol-boulder","");
        hud.enabled=false;hud.enabled=true;Present(45,11.2f);Count("trimol-boulder","3");
        Present(0,0);Count("trimol-boulder","3"); // Round reset/rewound clock baselines cleanly.
        Present(3,.1f);Count("trimol-boulder","");
    }

    [Test]public void EveryOneAndEditedPeriodRequireANewActivationSequence()
    {
        const string id="robtron-alternating-critical";
        Present(19,0,id,1);Count(id,"1");
        Present(20,.1f,id,1);Count(id,"");
        Assert.AreSame(RuleEffectHudIcons.Small(RuleEffectId.DamageMultiply),Passive(id).GetComponentInChildren<Image>().sprite);
        Present(20,.56f,id,1);Count(id,"1");
        Present(20,.6f,id,2);Count(id,"2"); // A balance change is not a proc.
        Present(22,.7f,id,2);Count(id,"");
    }

    [TestCase("tsu-root",RuleEffectId.RootGum)]
    [TestCase("akryn-draining-spin",RuleEffectId.EnergyDrain)]
    [TestCase("drayven-dominio-de-las-mareas",RuleEffectId.DamageAdd)]
    [TestCase("antidota-savia-compartida",RuleEffectId.Heal)]
    [TestCase("lethal-hit",RuleEffectId.Execute)]
    public void ActivationUsesTheActualEffectRatherThanGenericDamage(string id,RuleEffectId effect)
    {
        Present(0,0,id);Present(3,.1f,id);Count(id,"");
        Assert.NotNull(Passive(id).GetComponentInChildren<Image>().sprite);
        Assert.AreSame(RuleEffectHudIcons.Small(effect),Passive(id).GetComponentInChildren<Image>().sprite);
    }

    [Test]public void MusicalNoteKeepsItsSpecificCombinedOutcomeArtwork()
    {
        const string id="alvora-resounding-note";Present(0,0,id);Present(3,.1f,id);Count(id,"");
        Assert.NotNull(AbilityArtwork.Get(id));
        Assert.AreSame(AbilityArtwork.Get(id),Passive(id).GetComponentInChildren<Image>().sprite);
        Assert.AreNotSame(RuleEffectHudIcons.Small(RuleEffectId.DamageAdd),Passive(id).GetComponentInChildren<Image>().sprite);
    }

    [Test]public void RealPersistentEffectExpiresSeparatelyFromTheProcAcknowledgment()
    {
        const string id="robtron-alternating-critical";
        hud.PresentEffects(new[]{new ActorEffectBadge(RuleEffectId.DamageAdd,2)},new[]{new PassiveProgress(id,0,2)},0);
        hud.PresentEffects(new[]{new ActorEffectBadge(RuleEffectId.DamageAdd,1.8f)},new[]{new PassiveProgress(id,2,2)},.2f);
        var status=root.transform.Find("status-"+RuleEffectSymbolCatalog.StatusId(RuleEffectId.DamageAdd));
        Assert.NotNull(status);Count(id,"");
        hud.PresentEffects(new[]{new ActorEffectBadge(RuleEffectId.DamageAdd,1.2f)},new[]{new PassiveProgress(id,2,2)},.8f);
        Count(id,"2");Assert.IsTrue(status.gameObject.activeSelf);
        Assert.That(status.GetComponent<CombatBadgeRing>().RemainingFraction,Is.EqualTo(.6f).Within(.001f));
        hud.PresentEffects(Array.Empty<ActorEffectBadge>(),new[]{new PassiveProgress(id,2,2)},2.1f);
        Assert.IsFalse(status.gameObject.activeSelf);Assert.AreEqual(1,hud.VisibleCount);Count(id,"2");
    }

    [Test]public void Qa17StableStackLeavesIconAndTextCleanWhileTimerAdvances()
    {
        var effect=new[]{new ActorEffectBadge(RuleEffectId.Burn,4,3,true)};
        var none=Array.Empty<PassiveProgress>();
        hud.PresentEffects(effect,none,0);
        var ring=hud.GetComponentInChildren<CombatBadgeRing>();
        var icon=ring.GetComponentInChildren<Image>();var label=ring.GetComponentInChildren<Text>();
        Assert.NotNull(icon.sprite);Assert.AreSame(RuleEffectHudIcons.Small(RuleEffectId.Burn),icon.sprite);
        Assert.AreEqual("3",label.text);
        int icons=0,texts=0,rings=0;
        icon.RegisterDirtyVerticesCallback(()=>icons++);
        label.RegisterDirtyVerticesCallback(()=>texts++);
        ring.RegisterDirtyVerticesCallback(()=>rings++);
        for(int frame=1;frame<=120;frame++)
        {
            float elapsed=frame/60f;
            effect[0]=new ActorEffectBadge(RuleEffectId.Burn,4-elapsed,3,true);
            hud.PresentEffects(effect,none,elapsed);
        }
        Assert.AreEqual(0,icons,"A stable cropped sprite must never be replaced with the generic icon.");
        Assert.AreEqual(0,texts,"Never clear and rewrite a stable stack count.");
        Assert.Greater(rings,0);Assert.AreEqual(.5f,ring.RemainingFraction,.0001f);
        Assert.AreEqual("3",label.text);
        effect[0]=new ActorEffectBadge(RuleEffectId.Burn,1.9f,4,true);
        hud.PresentEffects(effect,none,2.1f);
        Assert.AreEqual("4",label.text);Assert.Greater(texts,0);Assert.AreEqual(0,icons);
        hud.Present(new[]{new ActiveStatus("burn",1.8f)},none,2.2f);
        Assert.Greater(icons,0);Assert.AreSame(CombatHudSymbols.Get("burn"),icon.sprite);
        Assert.AreEqual("",label.text);
        hud.PresentEffects(effect,none,2.3f);
        Assert.AreEqual("4",label.text);Assert.AreSame(RuleEffectHudIcons.Small(RuleEffectId.Burn),icon.sprite);
    }

    [Test]public void Qa17RecycledBadgeRestoresCountsAndCroppedArtwork()
    {
        var none=Array.Empty<PassiveProgress>();
        hud.PresentEffects(new[]{new ActorEffectBadge(RuleEffectId.Burn,4,7)},none,0);
        var ring=hud.GetComponentInChildren<CombatBadgeRing>();
        var label=ring.GetComponentInChildren<Text>();var icon=ring.GetComponentInChildren<Image>();
        Assert.AreEqual("7",label.text);
        hud.PresentEffects(Array.Empty<ActorEffectBadge>(),none,.1f);
        Assert.AreEqual(0,hud.VisibleCount);Assert.IsFalse(ring.gameObject.activeSelf);
        hud.PresentEffects(new[]{new ActorEffectBadge(RuleEffectId.AbsorptionShield)},none,.2f);
        Assert.AreSame(ring,hud.GetComponentInChildren<CombatBadgeRing>());
        Assert.AreEqual("",label.text);Assert.IsTrue(icon.enabled);
        Assert.AreSame(RuleEffectHudIcons.Small(RuleEffectId.AbsorptionShield),icon.sprite);
        hud.PresentEffects(new[]{new ActorEffectBadge(RuleEffectId.AbsorptionShield,-1,1,true)},none,.3f);
        Assert.AreEqual("1",label.text);
        hud.PresentEffects(new[]{new ActorEffectBadge(RuleEffectId.AbsorptionShield,-1,1,false)},none,.4f);
        Assert.AreEqual("",label.text);
        hud.PresentEffects(new[]{new ActorEffectBadge(RuleEffectId.AbsorptionShield,-1,1,true)},none,.5f);
        Assert.AreEqual("1",label.text);
        hud.PresentEffects(new[]{new ActorEffectBadge(RuleEffectId.AbsorptionShield,-1,8),
            new ActorEffectBadge(RuleEffectId.AbsorptionShield,-1,7)},none,.6f);
        Assert.AreEqual(1,hud.VisibleCount);Assert.AreEqual("7",label.text,"Last input still supplies the count.");
        Assert.AreEqual(new Vector2(18,18),icon.rectTransform.sizeDelta);
    }

    [Test]public void LargerSymbolsWrapAboveBothGaugesWithoutDroppingStates()
    {
        hud.Present(new[]{new ActiveStatus("burn",2),new ActiveStatus("slow",2),new ActiveStatus("shield",2),new ActiveStatus("haste",2)},new[]{new PassiveProgress("bonus-hit",0,3)},0);
        Assert.AreEqual(5,hud.VisibleCount);
        var rings=hud.GetComponentsInChildren<CombatBadgeRing>();
        foreach(var ring in rings)
        {
            var rect=(RectTransform)ring.transform;
            Assert.AreEqual(new Vector2(21,21),rect.sizeDelta);
            Assert.Greater(rect.anchoredPosition.y-rect.sizeDelta.y*.5f,0,"All circles stay above the parent HP gauge.");
            var image=ring.GetComponentInChildren<Image>();Assert.AreEqual(new Vector2(18,18),image.rectTransform.sizeDelta);Assert.IsFalse(image.raycastTarget);
        }
        for(int a=0;a<rings.Length;a++)for(int b=a+1;b<rings.Length;b++)
        {
            var x=(RectTransform)rings[a].transform;var y=(RectTransform)rings[b].transform;
            Assert.IsTrue(Mathf.Abs(x.anchoredPosition.x-y.anchoredPosition.x)>=21||Mathf.Abs(x.anchoredPosition.y-y.anchoredPosition.y)>=21);
        }
    }

    [TestCase("anuik")][TestCase("cael")][TestCase("drayven")][TestCase("korran")][TestCase("alveyr")][TestCase("serya")]
    public void HeroVitalsRespectTheActiveBuildAndPreserveBarAnchorsAfterUpgrade(string id)
    {
        var definition=DocumentedRoster.CreateAll().Single(d=>d.Id==id);var owned=new OwnedUnit(definition);
        var actor=new GameObject("Actor").AddComponent<WhelpUnit>();
        try
        {
            actor.Initialize(id,BoardSide.Blue,UnitStats.FromDefinition(definition,owned));var vitals=root.AddComponent<UnitVitalsUI>();
            vitals.Refresh(actor,owned,0,BoardSide.Blue);var emblem=root.transform.Find("Faction leader emblem").GetComponent<Image>();
            Assert.AreEqual(new Vector2(32,28),emblem.rectTransform.sizeDelta);Assert.IsFalse(emblem.GetComponent<Outline>().enabled);
            Assert.AreSame(LeaderBadgeArtwork.Get(id,false),emblem.sprite);
            owned.Tricks[0]=true;typeof(OwnedUnit).GetProperty("UpgradePurchasedRound").SetValue(owned,1);actor.Initialize(id,BoardSide.Blue,UnitStats.FromDefinition(definition,owned));vitals.Refresh(actor,owned,0,BoardSide.Blue);
            Assert.AreSame(LeaderBadgeArtwork.Get(id,true),emblem.sprite);Assert.IsTrue(emblem.GetComponent<Outline>().enabled);
            Assert.IsFalse(emblem.raycastTarget);Assert.AreEqual(-1,vitals.BottomEdge);
            Assert.Less(emblem.rectTransform.anchoredPosition.y+emblem.rectTransform.sizeDelta.y+1,28+12-21*.5f,"Even the upgraded outline stays below the first status row.");
        }
        finally{Object.DestroyImmediate(actor.gameObject);}
    }

    [TestCase(1)][TestCase(2)][TestCase(3)]
    public void LargerWhelpUpgradeStarsStayDistinctAndLeftOfTheGauge(int count)
    {
        var definition=DocumentedRoster.CreateTrimol();var owned=new OwnedUnit(definition);
        for(int i=0;i<count;i++)owned.Tricks[i]=true;
        var actor=new GameObject("Star actor").AddComponent<WhelpUnit>();
        var mesh=new Mesh();
        try
        {
            actor.Initialize("stars",BoardSide.Blue,UnitStats.FromDefinition(definition,owned));var vitals=root.AddComponent<UnitVitalsUI>();vitals.Refresh(actor,owned,0,BoardSide.Blue);
            using(var vertices=new VertexHelper())
            {
                typeof(UnitVitalsUI).GetMethod("OnPopulateMesh",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic,
                    null,new[]{typeof(VertexHelper)},null).Invoke(vitals,new object[]{vertices});vertices.FillMesh(mesh);
            }
            var origin=((RectTransform)root.transform).rect.min;var points=mesh.vertices;
            var left=points.Where(v=>v.x<origin.x).ToArray();Assert.IsNotEmpty(left);
            Assert.Less(left.Max(v=>v.x),origin.x,"The larger upgrade stars leave a gap before HP.");
            Assert.GreaterOrEqual(left.Min(v=>v.y)-origin.y,vitals.BottomEdge-.01f,"Head clearance includes the lowest enlarged star.");
            Assert.AreEqual(count*33,left.Length,"Each complete three-layer star remains separate in the mesh.");
        }
        finally{Object.DestroyImmediate(mesh);Object.DestroyImmediate(actor.gameObject);}
    }

    [Test]public void CollectionEmblemsStayNormalAndHaveNoCombatUpgradeMask()
    {
        var card=(RectTransform)new GameObject("Collection card",typeof(RectTransform)).transform;card.SetParent(root.transform,false);
        RosterCharacterCard.Draw(card,"cael","Cael",true);
        var emblem=card.Find("Hero roster emblem").GetComponent<Image>();
        Assert.AreEqual(new Vector2(32,32),emblem.rectTransform.sizeDelta);
#if ERONYA_BOT_BETA
        Assert.AreSame(LeaderBadgeArtwork.Get("cael",false),emblem.sprite);Assert.IsNull(emblem.GetComponent<Outline>());
#else
        Assert.AreSame(LeaderBadgeArtwork.Get("cael",true),emblem.sprite);Assert.IsNull(emblem.GetComponent<Outline>());
#endif
        Assert.IsFalse(emblem.raycastTarget);Assert.IsTrue(emblem.preserveAspect);
    }
}
