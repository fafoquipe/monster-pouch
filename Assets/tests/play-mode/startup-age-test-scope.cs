using System;
using System.Reflection;
using MonsterPouch.Local;

// Test assembly only. Every age read/write stays in memory, including an interrupted run.
// This scope is deliberately independent of profiles and GameView capture dimensions.
internal sealed class StartupAgeTestScope : IDisposable
{
#if UNITY_EDITOR
    const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
    static readonly PropertyInfo Reader = typeof(AdMobRewardedProvider).GetProperty("AgeGroupReadOverride", Hidden);
    static readonly PropertyInfo Writer = typeof(AdMobRewardedProvider).GetProperty("AgeGroupWriteOverride", Hidden);
    readonly Func<int> previousRead;
    readonly Action<int> previousWrite;
    int savedGroup;
    bool disposed;
#endif

    // Group 1 is eligible with the more restrictive existing ad treatment.
    public StartupAgeTestScope(int group = 1)
    {
#if UNITY_EDITOR
        if (Reader == null || Writer == null)
            throw new InvalidOperationException("Integrate the editor-only age storage seam first.");
        if (group < 0 || group > 3) throw new ArgumentOutOfRangeException(nameof(group));
        savedGroup = group;
        previousRead = (Func<int>)Reader.GetValue(null);
        previousWrite = (Action<int>)Writer.GetValue(null);
        try
        {
            Reader.SetValue(null, new Func<int>(() => savedGroup));
            Writer.SetValue(null, new Action<int>(value => savedGroup = value));
        }
        catch
        {
            try { Reader.SetValue(null, previousRead); }
            finally { Writer.SetValue(null, previousWrite); }
            throw;
        }
#else
        // Android players and Android test players never receive an age bypass.
        throw new PlatformNotSupportedException("Age fixture storage is available only in the Unity Editor.");
#endif
    }

    public void Dispose()
    {
#if UNITY_EDITOR
        if (disposed) return;
        disposed = true;
        try { Reader.SetValue(null, previousRead); }
        finally { Writer.SetValue(null, previousWrite); }
#endif
    }
}
