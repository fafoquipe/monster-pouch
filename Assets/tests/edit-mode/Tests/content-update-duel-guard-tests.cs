using System;
using System.Reflection;
using MonsterPouch.Local.Updates;
using NUnit.Framework;

namespace MonsterPouch.Tests
{
    public sealed class ContentUpdateDuelGuardTests
    {
        [Test] public void RetryDuringDuelReturnsWithoutStartingAnAttempt()
        {
            var type = typeof(ContentUpdateClient);
            var valid = type.GetField("configurationValid", BindingFlags.NonPublic | BindingFlags.Static);
            var committed = type.GetField("sessionCommitted", BindingFlags.NonPublic | BindingFlags.Static);
            var state = type.GetProperty("State", BindingFlags.Public | BindingFlags.Static);
            var oldValid = valid.GetValue(null); var oldCommitted = committed.GetValue(null);
            var oldState = state.GetValue(null); Func<bool> oldGameplay = ContentUpdateClient.GameplayActive;
            try
            {
                valid.SetValue(null, true); committed.SetValue(null, false);
                state.SetValue(null, ContentUpdateState.Retry);
                ContentUpdateClient.GameplayActive = () => false;
                Assert.That(ContentUpdateClient.CanRetry, Is.True, "Fixture must be retry-eligible before entering the duel.");
                ContentUpdateClient.GameplayActive = () => true;
                Assert.That(ContentUpdateClient.CanRetry, Is.False);
                var retry = ContentUpdateClient.RetryAsync();
                Assert.That(retry.IsCompleted, Is.True, "A blocked retry must not wait on network or Addressables.");
                retry.GetAwaiter().GetResult();
                Assert.That(ContentUpdateClient.State, Is.EqualTo(ContentUpdateState.Retry));
            }
            finally
            {
                valid.SetValue(null, oldValid); committed.SetValue(null, oldCommitted);
                state.SetValue(null, oldState); ContentUpdateClient.GameplayActive = oldGameplay;
            }
        }
    }
}
