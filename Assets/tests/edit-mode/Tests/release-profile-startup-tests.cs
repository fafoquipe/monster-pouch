using System;
using System.IO;
using System.Reflection;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

// Real store fixtures. Directory overrides keep the editor's normal and DEV
// accounts untouched; the separate orchestration harness compiles without DEV.
public sealed class ReleaseProfileStartupTests
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly string[] Overrides={"GuestProfileDirectoryOverride","ProgressionDirectoryOverride","DeckDirectoryOverride"};
    string root;
    string[] previousDirectories;
    GameObject owner;
    LocalGameUI ui;
    string ProfileDirectory=>Path.Combine(root,"GuestProfile");
    string Primary=>Path.Combine(ProfileDirectory,"guest-profile.json");
    string Backup=>Path.Combine(ProfileDirectory,"guest-profile.backup.json");
    LocalGuestProfile Profile=>(LocalGuestProfile)typeof(LocalGameUI).GetField("guestProfile",Flags).GetValue(ui);
    string Error=>(string)typeof(LocalGameUI).GetField("guestProfileError",Flags).GetValue(ui);
    object Invoke(string method)=>typeof(LocalGameUI).GetMethod(method,Flags).Invoke(ui,null);
    bool Retry()=>(bool)Invoke("TryReloadGuestProfile");

    [SetUp] public void Setup()
    {
        root=Path.Combine(Path.GetTempPath(),"MonsterPouchReleaseLoaderTests",Guid.NewGuid().ToString("N"));
        previousDirectories=new string[Overrides.Length];
        string[] paths={ProfileDirectory,Path.Combine(root,"PlayerProgress"),Path.Combine(root,"PlayerDecks")};
        for(int i=0;i<Overrides.Length;i++)
        {
            var property=typeof(LocalGameUI).GetProperty(Overrides[i],BindingFlags.Static|BindingFlags.NonPublic);
            previousDirectories[i]=(string)property.GetValue(null);
            property.SetValue(null,paths[i]);
        }
        // Inactive: no scene startup, online client, audio or live save access.
        owner=new GameObject("Isolated release loader test");owner.SetActive(false);
        ui=owner.AddComponent<LocalGameUI>();
        // Pass the read-only bootstrap fixture explicitly so real PlayerPrefs
        // cannot classify these isolated cases as a legacy account.
        typeof(LocalGameUI).GetField("guestProfileBootstrapAttempted",Flags).SetValue(ui,true);
        typeof(LocalGameUI).GetField("guestProfileHadExistingPlayerData",Flags).SetValue(ui,(bool?)false);
    }
    [TearDown] public void Cleanup()
    {
        if(owner!=null)UnityEngine.Object.DestroyImmediate(owner);
        for(int i=0;i<Overrides.Length;i++)
            typeof(LocalGameUI).GetProperty(Overrides[i],BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,previousDirectories[i]);
        string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchReleaseLoaderTests"))+Path.DirectorySeparatorChar;
        string target=Path.GetFullPath(root);
        Assert.IsTrue(target.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(target))Directory.Delete(target,true);
    }
    [Test] public void CleanNormalProfileStartsOnboardingAndRetainsIdentityOnRetry()
    {
        Invoke("SetupGuestProfile");
        Assert.IsNull(Error);Assert.IsNotNull(Profile);Assert.IsFalse(Profile.HasLegacyAccess);
        Assert.IsTrue(Profile.OnboardingRequired);Assert.IsNull(Profile.Starter);
        string identity=Profile.ProfileId,bytes=File.ReadAllText(Primary);
        Assert.IsTrue(Retry());Assert.AreEqual(identity,Profile.ProfileId);
        Assert.AreEqual(bytes,File.ReadAllText(Primary));
    }
    [Test] public void TransientFirstOpenCanRetryWithoutImportingStoresCreatedLater()
    {
        Directory.CreateDirectory(ProfileDirectory);
        using(new FileStream(Path.Combine(ProfileDirectory,"guest-profile.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
        {
            Invoke("SetupGuestProfile");Assert.IsNull(Profile);Assert.AreEqual("load",Error);
        }
        Directory.CreateDirectory(Path.Combine(root,"PlayerProgress"));
        File.WriteAllText(Path.Combine(root,"PlayerProgress","progress.json"),"Fixture created by later XP startup");
        Assert.IsTrue(Retry());Assert.IsNull(Error);Assert.IsFalse(Profile.HasLegacyAccess);
        Assert.AreEqual(GuestOnboardingStage.ChooseStarter,Profile.OnboardingStage);
    }
    [Test] public void SuccessfulReadClearsAFormerLoadFailure()
    {
        Invoke("SetupGuestProfile");string identity=Profile.ProfileId;
        typeof(LocalGameUI).GetField("guestProfileError",Flags).SetValue(ui,"load");
        Assert.IsTrue(Retry());Assert.IsNull(Error);Assert.AreEqual(identity,Profile.ProfileId);
    }
    [Test] public void CorruptProfileWithoutBackupIsNeverReplacedOnRetry()
    {
        new LocalGuestProfileStore(ProfileDirectory).OpenOrCreate(false);
        const string damaged="{ broken identity";File.WriteAllText(Primary,damaged);
        Invoke("SetupGuestProfile");Assert.IsNull(Profile);Assert.AreEqual("load",Error);
        Assert.IsFalse(Retry());Assert.IsNull(Profile);Assert.AreEqual(damaged,File.ReadAllText(Primary));
        Assert.IsFalse(File.Exists(Backup));
    }
    [Test] public void BackupRecoveryRemainsReadOnlyUntilThePrimaryIsExplicitlyRestored()
    {
        string identity=new LocalGuestProfileStore(ProfileDirectory).OpenOrCreate(false).ProfileId;
        string good=File.ReadAllText(Primary);File.WriteAllText(Backup,good);File.WriteAllText(Primary,"corrupt");
        Invoke("SetupGuestProfile");Assert.AreEqual("recovery",Error);Assert.AreEqual(identity,Profile.ProfileId);
        Assert.IsFalse(Retry());Assert.AreEqual("recovery",Error);
        Assert.AreEqual("corrupt",File.ReadAllText(Primary));Assert.AreEqual(good,File.ReadAllText(Backup));
        // Simulate an external, explicit repair; retry itself never performs one.
        File.WriteAllText(Primary,good);
        Assert.IsTrue(Retry());Assert.IsNull(Error);Assert.AreEqual(identity,Profile.ProfileId);
    }
    [Test] public void UnsupportedEnvelopeCannotDowngradeOrCreateANewProfile()
    {
        Directory.CreateDirectory(ProfileDirectory);
        const string future="{\"Version\":2,\"Payload\":\"future\",\"Sha256\":\"preserve\"}";
        File.WriteAllText(Primary,future);
        Invoke("SetupGuestProfile");Assert.AreEqual("version",Error);Assert.IsNull(Profile);
        Assert.IsFalse(Retry());Assert.AreEqual("version",Error);Assert.AreEqual(future,File.ReadAllText(Primary));
    }
}
