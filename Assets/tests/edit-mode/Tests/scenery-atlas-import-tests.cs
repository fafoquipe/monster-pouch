using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;

public sealed class SceneryAtlasImportTests
{
    [TestCase("classic")]
    [TestCase("lounge")]
    [TestCase("royal")]
    [TestCase("naturalis")]
    [TestCase("aquarion")]
    [TestCase("geothar")]
    [TestCase("volkanar")]
    [TestCase("casino-night")]
    [TestCase("aireola")]
    public void SelectableMapKeepsItsCurrentBoardLobbyAndMiniature(string id)
    {
        var board=Resources.Load<NationBoardArtwork>("MonsterPouch/Styles/Nations/"+id);
        var lobby=LobbyArtwork.Find(id);
        Assert.IsNotNull(board,id);
        Assert.AreEqual(id,board.NationId);
        Assert.IsNotNull(board.CombatPanorama,id+" combat panorama");
        Assert.IsNotNull(board.EnvironmentPlate,id+" environment plate");
        Assert.IsNotNull(board.RegisteredFrame,id+" registered frame");
        Assert.IsNotNull(board.LobbyBackground,id+" menu background");
        Assert.IsNotNull(board.Miniature,id+" miniature");
        Assert.IsNotNull(lobby,id+" lobby");
        Assert.IsNotNull(lobby.Background,id+" clean lobby background");
        Assert.IsNotNull(lobby.Pedestal,id+" separate pedestal");
    }
    [TestCase("brief-classic-cabinet-v2")]
    [TestCase("brief-lounge-cabinet-v2")]
    [TestCase("brief-royal-cabinet-v2")]
    [TestCase("furniture-props")]
    public void ModularAtlasPreservesPixelFilteringAndAndroidCompression(string sheet)
    {
        AssertPixelAtlas("Assets/art/ambientations/modular/" + sheet + ".spriteatlasv2");
    }

    static void AssertPixelAtlas(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as SpriteAtlasImporter;
        Assert.IsNotNull(importer, path);
        Assert.IsTrue(importer.includeInBuild);
        Assert.AreEqual(FilterMode.Point, importer.textureSettings.filterMode);
        Assert.IsFalse(importer.textureSettings.generateMipMaps);
        Assert.IsFalse(importer.textureSettings.readable);
        Assert.IsFalse(importer.packingSettings.enableRotation);
        Assert.IsFalse(importer.packingSettings.enableTightPacking);
        var android = importer.GetPlatformSettings("Android");
        Assert.IsTrue(android.overridden);
        Assert.AreEqual(TextureImporterFormat.ETC2_RGBA8, android.format);
        Assert.AreEqual(2048, android.maxTextureSize);
    }
}
