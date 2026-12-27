using System.Collections;
using System.Collections.Generic;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class TutorialGlovePlayTests
{
    GameObject canvas, ownedEvents;
    RectTransform portrait, target;
    TutorialGlove glove;
    Image hand;
    Sprite point, press;

    [SetUp]
    public void BuildPortrait()
    {
        canvas = new GameObject("Guide test canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        portrait = Box((RectTransform)canvas.transform, Vector2.zero, new Vector2(540, 960));
        portrait.localScale = Vector3.one * Mathf.Min(Screen.width / 540f, Screen.height / 960f);
        target = Box(portrait, Vector2.zero, new Vector2(72, 72));
        target.gameObject.AddComponent<Image>();
        target.gameObject.AddComponent<Button>();
        glove = TutorialGlove.Create(portrait);
        hand = glove.GetComponentInChildren<Image>();
        point = Resources.Load<Sprite>("MonsterPouch/UI/Lobby/tutorial-point");
        press = Resources.Load<Sprite>("MonsterPouch/UI/Lobby/tutorial-press");
        Assert.IsNotNull(point);
        Assert.IsNotNull(press);
        Assert.AreNotSame(point, press);
        Canvas.ForceUpdateCanvases();
    }

    [TearDown]
    public void CleanUp()
    {
        if (canvas != null) Object.Destroy(canvas);
        if (ownedEvents != null) Object.Destroy(ownedEvents);
    }

    static RectTransform Box(RectTransform parent, Vector2 center, Vector2 size)
    {
        var item = (RectTransform)new GameObject("Guide test target", typeof(RectTransform)).transform;
        item.SetParent(parent, false);
        item.anchoredPosition = center;
        item.sizeDelta = size;
        return item;
    }

    [TestCase(TutorialGloveGesture.Point, 0)]
    [TestCase(TutorialGloveGesture.Tap, 1)]
    [TestCase(TutorialGloveGesture.DoubleTap, 2)]
    public void ExactPressCountSurvivesRepeatedRefresh(TutorialGloveGesture gesture, int expected)
    {
        int contacts = 0, first = 0;
        bool wasDown = false;
        for (int frame = 0; frame < 120; frame++)
        {
            glove.Show(target, gesture);
            glove.Advance(.01f);
            bool down = hand.sprite == press;
            if (down && !wasDown)
            {
                if (++contacts == 1) first = frame;
                else Assert.That(frame - first, Is.InRange(21, 23), "The real Brief accepts 280 ms.");
            }
            if (down)
            {
                Assert.Less(Vector2.Distance(hand.rectTransform.anchoredPosition, target.anchoredPosition), .01f);
                Assert.Less(Vector2.Distance(hand.rectTransform.pivot, new Vector2(.068182f, .853668f)), .0001f);
            }
            else Assert.AreSame(point, hand.sprite);
            wasDown = down;
        }
        Assert.AreEqual(expected, contacts);
        Assert.AreEqual(1, portrait.GetComponentsInChildren<TutorialGlove>().Length);
    }

    [Test]
    public void DragFollowsNestedMovingEndpointsAndReleasesBeforeReturning()
    {
        var tray = Box(portrait, new Vector2(-90, -280), new Vector2(210, 120));
        tray.localScale = Vector3.one * .8f;
        target.SetParent(tray, false);
        target.anchoredPosition = new Vector2(25, 0);
        var tile = Box(portrait, new Vector2(70, 20), Vector2.zero);
        glove.Show(target, TutorialGloveGesture.Drag, tile);
        glove.Advance(.32f);
        Assert.AreSame(press, hand.sprite);
        Assert.Less(Vector2.Distance(hand.rectTransform.anchoredPosition, new Vector2(-70, -280)), .05f);
        glove.Advance(.44f);
        Assert.Less(Vector2.Distance(hand.rectTransform.anchoredPosition, new Vector2(0, -130)), .05f);
        tile.anchoredPosition = new Vector2(96, 45);
        glove.Advance(.39f);
        Assert.AreSame(press, hand.sprite);
        Assert.Less(Vector2.Distance(hand.rectTransform.anchoredPosition, tile.anchoredPosition), .05f);
        glove.Advance(.37f);
        Assert.AreSame(point, hand.sprite);
        Assert.AreEqual(0, glove.GetComponent<CanvasGroup>().alpha);
        glove.Show(target, TutorialGloveGesture.Point);
        Assert.AreEqual(1, glove.GetComponent<CanvasGroup>().alpha);
        Assert.Less(Vector2.Distance(hand.rectTransform.anchoredPosition, new Vector2(-70, -280)), 15);
    }

    [Test]
    public void FirstContactArcLeavesTheInstructionLineFreeAndEndsWithTheStep()
    {
        target.sizeDelta = new Vector2(100, 112);
        target.anchoredPosition = new Vector2(-192, -347);
        var caption = Box(portrait, new Vector2(58, -333), new Vector2(360, 106));
        var tile = Box(portrait, new Vector2(36, -98), Vector2.zero);
        glove.Show(target, TutorialGloveGesture.Drag, tile, caption);
        var corners = new Vector3[4];
        for (int frame = 0; frame < 90; frame++)
        {
            glove.Advance(1f / 60);
            hand.rectTransform.GetWorldCorners(corners);
            var bounds = new Bounds(caption.InverseTransformPoint(corners[0]), Vector3.zero);
            foreach (var corner in corners) bounds.Encapsulate(caption.InverseTransformPoint(corner));
            Assert.IsFalse(caption.rect.Overlaps(new Rect(bounds.min, bounds.size)), "Frame " + frame);
        }
        tile.gameObject.SetActive(false);
        glove.Advance(0);
        Assert.IsFalse(glove.gameObject.activeSelf);
    }

    [Test]
    public void HandFitsSafeCornersAndTurnsAwayFromCaption()
    {
        var corners = new Vector3[4];
        glove.Show(target, TutorialGloveGesture.Tap);
        glove.Advance(.30f);
        foreach (float height in new[] { 960f, 1180f })
        foreach (int x in new[] { -1, 1 })
        foreach (int y in new[] { -1, 1 })
        {
            portrait.sizeDelta = new Vector2(540, height);
            target.anchoredPosition = new Vector2(x * 230, y * (height / 2 - 40));
            glove.Advance(0);
            hand.rectTransform.GetWorldCorners(corners);
            foreach (var corner in corners) Assert.IsTrue(portrait.rect.Contains(portrait.InverseTransformPoint(corner)));
        }
        target.anchoredPosition = Vector2.zero;
        var caption = Box(portrait, new Vector2(0, -60), new Vector2(480, 68));
        glove.Show(target, TutorialGloveGesture.Tap, null, caption);
        glove.Advance(0);
        hand.rectTransform.GetWorldCorners(corners);
        foreach (var corner in corners) Assert.Greater(portrait.InverseTransformPoint(corner).y, -26);
    }

    [UnityTest]
    public IEnumerator RealRaycastReachesButtonAndRemovedTargetRetiresGuide()
    {
        if (EventSystem.current == null) ownedEvents = new GameObject("Guide test events", typeof(EventSystem));
        int clicks = 0;
        target.GetComponent<Button>().onClick.AddListener(() => clicks++);
        glove.Show(target, TutorialGloveGesture.Tap);
        yield return null;
        Canvas.ForceUpdateCanvases();
        Assert.AreEqual(0, clicks);
        foreach (var graphic in glove.GetComponentsInChildren<Graphic>()) Assert.IsFalse(graphic.raycastTarget);
        Assert.IsFalse(glove.GetComponent<CanvasGroup>().blocksRaycasts);
        var pointer = new PointerEventData(EventSystem.current)
        {
            position = RectTransformUtility.WorldToScreenPoint(null, target.position)
        };
        var hits = new List<RaycastResult>();
        canvas.GetComponent<GraphicRaycaster>().Raycast(pointer, hits);
        Assert.AreEqual(1, hits.Count);
        Assert.AreSame(target.gameObject, hits[0].gameObject);
        ExecuteEvents.Execute(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
        Assert.AreEqual(1, clicks);
        target.gameObject.SetActive(false);
        yield return null;
        yield return null;
        Assert.IsTrue(glove == null);
        Assert.IsNull(portrait.Find("Tutorial glove"));
    }
}
