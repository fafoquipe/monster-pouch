using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Isolated UI with injected persistence/presentation. Never changes live PlayerPrefs or calls UMP.
public sealed class StartupAgeGatePlayTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    GameObject owner;
    StartupAgeGate gate;
    InteractionCaptureGameView view;
    GameObject[] originalEvents;
    GameObject[] originalSelections;
    readonly List<int> persisted = new List<int>();
    int resumed;
    Task<bool> Decision => ((TaskCompletionSource<bool>)typeof(StartupAgeGate).GetField("decision", Hidden).GetValue(gate)).Task;
    T Named<T>(string name) where T : Component => owner.GetComponentsInChildren<T>(true).Single(c => c.name == name);
    void Open(int group = 0, bool spanish = true, Action<int> save = null)
    {
        owner = new GameObject("Isolated age gate", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        gate = owner.AddComponent<StartupAgeGate>();
        typeof(StartupAgeGate).GetMethod("Initialize", Hidden).Invoke(gate, new object[] {
            group, save ?? new Action<int>(value => persisted.Add(value)), spanish, new Action(() => resumed++) });
    }
    [SetUp] public void Setup()
    {
        persisted.Clear(); resumed = 0;
        originalEvents = UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Select(e => e.gameObject).ToArray();
        originalSelections = originalEvents.Select(e => e.GetComponent<EventSystem>().currentSelectedGameObject).ToArray();
        // Give the isolated gate its own input module; never replace a live scene module.
        foreach (var events in originalEvents) events.SetActive(false);
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if (owner != null) UnityEngine.Object.Destroy(owner);
        foreach (var events in UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None))
            if (!originalEvents.Contains(events.gameObject)) UnityEngine.Object.Destroy(events.gameObject);
        yield return null;
        for (int i = 0; i < originalEvents.Length; i++)
        {
            if (originalEvents[i] == null) continue;
            originalEvents[i].SetActive(true);
            originalEvents[i].GetComponent<EventSystem>().SetSelectedGameObject(originalSelections[i]);
        }
        view?.RestoreSelection();yield return null;
        if(view!=null)yield return view.WaitForRestoration();
        view=null;
    }

    [UnityTest] public IEnumerator CompactThumbAndConfirmationOnPortraitPhone(){yield return CheckVisibleControls(393,852);}
    [UnityTest] public IEnumerator CompactThumbAndConfirmationOnTallPhone(){yield return CheckVisibleControls(1080,2400);}
    [UnityTest] public IEnumerator ShortScreenCanScrollToTheWholeConfirmationButton(){yield return CheckVisibleControls(836,613);}

    IEnumerator CheckVisibleControls(int width,int height)
    {
        view=new InteractionCaptureGameView();yield return view.Open(width,height);
        Open();yield return null;yield return null;Canvas.ForceUpdateCanvases();
        var slider=Named<Slider>("Age slider");
        var thumb=Named<RectTransform>("Thumb");
        Assert.AreEqual(new Vector2(24,32),thumb.rect.size,"Visible thumb stays compact despite Slider anchors.");
        Assert.GreaterOrEqual(slider.handleRect.rect.width,44,"Keep a generous hit rectangle.");
        Assert.GreaterOrEqual(slider.handleRect.rect.height,70);
        Assert.IsFalse(thumb.GetComponent<Image>().raycastTarget);
        Assert.AreEqual(-1,slider.value,"Layout must not preselect an age.");
        string output=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(!string.IsNullOrEmpty(output))
        {
            System.IO.Directory.CreateDirectory(output);
            yield return CaptureAge(System.IO.Path.Combine(output,"age-"+width+"x"+height+"-initial.png"));
        }
        var scroll=Named<ScrollRect>("Safe area");scroll.verticalNormalizedPosition=0;scroll.StopMovement();
        yield return null;Canvas.ForceUpdateCanvases();
        var button=Named<Button>("Confirm age");
        var corners=new Vector3[4];((RectTransform)button.transform).GetWorldCorners(corners);
        var visible=new Vector3[4];scroll.viewport.GetWorldCorners(visible);
        Assert.GreaterOrEqual(corners[0].y,visible[0].y-.5f,"Whole confirm button remains reachable.");
        Assert.LessOrEqual(corners[2].y,visible[2].y+.5f);
        var hits=new List<RaycastResult>();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=(corners[0]+corners[2])*.5f},hits);
        Assert.IsTrue(hits.Any(h=>h.gameObject.GetComponentInParent<Button>()==button),"The reachable button receives touch.");
        Assert.IsEmpty(persisted);Assert.AreEqual(0,resumed);
        if(!string.IsNullOrEmpty(output))yield return CaptureAge(System.IO.Path.Combine(output,"age-"+width+"x"+height+"-confirmation.png"));
    }
    static IEnumerator CaptureAge(string path)
    {
        ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<90;i++){yield return null;if(i>1&&System.IO.File.Exists(path)&&new System.IO.FileInfo(path).Length>64)break;}
        Assert.IsTrue(System.IO.File.Exists(path)&&new System.IO.FileInfo(path).Length>64);
    }

    [UnityTest] public IEnumerator UnsetSliderCannotConfirmAndBothDirectionsUpdateTheLegibleNumber()
    {
        Open(); var slider = Named<Slider>("Age slider"); var confirm = Named<Button>("Confirm age");
        Assert.AreEqual(-1, slider.value); Assert.IsFalse(confirm.interactable);
        confirm.onClick.Invoke(); Assert.IsEmpty(persisted); Assert.IsFalse(Decision.IsCompleted);
        slider.value = 16; Assert.AreEqual("16", Named<Text>("Selected age").text); Assert.IsTrue(confirm.interactable);
        slider.value = 12; Assert.AreEqual("12", Named<Text>("Selected age").text);
        slider.value = 13; Named<Button>("Decrease age").onClick.Invoke(); Assert.AreEqual(12, slider.value);
        Named<Button>("Increase age").onClick.Invoke(); Assert.AreEqual(13, slider.value);
        slider.value = -1; Assert.AreEqual("—", Named<Text>("Selected age").text); Assert.IsFalse(confirm.interactable);
        Assert.IsNull(owner.GetComponentInParent<MenuSwipeGesture>());
        Assert.AreEqual(Navigation.Mode.Horizontal, slider.navigation.mode);
        Assert.IsEmpty(persisted); Assert.AreEqual(0, resumed);
        yield return null;
    }
    [UnityTest] public IEnumerator Under13PersistsOnceAndHasOnlyCloseWithoutThresholdOrRetry()
    {
        Open(); Named<Slider>("Age slider").value = 12;
        var confirm = Named<Button>("Confirm age"); confirm.onClick.Invoke(); confirm.onClick.Invoke();
        yield return null;
        CollectionAssert.AreEqual(new[] { 3 }, persisted); Assert.IsFalse(Decision.IsCompleted); Assert.AreEqual(0, resumed);
        var buttons = owner.GetComponentsInChildren<Button>(); Assert.AreEqual(1, buttons.Length); Assert.AreEqual("Close age gate", buttons[0].name);
        Assert.IsFalse(owner.GetComponentsInChildren<Text>().Any(t => t.text.Contains("13")));
    }
    [UnityTest] public IEnumerator PointerDragMovesBothWaysAndReleasingDoesNotConfirm()
    {
        Open(); yield return null; Canvas.ForceUpdateCanvases();
        var slider = Named<Slider>("Age slider"); var rect = (RectTransform)slider.transform;
        Vector2 At(float fraction) => RectTransformUtility.WorldToScreenPoint(null,
            rect.TransformPoint(new Vector3(Mathf.Lerp(rect.rect.xMin, rect.rect.xMax, fraction), 0, 0)));
        var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, position = At(.3f) };
        slider.OnPointerDown(pointer); float first = slider.value;
        pointer.position = At(.8f); slider.OnDrag(pointer); Assert.Greater(slider.value, first);
        float forward = slider.value; pointer.position = At(.2f); slider.OnDrag(pointer); Assert.Less(slider.value, forward);
        slider.OnPointerUp(pointer); yield return null;
        Assert.IsEmpty(persisted); Assert.AreEqual(0, resumed); Assert.IsFalse(Decision.IsCompleted);
        string output=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(!string.IsNullOrEmpty(output))
        {
            System.IO.Directory.CreateDirectory(output);
            string path=System.IO.Path.Combine(output,"age-selector-compact-thumb.png");
            Canvas.ForceUpdateCanvases();ScreenCapture.CaptureScreenshot(path);
            for(int i=0;i<90;i++){yield return null;if(i>1&&System.IO.File.Exists(path)&&new System.IO.FileInfo(path).Length>64)break;}
            Assert.IsTrue(System.IO.File.Exists(path)&&new System.IO.FileInfo(path).Length>64);TestContext.WriteLine(path);
        }
    }
    [UnityTest] public IEnumerator PersistedUnder13HasNoSelectionOrPersistenceOrResume()
    {
        Open(3, false); yield return null;
        Assert.IsNull(owner.GetComponentInChildren<Slider>()); Assert.IsEmpty(persisted); Assert.AreEqual(0, resumed);
        Assert.AreEqual("You can't continue", Named<Text>("Unavailable title").text);
        Assert.AreEqual(1, owner.GetComponentsInChildren<Button>().Length);
    }
    [UnityTest] public IEnumerator ValidConfirmationWaitsForTheInputFrameAndOnlyCompletesOnce()
    {
        Open(0, false); Named<Slider>("Age slider").value = 13; var result = Decision;
        var confirm = Named<Button>("Confirm age"); Assert.AreEqual("CONFIRM", confirm.GetComponentInChildren<Text>().text);
        confirm.onClick.Invoke(); confirm.onClick.Invoke(); Assert.IsFalse(result.IsCompleted);
        Assert.IsFalse(confirm.interactable); Assert.IsFalse(Named<Slider>("Age slider").interactable);
        for (int frame = 0; frame < 5 && !result.IsCompleted; frame++) yield return null;
        Assert.IsTrue(result.IsCompleted); Assert.IsTrue(result.Result); Assert.AreEqual(1, resumed);
        CollectionAssert.AreEqual(new[] { 1 }, persisted);
    }
    [UnityTest] public IEnumerator StorageFailureKeepsTheScreenAndAllowsAnExplicitRetry()
    {
        int attempts = 0;
        Open(0, true, value => { attempts++; throw new InvalidOperationException("Isolated fixture"); });
        Named<Slider>("Age slider").value = 16; Named<Button>("Confirm age").onClick.Invoke();
        Assert.AreEqual(1, attempts); Assert.IsFalse(Decision.IsCompleted); Assert.AreEqual(0, resumed);
        Assert.IsTrue(Named<Button>("Confirm age").interactable); Assert.IsTrue(Named<Text>("Age status").text.Contains("guardar"));
        Named<Button>("Confirm age").onClick.Invoke(); Assert.AreEqual(2, attempts);
        yield return null;
    }
    [UnityTest] public IEnumerator DestroyingDuringConfirmationCancelsWithoutStartingAnything()
    {
        Open(); Named<Slider>("Age slider").value = 16; var result = Decision;
        Named<Button>("Confirm age").onClick.Invoke(); UnityEngine.Object.Destroy(owner);
        yield return null; yield return null;
        Assert.IsTrue(result.IsCompleted); Assert.IsFalse(result.Result); Assert.AreEqual(0, resumed);
    }
    [UnityTest] public IEnumerator SceneChangeDuringConfirmationCancelsWithoutReopeningTheScreen()
    {
        var previous = SceneManager.GetActiveScene(); var next = SceneManager.CreateScene("Isolated age gate scene " + Guid.NewGuid().ToString("N"));
        Open(); Named<Slider>("Age slider").value = 16; var result = Decision;
        Named<Button>("Confirm age").onClick.Invoke(); SceneManager.SetActiveScene(next);
        Assert.IsTrue(result.IsCompleted); Assert.IsFalse(result.Result); Assert.AreEqual(0, resumed);
        SceneManager.SetActiveScene(previous); yield return SceneManager.UnloadSceneAsync(next);
        Assert.IsTrue(owner == null); Assert.AreEqual(0, resumed);
    }
}
