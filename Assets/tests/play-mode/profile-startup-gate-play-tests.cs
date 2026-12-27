using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Native controls/store tests with an inactive owner: no scene startup, real
// PlayerPrefs changes, online calls or large content initialization.
public sealed class ProfileStartupGatePlayTests
{
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    GameObject owner;
    LocalGameUI ui;
    string root;
    string[] oldOverrides;
    GameObject[] initialEventSystems;
    static readonly string[] OverrideNames={"GuestProfileDirectoryOverride","ProgressionDirectoryOverride","DeckDirectoryOverride"};
    object Invoke(string name,params object[] args)=>typeof(LocalGameUI).GetMethod(name,Private).Invoke(ui,args);
    object Field(string name)=>typeof(LocalGameUI).GetField(name,Private).GetValue(ui);
    void Set(string name,object value)=>typeof(LocalGameUI).GetField(name,Private).SetValue(ui,value);
    [SetUp] public void Setup()
    {
        root=Path.Combine(Path.GetTempPath(),"EronyaStartupGatePlayTests",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        oldOverrides=new string[OverrideNames.Length];
        for(int i=0;i<OverrideNames.Length;i++)
        {
            var property=typeof(LocalGameUI).GetProperty(OverrideNames[i],BindingFlags.Static|BindingFlags.NonPublic);
            oldOverrides[i]=(string)property.GetValue(null);
            property.SetValue(null,Path.Combine(root,new[]{"GuestProfile","PlayerProgress","PlayerDecks"}[i]));
        }
        initialEventSystems=UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Select(e=>e.gameObject).ToArray();
        owner=new GameObject("Inactive profile startup fixture");owner.SetActive(false);ui=owner.AddComponent<LocalGameUI>();
        Set("guestProfileBootstrapAttempted",true);Set("guestProfileHadExistingPlayerData",(bool?)false);
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(owner!=null)UnityEngine.Object.Destroy(owner);
        foreach(var events in UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None))
            if(!initialEventSystems.Contains(events.gameObject))UnityEngine.Object.Destroy(events.gameObject);
        yield return null;
        for(int i=0;i<OverrideNames.Length;i++)
            typeof(LocalGameUI).GetProperty(OverrideNames[i],BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,oldOverrides[i]);
        string parent=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"EronyaStartupGatePlayTests"))+Path.DirectorySeparatorChar;
        string target=Path.GetFullPath(root);Assert.IsTrue(target.StartsWith(parent,StringComparison.OrdinalIgnoreCase));Directory.Delete(target,true);
    }
    [UnityTest] public IEnumerator FailureSurfaceHasRetryAndCloseAndRejectsReentrantOrCompletedRetry()
    {
        int attempts=0;Button retry=null;
        Action action=()=>{attempts++;retry.onClick.Invoke();};
        Invoke("ShowProfileStartupFailure",action);
        var surface=(GameObject)Field("profileStartupSurface");
        Assert.IsNotNull(surface.GetComponent<GraphicRaycaster>());Assert.IsNull(LoadingArtworkScreen.Current);
        var buttons=surface.GetComponentsInChildren<Button>(true);Assert.AreEqual(2,buttons.Length);
        retry=buttons.Single(b=>b.name=="Retry");Assert.IsNotNull(buttons.Single(b=>b.name=="Close"));
        retry.onClick.Invoke();Assert.AreEqual(1,attempts);
        retry.onClick.Invoke();Assert.AreEqual(2,attempts);
        Set("playerStartupContinued",true);retry.onClick.Invoke();Assert.AreEqual(2,attempts);
        Assert.IsNull(ui.Match);Assert.IsFalse(Directory.Exists(Path.Combine(root,"PlayerProgress")));
        yield return null;
    }
    [UnityTest] public IEnumerator RealGuestLockCanRetryWithoutStartingXPOrDecks()
    {
        string guest=Path.Combine(root,"GuestProfile");Directory.CreateDirectory(guest);
        bool recovered=false;
        Action attempt=()=>{recovered=(bool)Invoke("TryReloadGuestProfile");};
        using(new FileStream(Path.Combine(guest,"guest-profile.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
        {
            Invoke("SetupGuestProfile");Assert.AreEqual("load",Field("guestProfileError"));
            Invoke("ShowProfileStartupFailure",attempt);
            ((GameObject)Field("profileStartupSurface")).GetComponentsInChildren<Button>(true).Single(b=>b.name=="Retry").onClick.Invoke();
            Assert.IsFalse(recovered);Assert.IsNull(Field("guestProfile"));
        }
        ((GameObject)Field("profileStartupSurface")).GetComponentsInChildren<Button>(true).Single(b=>b.name=="Retry").onClick.Invoke();
        Assert.IsTrue(recovered);Assert.IsNull(Field("guestProfileError"));Assert.IsNotNull(Field("guestProfile"));
        Assert.IsFalse(Directory.Exists(Path.Combine(root,"PlayerProgress")));Assert.IsFalse(Directory.Exists(Path.Combine(root,"PlayerDecks")));Assert.IsNull(ui.Match);
        yield return null;
    }
}
