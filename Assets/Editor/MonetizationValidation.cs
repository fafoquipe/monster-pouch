using System;
using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

[InitializeOnLoad]
public static class MonetizationValidation
{
    const string Key="MoE.MonetizationValidation.Pending";
    static MonetizationValidation(){TestRunnerApi.RegisterTestCallback(new Results());}
    public static string Edit()=>Run(TestMode.EditMode,new[]{"MonsterPouch.Gameplay.Tests.EditMode.MonetizationIntegrationTests","GuestShopTests","PouchRoomFiveSlotsTests","LocalChallengeStoreTests"});
    public static string Play()=>Run(TestMode.PlayMode,new[]{"AbilitySummaryCardsPlayTests.MatchLocksFollowExistingPurchaseEligibilityAndAcquiredState","AbilitySummaryCardsPlayTests.MatchSummaryUsesBriefCopyAndEnemyHasLocksWithoutPurchaseControls","AbilitySummaryCardsPlayTests.MatchGlyphRowsTrackActorChangesAndLanguageWithoutAdvancingCombat","AlveyrBattleInfoPlayTests"});
    static string Run(TestMode mode,string[] names)
    {
        var status=SharedSequencesValidation.Inspect();
        if(status.Contains("testRunning=True")||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)throw new InvalidOperationException(status);
        var path=Path.GetFullPath("Logs/local-validation/monetization-"+mode+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".xml");
        SessionState.SetString(Key,path);
        return ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter{testMode=mode,testNames=names}))+"; "+path;
    }
    sealed class Results:ICallbacks
    {
        public void RunStarted(ITestAdaptor t){} public void TestStarted(ITestAdaptor t){} public void TestFinished(ITestResultAdaptor r){}
        public void RunFinished(ITestResultAdaptor r){var path=SessionState.GetString(Key,"");if(path.Length==0)return;TestRunnerApi.SaveResultToFile(r,path);SessionState.EraseString(Key);}
    }
}
