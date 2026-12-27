#if !ERONYA_BOT_BETA
using System.Linq;
using MonsterPouch.Local;
using NUnit.Framework;

public sealed class CosmeticQualityPresentationTests
{
    [TestCase("bugrum-santa-claus",CosmeticQuality.Special)]
    [TestCase("floru-christmas-tree",CosmeticQuality.Special)]
    [TestCase("brol-decorated",CosmeticQuality.Special)]
    [TestCase("wudo-nutcracker",CosmeticQuality.Collector)]
    [TestCase("pombu-dragon",CosmeticQuality.Collector)]
    public void ExistingSkinsHaveTheRequestedDisplayQuality(string id,CosmeticQuality expected)
    {
        Assert.NotNull(CharacterSkinCatalog.Find(id));
        Assert.AreEqual(expected,CosmeticQualityPresentation.ForSkin(id));
    }

    [TestCase(null)][TestCase("")][TestCase("base")][TestCase("unknown")]
    public void BaseAndUnknownAppearanceHaveNoQuality(string id)
        =>Assert.IsNull(CosmeticQualityPresentation.ForSkin(id));

    [Test] public void CommonAndRareAreDeclaredWithoutAddingInventory()
    {
        Assert.AreEqual(5,CharacterSkinCatalog.All.Count);
        Assert.IsFalse(CharacterSkinCatalog.All.Any(s=>CosmeticQualityPresentation.ForSkin(s.Id)==CosmeticQuality.Common));
        Assert.IsFalse(CharacterSkinCatalog.All.Any(s=>CosmeticQualityPresentation.ForSkin(s.Id)==CosmeticQuality.Rare));
        Assert.AreEqual("Común",CosmeticQualityPresentation.Name(CosmeticQuality.Common,true));
        Assert.AreEqual("Common",CosmeticQualityPresentation.Name(CosmeticQuality.Common,false));
        Assert.AreEqual("Rara",CosmeticQualityPresentation.Name(CosmeticQuality.Rare,true));
        Assert.AreEqual("Rare",CosmeticQualityPresentation.Name(CosmeticQuality.Rare,false));
        Assert.AreEqual("Especial",CosmeticQualityPresentation.Name(CosmeticQuality.Special,true));
        Assert.AreEqual("Special",CosmeticQualityPresentation.Name(CosmeticQuality.Special,false));
        Assert.AreEqual("Coleccionista",CosmeticQualityPresentation.Name(CosmeticQuality.Collector,true));
        Assert.AreEqual("Collector",CosmeticQualityPresentation.Name(CosmeticQuality.Collector,false));
    }
}
#endif
