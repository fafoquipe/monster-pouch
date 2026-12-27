using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Reuse the shelf fixture's real scene, isolated account and teardown.
public sealed class BriefFocusEvidence
{
    readonly BriefShelfTransitionPlayTests fixture = new BriefShelfTransitionPlayTests();
    LocalGameUI ui;
    DeckLibrary Decks => (DeckLibrary)typeof(LocalGameUI).GetField("decks", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ui);
    RectTransform Part(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r => r.name == name);
    RectTransform Optional(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>().SingleOrDefault(r => r.name == name);
    static Vector3 FeetRelativeToPedestal(LobbyFrameGraphic drawing, RectTransform pedestal) =>
        pedestal.InverseTransformPoint(drawing.rectTransform.TransformPoint(drawing.FootAnchor));
    static void AssertCompactPose(RectTransform cabinet)
    {
        Assert.AreEqual(.6f, cabinet.localScale.x, .0001f);
        Assert.Less(Vector2.Distance(new Vector2(108, -4), cabinet.anchoredPosition), .001f);
    }
    [UnitySetUp] public IEnumerator OpenShelf()
    {
        yield return fixture.LoadRealMenu();
        ui = UnityEngine.Object.FindFirstObjectByType<LocalGameUI>();
    }
    [UnityTearDown] public IEnumerator Restore() => fixture.Restore();

    [UnityTest]
    public IEnumerator NativeTouchesTransferFocusAndCloseWithEvidence()
    {
        string output = Path.Combine(Application.dataPath, "../Logs/brief-focus");
        Directory.CreateDirectory(output);
        var view = new InteractionCaptureGameView();
        try
        {
            yield return view.Open();
            Canvas.ForceUpdateCanvases();
            int[] occupied = Enumerable.Range(0, 7)
                .Where(i => !string.IsNullOrEmpty(Decks.Current.Whelps[i])).Take(2).ToArray();
            Assert.AreEqual(2, occupied.Length);
            int first = occupied[0], second = occupied[1];
            int empty = Enumerable.Range(0, 7).First(i => i != first && i != second);
            Decks.Decks[1].Whelps[empty] = null;
            var cabinet = Part("Brief cabinet");
            var crest = Part("Cabinet crest");
            var slotA = Part("deck-slot-" + first);
            var slotB = Part("deck-slot-" + second);
            var a = slotA.GetComponentInChildren<LobbyFrameGraphic>();
            var b = slotB.GetComponentInChildren<LobbyFrameGraphic>();
            var pedestalA = Part("Whelp wooden pedestal " + first);
            var pedestalB = Part("Whelp wooden pedestal " + second);
            var footA = FeetRelativeToPedestal(a, pedestalA);
            var footB = FeetRelativeToPedestal(b, pedestalB);
            var trace = new List<string> { "stage,frame,time,deck,cabinet,firstScale,secondScale,firstFootDrift,secondFootDrift,selected,arrow" };
            var crestTrace = new List<string> { "frame,sampledPixels,changedPixels" };
            Color[] reference = null;
            Color[] CrestPixels(Texture2D texture)
            {
                var center = RectTransformUtility.WorldToScreenPoint(null, crest.TransformPoint(crest.rect.center));
                return texture.GetPixels(Mathf.RoundToInt(center.x) - 48, Mathf.RoundToInt(center.y) - 8, 96, 16);
            }
            var us = CultureInfo.InvariantCulture;
            string F(float n) => n.ToString("0.000000", us);
            void Sample(string stage)
            {
                Canvas.ForceUpdateCanvases();
                Assert.AreSame(cabinet, Part("Brief cabinet"));
                Assert.AreSame(crest, Part("Cabinet crest"));
                Assert.IsTrue(crest.GetComponent<Graphic>().isActiveAndEnabled);
                Assert.IsNull(Optional("Selected position arrow"));
                var currentB = slotB.GetComponentInChildren<LobbyFrameGraphic>();
                var pb = Optional("Whelp wooden pedestal " + second);
                float da = Vector3.Distance(footA, FeetRelativeToPedestal(a, Part("Whelp wooden pedestal " + first)));
                float db = currentB && pb ? Vector3.Distance(footB, FeetRelativeToPedestal(currentB, pb)) : 0;
                Assert.Less(da, .001f); Assert.Less(db, .001f);
                string focused = string.Join("+", cabinet.GetComponentsInChildren<BriefFigureFocus>()
                    .Where(f => f.IsSelected).Select(f => f.GetComponent<LobbyFrameGraphic>().UnitId));
                trace.Add(string.Join(",", stage, Time.frameCount, F(Time.unscaledTime), ui.ActiveDeck + 1,
                    F(cabinet.localScale.x), F(a.rectTransform.localScale.x),
                    currentB ? F(currentB.rectTransform.localScale.x) : "", F(da), pb ? F(db) : "", focused, "0"));
            }
            IEnumerator Observe(string stage, float seconds, bool compact)
            {
                float end = Time.realtimeSinceStartup + seconds;
                do
                {
                    Sample(stage);
                    if (compact) AssertCompactPose(cabinet);
                    yield return null;
                } while (Time.realtimeSinceStartup < end);
                Sample(stage);
            }
            IEnumerator Capture(string name)
            {
                yield return new WaitForEndOfFrame();
                var texture = ScreenCapture.CaptureScreenshotAsTexture();
                Assert.IsNotNull(texture);
                try
                {
                    File.WriteAllBytes(Path.Combine(output, name + ".png"), texture.EncodeToPNG());
                    if (name == "03-segunda")
                    {
                        reference = CrestPixels(texture);
                        Assert.Greater(reference.Max(c => c.grayscale) - reference.Min(c => c.grayscale), .1f);
                    }
                }
                finally { UnityEngine.Object.Destroy(texture); }
            }
            void Touch(RectTransform target, Vector2? screenPoint = null)
            {
                var p = new PointerEventData(EventSystem.current) {
                    position = screenPoint ?? RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(target.rect.center)),
                    button = PointerEventData.InputButton.Left };
                var hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(p, hits);
                Assert.IsNotEmpty(hits, target.name);
                var handler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
                Assert.AreSame(target.gameObject, handler, target.name);
                ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, p, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, p, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(handler, p, ExecuteEvents.pointerClickHandler);
            }
            Sample("rest");
            yield return Capture("01-reposo");
            Touch(slotA);
            yield return Observe("first", .52f, false);
            Assert.AreEqual(1.12f, a.rectTransform.localScale.x, .0001f);
            yield return Capture("02-primera");
            Touch(slotB);
            Assert.AreEqual(1.12f, a.rectTransform.localScale.x, .0001f);
            yield return Observe("transfer", .36f, true);
            Assert.AreEqual(1f, a.rectTransform.localScale.x, .0001f);
            Assert.AreEqual(1.12f, b.rectTransform.localScale.x, .0001f);
            yield return Capture("03-segunda");
            Touch(Part("Brief deck portrait 2"));
            Assert.AreEqual(1, ui.ActiveDeck);
            float end = Time.realtimeSinceStartup + .48f;
            do
            {
                Sample("deck"); AssertCompactPose(cabinet);
                yield return null;
                yield return new WaitForEndOfFrame();
                var texture = ScreenCapture.CaptureScreenshotAsTexture();
                try
                {
                    var pixels = CrestPixels(texture);
                    int changed = pixels.Where((c, i) => ((Vector4)(c - reference[i])).sqrMagnitude > .0002f).Count();
                    crestTrace.Add(string.Join(",", Time.frameCount, pixels.Length, changed));
                    Assert.Less(changed, pixels.Length / 20, "The rendered cabinet crest flickered on a deck change.");
                }
                finally { UnityEngine.Object.Destroy(texture); }
            } while (Time.realtimeSinceStartup < end || crestTrace.Count < 5);
            File.WriteAllLines(Path.Combine(output, "pixeles-estante.csv"), crestTrace);
            Assert.AreSame(b, slotB.GetComponentInChildren<LobbyFrameGraphic>());
            Assert.AreEqual(1.12f, b.rectTransform.localScale.x, .0001f);
            yield return Capture("04-otro-mazo");
            var emptySlot = Part("deck-slot-" + empty);
            Assert.IsNull(emptySlot.GetComponentInChildren<LobbyFrameGraphic>());
            Touch(emptySlot);
            yield return Observe("empty", .38f, true);
            Assert.IsFalse(cabinet.GetComponentsInChildren<BriefFigureFocus>().Any(f => f.IsSelected));
            yield return Capture("05-vacia");
            Touch(slotA);
            yield return Observe("before-close", .32f, true);
            Touch(Part("Character selection"), new Vector2(Screen.width - 4, Screen.height - 4));
            yield return Observe("outside", .52f, false);
            Assert.IsNull(Optional("Character selection"));
            Assert.IsEmpty(cabinet.GetComponentsInChildren<BriefFigureFocus>());
            Assert.AreEqual(Vector3.one, cabinet.localScale);
            Assert.AreEqual(1f, a.rectTransform.localScale.x, .0001f);
            yield return Capture("06-cierre-exterior");
            File.WriteAllLines(Path.Combine(output, "fotogramas.csv"), trace);
        }
        finally { view.RestoreSelection(); }
        yield return view.WaitForRestoration();
    }
}
