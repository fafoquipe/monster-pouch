#if !ERONYA_BOT_BETA
using System.Linq;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Tests
{
    // Extends the existing isolated lifecycle fixture. Keep this file beside
    // PlazaUiLifecyclePlayTests.cs; its SetUp/TearDown own the inactive host.
    public sealed partial class PlazaUiLifecyclePlayTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void KeyboardOpenAndCloseKeepDraftPlaneAndLatestMessagesVisible(bool spanish)
        {
            var language = typeof(GameText).GetProperty("Spanish").GetSetMethod(true);
            bool previous = GameText.Spanish;
            try
            {
                language.Invoke(null, new object[] { spanish });
                Assert.Greater(Screen.height, 0);
                // A virtual 540x960 portrait, independent of the editor GameView.
                // No native IME, focus, account, network or live player is used.
                var canvas = ui.CanvasRoot;
                canvas.position = new Vector3(Screen.width * .5f, Screen.height * .5f, 0);
                canvas.localScale = Vector3.one * (Screen.height / 960f);
                Set("appliedSafeArea", new Rect(0, 0, Screen.width, Screen.height));
                var history = Enumerable.Range(0, 18)
                    .Select(i => new PlazaMessage("m_keyboard_" + i, "p_other", "Mensaje " + i, 1000 + i))
                    .ToArray();
                Render(Snapshot(true, null, history));
                Call("PlazaKeyboardChanged", 0f);
                var input = Get<InputField>("plazaMessageInput");
                var send = Get<Button>("plazaSendButton");
                var scroll = Get<ScrollRect>("plazaChatScroll");
                var content = scroll.content;
                var first = Named("Plaza message m_keyboard_0");
                input.text = "Mi borrador sin enviar";
                content.anchoredPosition = new Vector2(0, Mathf.Max(0, content.rect.height - scroll.viewport.rect.height));
                float closedHeight = Get<float>("plazaAvailableHeight");
                float closedViewport = scroll.viewport.rect.height;
                var heading = Get<Text>("plazaHeading");
                Assert.AreEqual("La Arboleda", heading.text);
                Assert.IsFalse(Get<Text>("plazaDetail").gameObject.activeSelf);
                Assert.AreEqual(98f, heading.rectTransform.anchoredPosition.x);
                Assert.AreEqual(-30f, heading.rectTransform.anchoredPosition.y);
                var plane = Named("Plaza paper plane");
                Assert.NotNull(plane);
                Assert.AreSame(send.transform, plane.parent);
                var graphic = plane.GetComponent<Graphic>();
                Assert.NotNull(graphic);
                Assert.IsFalse(graphic.raycastTarget);
                Assert.Greater(graphic.color.a, 0);
                Assert.IsFalse(send.GetComponentsInChildren<Text>(true)
                    .Any(t => t.gameObject.activeSelf && !string.IsNullOrWhiteSpace(t.text)), "Send uses the plane without a visible text caption");
                AssertKeyboardComposerAndBottomRow(send, plane, scroll, "m_keyboard_17", 0);

                // Both a normal IME and a taller IME. Remain in the same frame:
                // LateUpdate cannot overwrite the injected covered-pixel value.
                foreach (float fraction in new[] { .42f, .68f })
                {
                    float coveredPixels = Screen.height * fraction;
                    Call("PlazaKeyboardChanged", coveredPixels);
                    Assert.Less(Get<float>("plazaAvailableHeight"), closedHeight);
                    Assert.Less(scroll.viewport.rect.height, closedViewport);
                    AssertKeyboardObjectsAndDraft(input, send, scroll, content, first);
                    AssertKeyboardComposerAndBottomRow(send, plane, scroll, "m_keyboard_17", coveredPixels);
                    // Polling a snapshot while typing must keep the same composer
                    // and move the new canonical message into the visible footer.
                    string appendedId = fraction < .5f ? "m_keyboard_new_normal" : "m_keyboard_new_tall";
                    var appended = history.Concat(new[] { new PlazaMessage(appendedId, "p_other", "Mensaje nuevo", 2000) }).ToArray();
                    Set("plazaSnapshot", Snapshot(true, null, appended));
                    Call("RefreshPlaza");
                    AssertKeyboardObjectsAndDraft(input, send, scroll, content, first);
                    AssertKeyboardComposerAndBottomRow(send, plane, scroll, appendedId, coveredPixels);
                    Set("plazaSnapshot", Snapshot(true, null, history));
                    Call("RefreshPlaza");
                }

                Call("PlazaKeyboardChanged", 0f);
                Assert.AreEqual(closedHeight, Get<float>("plazaAvailableHeight"), .1f);
                Assert.AreEqual(closedViewport, scroll.viewport.rect.height, .1f);
                AssertKeyboardObjectsAndDraft(input, send, scroll, content, first);
                AssertKeyboardComposerAndBottomRow(send, plane, scroll, "m_keyboard_17", 0);
            }
            finally { language.Invoke(null, new object[] { previous }); }
        }

        void AssertKeyboardObjectsAndDraft(InputField input, Button send, ScrollRect scroll, RectTransform content, Transform first)
        {
            Assert.AreSame(input, Get<InputField>("plazaMessageInput"));
            Assert.AreEqual("Mi borrador sin enviar", input.text);
            Assert.AreSame(send, Get<Button>("plazaSendButton"));
            Assert.IsTrue(send.interactable);
            Assert.AreSame(scroll, Get<ScrollRect>("plazaChatScroll"));
            Assert.AreSame(content, scroll.content);
            Assert.AreSame(first, Named("Plaza message m_keyboard_0"));
        }

        void AssertKeyboardComposerAndBottomRow(Button send, Transform plane, ScrollRect scroll, string lastId, float coveredPixels)
        {
            Assert.IsTrue(Get<RectTransform>("plazaComposer").gameObject.activeSelf);
            Assert.IsTrue(send.gameObject.activeSelf);
            Assert.IsTrue(plane.gameObject.activeSelf);
            var sendRect = send.GetComponent<RectTransform>();
            var corners = new Vector3[4]; sendRect.GetWorldCorners(corners);
            foreach (var corner in corners)
                Assert.GreaterOrEqual(RectTransformUtility.WorldToScreenPoint(null, corner).y, coveredPixels - .5f,
                    "The send button must remain above the simulated keyboard");
            var planeBounds = KeyboardBoundsIn(sendRect, plane.GetComponent<RectTransform>());
            Assert.GreaterOrEqual(planeBounds.xMin, sendRect.rect.xMin - .1f);
            Assert.LessOrEqual(planeBounds.xMax, sendRect.rect.xMax + .1f);
            Assert.GreaterOrEqual(planeBounds.yMin, sendRect.rect.yMin - .1f);
            Assert.LessOrEqual(planeBounds.yMax, sendRect.rect.yMax + .1f);
            var viewport = scroll.viewport;
            var latest = KeyboardBoundsIn(viewport, Named("Plaza message " + lastId).GetComponent<RectTransform>());
            Assert.GreaterOrEqual(latest.yMin, viewport.rect.yMin - .5f, "Latest message bottom is visible");
            Assert.LessOrEqual(latest.yMax, viewport.rect.yMax + .5f, "Latest message top is visible");
            Assert.LessOrEqual(latest.yMin - viewport.rect.yMin, 24f, "Latest message stays at the chat footer");
            Assert.AreEqual(Mathf.Max(0, scroll.content.rect.height - viewport.rect.height), scroll.content.anchoredPosition.y, .5f);
        }

        static Rect KeyboardBoundsIn(RectTransform relativeTo, RectTransform target)
        {
            var corners = new Vector3[4]; target.GetWorldCorners(corners);
            var points = corners.Select(p => relativeTo.InverseTransformPoint(p)).ToArray();
            return Rect.MinMaxRect(points.Min(p => p.x), points.Min(p => p.y), points.Max(p => p.x), points.Max(p => p.y));
        }
    }
}
#endif
