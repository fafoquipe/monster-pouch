using System;
using MonsterPouch.Gameplay.Profiles;

namespace MonsterPouch.Local
{
    /// <summary>
    /// A rewarded-video adapter must report RewardEarned only from the ad SDK's
    /// earned-reward event, never from a click, impression or close event.
    /// Request and receipt IDs must remain stable across duplicate callbacks.
    /// No production provider is registered until the advertising setup exists.
    /// </summary>
    public interface IPouchRewardedAdProvider
    {
        bool IsAvailable { get; }
        void Show(string requestId, Action<GuestPouchResetAdResult> completed);
    }

    public static class PouchRewardedAdService
    {
        static readonly IPouchRewardedAdProvider unavailable=new UnavailableProvider();
        static IPouchRewardedAdProvider provider=unavailable;
        public static IPouchRewardedAdProvider Provider => provider;
        public static void Register(IPouchRewardedAdProvider value) { provider=value??unavailable; }
        sealed class UnavailableProvider:IPouchRewardedAdProvider
        {
            public bool IsAvailable=>false;
            public void Show(string requestId,Action<GuestPouchResetAdResult> completed)
                =>completed?.Invoke(new GuestPouchResetAdResult {RequestId=requestId,Outcome=GuestPouchResetAdOutcome.Unavailable});
        }
    }
}
