#if UNITY_EDITOR
using NUnit.Framework;

// Global namespace deliberately covers this entire PlayMode test assembly and its namespaces.
// Tests needing unknown/blocked provider state must nest a StartupAgeTestScope(0/3).
[SetUpFixture]
public sealed class PlayModeAgeFixture
{
    StartupAgeTestScope ageScope;

    [OneTimeSetUp] public void EstablishIsolatedAgeStorage()
    {
        ageScope = new StartupAgeTestScope(1);
    }

    [OneTimeTearDown] public void RestoreAgeStorage()
    {
        try { ageScope?.Dispose(); }
        finally { ageScope = null; }
    }
}
#endif
