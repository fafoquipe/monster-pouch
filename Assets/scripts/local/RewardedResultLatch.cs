using System;
using System.Threading;
using MonsterPouch.Gameplay.Profiles;

namespace MonsterPouch.Local
{
    // A close/impression/click can never earn a reset. Repeated SDK events complete once.
    public sealed class RewardedResultLatch
    {
        readonly string requestId;
        readonly Action<GuestPouchResetAdResult> callback;
        int completed;
        public RewardedResultLatch(string id, Action<GuestPouchResetAdResult> callback)
        { requestId = id; this.callback = callback; }
        public bool Complete(GuestPouchResetAdOutcome outcome)
        {
            if (Interlocked.Exchange(ref completed, 1) != 0) return false;
            callback?.Invoke(new GuestPouchResetAdResult {
                RequestId = requestId, ProviderId = "admob-rewarded",
                RewardReceiptId = outcome == GuestPouchResetAdOutcome.RewardEarned ? "admob:" + requestId : null,
                Outcome = outcome
            });
            return true;
        }
    }
}
