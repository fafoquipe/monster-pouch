#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Editor-only sampling. Root owns Begin/Restore; this helper cannot enter Play or choose a real account.
[InitializeOnLoad]
public static class FinalMechanicsNativeCaptureReview
{
    const string ReportKey="MonsterPouch.FinalNativeCapture.Report";
    const BindingFlags AnyInstance=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    static readonly string[] BankIds={"rosie","suki","pokrak"};
    static Coroutine routine;
    static LocalGameUI owner;
    static LoadingArtworkScreen ownedLoading;
    static Report report;
    static string directory;

    [Serializable] sealed class Shot
    {
        public string name,detail;
        public int width,height,frame,percentage;
        public float realtime,opacity,blur;
    }
    [Serializable] sealed class Report
    {
        public string state,task,stage,message,startedUtc,endedUtc,directory;
        public int expectedCaptures;
        public List<Shot> captures=new List<Shot>();
    }
    static FinalMechanicsNativeCaptureReview()
    {
        EditorApplication.playModeStateChanged+=state=>
        {
            if(state==PlayModeStateChange.ExitingPlayMode)MarkInterrupted("QA Play session exited before capture completion.");
        };
        AssemblyReloadEvents.beforeAssemblyReload+=()=>MarkInterrupted("Assembly reload interrupted capture execution.");
    }
    static LocalGameUI RequireQa()
    {
        if(!MonsterPouchNationNativePreview.Status().StartsWith("Ready; QA only;",StringComparison.Ordinal))
            throw new InvalidOperationException("Call native preview Begin and wait for Ready; root retains Restore ownership.");
        var ui=Object.FindFirstObjectByType<LocalGameUI>();
        if(ui==null||ui.Match==null||ui.CanvasRoot==null||ui.Match.IsOnline)
            throw new InvalidOperationException("Only the isolated local QA view can be captured.");
        if(ui.Match.enabled)throw new InvalidOperationException("The QA match clock must remain frozen.");
        return ui;
    }
    public static string Status()
    {
        if(report==null)
        {
            string path=SessionState.GetString(ReportKey,"");
            if(string.IsNullOrEmpty(path)||!File.Exists(path))return "Idle; no native final capture report.";
            report=JsonUtility.FromJson<Report>(File.ReadAllText(path));directory=report.directory;
            if(report.state=="Running")MarkInterrupted("Capture execution did not survive the domain reload.");
        }
        if(report.state=="Running"&&!MonsterPouchNationNativePreview.Status().StartsWith("Ready; QA only;",StringComparison.Ordinal))
            MarkInterrupted("The owning QA session is no longer Ready.");
        return report.state+"; task="+report.task+"; stage="+report.stage+"; captures="+report.captures.Count+"/"+
            report.expectedCaptures+"; "+report.message+"; report="+Path.Combine(directory,"estado.json");
    }
    public static string Bank(string name)=>Start("bank",name,4,BankSequence());
    public static string Variants(string name)=>Start("variants",name,3,VariantSequence());
    public static string Loading(string name)=>Start("loading",name,5,LoadingSequence());
    public static string All(string name)=>Start("all",name,12,AllSequence());
    public static string Cancel()
    {
        RequireQa();
        if(owner!=null&&routine!=null)owner.StopCoroutine(routine);
        routine=null;
        if(ownedLoading!=null)ownedLoading.Dismiss();ownedLoading=null;
        SmoothAttackNativeReview.Clear();MarkInterrupted("Cancelled explicitly; root must still call Restore.");
        return Status();
    }
    static string Start(string task,string name,int expected,IEnumerator work)
    {
        var ui=RequireQa();
        if(report!=null&&report.state=="Running")throw new InvalidOperationException("A capture sequence is already running. Poll Status or Cancel.");
        if(string.IsNullOrWhiteSpace(name)||name.Length>64||name.Any(c=>!char.IsLetterOrDigit(c)&&c!='-'&&c!='_'))
            throw new ArgumentException("Use 1..64 letters, digits, hyphens or underscores for the run name.");
        directory=Path.GetFullPath(Path.Combine(Application.dataPath,"../Logs/local-validation/qa-final-native/"+
            name+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)));
        Directory.CreateDirectory(directory);
        report=new Report{state="Running",task=task,stage="starting",message="Native screenshots pending; no visual approval.",
            startedUtc=DateTime.UtcNow.ToString("O"),directory=directory,expectedCaptures=expected};
        SessionState.SetString(ReportKey,Path.Combine(directory,"estado.json"));Save();
        owner=ui;routine=ui.StartCoroutine(Guarded(work));return Status();
    }
    // Flatten nested enumerators so exceptions anywhere become Failed, rather than an unchanged Running status.
    static IEnumerator Guarded(IEnumerator work)
    {
        var stack=new Stack<IEnumerator>();stack.Push(work);Exception failure=null;
        while(stack.Count>0)
        {
            object next=null;bool moved=false;
            try
            {
                RequireQa();moved=stack.Peek().MoveNext();
                if(moved)next=stack.Peek().Current;else{(stack.Pop() as IDisposable)?.Dispose();}
            }
            catch(Exception error){failure=error;break;}
            if(!moved)continue;
            if(next is IEnumerator nested){stack.Push(nested);continue;}
            yield return next;
        }
        while(stack.Count>0)(stack.Pop() as IDisposable)?.Dispose();
        routine=null;
        if(failure!=null)
        {
            if(ownedLoading!=null)ownedLoading.Dismiss();ownedLoading=null;
            report.state="Failed";report.message=failure.ToString();Debug.LogException(failure);
        }
        else
        {
            report.state=report.captures.Count==report.expectedCaptures?"Captured":"Failed";
            report.message=report.state=="Captured"?"Files written at native resolution; inspect PNGs. Root Restore remains required.":"Capture count mismatch.";
        }
        report.endedUtc=DateTime.UtcNow.ToString("O");Save();
    }
    static void MarkInterrupted(string message)
    {
        if(report==null||report.state!="Running")return;
        report.state="Interrupted";report.message=message;report.endedUtc=DateTime.UtcNow.ToString("O");Save();
    }
    static void Stage(string value){report.stage=value;Save();}
    static void Save()
    {
        if(report==null||string.IsNullOrEmpty(directory))return;
        File.WriteAllText(Path.Combine(directory,"estado.json"),JsonUtility.ToJson(report,true));
        File.AppendAllText(Path.Combine(directory,"ejecucion.log"),DateTime.UtcNow.ToString("O")+" | "+report.state+" | "+report.stage+" | "+report.message+Environment.NewLine);
    }
    static IEnumerator AllSequence()
    {
        yield return BankSequence();yield return VariantSequence();yield return LoadingSequence();
    }
    static IEnumerator Await(Func<bool> predicate,float seconds,string failure)
    {
        float deadline=Time.realtimeSinceStartup+seconds;
        while(!predicate()){if(Time.realtimeSinceStartup>deadline)throw new TimeoutException(failure);yield return null;}
    }
    static IEnumerator Stable(string dimensions)
    {
        Stage("resize-"+dimensions);MonsterPouchNationNativePreview.Resize(dimensions);
        string[] values=dimensions.Split('x');int width=int.Parse(values[0]),height=int.Parse(values[1]);
        yield return Await(()=>Screen.width==width&&Screen.height==height,15,"Native Game view did not reach "+dimensions);
        yield return null;yield return null;Canvas.ForceUpdateCanvases();
    }
    static IEnumerator ReadyBrief(LocalGameUI ui)
    {
        yield return Await(()=>ui.BriefReady&&!ui.MapTransitionActive&&!LoadingArtworkScreen.IsBlocking,40,"Brief did not become ready.");
        yield return new WaitForSecondsRealtime(.4f);yield return null;Canvas.ForceUpdateCanvases();
    }
    static RectTransform Part(LocalGameUI ui,string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>(true)
        .Single(x=>x.name==name&&x.gameObject.activeInHierarchy);
    static LobbyFrameGraphic Figure(LocalGameUI ui,string name)
    {
        var result=Part(ui,name).GetComponentInChildren<LobbyFrameGraphic>();
        if(result==null||result.BodyWidth<=0||result.BodyHeight<=0)throw new InvalidOperationException("Missing visible figure "+name);
        return result;
    }
    static string FigureDetail(LobbyFrameGraphic figure)=>figure.UnitId+" body="+figure.BodyWidth.ToString("R",CultureInfo.InvariantCulture)+"x"+
        figure.BodyHeight.ToString("R",CultureInfo.InvariantCulture)+" box="+figure.rectTransform.rect+" contextScale="+figure.ContextScale+
        " footScreen="+RectTransformUtility.WorldToScreenPoint(null,figure.rectTransform.TransformPoint(figure.FootAnchor));
    static int BankSeed(MatchConfig config)
    {
        // Choose a reproducible legal offer draw, without modifying the config or injecting owned units.
        for(int seed=452;seed<580;seed++)
        {
            var pouch=new PouchState(config,seed,"bugaloo",BoardSide.Blue,BankIds,AbilityAccessSnapshot.Unrestricted);
            if(pouch.BeginPreparation(1)&&pouch.Offers.Count(x=>x!=null)==3&&pouch.Offers.Select(x=>x.UnitId).Distinct().Count()==3)return seed;
        }
        throw new InvalidOperationException("No three-distinct-offer seed in the bounded QA fixture range.");
    }
    static IEnumerator BankSequence()
    {
        yield return Await(()=>!LoadingArtworkScreen.IsBlocking,40,"Existing startup loading has not finished.");
        SmoothAttackNativeReview.Clear();
        foreach(string dimensions in new[]{"540x960","1080x2400"})
        {
            yield return Stable(dimensions);Stage("bank-fixture-"+dimensions);
            MonsterPouchNationNativePreview.Lobby("naturalis");var ui=RequireQa();
            if(!ui.Match.SetLocalAbilityAccess(AbilityAccessSnapshot.Unrestricted))throw new InvalidOperationException("QA ability fixture rejected.");
            int seed=BankSeed(ui.Match.Config);
            if(!ui.Match.StartMatch("bugaloo",BankIds,seed,"naturalis","naturalis"))throw new InvalidOperationException(ui.Match.Notice);
            ui.Match.enabled=false;ui.RenderPage();yield return ReadyBrief(ui);
            var baseline=new Dictionary<string,Vector2>();string detail="seed="+seed+"; ";
            for(int slot=0;slot<ui.Match.Player.Offers.Count;slot++)
            {
                var offer=ui.Match.Player.Offers[slot];if(offer==null)throw new InvalidOperationException("The three-offer fixture changed.");
                var figure=Figure(ui,"offer-"+slot);baseline.Add(offer.UnitId,new Vector2(figure.BodyWidth,figure.BodyHeight));detail+=FigureDetail(figure)+"; ";
            }
            Vector3 cameraPosition=ui.GameCamera.transform.position;float cameraSize=ui.GameCamera.orthographicSize;
            Vector2 coins=Part(ui,"Moonkens icon").position,reroll=Part(ui,"Reroll").position;
            yield return new WaitForEndOfFrame();CaptureNow("brief-three-"+dimensions,detail);
            int balance=ui.Match.Player.Coins;
            // Public controller uses its current tokens and native bank rules; no grants, field or score changes.
            for(int slot=0;slot<3;slot++)
            {
                var offer=ui.Match.Player.Offers[slot];
                if(offer==null||!ui.Match.BuyAndPlace(slot,offer.Token,null,true))throw new InvalidOperationException("Bank reservation failed: "+ui.Match.Notice);
                yield return null;
            }
            if(ui.Match.Player.BankedUnits.Count()!=3||ui.Match.Player.Coins!=balance)throw new InvalidOperationException("Three free native reservations were not preserved.");
            ui.RenderPage();yield return ReadyBrief(ui);ui.ToggleBankContents();
            yield return Await(()=>ui.BankExpanded&&ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Count(x=>
                x.name.StartsWith("bank-unit-",StringComparison.Ordinal)&&x.GetComponentInChildren<LobbyFrameGraphic>()!=null)==3,
                10,"Expanded bank has not rendered three figures.");
            yield return new WaitForSecondsRealtime(.4f);Canvas.ForceUpdateCanvases();
            detail="three public reservations; balance="+balance+"; ";
            foreach(var unit in ui.Match.Player.BankedUnits)
            {
                var figure=Figure(ui,"bank-unit-"+unit.Definition.Id);var before=baseline[unit.Definition.Id];
                if(Mathf.Abs(figure.BodyWidth-before.x)>.01f||Mathf.Abs(figure.BodyHeight-before.y)>.01f)
                    throw new InvalidOperationException("Bank/Brief body-size mismatch for "+unit.Definition.Id+": "+before+" vs "+figure.BodyWidth+"x"+figure.BodyHeight);
                detail+=FigureDetail(figure)+" equalToBrief=true; ";
            }
            if(Vector3.Distance(cameraPosition,ui.GameCamera.transform.position)>.001f||Mathf.Abs(cameraSize-ui.GameCamera.orthographicSize)>.001f||
                Vector2.Distance(coins,Part(ui,"Moonkens icon").position)>.1f||Vector2.Distance(reroll,Part(ui,"Reroll").position)>.1f)
                throw new InvalidOperationException("Opening the bank moved the board camera or counters.");
            if(Part(ui,"Brief contents").GetComponent<CanvasGroup>().alpha>.001f||Part(ui,"Bank contents").GetComponent<CanvasGroup>().alpha<.999f)
                throw new InvalidOperationException("The bank/offer presentation transition is not finished.");
            yield return new WaitForEndOfFrame();CaptureNow("bank-expanded-three-"+dimensions,detail+"camera/counters unchanged.");
        }
    }
    static IEnumerator VariantSequence()
    {
        yield return Await(()=>!LoadingArtworkScreen.IsBlocking,40,"Existing startup loading has not finished.");
        yield return Stable("540x960");
        foreach(string phase in new[]{"0.20","0.50","0.80"})
        {
            Stage("variants-"+phase);string detail=SmoothAttackNativeReview.Variants(phase);
            yield return null;yield return new WaitForEndOfFrame();CaptureNow("attack-action-variants-"+phase.Replace('.','-'),detail);
        }
        SmoothAttackNativeReview.Clear();
    }
    static IEnumerator LoadingSequence()
    {
        yield return Await(()=>!LoadingArtworkScreen.IsBlocking,40,"Existing startup loading has not finished.");
        SmoothAttackNativeReview.Clear();Stage("loading-presentation");
        ownedLoading=LoadingArtworkScreen.Show();if(ownedLoading==null)throw new InvalidOperationException("Loading artwork could not be shown.");
        var model=(StartupLoadingProgress)typeof(LoadingArtworkScreen).GetField("progress",AnyInstance).GetValue(ownedLoading);
        if(model==null)throw new InvalidOperationException("Cannot observe the current loading hold model.");
        bool half=false,connection=false,full=false,held=false,fade=false;
        float deadline=Time.realtimeSinceStartup+90,firstFull=0;int fullFrame=0;
        // Every observation/capture occurs after native LateUpdate, without changing its age, percentage or clock.
        while(ownedLoading!=null)
        {
            yield return new WaitForEndOfFrame();
            if(Time.realtimeSinceStartup>deadline)throw new TimeoutException("Native loading did not traverse its public presentation sequence.");
            var screen=ownedLoading;if(screen==null)break;
            if(!half&&screen.DisplayedPercentage==50)
            {
                CaptureNow("loading-50","Actual public loading model reached 50% before connection issue injection.",screen);half=true;
                screen.ConnectionUnavailable=true;Stage("loading-wait-67");
            }
            else if(half&&!connection&&screen.DisplayedPercentage==67)
            {
                CaptureNow("loading-67","Explicit presentation fixture ConnectionUnavailable=true; no network fault claimed.",screen);connection=true;
                screen.CompleteLoading();Stage("loading-ready-requested");
            }
            else if(connection&&!full&&screen.DisplayedPercentage==100)
            {
                firstFull=Time.realtimeSinceStartup;fullFrame=Time.frameCount;full=true;
                CaptureNow("loading-100","CompleteLoading reached 100%; destination/scene remain unchanged.",screen);
            }
            else if(full&&!held&&model.IsFading&&screen.ExitBlurAmount==0)
            {
                float elapsed=Time.realtimeSinceStartup-firstFull;
                if(elapsed<.95f||screen.Opacity<.999f||screen.DisplayedPercentage!=100)throw new InvalidOperationException("100% was not held visibly for one native second.");
                CaptureNow("loading-100-hold-1s","Read-only model IsFading=true after full hold; fade=0; elapsedReal="+
                    elapsed.ToString("R",CultureInfo.InvariantCulture)+"; frames="+(Time.frameCount-fullFrame),screen);held=true;
            }
            else if(held&&!fade&&screen.ExitBlurAmount>=.3f&&screen.ExitBlurAmount<=.75f)
            {
                CaptureNow("loading-blur-fade","Native blur/fade in progress; no manual presentation sampling.",screen);fade=true;
            }
        }
        ownedLoading=null;
        if(!half||!connection||!full||!held||!fade)throw new InvalidOperationException("Missing loading stage: 50="+half+" 67="+connection+" 100="+full+" hold="+held+" fade="+fade);
        if(LoadingArtworkScreen.IsBlocking)throw new InvalidOperationException("The finished QA loading overlay still blocks input.");
    }
    static void CaptureNow(string name,string detail,LoadingArtworkScreen loading=null)
    {
        RequireQa();Canvas.ForceUpdateCanvases();
        var texture=ScreenCapture.CaptureScreenshotAsTexture();
        if(texture==null)throw new InvalidOperationException("Native capture returned no texture.");
        try
        {
            if(texture.width!=Screen.width||texture.height!=Screen.height)throw new InvalidOperationException("Native screenshot size mismatch.");
            string path=Path.Combine(directory,name+".png");File.WriteAllBytes(path,texture.EncodeToPNG());
            var shot=new Shot{name=name,detail=detail,width=texture.width,height=texture.height,frame=Time.frameCount,realtime=Time.realtimeSinceStartup,
                percentage=loading!=null?loading.DisplayedPercentage:-1,opacity=loading!=null?loading.Opacity:1,blur=loading!=null?loading.ExitBlurAmount:0};
            report.captures.Add(shot);
            File.WriteAllText(Path.Combine(directory,name+".txt"),JsonUtility.ToJson(shot,true)+"\n"+MonsterPouchNationNativePreview.Status()+
                "\nQA fixture only. Native render captured; motion/artistic/Android approval remains separate.");Save();
        }
        finally{Object.Destroy(texture);}
    }
}
#endif
