using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

[InitializeOnLoad]
public static class MinraFlashValidation
{
    const string Key="MinraFlashValidation.Pending";
    static MinraFlashValidation(){TestRunnerApi.RegisterTestCallback(new Results());}
    public static string Edit()=>Run(TestMode.EditMode,new[]{
        "MonsterPouch.Gameplay.Tests.EditMode.MineraReworkTests",
        "MonsterPouch.Gameplay.Tests.EditMode.MineraMinePresentationTests",
        "MonsterPouch.Gameplay.Tests.EditMode.EronyaGeotharIntegrationTests",
        "MonsterPouch.Gameplay.Tests.EditMode.MinraOpeningFlashTests"});
    public static string Play()=>Run(TestMode.PlayMode,new[]{"MineraTunnelPresentationPlayTests","MinraEarthTrailPlayTests","MinraMineVisualPlayTests","MinraOpeningVisualPlayTests"});
    public static string Custom(string names)=>Run(TestMode.PlayMode,names.Split(';'));
    static string Run(TestMode mode,string[] names)
    {
        if(SharedSequencesValidation.Inspect().Contains("testRunning=True")||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)
            throw new InvalidOperationException("Editor ocupado: "+SharedSequencesValidation.Inspect());
        string folder=Path.GetFullPath("Logs/local-validation/minra-flash-20261118");Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,mode+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+".xml");
        SessionState.SetString(Key,path);SessionState.SetString(Key+"Names",string.Join(";",names));
        var api=ScriptableObject.CreateInstance<TestRunnerApi>();
        return "guid="+api.Execute(new ExecutionSettings(new Filter{testMode=mode,testNames=names}))+"; xml="+path;
    }
    sealed class Results:ICallbacks
    {
        static bool Ours(string full)=>SessionState.GetString(Key+"Names","").Split(';').Any(n=>n.Length>0&&(full==n||full.StartsWith(n+".")));
        public void RunStarted(ITestAdaptor test){}
        public void TestStarted(ITestAdaptor test){if(Ours(test.FullName))Progress("Running "+test.FullName);}
        public void TestFinished(ITestResultAdaptor result){if(Ours(result.FullName))Progress(result.ResultState+" "+result.FullName);}
        static void Progress(string value){var path=SessionState.GetString(Key,"");if(path.Length>0)File.WriteAllText(Path.ChangeExtension(path,"txt"),value);}
        static bool HasOurs(ITestResultAdaptor result)=>!result.HasChildren?Ours(result.FullName):result.Children.Any(HasOurs);
        public void RunFinished(ITestResultAdaptor result)
        {
            var path=SessionState.GetString(Key,"");if(path.Length==0||!HasOurs(result))return;
            TestRunnerApi.SaveResultToFile(result,path);Progress(result.ResultState+" passed="+result.PassCount+" failed="+result.FailCount+" skipped="+result.SkipCount);
            SessionState.EraseString(Key);SessionState.EraseString(Key+"Names");
        }
    }
}
