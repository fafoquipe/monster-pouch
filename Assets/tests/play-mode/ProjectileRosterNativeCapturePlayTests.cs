using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

// Opt-in native evidence collection, not a presence test and not an automatic visual approval.
// Runs normal combat producers in main-scene; changes only disposable QA pouch/starting energy.
public sealed class ProjectileRosterNativeCapturePlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    LocalGameUI ui;EronyaMapTestAccount account;InteractionCaptureGameView view;string folder,focus;
    readonly List<Request> pending=new List<Request>();readonly HashSet<string> observed=new HashSet<string>();
    readonly List<string> evidence=new List<string>();
    readonly HashSet<string> captured=new HashSet<string>(),receipts=new HashSet<string>();
    readonly HashSet<GameObject> renderedFlights=new HashSet<GameObject>();
    float lastNovelEvidence;
    [Serializable] sealed class CompletionContract
    {
        public string id,evidenceSource;public int mask,column;
        public string[] captures,receipts;
    }
    sealed class Request {public string Name;public float Due;}
    [Serializable] sealed class CaptureSettings
    {
        public string[] ids;public int[] masks;public CompletionContract[] completeWhen;
        public int width=540,height=960;
    }
    CaptureSettings settings;
    void Set(string name,object value)=>typeof(MatchController).GetProperty(name).SetValue(ui.Match,value);
    void Once(string key,float due){if(observed.Add(key)){pending.Add(new Request{Name=key,Due=due});lastNovelEvidence=ui.Match.Simulation.Elapsed;}}
    void Receipt(string key){if(receipts.Add(key))lastNovelEvidence=ui.Match.Simulation.Elapsed;Once(key,ui.Match.Simulation.Elapsed);}
    string Heading(BattleUnit source,BattleUnit target)
    {
        if(source==null||target==null)return "unknown";
        Vector3 Visible(BattleUnit unit){var p=unit.GetComponent<UnitPresentation>();return p!=null&&p.TryGetPresentationAnchors(out var a)?a.FootPivotWorldPosition:unit.transform.position;}
        var delta=Visible(target)-Visible(source);
        return delta.sqrMagnitude<.000001f?"stationary":Direction(delta).ToString();
    }
    static int Direction(Vector2 delta)=>(Mathf.RoundToInt(Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg/45)+8)%8*45;
    void ObserveFlightRoots()
    {
        // Actual renderer roots for ONLY the two demonstrated baseline contracts.
        foreach(var t in ui.CanvasRoot.GetComponentsInChildren<Transform>())
            if(t.name=="aquarion-flight-root"||t.name.StartsWith("maestro-traveling-wave-",StringComparison.Ordinal))renderedFlights.Add(t.gameObject);
    }
    bool CanFinish(CompletionContract contract)
    {
        if(contract==null||!contract.captures.All(captured.Contains)||!contract.receipts.All(receipts.Contains)||pending.Count!=0)return false;
        if(ui.Match.Simulation.Elapsed-lastNovelEvidence<.6f||renderedFlights.Count==0)return false;
        // An expected arrival timestamp cannot prove actual renderer cleanup.
        if(renderedFlights.Any(go=>go!=null&&go.activeInHierarchy))return false;
        return Object.FindObjectsByType<CombatStatusEffects>(FindObjectsSortMode.None).All(x=>x.ActiveContactCount==0&&x.PendingContactFlightCount==0);
    }
    CompletionContract Contract(int mask,int column)
    {
        var matches=(settings.completeWhen??Array.Empty<CompletionContract>()).Where(c=>c.id==focus&&c.mask==mask&&c.column==column).ToArray();
        Assert.LessOrEqual(matches.Length,1,"Ambiguous completion contract.");
        if(matches.Length==0)return null;
        var contract=matches[0];
        // Unknown characters, upgrades and rare triggers keep the 20-second fallback.
        Assert.True(mask==0&&(focus=="drayven"||focus=="maestro-de-las-mareas"),"Only demonstrated baseline contracts may end early.");
        Assert.IsNotEmpty(contract.evidenceSource);Assert.IsNotEmpty(contract.captures);Assert.IsNotEmpty(contract.receipts);
        string ability=focus=="drayven"?"drayven-marea-del-norte":"tamar-pushing-tide";
        foreach(string side in new[]{"Blue","Red"})
        {
            Assert.Contains(side+"-receipt-basic-"+focus,contract.receipts);
            Assert.Contains(side+"-receipt-super-"+ability,contract.receipts);
            foreach(string kind in new[]{"basic-"+focus,"super-"+ability})
                foreach(string phase in new[]{"launch","trajectory","arrival-window","end"})Assert.Contains(side+"-"+kind+"-"+phase,contract.captures);
        }
        return contract;
    }
    string Key(BattleUnit source,string kind)=>source.Side+"-"+kind;
    bool Focus(BattleUnit unit)=>unit!=null&&unit.BaseStats.DefinitionId==focus;

    [UnitySetUp]public IEnumerator Setup()
    {
        // A per-run QA request avoids restarting the Editor just to change its environment.
        string request=Path.GetFullPath("Logs/local-validation/projectile-capture-request.json");
        settings=File.Exists(request)?JsonUtility.FromJson<CaptureSettings>(File.ReadAllText(request)):new CaptureSettings();
        Assert.NotNull(settings);
        Assert.True(settings.width==540&&settings.height==960||settings.width==1080&&settings.height==2400,"Use an explicitly supported portrait capture size.");
        account=new EronyaMapTestAccount(0);view=new InteractionCaptureGameView();yield return view.Open(settings.width,settings.height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);ui.Match.enabled=false;
        yield return Settled();
        ui.Match.Attacked+=Attack;ui.Match.Impacted+=Impact;ui.Match.AbilityUsed+=Ability;ui.Match.AreaEffect+=Area;
        ui.Match.FishShieldLaunched+=Fish;ui.Match.HealingRoseLaunched+=Rose;ui.Match.AlvoraNoteLaunched+=Note;
        folder=Path.GetFullPath("Logs/local-validation/astra-projectile-roster/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(folder);
    }
    [UnityTearDown]public IEnumerator Cleanup()
    {
        if(ui!=null){ui.Match.Attacked-=Attack;ui.Match.Impacted-=Impact;ui.Match.AbilityUsed-=Ability;ui.Match.AreaEffect-=Area;
            ui.Match.FishShieldLaunched-=Fish;ui.Match.HealingRoseLaunched-=Rose;ui.Match.AlvoraNoteLaunched-=Note;ui.Match.Menu();}
        account?.Dispose();view?.RestoreSelection();if(view!=null)yield return view.WaitForRestoration();
    }
    IEnumerator Settled()
    {
        float deadline=Time.realtimeSinceStartup+25;yield return null;yield return null;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive,"No screenshot through a transition.");
    }
    void Flight(BattleUnit source,string kind,float preparation,float duration)
    {
        if(!Focus(source))return;float now=ui.Match.Simulation.Elapsed;string key=Key(source,kind);
        Once(key+"-launch",now+preparation);Once(key+"-trajectory",now+preparation+duration*.5f);
        Once(key+"-arrival-window",now+preparation+duration);Once(key+"-end",now+preparation+duration+.45f);
    }
    void Attack(BattleUnit source,BattleUnit target,bool projectile)
    {
        if(!Focus(source))return;var e=ui.Match.CurrentAttackPresentation;
        if(e!=null)
        {
            string kind=(e.IsAbility?"super-":"basic-")+e.EffectId;
            Flight(source,kind,e.PreparationSeconds,e.TravelSeconds); // Preserve original labels.
            Flight(source,kind+"-heading"+Heading(source,target),e.PreparationSeconds,e.TravelSeconds);
        }
        Log(source,"attack",target,projectile.ToString());
    }
    void Impact(BattleUnit source,BattleUnit target,int amount)
    {
        if(!Focus(source))return;var hit=ui.Match.Simulation.CurrentImpactPresentation;
        string effect=hit?.EffectId??"unknown";
        Once(Key(source,"impact-"+effect),ui.Match.Simulation.Elapsed);
        Once(Key(source,"impact-"+effect+"-heading"+Heading(source,target)),ui.Match.Simulation.Elapsed);
        if(hit!=null&&hit.Applied&&!hit.IsPeriodic)
            Receipt(Key(source,"receipt-"+(hit.IsAbility?"super-":hit.IsBasic?"basic-":"other-")+effect));
        Log(source,"impact",target,amount+" effect="+effect+" sequence="+(hit?.Sequence.ToString()??"none")+" applied="+(hit?.Applied.ToString()??"unknown")+" basic="+(hit?.IsBasic.ToString()??"unknown")+" ability="+(hit?.IsAbility.ToString()??"unknown"));
    }
    void Ability(BattleUnit source,string kind){if(Focus(source)){Once(Key(source,"ability-"+kind),ui.Match.Simulation.Elapsed);Log(source,"ability",null,kind);}}
    void Area(BattleUnit source,string kind,BoardCell[] cells){if(Focus(source)){Once(Key(source,"area-"+kind),ui.Match.Simulation.Elapsed);Log(source,"area",null,kind+":"+string.Join(";",cells.Select(c=>c.Coordinates.ToString())));}}
    void Fish(CombatSimulation.FishShieldFlight f){Flight(f.Source,"fish",0,f.Duration);Flight(f.Source,"fish-heading"+Heading(f.Source,f.Target),0,f.Duration);}
    void Rose(CombatSimulation.HealingRoseFlight f)
    {Flight(f.Source,"rose",0,f.Duration);if(f.Origin!=null)Flight(f.Source,"rose-board-heading"+Direction(f.End-new Vector2(f.Origin.X,f.Origin.Y)),0,f.Duration);}
    void Note(CombatSimulation.AlvoraNoteFlight f){Flight(f.Source,"note-"+f.Presentation.EffectId,0,f.Duration);Flight(f.Source,"note-"+f.Presentation.EffectId+"-board-heading"+Direction(f.Direction),0,f.Duration);}
    void Log(BattleUnit source,string kind,BattleUnit target,string detail)
    {
        string Position(BattleUnit unit)
        {
            if(unit==null)return "none";var presentation=unit.GetComponent<UnitPresentation>();
            return unit.UnitId+" logical="+unit.CurrentCell?.Coordinates+" root="+unit.transform.position+
                (presentation!=null&&presentation.TryGetPresentationAnchors(out var a)?" visible-foot="+a.FootPivotWorldPosition:" anchors=unavailable");
        }
        evidence.Add(ui.Match.Simulation.Elapsed.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" "+kind+" "+Position(source)+" -> "+Position(target)+" "+detail);
    }
    PouchState Pouch(string hero,string[] pieces,BoardSide side,int mask,int column)
    {
        var pouch=new PouchState(ui.Match.Config,961126,hero,side,pieces,AbilityAccessSnapshot.Unrestricted);pouch.BeginPreparation(1);pouch.AddCombatCoins(500);
        for(int pass=0;pass<20&&pieces.Any(id=>!pouch.Owned.ContainsKey(id));pass++)
        {
            for(int i=0;i<pouch.Offers.Count;i++){var offer=pouch.Offers[i];if(offer!=null&&!pouch.Owned.ContainsKey(offer.UnitId))pouch.TryBuy(i,offer.Token,out _);}
            if(pieces.Any(id=>!pouch.Owned.ContainsKey(id)))pouch.TryReroll(pouch.OfferVersion,out _);
        }
        Assert.IsTrue(pieces.All(id=>pouch.Owned.ContainsKey(id)),"Fixture must actually acquire every requested piece.");
        int support=0;
        foreach(var owned in pouch.Owned.Values)
        {
            bool main=owned.Definition.Id==focus;for(int i=0;i<3;i++)owned.Tricks[i]=main&&(mask&(1<<i))!=0;
            var cell=main?new Vector2Int(side==BoardSide.Blue?column:5-column,side==BoardSide.Blue?6:3):
                new Vector2Int(support++%6,side==BoardSide.Blue?8:1);
            Assert.IsTrue(pouch.TrySetLocation(owned.Definition.Id,UnitLocation.Field,cell,out _));
        }
        return pouch;
    }
    [UnityTest,Timeout(600000),Explicit("Native capture batch: sole Editor operator only. Read the delivery acceptance instructions.")]
    public IEnumerator CaptureRosterAndRealEvents()
    {
        string ids=Environment.GetEnvironmentVariable("ERONYA_CAPTURE_IDS");
        var requested=settings.ids??(string.IsNullOrWhiteSpace(ids)?new[]{"drayven","maestro-de-las-mareas","martio","canonero-del-orvek","protectora-del-mausoleo","serya","pokrak","jazar"}:
            ids=="all"?SmoothAttackFxCatalog.UnitIds:ids.Split(','));
        var masks=settings.masks??(Environment.GetEnvironmentVariable("ERONYA_CAPTURE_MASKS")??"0,1,2,4,7").Split(',').Select(int.Parse).ToArray();
        Assert.IsNotEmpty(requested);Assert.IsNotEmpty(masks);Assert.True(masks.All(m=>m>=0&&m<=7));
        foreach(string id in requested)foreach(int mask in masks)foreach(int column in new[]{1,3})
        {
            focus=id.Trim();var definition=ui.Match.Config.Get(focus);Assert.NotNull(definition,focus);
            if(definition.IsMonster&&mask==7)continue; // Heroes equip one Trick at a time.
            var contract=Contract(mask,column);
            ui.Match.Menu();yield return Settled();observed.Clear();pending.Clear();evidence.Clear();captured.Clear();receipts.Clear();renderedFlights.Clear();lastNovelEvidence=0;
            string hero=definition.IsMonster?focus:"bugaloo";
            var pieces=(definition.IsMonster?new[]{"rosie","pokrak"}:new[]{focus,"rosie","pokrak"}).Distinct().ToArray();
            Assert.IsTrue(ui.Match.StartMatch(hero,pieces,961126,"classic","classic"));
            typeof(MatchController).GetMethod("ClearActors",Hidden).Invoke(ui.Match,null);
            Set("Player",Pouch(hero,pieces,BoardSide.Blue,mask,column));Set("Bot",Pouch(hero,pieces,BoardSide.Red,mask,column));
            typeof(MatchController).GetMethod("SyncActors",Hidden).Invoke(ui.Match,null);
            ui.CloseModal();ui.EndDragPreview();yield return Settled();ui.Match.Ready();yield return null;
            string scenario=Path.Combine(folder,focus+"-tricks"+mask+"-column"+column);Directory.CreateDirectory(scenario);
            bool charged=false,completedContract=false;float limit=20,wallStarted=Time.realtimeSinceStartup;
            File.WriteAllText(Path.Combine(scenario,"completion-contract.json"),contract==null?"{\"status\":\"no-demonstrated-contract; full20s; upgrades/rare/eight-directions pending\"}":JsonUtility.ToJson(contract,true));
            while(ui.Match.Phase==MatchPhase.Combat&&ui.Match.Simulation.Elapsed<limit)
            {
                if(!charged&&ui.Match.Simulation.Elapsed>=3&&!ui.Match.Simulation.IsOpeningWindow)
                {foreach(var unit in ui.Match.Actors.Values.Where(Focus))unit.AddEnergy(unit.BaseStats.EnergyMax);charged=true;}
                ui.Match.Advance(CombatSimulation.TickDuration*.5f);
                yield return new WaitForSecondsRealtime(CombatSimulation.TickDuration*.5f);
                foreach(var unit in ui.Match.Actors.Values.Where(u=>u!=null&&u.IsAlive))
                    foreach(var state in ui.Match.Simulation.CaptureStatusFrame(unit).Statuses)
                        if(unit.Side==BoardSide.Blue||unit.Side==BoardSide.Red)Once(unit.UnitId+"-status-"+state.Id+"-"+state.EffectId,ui.Match.Simulation.Elapsed);
                if(contract!=null)ObserveFlightRoots();yield return CaptureDue(scenario);
                if(charged&&CanFinish(contract)){completedContract=true;break;}
            }
            evidence.Add("Not visual approval. Missing trigger/phase remains PENDING. Native images require human review. No art or gameplay asset changed; test pouches only; energy filled once at t>=3 outside the opening window.");
            evidence.Add("Unreached scheduled frames: "+string.Join(",",pending.Select(p=>p.Name)));
            evidence.Add("Completion: "+(completedContract?"demonstrated baseline contract; real receipts, captures and live flight/contact cleanup observed":"fallback or combat ended; coverage remains pending")+" simulation="+ui.Match.Simulation.Elapsed+" wallSeconds="+(Time.realtimeSinceStartup-wallStarted));
            evidence.Add("Missing contract captures: "+(contract==null?"no contract":string.Join(",",contract.captures.Where(k=>!captured.Contains(k)))));
            evidence.Add("Missing real receipts: "+(contract==null?"no contract":string.Join(",",contract.receipts.Where(k=>!receipts.Contains(k)))));
            evidence.Add("Eight directions, upgrade-specific and rare triggers are NOT approved by this baseline contract.");
            File.WriteAllLines(Path.Combine(scenario,"events.txt"),evidence);
            ui.Match.Menu();yield return null;yield return null;yield return new WaitForEndOfFrame();
            Assert.AreNotEqual(MatchPhase.Combat,ui.Match.Phase);
            Assert.IsTrue(renderedFlights.All(go=>go==null||!go.activeInHierarchy),"Observed projectile roots must be retired by round cleanup.");
            Assert.IsTrue(Object.FindObjectsByType<CombatStatusEffects>(FindObjectsSortMode.None).All(x=>x.ActiveContactCount==0&&x.PendingContactFlightCount==0),"Contacts must be cleared after Menu.");
            var ended=ScreenCapture.CaptureScreenshotAsTexture();try{Assert.AreEqual(settings.width,ended.width);Assert.AreEqual(settings.height,ended.height);File.WriteAllBytes(Path.Combine(scenario,"round-cleanup.png"),ended.EncodeToPNG());}finally{Object.Destroy(ended);}
        }
    }
    IEnumerator CaptureDue(string directory)
    {
        var ready=pending.Where(r=>r.Due<=ui.Match.Simulation.Elapsed+.00001f).ToArray();if(ready.Length==0)yield break;
        Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive);
        var shot=ScreenCapture.CaptureScreenshotAsTexture();
        try
        {
            // Several events may share one rendered frame. Keep their labels without
            // writing duplicate PNG files for every icon and every participant.
            string time=ui.Match.Simulation.Elapsed.ToString("F3",System.Globalization.CultureInfo.InvariantCulture);
            Assert.AreEqual(settings.width,shot.width);Assert.AreEqual(settings.height,shot.height);
            string frameName="frame-"+time+"-render"+Time.frameCount+".png";
            File.WriteAllBytes(Path.Combine(directory,frameName),shot.EncodeToPNG());
            File.AppendAllLines(Path.Combine(directory,"captures.tsv"),ready.Select(item=>time+"\t"+item.Name+"\t"+frameName));
            foreach(var item in ready){captured.Add(item.Name);pending.Remove(item);}
        }
        finally{Object.Destroy(shot);}
    }
}
