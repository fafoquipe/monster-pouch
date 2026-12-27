using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Isolated artwork sheet. The numbered samples are designs, never match scores.
// Real history/HUD captures live in BattleIdentityLayoutCapturePlayTests.
public sealed class RoundMedalArtworkPlayTests
{
    GameObject root;
    InteractionCaptureGameView view;
    readonly List<RoundMedalGraphic> samples = new List<RoundMedalGraphic>();

    [UnityTearDown] public IEnumerator Cleanup()
    {
        if (root != null) Object.Destroy(root);
        samples.Clear(); view?.RestoreSelection(); yield return null;
        if (view != null) yield return view.WaitForRestoration();
    }

    [UnityTest, Timeout(180000)] public IEnumerator SixDesignsAt540x960() => Capture(540, 960);
    [UnityTest, Timeout(180000)] public IEnumerator SixDesignsAt1080x2400() => Capture(1080, 2400);
    [UnityTest, Timeout(180000)] public IEnumerator SixDesignsAt1536x2048Tablet() => Capture(1536, 2048);

    IEnumerator Capture(int width, int height)
    {
        Assert.AreNotEqual(UnityEngine.Rendering.GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType);
        view = new InteractionCaptureGameView(); yield return view.Open(width, height);
        root = new GameObject("Round medal artwork proof", typeof(Canvas), typeof(CanvasScaler));
        var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32760;
        var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(540, 960); scaler.matchWidthOrHeight = .5f;
        var plate = new GameObject("Artwork background", typeof(RectTransform), typeof(Image));
        plate.transform.SetParent(root.transform, false);
        var rect = plate.GetComponent<RectTransform>(); rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        plate.GetComponent<Image>().color = new Color32(25, 36, 47, 255); plate.GetComponent<Image>().raycastTarget = false;
        Font font = Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold"); Assert.IsNotNull(font);

        for (int i = 0; i < 6; i++)
        {
            // Both the exact HUD size and enlarged geometry use the same component.
            var small = Sample(font, i + 1, i == 5, new Vector2(-140 + i * 56, 94), new Vector2(30, 38));
            var large = Sample(font, i + 1, i == 5, new Vector2(-180 + i * 72, -20), new Vector2(60, 76));
            samples.Add(small); samples.Add(large);
        }
        var empty = Sample(font, 0, false, new Vector2(-34, -130), new Vector2(30, 38));
        var beyondFive = Sample(font, 6, false, new Vector2(0, -130), new Vector2(30, 38));
        var finalInThird = Sample(font, 3, true, new Vector2(34, -130), new Vector2(30, 38));
        samples.Add(empty); samples.Add(beyondFive); samples.Add(finalInThird);
        yield return null; yield return null; Canvas.ForceUpdateCanvases();

        foreach (var sample in samples)
        {
            var text = sample.transform.Find("Round number").GetComponent<Text>();
            Assert.IsFalse(sample.raycastTarget); Assert.IsFalse(text.raycastTarget);
            Assert.AreEqual(sample.Won && !sample.WonMatch, text.gameObject.activeSelf);
            Assert.AreEqual(sample.Won && !sample.WonMatch ? sample.RoundNumber.ToString() : "", text.text);
            if (text.gameObject.activeSelf) Assert.Greater(text.cachedTextGenerator.vertexCount, 0, "Numeral must render with the real font.");
        }
        Assert.AreEqual("6", beyondFive.transform.Find("Round number").GetComponent<Text>().text);
        Assert.IsTrue(finalInThird.WonMatch); Assert.IsFalse(finalInThird.transform.Find("Round number").gameObject.activeSelf);
        Assert.AreEqual(5, samples.Take(10).Where((m, i) => i % 2 == 0).Select(MeshPalette).Distinct().Count(),
            "The five numbered designs must have different materials.");
        Assert.IsEmpty(root.GetComponentsInChildren<Text>(true).Where(t => t.text.IndexOf("victory", StringComparison.OrdinalIgnoreCase) >= 0));

        string folder = Environment.GetEnvironmentVariable("MONSTER_POUCH_MEDAL_CAPTURES");
        if (string.IsNullOrWhiteSpace(folder)) folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs", "local-validation", "medallas-rondas-20261126");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, width + "x" + height + "-six-medal-designs.png");
        if (File.Exists(file)) File.Delete(file);
        Assert.AreEqual(width, Screen.width); Assert.AreEqual(height, Screen.height);
        ScreenCapture.CaptureScreenshot(file);
        for (int frame = 0; frame < 120; frame++)
        { yield return null; if (frame >= 3 && File.Exists(file) && new FileInfo(file).Length > 24) break; }
        Assert.IsTrue(File.Exists(file)); byte[] png = File.ReadAllBytes(file);
        int Size(int i) => (png[i] << 24) | (png[i + 1] << 16) | (png[i + 2] << 8) | png[i + 3];
        Assert.AreEqual(width, Size(16)); Assert.AreEqual(height, Size(20));
        Debug.Log("Round medal artwork capture: " + file);
        LogAssert.NoUnexpectedReceived();
    }

    RoundMedalGraphic Sample(Font font, int round, bool wonMatch, Vector2 position, Vector2 size)
    {
        var item = new GameObject("Medal sample " + round, typeof(RectTransform), typeof(CanvasRenderer));
        item.transform.SetParent(root.transform, false);
        var rect = item.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.anchoredPosition = position; rect.sizeDelta = new Vector2(30, 38);
        rect.localScale = new Vector3(size.x / 30, size.y / 38, 1);
        var graphic = item.AddComponent<RoundMedalGraphic>(); graphic.Configure(font); graphic.SetMedal(round, wonMatch);
        return graphic;
    }

    static string MeshPalette(RoundMedalGraphic graphic)
    {
        using (var helper = new VertexHelper())
        {
            typeof(RoundMedalGraphic).GetMethod("OnPopulateMesh", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(graphic, new object[] { helper });
            Assert.Greater(helper.currentVertCount, 0); Assert.Less(helper.currentVertCount, 2000);
            var vertices = new List<UIVertex>(); helper.GetUIVertexStream(vertices);
            Rect bounds = graphic.rectTransform.rect;
            foreach (var vertex in vertices)
            {
                Assert.IsFalse(float.IsNaN(vertex.position.x)); Assert.IsFalse(float.IsNaN(vertex.position.y));
                Assert.That(vertex.position.x, Is.InRange(bounds.xMin - .7f, bounds.xMax + .7f));
                Assert.That(vertex.position.y, Is.InRange(bounds.yMin - .7f, bounds.yMax + .7f));
            }
            return string.Join(";", vertices.Select(v => v.color.ToString()).Distinct().OrderBy(c => c));
        }
    }
}
