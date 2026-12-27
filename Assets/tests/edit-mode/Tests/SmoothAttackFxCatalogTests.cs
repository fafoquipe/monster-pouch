#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEngine;

public sealed class SmoothAttackFxCatalogTests
{
    [Test]
    public void WholeLiveRosterHasDistinctCompleteNonpixelArt()
    {
        CollectionAssert.AreEquivalent(DocumentedRoster.CreateAll().Select(x=>x.Id),SmoothAttackFxCatalog.UnitIds);
        var arts=SmoothAttackFxCatalog.UnitIds.Select(id=>Resources.Load<SmoothAttackFxCatalog>("MonsterPouch/SmoothAttackFxV2/"+id)).ToArray();
        Assert.That(arts.All(x=>x!=null&&x.Flight!=null&&x.Impact!=null),Is.True);
        Assert.That(arts.Select(x=>x.Flight).Distinct().Count(),Is.EqualTo(45));
        Assert.That(arts.Select(x=>x.Impact).Distinct().Count(),Is.EqualTo(45));
        Assert.That(arts.SelectMany(x=>new[]{x.Flight,x.Impact}).Select(x=>x.texture).Distinct().Count(),Is.EqualTo(5));
        foreach(var art in arts)
        {
            Assert.That(art.Flight.texture.filterMode,Is.EqualTo(FilterMode.Bilinear));
            Assert.That(art.Flight.rect.width,Is.GreaterThanOrEqualTo(240));
            Assert.That(art.FlightVisible.width,Is.GreaterThan(0));
            Assert.That(art.FlightVisible.height,Is.GreaterThan(0));
            Assert.That(art.FlightVisible.xMax,Is.LessThanOrEqualTo(1.00001f));
            Assert.That(art.FlightVisible.yMax,Is.LessThanOrEqualTo(1.00001f));
        }
    }
    [Test]
    public void RosesDaisiesAndCelestialCompanionsHaveTheirOwnIdentities()
    {
        SmoothAttackFxCatalog Load(string id)=>Resources.Load<SmoothAttackFxCatalog>("MonsterPouch/SmoothAttackFxV2/"+id);
        var rosy=Load("rosie");var nidra=Load("antidota");var martio=Load("martio");
        Assert.That(rosy.Motif,Is.EqualTo("rose"));Assert.That(nidra.Motif,Is.EqualTo("cream-daisy"));
        Assert.That(nidra.SpecialFlight,Is.Not.Null);Assert.That(nidra.SpecialFlight,Is.Not.EqualTo(rosy.Flight));
        Assert.That(martio.Moon,Is.Not.Null);Assert.That(martio.MoonImpact,Is.Not.Null);
        Assert.That(martio.Moon,Is.Not.EqualTo(martio.Flight));
        var suki=Load("suki");
        Assert.That(suki.Resolve("special","flight",out _).name,Is.EqualTo("suki-skeleton-flight"));
        Assert.That(suki.Resolve("special","impact",out _).name,Is.EqualTo("suki-skeleton-impact"));
        Assert.That(suki.Resolve("attack","impact",out _),Is.Not.EqualTo(suki.SpecialImpact));
        foreach(string id in new[]{"zephalontropo","maestro-de-las-mareas","canonero-del-orvek","tokoro"})
        {
            var art=Load(id);
            Assert.That(art.Resolve("special","flight",out _).name,Is.EqualTo(id+"-special-flight"));
            Assert.That(art.Resolve("special","impact",out _).name,Is.EqualTo(id+"-special-impact"));
            Assert.That(art.SpecialFlight,Is.Not.EqualTo(art.Flight));
            Assert.That(art.SpecialImpact,Is.Not.EqualTo(art.Impact));
        }
        Assert.That(Load("popow").DashFlame,Is.Not.Null);
        Assert.That(Load("popow").DashCore,Is.Not.Null);
        Assert.That(Load("stein").Beam,Is.Not.EqualTo(Load("sepora").Beam));
    }
    [Test]
    public void MotionSamplesAreFiniteAndContactsEndTransparent()
    {
        foreach(string id in SmoothAttackFxCatalog.UnitIds)
        {
            var art=Resources.Load<SmoothAttackFxCatalog>("MonsterPouch/SmoothAttackFxV2/"+id);
            for(int i=0;i<=60;i++)
            {
                art.Sample("flight",i/60f,out var scale,out var angle,out var alpha);
                Assert.That(float.IsNaN(angle)||float.IsInfinity(angle),Is.False);
                Assert.That(scale.x,Is.InRange(.89f,1.00001f));Assert.That(scale.y,Is.InRange(.89f,1.00001f));
            }
            art.Sample("impact",1,out _,out _,out var opacity);Assert.That(opacity,Is.Zero);
        }
    }
}
#endif
