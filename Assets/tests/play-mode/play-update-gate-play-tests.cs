using System.Collections;
using NUnit.Framework;
using MonsterPouch.Local;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class PlayUpdateGatePlayTests
{
    sealed class Query : IPlayUpdateQuery
    {
        public bool Done,Ok=true;public PlayUpdateAvailability Value=PlayUpdateAvailability.Available;
        public bool IsDone=>Done;public bool Succeeded=>Ok;public PlayUpdateAvailability Availability=>Value;
        public bool ImmediateAllowed=>true;public object Ticket=>this;
    }
    sealed class Flow:IPlayUpdateFlow{public bool Done;public bool IsDone=>Done;}
    sealed class Provider:IPlayUpdateProvider
    {
        public Query Next=new Query();public Flow Flow=new Flow();public int Starts;
        public IPlayUpdateQuery Query()=>Next;
        public IPlayUpdateFlow StartImmediate(object ticket){Starts++;return Flow;}
    }
    GameObject host;PlayUpdateGate gate;Provider provider;GameObject ownedEvents;
    [SetUp]public void Setup()
    {
        bool hadEvents=EventSystem.current!=null;
        host=new GameObject("Play update isolated fixture");gate=host.AddComponent<PlayUpdateGate>();provider=new Provider();gate.Initialize(provider,true);
        if(!hadEvents&&EventSystem.current!=null)ownedEvents=EventSystem.current.gameObject;
    }
    [TearDown]public void TearDown(){Object.DestroyImmediate(host);if(ownedEvents!=null)Object.DestroyImmediate(ownedEvents);}
    [UnityTest]public IEnumerator CheckingKeepsArtworkVisibleAndInputShieldUntilActionRequired()
    {
        yield return null;
        var background=host.transform.Find("Google Play required update/Background");
        Assert.IsTrue(gate.Blocking);
        Assert.AreEqual(0f,background.GetComponent<Image>().color.a);
        Assert.IsTrue(background.GetComponent<Image>().raycastTarget);
        Assert.IsFalse(background.Find("Safe area").gameObject.activeInHierarchy);
        provider.Next.Done=true;yield return null;yield return null;
        Assert.IsTrue(background.Find("Safe area").gameObject.activeInHierarchy);
        Assert.AreEqual(1f,background.GetComponent<Image>().color.a);
        Assert.True(gate.Blocking);
    }
    [UnityTest]public IEnumerator StartupContinuationWaitsForValidPlayResponse()
    {
        var entry=gate.WaitForEntryAsync();yield return null;Assert.False(entry.IsCompleted);Assert.True(gate.Blocking);
        provider.Next.Done=true;provider.Next.Ok=false;yield return null;Assert.False(entry.IsCompleted);
        provider.Next=new Query{Done=true,Value=PlayUpdateAvailability.Current};gate.Model.Press(Time.realtimeSinceStartupAsDouble);
        yield return null;yield return null;Assert.True(entry.IsCompleted);Assert.True(entry.Result);
    }
    [UnityTest]public IEnumerator ActualButtonCancelRetryRetainsScreenAndBlocksNavigation()
    {
        provider.Next.Done=true;yield return null;
        var button=host.GetComponentInChildren<Button>();Assert.NotNull(button);Assert.AreEqual(Navigation.Mode.None,button.navigation.mode);
        Assert.AreEqual(32767,host.GetComponentInChildren<Canvas>().sortingOrder);
        button.onClick.Invoke();yield return null;Assert.AreEqual(1,provider.Starts);
        provider.Flow.Done=true;provider.Next=new Query{Done=true};yield return null;yield return null;
        Assert.True(gate.Blocking);Assert.AreEqual(1,provider.Starts);
        ExecuteEvents.Execute(button.gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.cancelHandler);yield return null;
        Assert.True(gate.Blocking);Assert.True(button.gameObject.activeInHierarchy);
        provider.Flow=new Flow();provider.Next=new Query{Done=true};button.onClick.Invoke();yield return null;Assert.AreEqual(2,provider.Starts);
    }
    [UnityTest]public IEnumerator QueryDuringDuelDefersSurfaceUntilLobbyWithoutAdmittingNextEntry()
    {
        bool activeDuel=true;gate.DeferForActiveMatch=()=>activeDuel;
        provider.Next.Done=true;yield return null;Assert.False(gate.Blocking);Assert.True(gate.Model.Blocking);
        Assert.IsNull(host.GetComponentInChildren<Button>());
        activeDuel=false;yield return null;yield return null;
        Assert.True(gate.Blocking);Assert.NotNull(host.GetComponentInChildren<Button>());Assert.False(gate.WaitForEntryAsync().IsCompleted);
    }
    [UnityTest]public IEnumerator InputShieldIsTopRaycastAndResumeDoesNotDuplicateSurface()
    {
        yield return null;
        var eventData=new PointerEventData(EventSystem.current){position=new Vector2(Screen.width/2f,Screen.height/2f)};
        var hits=new System.Collections.Generic.List<RaycastResult>();EventSystem.current.RaycastAll(eventData,hits);
        Assert.IsTrue(hits.Count>0);Assert.True(hits[0].gameObject.transform.IsChildOf(host.transform));
        host.SendMessage("OnApplicationPause",true);host.SendMessage("OnApplicationPause",false);host.SendMessage("OnApplicationPause",false);
        yield return null;Assert.AreEqual(1,host.GetComponentsInChildren<Canvas>(true).Length);Assert.True(gate.Blocking);Assert.AreEqual(0,provider.Starts);
    }
}
