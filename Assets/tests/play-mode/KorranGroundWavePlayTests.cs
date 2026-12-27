using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class AbilitySummaryCardsPlayTests
{
    IEnumerator CaptureSuperView(string name)
    {
        // Capture the composited Game view. A camera render alone omits the effects canvas.
        string folder=System.Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(string.IsNullOrWhiteSpace(folder))folder=Path.GetFullPath("Logs/local-validation/korran-wave-20261212");
        Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,name+".png");
        Canvas.ForceUpdateCanvases();yield return null;
        ScreenCapture.CaptureScreenshot(file);
        float deadline=Time.realtimeSinceStartup+10;
        while((!File.Exists(file)||new FileInfo(file).Length<1000)&&Time.realtimeSinceStartup<deadline)yield return null;
        yield return null;
        Assert.IsTrue(File.Exists(file)&&new FileInfo(file).Length>1000,file);
    }

    [UnityTest] public IEnumerator NidraRealSuperShowsOneTravelingDaisyAndClearsAtExit()
    {
        var m=ui.Match;
        Assert.IsTrue(m.StartMatch("alveyr",new[]{"antidota"},22671,"naturalis","naturalis"),m.Notice);
        m.Player.AddCombatCoins(100);
        int slot=Enumerable.Range(0,m.Player.Offers.Count).First(i=>m.Player.Offers[i]?.UnitId=="antidota");
        Assert.IsTrue(m.BuyAndPlace(slot,m.Player.Offers[slot].Token,m.Board.GetCell(1,8)),m.Notice);
        m.Ready();Assert.AreEqual(MatchPhase.Combat,m.Phase);
        float deadline=Time.realtimeSinceStartup+15;
        while((ui.AreRoundArrivalsInProgress||ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(ui.AreRoundArrivalsInProgress||ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking);
        var source=m.Actors[m.Player.Owned["antidota"]];var ally=m.Actors[m.Player.Monster];
        foreach(var actor in m.Actors.Values)
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor,actor!=source);
        Assert.IsTrue(m.Board.ReleaseUnit(ally));Assert.IsTrue(m.Board.TryOccupyCell(ally,3,5));
        ally.GetComponent<UnitPresentation>().SnapToCell();
        int emitted=0;
        System.Action<CombatSimulation.HealingRoseFlight> launch=flight=>{if(flight.Source==source)emitted++;};
        m.HealingRoseLaunched+=launch;
        UnityEngine.UI.Image[] Daisies()=>ui.CanvasRoot.GetComponentsInChildren<UnityEngine.UI.Image>().Where(x=>x.enabled&&x.sprite!=null&&x.sprite.name=="nidra-healing-daisy").ToArray();
        try
        {
            source.AddEnergy(source.BaseStats.EnergyMax);
            for(int tick=0;tick<600&&emitted==0;tick++){m.Advance(.02f);yield return null;}
            Assert.AreEqual(1,emitted,"Nidra must emit an actual super.");
            var flower=Daisies().Single();var start=flower.rectTransform.anchoredPosition;
            for(int i=0;i<27;i++){m.Advance(.02f);yield return null;}
            Assert.AreSame(flower,Daisies().Single());
            Assert.Greater(Vector2.Distance(start,flower.rectTransform.anchoredPosition),10);
            Assert.Greater(flower.rectTransform.sizeDelta.x,40);
            yield return CaptureSuperView("nidra");
            Assert.AreEqual(1,emitted);
        }
        finally{m.HealingRoseLaunched-=launch;m.Menu();}
        yield return null;yield return null;
        Assert.IsEmpty(Daisies());
    }
    [UnityTest] public IEnumerator KorranGroundWaveUsesRealSuperEmissionPausesExpiresAndClearsOnRoundExit()
    {
        yield return KorranGroundWaveCase(false);
        yield return KorranGroundWaveCase(true);
    }

    IEnumerator KorranGroundWaveCase(bool edited)
    {
        const string effect="korran-bastion-imperial";
        var match=ui.Match;
        Assert.IsTrue(match.StartMatch("korran",new[]{"golem-tectonico"},74329,"geothar","geothar"),match.Notice);
        match.Ready();Assert.AreEqual(MatchPhase.Combat,match.Phase);
        float deadline=Time.realtimeSinceStartup+15;
        while((ui.AreRoundArrivalsInProgress||ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking)&&Time.realtimeSinceStartup<deadline)
            yield return null;
        Assert.IsFalse(ui.AreRoundArrivalsInProgress||ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking);
        var source=match.Actors[match.Player.Monster];
        var target=match.Actors.Values.First(u=>u.Side!=source.Side);
        foreach(var actor in match.Actors.Values)
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor,actor!=source);
        Assert.IsTrue(match.Board.ReleaseUnit(source));Assert.IsTrue(match.Board.ReleaseUnit(target));
        Assert.IsTrue(match.Board.TryOccupyCell(source,2,5));Assert.IsTrue(match.Board.TryOccupyCell(target,2,4));
        source.GetComponent<UnitPresentation>().SnapToCell();target.GetComponent<UnitPresentation>().SnapToCell();
        if(edited)
        {
            var areas=(Dictionary<string,AbilityAreaDefinition>)typeof(UnitStats).GetField("abilityAreas",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(source.BaseStats);
            areas[effect]=new AbilityAreaDefinition { Shape=AbilityAreaShape.Cross,IncludeCenter=true,UpWidth=1,UpDepth=2,DownWidth=1,DownDepth=1,RightWidth=1,RightDepth=1 };
        }
        int emitted=0,contacts=0,footprint=0;int[] hitCells=null;
        System.Action<BattleUnit,string,MonsterPouch.Gameplay.Board.BoardCell[]> area=(unit,kind,cells)=>
        {if(unit==source&&(kind==effect||kind=="edited-area:"+effect)){emitted++;footprint=cells.Length;hitCells=cells.Select(c=>10*c.X+c.Y).ToArray();}};
        System.Action<BattleUnit,BattleUnit,int> impact=(unit,victim,damage)=>
        {if(unit==source&&match.Simulation.CurrentImpactPresentation?.EffectId==effect)contacts++;};
        match.AreaEffect+=area;match.Impacted+=impact;
        try
        {
            bool anticipated=false;
            source.AddEnergy(source.BaseStats.EnergyMax);
            for(int tick=0;tick<600&&emitted==0;tick++)
            {
                match.Advance(.02f);yield return null;
                anticipated|=ui.CanvasRoot.GetComponentsInChildren<KorranGroundWaveGraphic>().Any(g=>g.Anticipating&&g.enabled);
            }
            Assert.IsTrue(anticipated,"The last part of the actual hammer preparation contracts a ground ring.");
            Assert.AreEqual(1,emitted,"Use the scheduled real super, not a reflected/private VFX callback.");
            Assert.AreEqual(1,contacts,"One victim receives one authoritative super impact.");
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(source,true);
            var waves=ui.CanvasRoot.GetComponentsInChildren<KorranGroundWaveGraphic>().Where(g=>!g.Anticipating).ToArray();
            Assert.AreEqual(1,waves.Length,"Victim count never creates another wave.");
            var wave=waves[0];
            Assert.AreEqual(edited?5:9,footprint,"Use the live 3x3 square or the asymmetric override.");
            if(!edited)CollectionAssert.AreEquivalent(new[]{14,15,16,24,25,26,34,35,36},hitCells);
            Assert.AreEqual(footprint,wave.AffectedCellCount,"Every emitted cell gets its own cracks.");
            match.Advance(.16f);yield return null;Canvas.ForceUpdateCanvases();
            Assert.Greater(wave.GeneratedVertices,0,"The emitted effect must contain visible mesh geometry.");
            Assert.Less(wave.GeneratedVertices,12000,"A full cast stays inside a modest mobile vertex budget.");
            var plane=GameObject.Find("Korran ground plane");Assert.NotNull(plane);
            var floor=plane.GetComponent<MeshRenderer>();
            Assert.IsTrue(floor.enabled);Assert.IsNotNull(floor.sharedMaterial);
            Assert.Less(floor.sortingOrder,source.GetComponent<UnitPresentation>().Renderer.sortingOrder);
            Assert.AreEqual(wave.GeneratedVertices,plane.GetComponent<MeshFilter>().sharedMesh.vertexCount);
            float held=wave.Age;int heldVertices=wave.GeneratedVertices;
            match.Pause(true);match.Advance(.4f);
            yield return null;yield return null;Canvas.ForceUpdateCanvases();
            Assert.AreEqual(held,wave.Age);Assert.AreEqual(heldVertices,wave.GeneratedVertices);
            yield return CaptureSuperView(edited?"cross":"hammer");
            match.Pause(false);
            match.Advance(.23f);yield return null;Canvas.ForceUpdateCanvases();
            Assert.Greater(wave.GeneratedVertices,0);Assert.Less(wave.GeneratedVertices,12000);
            yield return CaptureSuperView(edited?"cross-settled":"hammer-settled");
            if(edited)match.Menu(); // Active cast removed on phase exit, not after wall-clock timeout.
            else match.Advance(1.2f);
            yield return null;yield return null;
            Assert.IsTrue(floor==null||!floor.enabled);
            Assert.IsNull(GameObject.Find("Korran ground plane"));
            Assert.IsEmpty(ui.CanvasRoot.GetComponentsInChildren<KorranGroundWaveGraphic>(),"No crack mesh survives its lifetime or round exit.");
            Assert.AreEqual(1,emitted);Assert.AreEqual(1,contacts);
        }
        finally{match.AreaEffect-=area;match.Impacted-=impact;match.Pause(false);match.Menu();}
        yield return null;
    }
}
