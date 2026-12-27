#if UNITY_EDITOR
using System;
using System.Globalization;
using System.Linq;
using System.Text;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Local;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Editor-only adapter. All profile isolation, backup/recovery and native phase changes
// remain owned by MonsterPouchNationNativePreview. No automatic activation or asset save.
public static class NaturalisLayerReview
{
    public static string Begin(string dimensions) => MonsterPouchNationNativePreview.Begin(dimensions);
    public static string Status() => MonsterPouchNationNativePreview.Status();
    public static string Preparation() => MonsterPouchNationNativePreview.Preparation("naturalis");
    public static string Battle() => MonsterPouchNationNativePreview.Battle("naturalis");
    public static string Capture(string name)
    {
        string audit = Audit(); // Validate first; never capture a real account or unrelated map.
        return MonsterPouchNationNativePreview.Capture(name) + "\n" + audit;
    }
    public static string Restore() => MonsterPouchNationNativePreview.Restore();

    [MenuItem("Monster Pouch/Art review/Naturalis layers/Audit isolated live scene")]
    static void AuditMenu() => Debug.Log(Audit());
    [MenuItem("Monster Pouch/Art review/Naturalis layers/Restore isolated preview")]
    static void RestoreMenu() => Debug.Log(Restore());

    public static string Audit()
    {
        string state = Status();
        if (!state.StartsWith("Ready; QA only;", StringComparison.Ordinal))
            throw new InvalidOperationException("Call Begin from Edit Mode, wait for Ready: " + state);
        var all = Object.FindObjectsByType<NationArenaScenery>(FindObjectsSortMode.None)
            .Where(x => x.IsVisible).ToArray();
        if (all.Length != 1 || all[0].Artwork == null || all[0].Artwork.NationId != "naturalis")
            throw new InvalidOperationException("Require exactly one visible Naturalis scenery in the isolated native preview.");
        var scenery = all[0]; var art = scenery.Artwork;
        if (BoardManager.Width != 6 || BoardManager.Height != 10 || scenery.TileCount != 60 || !art.RegisterPaintedCanvas)
            throw new InvalidOperationException("Require 60 unchanged logical cells and the opt-in painted canvas.");
        var cell = scenery.GetComponentsInChildren<MeshFilter>(true)
            .SingleOrDefault(x => x.name == "Nation uniform playable cells" && x.gameObject.activeInHierarchy);
        if (cell == null || cell.sharedMesh == null || cell.sharedMesh.vertexCount != 60 * 16)
            throw new InvalidOperationException("Require the original opaque normal-cell mesh (16 vertices per cell).");
        if (scenery.EnvironmentRenderer == null || !scenery.EnvironmentRenderer.forceRenderingOff)
            throw new InvalidOperationException("Legacy environment token must be hidden to prevent doubled decoration.");
        if (scenery.RegisteredFrameRenderer == null || scenery.RegisteredFrameRenderer.sortingOrder != 19)
            throw new InvalidOperationException("Require one registered transparent frame above cells at order 19.");
        if (art.GroundPattern != null || art.GroundDecorations != null || art.GroundFissures != null)
            throw new InvalidOperationException("Legacy patterned decoration must be cleared on this opt-in map.");
        var renderers = scenery.GetComponentsInChildren<MeshRenderer>(true)
            .Where(x => x.gameObject.activeInHierarchy).ToArray();
        if (renderers.Count(x => x.name == "Nation registered painted ground") != 1)
            throw new InvalidOperationException("Require exactly one registered ground mesh.");
        var pieces = art.ArtworkPieces.Where(p => p != null && p.Texture != null).ToArray();
        if (pieces.Select(p => p.Name).Distinct().Count() != pieces.Length)
            throw new InvalidOperationException("Give every individually movable layer a unique name.");
        var inverse = NationArenaScenery.PaintedCanvasToBoard(art.PaintedBoardQuad);
        var expected = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
        float residual = 0;
        for (int i = 0; i < 4; i++)
            residual = Mathf.Max(residual, Vector2.Distance(inverse.MultiplyPoint(art.PaintedBoardQuad[i]), expected[i]));
        if (residual > .0001f) throw new InvalidOperationException("Source quad registration residual exceeds 0.0001 board units.");
        var frameQuad = art.FramePaintedBoardQuad != null && art.FramePaintedBoardQuad.Length == 4
            ? art.FramePaintedBoardQuad : art.PaintedBoardQuad;
        var frameInverse = NationArenaScenery.PaintedCanvasToBoard(frameQuad);
        float frameResidual = 0;
        for (int i = 0; i < 4; i++)
            frameResidual = Mathf.Max(frameResidual, Vector2.Distance(frameInverse.MultiplyPoint(frameQuad[i]), expected[i]));
        if (frameResidual > .0001f) throw new InvalidOperationException("Frame source quad registration residual exceeds 0.0001 board units.");
        var output = new StringBuilder(state);
        output.AppendLine().Append("logicalCells=6x10; nativeNationTiles=60; cornerResidual=")
            .Append(residual.ToString("G6", CultureInfo.InvariantCulture)).Append("; frameCornerResidual=")
            .Append(frameResidual.ToString("G6", CultureInfo.InvariantCulture));
        foreach (var piece in pieces)
        {
            var renderer = renderers.SingleOrDefault(x => x.name == piece.Name);
            if (renderer == null || !piece.UsePaintedCanvas || renderer.gameObject.layer != BoardVisualProjection.EnvironmentLayer)
                throw new InvalidOperationException("Missing independent registered mesh for " + piece.Name);
            output.AppendLine().Append(piece.Name).Append("; boardRect=").Append(piece.BoardRect)
                .Append("; liveOffsetWorld=").Append(renderer.transform.localPosition)
                .Append("; liveScale=").Append(renderer.transform.localScale);
        }
        output.AppendLine("\nStatic registration and live hierarchy checked. Inspect PNGs for visible overlap, frame alignment and crops; Android remains separate.");
        return output.ToString();
    }
}
#endif
