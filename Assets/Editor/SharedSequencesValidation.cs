using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

[InitializeOnLoad]
public static class SharedSequencesValidation
{
    const string Pending="Eronya.SharedSequences.Result";
    const string PendingMaps="Eronya.SharedSequences.Maps.Result";
    const string PendingMapNames="Eronya.SharedSequences.Maps.Tests";
    const string MapCapture="FinalMobileMapCombatCapturePlayTests.CaptureNineMapsAt1080x1920DuringNaturalCombat";
    static SharedSequencesValidation(){TestRunnerApi.RegisterTestCallback(new Results());}
    public static string Inspect()
    {
        bool running=(bool)typeof(TestRunnerApi).GetMethod("IsRunActive",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
        return "playing="+EditorApplication.isPlaying+"; compiling="+EditorApplication.isCompiling+"; updating="+EditorApplication.isUpdating+"; testRunning="+running+"; compilationFailed="+EditorUtility.scriptCompilationFailed;
    }
    public static string Run()
    {
        bool running=(bool)typeof(TestRunnerApi).GetMethod("IsRunActive",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
        if(running||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)return "Editor ocupado: "+Inspect();
        string path=Path.GetFullPath("Logs/local-validation/shared-sequences-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".xml");
        SessionState.SetString(Pending,path);
        var runner=ScriptableObject.CreateInstance<TestRunnerApi>();
        string guid=runner.Execute(new ExecutionSettings(new Filter{testMode=TestMode.PlayMode,testNames=new[]{"CombatStatusEffectsPlayTests","MinraEarthTrailPlayTests","KazuruPlayTests","LegionarioCadencePlayTests","RosiePlayTests","SharedSequenceImportPlayTests","SharedStatusPixelPlayTests","BaltrikBaseFlashVisualPlayTests","SpeedChannelContractPlayTests"}}));
        return "guid="+guid+"; xml="+path;
    }
    public static string RunMaps() => RunMapTests(new[] {"FinalMobileMapCombatCapturePlayTests.CaptureNineMapsAt1080x1920DuringNaturalCombat"} );

    public static string RunUniformMaps() => RunMapTests(new[] {
        "BoardVisualProjectionPlayTests.AllNineMapsHaveTheSamePlayableCornersAndOpticalZoomInBothPhases",
        "BoardVisualProjectionPlayTests.PlaygroundBoardKeepsRoyalCellAndFigureProportionsAcrossScreenAspects",
        "BoardVisualProjectionPlayTests.PlaygroundFiguresKeepRoyalProportionsWithoutChangingOtherMaps",
        "FinalMobileMapCombatCapturePlayTests.CaptureNineMapsAt1080x1920DuringNaturalCombat"
    });

    static string RunMapTests(string[] names)
    {
        if(Inspect().Contains("testRunning=True")||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)return "Editor ocupado: "+Inspect();
        string path=Path.GetFullPath("Logs/local-validation/nine-maps-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N")+".xml");
        SessionState.SetString(PendingMaps,path);
        SessionState.SetString(PendingMapNames,string.Join("\n",names));
        var runner=ScriptableObject.CreateInstance<TestRunnerApi>();
        string guid=runner.Execute(new ExecutionSettings(new Filter{testMode=TestMode.PlayMode,testNames=names}));
        return "guid="+guid+"; xml="+path;
    }
    public static string RunMoonken()
    {
        if(Inspect().Contains("testRunning=True")||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)return "Editor ocupado: "+Inspect();
        string path=Path.GetFullPath("Logs/local-validation/shared-moonken-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".xml");
        SessionState.SetString(Pending,path);
        var runner=ScriptableObject.CreateInstance<TestRunnerApi>();
        string guid=runner.Execute(new ExecutionSettings(new Filter{testMode=TestMode.PlayMode,testNames=new[]{"CombatStatusEffectsPlayTests.MoonkenFlashUsesTheDisplayedFifthFrameAndEmitsOncePerGeneration","CombatStatusEffectsPlayTests.KazuruDamageGlowFollowsTheActualSupportReleaseAndEachRecipient"}}));
        return "guid="+guid+"; xml="+path;
    }
    public static string InspectJobs()
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        object holder=typeof(TestRunnerApi).GetProperty("m_testJobDataHolder",flags)?.GetValue(null)??typeof(TestRunnerApi).GetField("m_testJobDataHolder",flags)?.GetValue(null);
        if(holder==null)return "No holder";
        var runs=(System.Collections.IEnumerable)holder.GetType().GetField("TestRuns",flags).GetValue(holder);
        var text=new System.Text.StringBuilder(Inspect());
        foreach(var job in runs)
        {
            object Field(string name)=>job.GetType().GetField(name,flags)?.GetValue(job);
            text.Append("\nJOB ").Append(Field("guid")).Append(" start=").Append(Field("startTime")).Append(" running=").Append(Field("isRunning")).Append(" taskPC=").Append(Field("taskPC"));
            text.Append(" settings=").Append(JsonUtility.ToJson(Field("executionSettings"))).Append(" progress=").Append(JsonUtility.ToJson(Field("runProgress")));
            var tasks=Field("Tasks") as Array;if(tasks!=null)for(int i=0;i<tasks.Length;i++)text.Append("\n  ").Append(i).Append(": ").Append(tasks.GetValue(i)?.GetType().Name);
            var stack=Field("taskInfoStack") as System.Collections.IEnumerable;if(stack!=null)foreach(var info in stack)text.Append("\n stack=").Append(JsonUtility.ToJson(info));
            text.Append("\n result=").Append(Field("TestResults"));
        }
        return text.ToString();
    }
    sealed class Results:ICallbacks
    {
        static bool ContainsCapture(ITestResultAdaptor result)
        {
            if(result==null)return false;
            if(result.FullName==MapCapture && !result.HasChildren)return true;
            if(result.HasChildren)foreach(var child in result.Children)if(ContainsCapture(child))return true;
            return false;
        }
        static bool IsRequestedMapTest(string fullName)
        {
            if(string.IsNullOrEmpty(fullName))return false;
            foreach(string name in SessionState.GetString(PendingMapNames,"").Split('\n'))
                if(name.Length>0 && name==fullName)return true;
            return false;
        }
        public void RunStarted(ITestAdaptor test){}
        public void TestStarted(ITestAdaptor test)
        {
            if(IsRequestedMapTest(test.FullName)){MapProgress("started "+test.FullName);return;}
            Progress("started "+test.FullName);
        }
        public void TestFinished(ITestResultAdaptor result)
        {
            if(IsRequestedMapTest(result.FullName)){MapProgress(result.ResultState+" "+result.FullName);return;}
            Progress(result.ResultState+" "+result.FullName);
        }
        static void WriteProgress(string path,string message)
        {
            if(string.IsNullOrEmpty(path))return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(Path.ChangeExtension(path,"progress.txt"),DateTime.UtcNow.ToString("O")+" "+message);
        }
        static void MapProgress(string message)=>WriteProgress(SessionState.GetString(PendingMaps,""),message);
        static void Progress(string message)=>WriteProgress(SessionState.GetString(Pending,""),message);
        public void RunFinished(ITestResultAdaptor result)
        {
            // All callbacks are global. A pending map request is fulfilled only by
            // a result leaf for its actual capture test. Suite adaptors can list
            // tests that were never executed, so only result.Children are traversed. Foreign
            // runs neither write its XML/progress nor erase its SessionState.
            if(ContainsCapture(result))
            {
                string mapPath=SessionState.GetString(PendingMaps,"");
                if(string.IsNullOrEmpty(mapPath))return;
                Directory.CreateDirectory(Path.GetDirectoryName(mapPath));
                TestRunnerApi.SaveResultToFile(result,mapPath);
                MapProgress("finished "+result.ResultState+"; passed="+result.PassCount+"; failed="+result.FailCount);
                SessionState.EraseString(PendingMaps);
                SessionState.EraseString(PendingMapNames);
                Debug.Log("Nine maps: "+result.ResultState+"; passed="+result.PassCount+"; failed="+result.FailCount+"; "+mapPath);
                return;
            }
            string path=SessionState.GetString(Pending,"");if(string.IsNullOrEmpty(path))return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));TestRunnerApi.SaveResultToFile(result,path);SessionState.EraseString(Pending);
            Debug.Log("Shared sequences: "+result.ResultState+"; passed="+result.PassCount+"; failed="+result.FailCount+"; "+path);
        }
    }
}
