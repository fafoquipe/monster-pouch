#if UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using UnityEngine;
public static class TamarNativeBattleReview
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static LocalGameUI Ui()
    {
        if(!MonsterPouchNationNativePreview.Status().StartsWith("Ready; QA only;",StringComparison.Ordinal))throw new InvalidOperationException("Isolated QA required.");
        var ui=UnityEngine.Object.FindFirstObjectByType<LocalGameUI>();
        if(ui==null||ui.Match.IsOnline||ui.Match.enabled)throw new InvalidOperationException("Frozen local QA required.");
        return ui;
    }
    public static string Begin(string perspective)
    {
        if(perspective!="normal"&&perspective!="flipped")throw new ArgumentException("normal or flipped");
        var ui=Ui();MonsterPouchNationNativePreview.Lobby("aquarion");
        ui.Match.SetLocalAbilityAccess(AbilityAccessSnapshot.Unrestricted);
        if(!ui.Match.StartMatch("bugaloo",new[]{"maestro-de-las-mareas"},452,"aquarion","aquarion"))throw new InvalidOperationException(ui.Match.Notice);
        ui.Match.Player.AddCombatCoins(100);
        var offer=ui.Match.Player.Offers[0];
        if(!ui.Match.BuyAndPlace(0,offer.Token,ui.Match.Board.GetCell(2,7)))throw new InvalidOperationException(ui.Match.Notice);
        ui.Match.Mapper.Flipped=perspective=="flipped";
        ui.Match.Ready();ui.RenderPage();
        var sim=ui.Match.Simulation;if(sim==null)throw new InvalidOperationException("Combat simulation missing.");
        foreach(object actor in (IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim))
        {actor.GetType().GetField("NextMove").SetValue(actor,99999);actor.GetType().GetField("NextAttack").SetValue(actor,99999);}
        return "QA Tamar combat prepared; actual producer awaits Release; perspective="+perspective;
    }
    public static string Release()
    {
        var ui=Ui();var sim=ui.Match.Simulation;
        var actor=((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>().Single(a=>((BattleUnit)a.GetType().GetField("Unit").GetValue(a)).BaseStats.DefinitionId=="maestro-de-las-mareas");
        typeof(CombatSimulation).GetMethod("ReleaseTamarWave",Hidden).Invoke(sim,new[]{actor});
        return "QA actual ReleaseTamarWave invoked once; no replacement presentation event.";
    }
    public static string Sample(string seconds)
    {
        var ui=Ui();float target=float.Parse(seconds,CultureInfo.InvariantCulture);
        if(target<ui.Match.Simulation.Elapsed||target>1.3f)throw new ArgumentException("Forward sample within first1.3seconds only.");
        while(target-ui.Match.Simulation.PresentationElapsed>.0001f)ui.Match.Advance(Mathf.Min(.02f,target-ui.Match.Simulation.PresentationElapsed));
        Canvas.ForceUpdateCanvases();
        return "Actual wave simulation/presentation="+ui.Match.Simulation.Elapsed.ToString("R",CultureInfo.InvariantCulture)+"/"+ui.Match.Simulation.PresentationElapsed.ToString("R",CultureInfo.InvariantCulture)+"; active graphics="+UnityEngine.Object.FindObjectsByType<MaestroWaveGraphic>(FindObjectsSortMode.None).Length;
    }
}
#endif
