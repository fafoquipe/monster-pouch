using System;

namespace MonsterPouch.Local
{
    // Per accepted transport peer, before application allocation/JSON parsing.
    // This does not replace transport/service-wide or distributed quota limits.
    public sealed class OnlinePeerBudget
    {
        public const int MaxFrameBytes=60004, BurstPackets=32, BurstBytes=128*1024;
        public const double PacketsPerSecond=8, BytesPerSecond=32*1024;
        double packets=BurstPackets, bytes=BurstBytes, last;
        bool started;
        public bool TryConsume(int frameBytes,double now)
        {
            if(frameBytes<4||frameBytes>MaxFrameBytes||double.IsNaN(now)||double.IsInfinity(now)||now<0||started&&now<last)return false;
            if(started)
            {
                var elapsed=now-last;
                packets=Math.Min(BurstPackets,packets+elapsed*PacketsPerSecond);
                bytes=Math.Min(BurstBytes,bytes+elapsed*BytesPerSecond);
            }
            started=true;last=now;
            if(packets<1||bytes<frameBytes)return false;
            packets--;bytes-=frameBytes;return true;
        }
    }
}
