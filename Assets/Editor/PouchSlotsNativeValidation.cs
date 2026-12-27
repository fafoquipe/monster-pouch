using System;
using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

[InitializeOnLoad]
public static class PouchSlotsNativeValidation
{
    const string Pending="Eronya.FivePouchSlots.Validation";
    [Serializable] public class Request { public string mode; public string[] tests; public string output; }
    static PouchSlotsNativeValidation(){TestRunnerApi.RegisterTestCallback(new Results());}
    public static string Run(string requestFile)
    {
        string state=SharedSequencesValidation.Inspect();
        if(state.Contains("=True"))throw new InvalidOperationException("Editor is not idle: "+state);
        var request=JsonUtility.FromJson<Request>(File.ReadAllText(requestFile));
        if(request.tests==null||request.tests.Length==0||string.IsNullOrWhiteSpace(request.output)||(request.mode!="edit"&&request.mode!="play"))throw new ArgumentException("Explicit tests, mode and result path required.");
        if(!string.IsNullOrEmpty(SessionState.GetString(Pending,"")))throw new InvalidOperationException("A previous result is pending.");
        SessionState.SetString(Pending,Path.GetFullPath(request.output));
        try
        {
            var runner=ScriptableObject.CreateInstance<TestRunnerApi>();
            return runner.Execute(new ExecutionSettings(new Filter{testMode=request.mode=="edit"?TestMode.EditMode:TestMode.PlayMode,testNames=request.tests}));
        }
        catch{SessionState.EraseString(Pending);throw;}
    }
    sealed class Results:ICallbacks
    {
        public void RunStarted(ITestAdaptor test){}
        public void TestStarted(ITestAdaptor test){}
        public void TestFinished(ITestResultAdaptor result){}
        public void RunFinished(ITestResultAdaptor result)
        {
            string path=SessionState.GetString(Pending,"");if(string.IsNullOrEmpty(path))return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));TestRunnerApi.SaveResultToFile(result,path);
            Debug.Log("Five pouch slots: "+result.ResultState+"; passed="+result.PassCount+"; failed="+result.FailCount+"; "+path);
            SessionState.EraseString(Pending);
        }
    }
}
