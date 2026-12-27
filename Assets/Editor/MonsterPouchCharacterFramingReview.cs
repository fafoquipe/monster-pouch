using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;

public static class MonsterPouchCharacterFramingReview
{
    [Serializable] sealed class Report
    {
        public int checkedCharacters;
        public List<string> failures = new List<string>();
    }

    public static void Capture(string output)
    {
        Directory.CreateDirectory(output);
        var report = new Report();
        var roster = Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters").OrderBy(c => c.Id).ToArray();
        using (var preview = new CharacterMotionPreview())
        {
            foreach (var character in roster)
            {
                var texture = (RenderTexture)preview.Render(character, UnitFacing.SouthEast, CharacterMotionPreview.Idle, null, 0, true);
                var camera = preview.Presentation.transform.root.GetComponentInChildren<Camera>();
                var sprites = preview.Presentation.GetComponentsInChildren<SpriteRenderer>().Where(s => s.enabled && !s.forceRenderingOff && s.sprite != null && s.color.a > .001f);
                foreach (var sprite in sprites)
                {
                    var min = camera.WorldToViewportPoint(sprite.bounds.min);
                    var max = camera.WorldToViewportPoint(sprite.bounds.max);
                    if (min.x < .005f || min.y < .005f || max.x > .995f || max.y > .995f)
                        report.failures.Add(character.Id + " sprite outside the preview: " + sprite.name);
                }
                var tiles = camera.transform.root.GetComponentsInChildren<SpriteRenderer>().Where(s => s.name == "Tile").ToArray();
                if (tiles.Length != 20 || tiles.Any(t => !Inside(camera, t.bounds))) report.failures.Add(character.Id + " board cropped");
                if (character.Id == "antidota" || character.Id == "maestro-de-las-mareas" || character.Id == "korran")
                {
                    var previous = RenderTexture.active;
                    var snapshot = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
                    try
                    {
                        RenderTexture.active = texture;
                        snapshot.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);
                        snapshot.Apply();
                        File.WriteAllBytes(Path.Combine(output,character.Id + ".png"),snapshot.EncodeToPNG());
                        var tile = tiles.OrderBy(t => t.transform.position.x + t.transform.position.y).First();
                        var pixel = camera.WorldToViewportPoint(tile.transform.position);
                        if (snapshot.GetPixelBilinear(pixel.x,pixel.y).grayscale < .065f)
                            report.failures.Add(character.Id + " unlit grid rendered black");
                    }
                    finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(snapshot); }
                }
                report.checkedCharacters++;
            }
        }
        File.WriteAllText(Path.Combine(output,"encuadre.json"),JsonUtility.ToJson(report,true));
        if (report.checkedCharacters != 44 || report.failures.Count != 0) throw new InvalidOperationException("Character framing validation: " + string.Join(", ", report.failures));
    }

    static bool Inside(Camera camera, Bounds bounds)
    {
        var min = camera.WorldToViewportPoint(bounds.min);
        var max = camera.WorldToViewportPoint(bounds.max);
        return min.x >= 0 && min.y >= 0 && max.x <= 1 && max.y <= 1;
    }
}
