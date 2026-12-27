using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace MonsterPouch.Local
{
    public enum OnlineCanonicalEntryStage { Tap, Authentication, Recovery, AdmissionGuard, Profile, Selection, Probe, Queue, Waiting, Reservation, Socket, BoardReady }
    public enum OnlineCanonicalEntryMarkKind { Started, Completed, Failed, Observed }
    public sealed class OnlineCanonicalEntryMark
    {
        public OnlineCanonicalEntryStage Stage { get; }
        public OnlineCanonicalEntryMarkKind Kind { get; }
        public double ElapsedMilliseconds { get; }
        internal OnlineCanonicalEntryMark(OnlineCanonicalEntryStage stage,OnlineCanonicalEntryMarkKind kind,double elapsed)
        {Stage=stage;Kind=kind;ElapsedMilliseconds=elapsed;}
    }
    // One attempt, monotonic elapsed time only. No accounts, tokens, match IDs,
    // frames or remote strings. Observers cannot change admission correctness.
    public sealed class OnlineCanonicalEntryTrace
    {
        readonly object gate=new object();
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly List<OnlineCanonicalEntryMark> marks=new List<OnlineCanonicalEntryMark>();
        public event Action<OnlineCanonicalEntryMark> Marked;
        public OnlineCanonicalEntryMark[] Snapshot {get{lock(gate)return marks.ToArray();}}
        public void Mark(OnlineCanonicalEntryStage stage,OnlineCanonicalEntryMarkKind kind=OnlineCanonicalEntryMarkKind.Observed)
        {
            OnlineCanonicalEntryMark mark;
            lock(gate){if(marks.Count>=64)return;mark=new OnlineCanonicalEntryMark(stage,kind,clock.Elapsed.TotalMilliseconds);marks.Add(mark);}
            try{Marked?.Invoke(mark);}catch{} // Diagnostics never own the protocol.
        }
        public async Task<T> MeasureAsync<T>(OnlineCanonicalEntryStage stage,Func<Task<T>> work)
        {
            Mark(stage,OnlineCanonicalEntryMarkKind.Started);
            try{var value=await work();Mark(stage,OnlineCanonicalEntryMarkKind.Completed);return value;}
            catch{Mark(stage,OnlineCanonicalEntryMarkKind.Failed);throw;}
        }
    }
    public static class OnlineCanonicalSearchCadence
    {
        // Immediate first observation. The short burst is finite; long waits keep
        // the original two-second pace rather than an unbounded fast poll loop.
        public static int DelayBeforePollMilliseconds(int completedPolls)
        {
            if(completedPolls<0)throw new ArgumentOutOfRangeException(nameof(completedPolls));
            return completedPolls==0?0:completedPolls<4?500:completedPolls<10?1000:2000;
        }
        public static Task WaitAsync(int completedPolls,SemaphoreSlim wake,CancellationToken cancel)
        {return wake.WaitAsync(DelayBeforePollMilliseconds(completedPolls),cancel);}
    }
}
