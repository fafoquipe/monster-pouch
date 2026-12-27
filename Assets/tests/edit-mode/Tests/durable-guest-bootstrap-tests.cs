using System;
using System.IO;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;

// Isolated disk fixtures. No PlayerPrefs, real save path, DEV or Google services.
public sealed class DurableGuestBootstrapTests
{
    string root,guest,primary,backup,state;
    int probes,creates,reloads;
    const string Identity="1234567890abcdef1234567890abcdef";
    sealed class Profile { public string Id; public bool Legacy; }
    [SetUp] public void Setup()
    {
        root=Path.Combine(Path.GetTempPath(),"EronyaDurableBootstrapTests",Guid.NewGuid().ToString("N"));
        guest=Path.Combine(root,"GuestProfile");Directory.CreateDirectory(guest);
        primary=Path.Combine(guest,"guest-profile.json");backup=Path.Combine(guest,"guest-profile.backup.json");
        state=Path.Combine(guest,GuestProfileInitialization.StateFileName);probes=creates=reloads=0;
    }
    [TearDown] public void Cleanup()
    {
        string parent=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"EronyaDurableBootstrapTests"))+Path.DirectorySeparatorChar;
        string target=Path.GetFullPath(root);
        Assert.IsTrue(target.StartsWith(parent,StringComparison.OrdinalIgnoreCase));
        Directory.Delete(target,true);
    }
    Profile Reload()
    {
        reloads++;
        string value=File.ReadAllText(File.Exists(primary)?primary:backup);
        if(value=="future")throw new NotSupportedException();
        if(!value.StartsWith(Identity+"|",StringComparison.Ordinal))throw new InvalidDataException();
        return new Profile{Id=Identity,Legacy=value.EndsWith("legacy",StringComparison.Ordinal)};
    }
    Profile Open(bool legacy=false,bool failCreate=false,Action onProbe=null)
    {
        return new GuestProfileInitialization(guest).Open(
            ()=>{probes++;onProbe?.Invoke();return legacy;},Reload,
            decision=>
            {
                creates++;
                if(failCreate)throw new IOException("simulated profile IO failure");
                File.WriteAllText(primary,Identity+"|"+(decision?"legacy":"new"));
                return new Profile{Id=Identity,Legacy=decision};
            },p=>p.Id,p=>p.Legacy);
    }
    [Test] public void CleanStartIsDurableAndNeverReprobes()
    {
        Assert.IsFalse(Open().Legacy);string original=File.ReadAllText(state);
        Assert.IsFalse(Open(true).Legacy);Assert.AreEqual(1,probes);Assert.AreEqual(1,creates);
        Assert.AreEqual(original,File.ReadAllText(state));
    }
    [Test] public void AuthenticLegacyIsRetained()
    {
        Assert.IsTrue(Open(true).Legacy);Assert.IsTrue(Open(false).Legacy);Assert.AreEqual(1,probes);
    }
    [Test] public void NewInstanceAfterIOCannotImportFilesCreatedAfterTheDecision()
    {
        Assert.Throws<IOException>(()=>Open(false,true));
        Directory.CreateDirectory(Path.Combine(root,"PlayerProgress"));
        File.WriteAllText(Path.Combine(root,"PlayerProgress","progress.json"),"later startup");
        Assert.IsFalse(Open(true).Legacy);Assert.AreEqual(1,probes);
    }
    [Test] public void LegacyDecisionAlsoSurvivesFailedCreation()
    {
        Assert.Throws<IOException>(()=>Open(true,true));
        Assert.IsTrue(Open(false).Legacy);Assert.AreEqual(1,probes);
    }
    [Test] public void FailedPublicationCannotOpenGuestOrDependentStores()
    {
        int dependents=0;
        Assert.Throws<IOException>(()=>
        {
            Open(false,false,()=>Directory.CreateDirectory(state));
            dependents++;
        });
        Assert.AreEqual(0,creates);Assert.AreEqual(0,dependents);Assert.IsFalse(File.Exists(primary));
        Directory.Delete(state);Assert.IsFalse(Open().Legacy);
    }
    [Test] public void InvalidMarkerIsPreservedAndNeverCallsStores()
    {
        File.WriteAllText(state,"broken classification");
        Assert.Throws<InvalidDataException>(()=>Open());Assert.AreEqual(0,probes+creates+reloads);
        Assert.AreEqual("broken classification",File.ReadAllText(state));
    }
    [Test] public void FutureMarkerIsPreservedAndNeverCallsStores()
    {
        const string future="ERONYA-GUEST-BOOTSTRAP\n2\nnew\npending\n";
        File.WriteAllText(state,future);Assert.Throws<NotSupportedException>(()=>Open());
        Assert.AreEqual(future,File.ReadAllText(state));Assert.AreEqual(0,probes+creates+reloads);
    }
    [Test] public void MissingFieldsAndExtraFieldsCannotBecomeNewAccount()
    {
        foreach(string invalid in new[]{"ERONYA-GUEST-BOOTSTRAP\n1\nnew\n", "ERONYA-GUEST-BOOTSTRAP\n1\nnew\npending\nextra\n", "ERONYA-GUEST-BOOTSTRAP\n1\nfalse\npending\n"})
        {File.WriteAllText(state,invalid);Assert.Throws<InvalidDataException>(()=>Open());}
        Assert.AreEqual(0,probes+creates+reloads);
    }
    [Test] public void CorruptExistingGuestIsNeverReplacedOrClassified()
    {
        File.WriteAllText(primary,"corrupt");Assert.Throws<InvalidDataException>(()=>Open());
        Assert.AreEqual("corrupt",File.ReadAllText(primary));Assert.AreEqual(0,probes+creates);Assert.IsFalse(File.Exists(state));
    }
    [Test] public void FutureExistingGuestIsNeverReplaced()
    {
        File.WriteAllText(primary,"future");Assert.Throws<NotSupportedException>(()=>Open());
        Assert.AreEqual("future",File.ReadAllText(primary));Assert.AreEqual(0,probes+creates);
    }
    [Test] public void ExistingBackupUsesReloadAndRetainsIdentity()
    {
        File.WriteAllText(backup,Identity+"|legacy");
        Assert.IsTrue(Open().Legacy);Assert.AreEqual(1,reloads);Assert.AreEqual(0,probes+creates);Assert.IsFalse(File.Exists(primary));
        Assert.IsTrue(File.Exists(state));Assert.IsTrue(File.ReadAllText(state).Contains("\nlegacy\n"));
    }
    [Test] public void ExistingProfileAlsoGetsReceiptAndCannotBeSilentlyReplacedAfterLoss()
    {
        File.WriteAllText(primary,Identity+"|legacy");Assert.IsTrue(Open().Legacy);
        File.Delete(primary);Assert.Throws<InvalidDataException>(()=>Open());Assert.AreEqual(0,creates);
    }
    [Test] public void DirectoryInLegacyFilePathFailsClosed()
    {
        string invalid=Path.Combine(root,"not-a-file");Directory.CreateDirectory(invalid);
        Assert.Throws<InvalidDataException>(()=>GuestProfileInitialization.ExistingDataFile(invalid));
    }
    [Test] public void CommittedIdentityCannotBeRecreatedAfterFilesDisappear()
    {
        Open();File.Delete(primary);string original=File.ReadAllText(state);
        Assert.Throws<InvalidDataException>(()=>Open(true));Assert.AreEqual(1,creates);Assert.AreEqual(original,File.ReadAllText(state));
    }
    [Test] public void PartialCommitFinishesByReloadWithoutRecreating()
    {
        Assert.Throws<IOException>(()=>Open(false,true));
        File.WriteAllText(primary,Identity+"|new");
        Assert.IsFalse(Open(true).Legacy);Assert.AreEqual(1,creates);Assert.IsTrue(File.ReadAllText(state).Contains(Identity));
    }
    [Test] public void AccountLockRejectsSecondInitializerBeforeProbe()
    {
        using(new FileStream(Path.Combine(guest,"guest-bootstrap.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
            Assert.Throws<IOException>(()=>Open());
        Assert.AreEqual(0,probes+creates+reloads);Assert.IsFalse(Open().Legacy);
    }
    [Test] public void OrphanTemporaryNeverEstablishesLegacyOrCommittedState()
    {
        File.WriteAllText(Path.Combine(guest,"guest-bootstrap.crashed.tmp"),"legacy");
        Assert.IsFalse(Open().Legacy);Assert.AreEqual(1,probes);
    }
    [Test] public void InvalidUtf8IsPreserved()
    {
        byte[] bytes={0xff,0xfe,0x00};File.WriteAllBytes(state,bytes);
        Assert.Throws<InvalidDataException>(()=>Open());CollectionAssert.AreEqual(bytes,File.ReadAllBytes(state));
    }
}
