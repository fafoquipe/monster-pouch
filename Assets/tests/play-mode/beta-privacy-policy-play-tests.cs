#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class BetaPrivacyPolicyPlayTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

#if ERONYA_BOT_BETA
    LocalGameUI ui;
    EronyaMapTestAccount account;
    bool originalSpanish;

    [UnitySetUp] public IEnumerator SetUp()
    {
        originalSpanish = GameText.Spanish;
        account = new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>();
        Assert.IsNotNull(ui);
        float deadline = Time.realtimeSinceStartup + 20;
        while ((LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive) && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive);
        ui.CloseModal(); ui.OpenHome(); yield return null;
    }

    [TearDown] public void TearDown()
    {
        if (ui != null) ui.CloseModal();
        GameText.SetLanguage(originalSpanish);
        account?.Dispose();
    }

    void Call(string method, params object[] args) => typeof(LocalGameUI).GetMethod(method,Private).Invoke(ui,args);
    RectTransform Find(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>()
        .Single(t => t.name == name);

    [UnityTest] public IEnumerator SettingsRetainsAdsPrivacyAndPolicyReturnsToSettingsInBothLanguages()
    {
        foreach (bool spanish in new[] { false, true })
        {
            GameText.SetLanguage(spanish);
            Call("ShowLobbySettings"); yield return null;
            var scroll = Find("Settings scroll").GetComponent<ScrollRect>();
            Assert.IsFalse(scroll.horizontal); Assert.IsTrue(scroll.vertical);
            Assert.IsNotNull(scroll.viewport.GetComponent<RectMask2D>());
            scroll.verticalNormalizedPosition = 0; Canvas.ForceUpdateCanvases(); yield return null;
            var policy = Find("Privacy policy"); var ads = Find("Ads privacy");
            foreach (var button in new[] { policy, ads })
            {
                Assert.GreaterOrEqual(button.rect.height,64);
                AssertInside(scroll.viewport,button);
                AssertReadable(button.GetComponentInChildren<Text>(),20);
            }
            Assert.IsFalse(Bounds(policy).Overlaps(Bounds(ads)));
            Assert.IsNotNull(ads.GetComponent<Button>());
            policy.GetComponent<Button>().onClick.Invoke(); yield return null;
            Assert.IsNotNull(Find("Beta privacy policy"));
            Assert.AreEqual(ReadResource(spanish),Find("Privacy policy text").GetComponent<Text>().text);
            Find("Privacy policy back").GetComponent<Button>().onClick.Invoke(); yield return null;
            Assert.IsNotNull(Find("Settings")); Assert.IsNotNull(Find("Ads privacy"));

            // The separate UMP/region action remains wired to the original route.
            if (!AdMobRewardedProvider.PrivacyOptionsRequired)
            {
                Find("Ads privacy").GetComponent<Button>().onClick.Invoke(); yield return null;
                Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(t =>
                    t.text == (spanish ? "Las opciones de consentimiento aparecerán cuando estén disponibles para tu región." :
                        "Consent options will appear when available for your region.")),
                    "Preserve the original notice when no regional UMP form is required.");
            }
            ui.CloseModal();
        }
    }

    [UnityTest] public IEnumerator LongPlainPolicyScrollsByDragToTheLastParagraphWithoutClippingControls()
    {
        const string last = "ÚLTIMO PÁRRAFO / LAST PARAGRAPH";
        string copy = string.Join("\n\n",Enumerable.Repeat("TÍTULO / HEADING\nTexto UTF-8 con acentos. <b>Plain text stays literal</b>.",40)) + "\n\n" + last;
        Call("ShowBetaPrivacyPolicyText",true,copy); yield return null;
        var scroll = Find("Privacy policy scroll").GetComponent<ScrollRect>();
        var text = Find("Privacy policy text").GetComponent<Text>();
        Assert.AreEqual(copy,text.text); Assert.IsFalse(text.supportRichText);
        Assert.IsFalse(text.resizeTextForBestFit); Assert.GreaterOrEqual(text.fontSize,22);
        Assert.Greater(text.rectTransform.rect.height,scroll.viewport.rect.height);
        AssertReadable(text,22);
        Assert.AreEqual(ScrollRect.MovementType.Clamped,scroll.movementType);
        Assert.IsFalse(scroll.horizontal); Assert.IsTrue(scroll.vertical);
        Assert.IsNotNull(scroll.viewport.GetComponent<RectMask2D>());

        var pointer = new PointerEventData(EventSystem.current) {
            button = PointerEventData.InputButton.Left,
            position = RectTransformUtility.WorldToScreenPoint(null,scroll.viewport.TransformPoint(scroll.viewport.rect.center))
        };
        scroll.OnInitializePotentialDrag(pointer); scroll.OnBeginDrag(pointer);
        pointer.position += Vector2.up * 180;
        scroll.OnDrag(pointer); scroll.OnEndDrag(pointer); yield return null;
        Assert.Greater(scroll.content.anchoredPosition.y,1,"A vertical touch drag moves the policy content.");
        scroll.StopMovement(); scroll.verticalNormalizedPosition = 0;
        Canvas.ForceUpdateCanvases(); yield return null;
        Assert.AreEqual(Bounds(scroll.viewport).yMin,Bounds(scroll.content).yMin,1,
            "At the bottom the last paragraph is reachable, with its measured text height preserved.");
        var box = (RectTransform)scroll.transform.parent.parent;
        foreach (string name in new[] { "Privacy Spanish", "Privacy English", "Privacy policy back", "Close privacy policy" })
        {
            var control = Find(name); AssertInside(box,control);
            Assert.GreaterOrEqual(control.rect.height,56);
            foreach (var caption in control.GetComponentsInChildren<Text>()) AssertReadable(caption,20);
        }
        AssertReadable(Find("Privacy policy heading").GetComponent<Text>(),20);
        Find("Close privacy policy").GetComponent<Button>().onClick.Invoke(); yield return null;
        Assert.IsNotNull(Find("Settings"));
    }

    [UnityTest] public IEnumerator PolicyLanguageButtonsLoadBothAssetsWithoutChangingGameLanguage()
    {
        bool language = GameText.Spanish;
        Call("ShowBetaPrivacyPolicy"); yield return null;
        foreach (bool spanish in new[] { true, false })
        {
            Find(spanish ? "Privacy Spanish" : "Privacy English").GetComponent<Button>().onClick.Invoke(); yield return null;
            Assert.AreEqual(ReadResource(spanish),Find("Privacy policy text").GetComponent<Text>().text);
            Assert.AreEqual(language,GameText.Spanish);
            Assert.AreEqual(1,Find("Privacy policy scroll").GetComponent<ScrollRect>().verticalNormalizedPosition,.01f);
        }
    }

    // Release gate: these assets are supplied by jefatura, deliberately absent from this staging.
    static string ReadResource(bool spanish)
    {
        string path = "MonsterPouch/Privacy/" + (spanish ? "BetaPolicyEs" : "BetaPolicyEn");
        var resource = Resources.Load<TextAsset>(path);
        Assert.IsNotNull(resource,path+" is required before release.");
        Assert.IsFalse(string.IsNullOrWhiteSpace(resource.text),path);
        return resource.text.TrimStart('\uFEFF');
    }

    static void AssertReadable(Text text,int minimum)
    {
        text.cachedTextGenerator.Populate(text.text,text.GetGenerationSettings(text.rectTransform.rect.size));
        Assert.GreaterOrEqual(text.cachedTextGenerator.characterCountVisible,text.text.Length,text.name);
        if (text.resizeTextForBestFit)
            Assert.GreaterOrEqual(text.cachedTextGenerator.fontSizeUsedForBestFit,
                Mathf.FloorToInt(minimum*text.pixelsPerUnit),text.name);
        else Assert.GreaterOrEqual(text.fontSize,minimum,text.name);
    }

    static Rect Bounds(RectTransform rect)
    {
        var corners = new Vector3[4]; rect.GetWorldCorners(corners);
        return Rect.MinMaxRect(corners.Min(p=>p.x),corners.Min(p=>p.y),corners.Max(p=>p.x),corners.Max(p=>p.y));
    }
    static void AssertInside(RectTransform parent,RectTransform child)
    {
        var outer=Bounds(parent); var inner=Bounds(child);
        Assert.GreaterOrEqual(inner.xMin,outer.xMin-1,child.name);
        Assert.LessOrEqual(inner.xMax,outer.xMax+1,child.name);
        Assert.GreaterOrEqual(inner.yMin,outer.yMin-1,child.name);
        Assert.LessOrEqual(inner.yMax,outer.yMax+1,child.name);
    }
#else
    [Test] public void NormalVariantExcludesBetaPolicyWindowAndKeepsAdPrivacyRoute()
    {
        Assert.IsNull(typeof(LocalGameUI).GetMethod("ShowBetaPrivacyPolicy",Private));
        Assert.IsNull(typeof(LocalGameUI).GetMethod("CreateBetaSettingsBody",Private));
        Assert.IsNotNull(typeof(LocalGameUI).GetMethod("ShowAdPrivacyOptions",Private));
    }
#endif
}
#endif
