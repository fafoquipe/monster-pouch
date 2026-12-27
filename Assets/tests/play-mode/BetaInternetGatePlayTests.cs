#if ERONYA_BOT_BETA && UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class BetaInternetGatePlayTests
{
    BetaInternetGate gate;
    GameObject ownedEvents;
    bool lobby, connected;
    int checks;

    [SetUp]
    public void SetUp()
    {
        if (EventSystem.current == null) ownedEvents = new GameObject("Beta network test events", typeof(EventSystem));
        gate = new GameObject("Beta network test").AddComponent<BetaInternetGate>();
        lobby = true;
        connected = false;
        checks = 0;
    }

    [UnityTearDown]
    public IEnumerator CleanUp()
    {
        if (gate != null) Object.Destroy(gate.gameObject);
        if (ownedEvents != null) Object.Destroy(ownedEvents);
        yield return null;
    }

    void UseFakeNetwork()
    {
        gate.EditorProbe = () => { ++checks; return connected; };
    }

    [UnityTest]
    public IEnumerator EditorDefaultsToBypass()
    {
        Assert.IsTrue(gate.WaitForStartupAsync(() => lobby).IsCompletedSuccessfully);
        Assert.IsTrue(BetaInternetGate.VerifyEntry());
        yield return null;
        Assert.IsFalse(gate.Blocking);
        Assert.IsNull(gate.GetComponentInChildren<Canvas>(true));
    }

    [UnityTest]
    public IEnumerator OfflineStartupOwnsInputAboveAgeAndLoadingUntilRetry()
    {
        UseFakeNetwork();
        var startup = gate.WaitForStartupAsync(() => lobby);
        yield return null;
        Assert.IsTrue(gate.Blocking);
        Assert.IsFalse(startup.IsCompleted);
        var canvas = gate.GetComponentInChildren<Canvas>();
        Assert.Greater(canvas.sortingOrder, 32001);
        Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode);
        var button = canvas.GetComponentInChildren<Button>();
        Assert.AreEqual(GameText.Spanish ? "REINTENTAR" : "RETRY", button.GetComponentInChildren<Text>().text);
        Assert.AreSame(button.gameObject, EventSystem.current.currentSelectedGameObject);
        Canvas.ForceUpdateCanvases();
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = new Vector2(1, 1) }, hits);
        Assert.IsNotEmpty(hits);
        Assert.AreSame(canvas, hits[0].gameObject.GetComponentInParent<Canvas>());
        hits.Clear();
        var center = RectTransformUtility.WorldToScreenPoint(null, button.transform.position);
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = center }, hits);
        Assert.IsNotEmpty(hits);
        Assert.AreSame(button, hits[0].gameObject.GetComponentInParent<Button>());
        button.onClick.Invoke();
        Assert.IsFalse(startup.IsCompleted);
        connected = true;
        button.onClick.Invoke();
        Assert.IsTrue(startup.IsCompletedSuccessfully);
        Assert.IsFalse(gate.Blocking);
        Assert.IsFalse(canvas.gameObject.activeSelf);
        Assert.AreNotSame(button.gameObject, EventSystem.current.currentSelectedGameObject);
    }

    [UnityTest]
    public IEnumerator EntryRechecksImmediatelyAndAutomaticRetryReleasesTheLobby()
    {
        UseFakeNetwork();
        connected = true;
        Assert.IsTrue(gate.WaitForStartupAsync(() => lobby).IsCompletedSuccessfully);
        connected = false;
        Assert.IsFalse(BetaInternetGate.VerifyEntry());
        Assert.IsTrue(gate.Blocking);
        connected = true;
        double end = Time.realtimeSinceStartupAsDouble + 4;
        while (gate.Blocking && Time.realtimeSinceStartupAsDouble < end) yield return null;
        Assert.IsFalse(gate.Blocking);
        Assert.IsTrue(BetaInternetGate.VerifyEntry());
    }

    [UnityTest]
    public IEnumerator ResumeValidatesAgainBeforeAllowingEntry()
    {
        UseFakeNetwork();
        connected = true;
        Assert.IsTrue(gate.WaitForStartupAsync(() => lobby).IsCompletedSuccessfully);
        gate.SendMessage("OnApplicationPause", true);
        Assert.IsFalse(BetaInternetGate.VerifyEntry());
        connected = false;
        gate.SendMessage("OnApplicationPause", false);
        Assert.IsTrue(gate.Blocking);
        connected = true;
        gate.SendMessage("OnApplicationFocus", true);
        Assert.IsFalse(gate.Blocking);
        yield return null;
    }

    [UnityTest]
    public IEnumerator ResumeInMatchDefersUntilTheFirstLobbyFrame()
    {
        UseFakeNetwork();
        connected = true;
        Assert.IsTrue(gate.WaitForStartupAsync(() => lobby).IsCompletedSuccessfully);
        int before = checks;
        lobby = connected = false;
        gate.SendMessage("OnApplicationPause", true);
        gate.SendMessage("OnApplicationPause", false);
        yield return null;
        Assert.AreEqual(before, checks);
        Assert.IsFalse(gate.Blocking);
        Assert.IsNull(gate.GetComponentInChildren<Canvas>());
        lobby = true;
        yield return null;
        Assert.IsTrue(gate.Blocking);
        Assert.IsNotNull(gate.GetComponentInChildren<Canvas>());
    }
}
#endif
