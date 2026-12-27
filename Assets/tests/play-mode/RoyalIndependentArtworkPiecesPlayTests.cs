using System.Collections;
using System.Linq;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class RoyalIndependentArtworkPiecesPlayTests
{
    [TestCase(.5625f, 12.2f, 0f, 0f)]
    [TestCase(1.7778f, 9.3f, 1.2f, -.8f)]
    [TestCase(.75f, 15f, -.6f, .4f)]
    public void BothCameraMatricesKeepTheSameBoardPlane(float aspect, float zoom, float offsetX, float offsetY)
    {
        var mainObject = new GameObject("Test board camera", typeof(Camera));
        var fullObject = new GameObject("Test full-screen scenery", typeof(Camera));
        try
        {
            var main = mainObject.GetComponent<Camera>();
            var full = fullObject.GetComponent<Camera>();
            main.orthographic = full.orthographic = true;
            main.orthographicSize = full.orthographicSize = zoom;
            main.aspect = .5625f; full.aspect = aspect;
            main.transform.position = new Vector3(.2f, .55f, -10);
            full.transform.position = main.transform.position + new Vector3(offsetX, offsetY, 0);
            var board = new Rect(-3, -5, 6, 10);
            BoardVisualProjection.SetMap(main, "royal", board, true);
            BoardVisualProjection.Connect(main, full);
            var projection = main.GetComponent<BoardVisualProjection>();
            Assert.IsTrue(projection.IsProjected);
            // Convert both cameras back to their unprojected world plane. These
            // must agree even outside the board and for asymmetric safe areas.
            var basis = Matrix4x4.Ortho(-zoom * main.aspect, zoom * main.aspect, -zoom, zoom, main.nearClipPlane, main.farClipPlane);
            var fullBasis = Matrix4x4.Ortho(-zoom * aspect, zoom * aspect, -zoom, zoom, full.nearClipPlane, full.farClipPlane);
            var mainToWorld = (basis * main.worldToCameraMatrix).inverse;
            var fullToWorld = (fullBasis * full.worldToCameraMatrix).inverse;
            foreach (float x in new[] {-8f, -3f, 0f, 3f, 8f})
                foreach (float y in new[] {-9f, -5f, 0f, 5f, 9f})
                {
                    var point = new Vector4(x, y, 0, 1);
                    Vector4 a = mainToWorld * main.projectionMatrix * main.worldToCameraMatrix * point;
                    Vector4 b = fullToWorld * full.projectionMatrix * full.worldToCameraMatrix * projection.SceneryGroundWarp * point;
                    Assert.That(Vector3.Distance((Vector3)a / a.w, (Vector3)b / b.w), Is.LessThan(.0001f));
                }
            BoardVisualProjection.SetMap(main, "royal", board, false);
            Assert.AreEqual(Matrix4x4.identity, projection.SceneryGroundWarp);
        }
        finally { Object.DestroyImmediate(mainObject); Object.DestroyImmediate(fullObject); }
    }

    [UnityTest]
    public IEnumerator ReconfigureAndMapChangesKeepPiecesIndependentAndReleaseResources()
    {
        var account = new EronyaMapTestAccount(50);
        var display = new InteractionCaptureGameView();
        NationBoardArtwork copy = null;
        Texture2D texture = null;
        Texture2D fountainTexture = null;
        LocalGameUI ui = null;
        try
        {
            yield return display.Open(1080, 1920);
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
            yield return null; yield return null;
            ui = Object.FindFirstObjectByType<LocalGameUI>();
            Assert.IsNotNull(ui); ui.Match.enabled = false;
            Assert.IsTrue(ui.Match.StartMatch("bugaloo", new[] {"stein", "rosie"}, 961115, "royal", "royal"));
            float deadline = Time.realtimeSinceStartup + 30;
            while ((LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive) && Time.realtimeSinceStartup < deadline) yield return null;
            var arena = ui.Match.Mapper.GetComponent<CardTableArena>();
            var scenery = arena.GetComponent<NationArenaScenery>();
            var original = scenery.Artwork;
            copy = Object.Instantiate(original);
            texture = new Texture2D(8, 8, TextureFormat.RGBA32, false);
            fountainTexture = new Texture2D(16, 8, TextureFormat.RGBA32, false);
            copy.ArtworkPieces = new[] {
                new NationBoardArtwork.ArtworkPiece {Name = "Test castle", Texture = texture, BoardRect = new Rect(-.4f, 1.1f, .7f, .6f)},
                new NationBoardArtwork.ArtworkPiece {Name = "Test fountain", Texture = fountainTexture, AboveFrame = true, BoardRect = new Rect(.2f, -.3f, .2f, .2f)}
            };
            scenery.Configure(arena, ui.GameCamera, copy); scenery.SetVisible(true);
            var pieces = scenery.GetComponentsInChildren<SpriteRenderer>(true).Where(r => r.name.StartsWith("Test ")).ToArray();
            Assert.AreEqual(2, pieces.Length);
            Assert.AreSame(texture, pieces[0].sprite.texture);
            Assert.AreSame(fountainTexture, pieces[1].sprite.texture);
            Assert.AreNotSame(pieces[0].sprite, pieces[1].sprite);
            Assert.AreEqual(17, pieces[0].GetComponentInParent<UnityEngine.Rendering.SortingGroup>().sortingOrder);
            Assert.AreEqual(20, pieces[1].GetComponentInParent<UnityEngine.Rendering.SortingGroup>().sortingOrder);
            Vector3 fountain = pieces[1].transform.position;
            pieces[0].transform.position += Vector3.right;
            Assert.AreEqual(fountain, pieces[1].transform.position);
            pieces[0].gameObject.SetActive(false);
            Assert.IsTrue(pieces[1].gameObject.activeInHierarchy);
            Assert.AreEqual(1, scenery.GetComponentsInChildren<SpriteRenderer>().Count(r => r.name.StartsWith("Test ")));
            scenery.Configure(arena, ui.GameCamera, copy);
            Assert.AreEqual(2, scenery.GetComponentsInChildren<SpriteRenderer>(true).Count(r => r.name.StartsWith("Test ")));
            var material = pieces[0].sharedMaterial;
            var sprites = pieces.Select(r => r.sprite).ToArray();
            scenery.Configure(arena, ui.GameCamera, original);
            yield return null;
            Assert.IsTrue(material == null);
            Assert.IsTrue(sprites.All(s => s == null));
            Assert.IsFalse(scenery.GetComponentsInChildren<SpriteRenderer>(true).Any(r => r.name.StartsWith("Test ")));
            Assert.AreEqual(60, scenery.TileCount);
        }
        finally
        {
            if (ui != null) ui.Match.Menu();
            if (copy != null) Object.Destroy(copy);
            if (texture != null) Object.Destroy(texture);
            if (fountainTexture != null) Object.Destroy(fountainTexture);
            account.Dispose(); display.RestoreSelection();
        }
        yield return display.WaitForRestoration();
    }
}
