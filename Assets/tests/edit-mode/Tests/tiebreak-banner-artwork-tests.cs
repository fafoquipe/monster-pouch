using MonsterPouch.Local;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public sealed class TiebreakBannerArtworkTests
{
    [TestCase("DESEMPATE")]
    [TestCase("TIEBREAKER")]
    public void GeneratedPlateKeepsLocalizedCaptionInsideItsInset(string localized)
    {
        var root = new GameObject("Timeout banner", typeof(RectTransform));
        try
        {
            ((RectTransform)root.transform).sizeDelta = new Vector2(416, 140);
            var label = new GameObject("Caption", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(root.transform, false);
            var caption = label.GetComponent<Text>();
            caption.text = localized;
            caption.font = Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular");
            root.AddComponent<TiebreakBannerArtwork>().Configure(caption);
            var image = root.GetComponent<Image>();
            Assert.IsNotNull(image.sprite);
            Assert.AreEqual("TiebreakBoard", image.sprite.name);
            Assert.IsTrue(image.preserveAspect);
            Assert.IsFalse(image.raycastTarget);
            Assert.IsFalse(caption.raycastTarget);
            Assert.AreEqual(localized, caption.text);
            Assert.IsTrue(caption.resizeTextForBestFit);
            Assert.That(caption.rectTransform.rect.width, Is.EqualTo(282.88f).Within(.01f));
            Assert.That(caption.rectTransform.rect.height, Is.EqualTo(58.8f).Within(.01f));
            Assert.IsNotNull(caption.font);
            Assert.IsTrue(caption.cachedTextGenerator.Populate(caption.text,
                caption.GetGenerationSettings(caption.rectTransform.rect.size)));
            Assert.Greater(caption.cachedTextGenerator.vertexCount, 0);
            Assert.AreEqual(1, caption.cachedTextGenerator.lineCount, "Both labels fit on one line.");
            Assert.IsNotNull(caption.GetComponent<Outline>());
            Assert.AreEqual(1, root.GetComponentsInChildren<Image>().Length);
        }
        finally { Object.DestroyImmediate(root); }
    }
    [Test]
    public void TransparentSpriteHasBoundedAndroidImport()
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath("Assets/resources/MonsterPouch/UI/Lobby/TiebreakBoard.png");
        Assert.IsNotNull(importer);
        Assert.AreEqual(TextureImporterType.Sprite, importer.textureType);
        Assert.IsTrue(importer.alphaIsTransparency);
        Assert.IsFalse(importer.mipmapEnabled);
        Assert.IsFalse(importer.isReadable);
        var android = importer.GetPlatformTextureSettings("Android");
        Assert.IsTrue(android.overridden);
        Assert.AreEqual(512, android.maxTextureSize);
        Assert.AreEqual(TextureImporterFormat.ASTC_4x4, android.format);
    }
}
