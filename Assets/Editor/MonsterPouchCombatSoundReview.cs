using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
public static class MonsterPouchCombatSoundReview
{
    public static void PlaybackTests()
    {
        SessionState.SetString("MonsterPouch.Validation.PendingRun","combat-sound-play");
        var runner=ScriptableObject.CreateInstance<TestRunnerApi>();
        runner.Execute(new ExecutionSettings(new Filter{testMode=TestMode.PlayMode,testNames=new[]{"CombatSfxPlaybackTests"}}));
    }
    public static void Tests()
    {
        SessionState.SetString("MonsterPouch.Validation.PendingRun","combat-sound-edit");
        var runner=ScriptableObject.CreateInstance<TestRunnerApi>();
        runner.Execute(new ExecutionSettings(new Filter {testMode=TestMode.EditMode,testNames=new[]{
            "MonsterPouch.Gameplay.Tests.EditMode.CombatSoundEventTests","MonsterPouch.Gameplay.Tests.EditMode.JazzyReworkTests","MonsterPouch.Gameplay.Tests.EditMode.CombatStatusFeedbackTests"}}));
    }
}
