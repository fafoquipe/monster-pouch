#if !ERONYA_BOT_BETA
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MonsterPouch.Tests
{
    // Isolated, inactive view: no startup gates, identity, transport, account or network.
    public sealed partial class PlazaUiLifecyclePlayTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject host;
        MatchConfig config;
        LocalGameUI ui;
        RectTransform page;
        readonly PlazaMember self = new PlazaMember("p_self", "Yo", "miko", 120, true, false);
        readonly PlazaMember other = new PlazaMember("p_other", "Luz", "flo", 180, false, false);

        [SetUp] public void Create()
        {
            host = new GameObject("Plaza isolated view"); host.SetActive(false);
            ui = host.AddComponent<LocalGameUI>();
            var canvas = new GameObject("Plaza test canvas", typeof(RectTransform), typeof(Canvas));
            canvas.transform.SetParent(host.transform, false);
            var root = canvas.GetComponent<RectTransform>(); root.sizeDelta = new Vector2(540, 960);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            page = new GameObject("Page", typeof(RectTransform)).GetComponent<RectTransform>(); page.SetParent(root, false);
            page.sizeDelta = new Vector2(540, 960);
            typeof(LocalGameUI).GetProperty("CanvasRoot").GetSetMethod(true).Invoke(ui, new object[] { root });
            Set("page", page);
            Set("appliedSafeArea", new Rect(0, 0, Screen.width, Screen.height));
            var body = Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold");
            var heading = Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular");
            Assert.NotNull(body); Assert.NotNull(heading);
            Set("font", body); Set("headingFont", heading);
            var match = host.AddComponent<MatchController>();
            config = ScriptableObject.CreateInstance<MatchConfig>();
            typeof(MatchController).GetProperty("Config").GetSetMethod(true).Invoke(match, new object[] { config });
            typeof(LocalGameUI).GetProperty("Match").GetSetMethod(true).Invoke(ui, new object[] { match });
        }

        [UnityTearDown] public IEnumerator Cleanup()
        {
            if (host != null) Object.Destroy(host);
            if (config != null) Object.Destroy(config);
            yield return null;
        }

        void Set(string field, object value) => typeof(LocalGameUI).GetField(field, Private).SetValue(ui, value);
        T Get<T>(string field) => (T)typeof(LocalGameUI).GetField(field, Private).GetValue(ui);
        void Call(string method, params object[] arguments) => typeof(LocalGameUI).GetMethod(method, Private).Invoke(ui, arguments);
        PlazaSnapshot Snapshot(bool accepted = true, PlazaMember[] members = null, params PlazaMessage[] messages) =>
            new PlazaSnapshot("p_self", 25, 12, "ABCD234567", "La Arboleda", 2, accepted, members ?? new[] { self, other }, messages, Array.Empty<PlazaMember>());
        void Render(PlazaSnapshot snapshot) { Set("plazaSnapshot", snapshot); Call("RenderPlaza"); }
        Transform Named(string name) => page.GetComponentsInChildren<Transform>(true).SingleOrDefault(t => t.name == name);

        [Test] public void SystemEventsInterleaveWithoutReusingPlayerMessagesOrControls()
        {
            var notices=new[]{
                new PlazaEvent("e_00000000000000000000000000000001","join","Luz","",0,100),
                new PlazaEvent("e_00000000000000000000000000000002","below","Luz","",1500,300),
                new PlazaEvent("e_00000000000000000000000000000003","leave","Norte","",0,400),
                new PlazaEvent("e_00000000000000000000000000000004","kick","Sol","Luz",0,500)};
            var snapshot=new PlazaSnapshot("p_self",25,12,"ABCD234567","La Arboleda",2,true,new[]{self,other},
                new[]{new PlazaMessage("m_first","p_other","Hola",200)},Array.Empty<PlazaMember>(),events:notices);
            Render(snapshot);
            var root=Named("Plaza event "+notices[0].Id);
            var input=Get<InputField>("plazaMessageInput");input.text="Borrador";
            var regular=Named("Plaza message m_first").GetComponent<RectTransform>();
            Assert.Greater(root.GetComponent<RectTransform>().anchoredPosition.y,regular.anchoredPosition.y);
            Assert.Greater(regular.anchoredPosition.y,Named("Plaza event "+notices[1].Id).GetComponent<RectTransform>().anchoredPosition.y);
            foreach(var n in notices)
            {
                var row=Named("Plaza event "+n.Id);
                Assert.IsNull(row.GetComponentInChildren<Button>(true));
                var label=row.GetComponentInChildren<Text>(true);
                Assert.IsFalse(label.supportRichText);
                StringAssert.Contains(n.Name,label.text);
                if(n.Kind=="kick")StringAssert.Contains(n.By,label.text);
                if(n.Kind=="below")StringAssert.Contains("500",label.text);
            }
            Call("RefreshPlaza");Call("RefreshPlaza");
            Assert.AreSame(root,Named("Plaza event "+notices[0].Id));
            Assert.AreEqual(4,page.GetComponentsInChildren<Text>(true).Count(t=>t.name=="Plaza event caption"));
            Assert.AreEqual("Borrador",input.text);
        }

        [Test] public void RefreshPreservesInputDraftAndExistingRowsWhenServerAppends()
        {
            var first = new PlazaMessage("m_first", "p_other", "Hola", 1798045080897);
            Render(Snapshot(true, null, first));
            var input = Get<InputField>("plazaMessageInput");
            input.text = "Mi borrador sin enviar";
            var originalRow = Named("Plaza message m_first");
            var scroll = Get<ScrollRect>("plazaChatScroll");
            Set("plazaSnapshot", Snapshot(true, null, first, new PlazaMessage("m_next", "p_other", "¿Todo listo?", 1798045090897)));
            Set("plazaBusy", true); Call("RefreshPlaza");
            Assert.AreSame(input, Get<InputField>("plazaMessageInput"));
            Assert.AreEqual("Mi borrador sin enviar", input.text);
            Assert.AreSame(originalRow, Named("Plaza message m_first"));
            Assert.AreSame(scroll, Get<ScrollRect>("plazaChatScroll"));
            Assert.IsFalse(Get<Button>("plazaSendButton").interactable);
            Set("plazaBusy", false); Call("RefreshPlaza");
            Assert.IsTrue(Get<Button>("plazaSendButton").interactable);
            Assert.IsInstanceOf<MenuCollectionScroll>(scroll);
            Assert.IsFalse(scroll.horizontal); Assert.IsTrue(scroll.vertical);
        }

        [Test] public void RulesAreExplicitAndDoNotReplaceTheComposerOnAcceptance()
        {
            Render(Snapshot(false));
            var composer = Get<RectTransform>("plazaComposer");
            var input = Get<InputField>("plazaMessageInput");
            Assert.IsFalse(composer.gameObject.activeSelf);
            Assert.IsTrue(Get<RectTransform>("plazaRulesPanel").gameObject.activeSelf);
            Assert.NotNull(Named("Plaza accept rules"));
            Set("plazaSnapshot", Snapshot()); Call("RefreshPlaza");
            Assert.AreSame(input, Get<InputField>("plazaMessageInput"));
            Assert.AreSame(composer, Get<RectTransform>("plazaComposer"));
            Assert.IsTrue(composer.gameObject.activeSelf);
            Assert.IsFalse(Get<RectTransform>("plazaRulesPanel").gameObject.activeSelf);
        }

        [Test] public void ConfirmedSendNeverErasesANewerDraftAndFailureKeepsText()
        {
            Render(Snapshot());
            var input = Get<InputField>("plazaMessageInput"); input.text = "Mensaje enviado";
            Set("plazaPendingDraft", "Mensaje enviado"); Set("plazaBeforeSend", new HashSet<string>(StringComparer.Ordinal));
            Set("plazaNotice", "No se pudo enviar"); Call("RefreshPlaza");
            Assert.AreEqual("Mensaje enviado", input.text);
            input.text = "Ahora estoy escribiendo otra cosa";
            Set("plazaSnapshot", Snapshot(true, null, new PlazaMessage("m_ack", "p_self", "Mensaje enviado", 1798045080897)));
            Call("RefreshPlaza");
            Assert.AreEqual("Ahora estoy escribiendo otra cosa", input.text);
            Assert.IsNull(Get<string>("plazaPendingDraft"));
        }

        [Test] public void OwnerModerationAndMemberReportReflectActualRole()
        {
            var own = new PlazaMessage("m_own", "p_self", "Hola", 1798045080897);
            Render(Snapshot(true, new[] { new PlazaMember("p_self", "Yo", "miko", 120, false, false), other }, own));
            Call("OpenPlazaMessageMenu", own);
            Assert.IsNull(Get<RectTransform>("plazaSheet"));
            Set("plazaSnapshot", Snapshot(true, null, own)); Call("RefreshPlaza");
            Call("OpenPlazaMessageMenu", own);
            Assert.NotNull(Named("Plaza remove message"));
            Assert.IsNull(Named("Plaza report message"));
        }

        [Test] public void LeavingForSlideReleasesViewWithoutHidingOutgoingArtwork()
        {
            Render(Snapshot());
            var root = Get<RectTransform>("plazaRoot"); var input = Get<InputField>("plazaMessageInput");
            Call("ReleaseOutgoingPlaza");
            Assert.IsTrue(root.gameObject.activeSelf);
            Assert.IsTrue(input.gameObject.activeSelf);
            Assert.IsNull(Get<RectTransform>("plazaRoot"));
            Assert.IsNull(Get<InputField>("plazaMessageInput"));
            Assert.IsNull(root.GetComponentInChildren<MenuCollectionScroll>(true).Owner);
        }

        [Test] public void AtlasKeepsNineDistinctWindowsInsideUntouchedTexture()
        {
            var windows = Enumerable.Range(0, 9).Select(PlazaFlagGraphic.AtlasUv).ToArray();
            Assert.AreEqual(9, windows.Distinct().Count());
            foreach (var r in windows)
            { Assert.GreaterOrEqual(r.xMin, 0); Assert.GreaterOrEqual(r.yMin, 0); Assert.LessOrEqual(r.xMax, 1); Assert.LessOrEqual(r.yMax, 1); }
            Assert.Greater(windows[1].x, windows[0].x);
            Assert.Less(windows[3].y, windows[0].y);
            Assert.AreEqual(windows[0], PlazaFlagGraphic.AtlasUv(-1));
            Assert.AreEqual(windows[8], PlazaFlagGraphic.AtlasUv(99));
        }
    }
}
#endif
