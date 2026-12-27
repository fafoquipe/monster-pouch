using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

[InitializeOnLoad]
public static class ProfileAvatarValidation
{
    const string Pending = "MonsterPouch.ProfileAvatarValidation.Result";
    const string PreviousEnvironment = "MonsterPouch.ProfileAvatarValidation.Environment";
    const string EnvironmentPresent = "MonsterPouch.ProfileAvatarValidation.EnvironmentPresent";
    static ProfileAvatarValidation() { TestRunnerApi.RegisterTestCallback(new Results()); }
    public static string Run(string mode)
    {
        bool active=(bool)typeof(TestRunnerApi).GetMethod("IsRunActive",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
        if(active||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)
            throw new InvalidOperationException("Editor busy; do not interrupt another session.");
        if(mode!="edit"&&mode!="play"&&mode!="capture")throw new ArgumentException("edit, play or capture");
        string folder = Path.GetFullPath(Path.Combine("Logs", "profile-avatar", mode + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")));
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,"results.xml");
        var old=Environment.GetEnvironmentVariable("MONSTER_POUCH_AVATAR_CAPTURES");
        SessionState.SetBool(EnvironmentPresent,old!=null);
        SessionState.SetString(PreviousEnvironment,old??"");
        Environment.SetEnvironmentVariable("MONSTER_POUCH_AVATAR_CAPTURES",folder);
        SessionState.SetString(Pending,path);
        string[] names=mode=="edit"?new[]{"LobbyAvatarTests"}:mode=="play"?
            new[]{"LobbyRedesignPlayTests.AvatarUnlockAndSelectionPersistWithoutChangingBriefOrOwnership", "AvatarNativeCapturePlayTests.SelectorAndHudAt720x1280"}:
            new[]{"AvatarNativeCapturePlayTests.SelectorAndHudAt720x1280"};
        var runner=ScriptableObject.CreateInstance<TestRunnerApi>();
        try { runner.Execute(new ExecutionSettings(new Filter{testMode=mode=="edit"?TestMode.EditMode:TestMode.PlayMode,testNames=names})); }
        catch { Restore();throw; }
        return path;
    }
    static void Restore()
    {
        Environment.SetEnvironmentVariable("MONSTER_POUCH_AVATAR_CAPTURES",SessionState.GetBool(EnvironmentPresent,false)?SessionState.GetString(PreviousEnvironment,""):null);
        SessionState.EraseString(Pending);SessionState.EraseString(PreviousEnvironment);SessionState.EraseBool(EnvironmentPresent);
    }
    sealed class Results:ICallbacks
    {
        public void RunStarted(ITestAdaptor test){}
        public void TestStarted(ITestAdaptor test){}
        public void TestFinished(ITestResultAdaptor result){}
        public void RunFinished(ITestResultAdaptor result)
        {
            string path=SessionState.GetString(Pending,"");
            if(string.IsNullOrEmpty(path))return;
            try { TestRunnerApi.SaveResultToFile(result,path);Debug.Log("Avatar QA "+result.ResultState+" passed="+result.PassCount+" failed="+result.FailCount+" "+path); }
            finally { Restore(); }
        }
    }
}
