using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Sprites;

namespace MonsterPouch.Gameplay.Presentation
{
    internal static class NativeAttackLandmarks
    {
        static Dictionary<string, Vector4> registered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => registered = null;

        static Dictionary<string, Vector4> Load()
        {
            var result = new Dictionary<string, Vector4>(3072, System.StringComparer.Ordinal);
            var asset = Resources.Load<TextAsset>("MonsterPouch/native-attack-landmarks");
            if (asset == null) return result;
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(asset.bytes)))
                {
                    if (reader.ReadUInt32() != 0x3154414e) return result; // NAT1
                    int count = reader.ReadInt32();
                    for (int i = 0; i < count; i++)
                    {
                        string name = reader.ReadString();
                        result[name] = new Vector4(reader.ReadUInt16(), reader.ReadUInt16(),
                            reader.ReadUInt16(), reader.ReadUInt16()) / 65535f;
                    }
                }
            }
            catch (EndOfStreamException) { result.Clear(); }
            finally { Resources.UnloadAsset(asset); }
            return result;
        }

        // Return the upper-body and belt anchors in the same foot-relative units as the sprite.
        internal static bool Read(Sprite sprite, out Vector4 pose)
        {
            if (registered == null) registered = Load();
            if (!registered.TryGetValue(sprite.name, out pose)) return false;
            if (sprite.packed && (sprite.packingMode == SpritePackingMode.Tight ||
                                  sprite.packingRotation != SpritePackingRotation.None)) return false;
            var rect = sprite.rect;
            var pivot = sprite.pivot;
            pose = (Vector4.Scale(pose, new Vector4(rect.width, rect.height, rect.width, rect.height)) -
                    new Vector4(pivot.x, pivot.y, pivot.x, pivot.y)) / sprite.pixelsPerUnit;
            return true;
        }
    }

    public sealed partial class UnitPresentation
    {
        const int AttackRows = 13;
        Sprite[] registeredAttack;
        readonly Vector4[] attackAnchors = new Vector4[8];
        bool hasAttackAnchors;
        Sprite attackDrawing;
        Vector4 attackSourceAnchors, attackOffset;
        Mesh attackMesh;
        Vector3[] attackVertices;
        Vector2[] attackUV;
        Sprite attackUVSprite;

        void SampleAttackMotion(Sprite[] frames, int index, float preparation, float recovery, bool released)
        {
            if (!ReferenceEquals(registeredAttack, frames))
            {
                registeredAttack = frames;
                hasAttackAnchors = true;
                for (int i = 0; i < frames.Length; i++)
                    if (!NativeAttackLandmarks.Read(frames[i], out attackAnchors[i])) { hasAttackAnchors = false; break; }
            }
            if (!hasAttackAnchors) return;

            // Use exactly the intervals used by ActionFrame, including the character's contact hold.
            // At release the authored fifth drawing is shown at its exact original coordinates.
            float phase = Mathf.Clamp01(released ? recovery : preparation);
            float adjustment = AttackTimingAdjustment * .035f;
            float boundary(int i)
            {
                if (i == 3 && !released) return .75f + adjustment;
                if (i == 5 && released) return .25f - adjustment;
                return .25f * (released ? i - 4 : i);
            }
            float within = Mathf.InverseLerp(boundary(index), boundary(index + 1), phase);
            float position = index + within - .5f;
            if (index == 3 && within > .5f) position = 3f + (within - .5f) * 2f;
            if (index == 4) position = 4f + within * .5f;
            position = Mathf.Clamp(position, 0f, 7f);
            int a = Mathf.Min(Mathf.FloorToInt(position), 6);
            float t = position - a;
            Vector4 previous = attackAnchors[Mathf.Max(0, a - 1)], start = attackAnchors[a];
            Vector4 end = attackAnchors[a + 1], next = attackAnchors[Mathf.Min(7, a + 2)];
            Vector4 tangentStart = (end - previous) * .5f, tangentEnd = (next - start) * .5f;
            Vector4 target = start + t * (tangentStart + t * (3f*(end-start) - 2f*tangentStart - tangentEnd
                              + t*(2f*(start-end) + tangentStart + tangentEnd)));
            attackSourceAnchors = attackAnchors[index];
            attackOffset = target - attackSourceAnchors;
            attackDrawing = frames[index];
        }

        void DrawAttackMotion()
        {
            if (attackOffset.sqrMagnitude < 1e-9f || !EnsurePoseRenderer()) return;
            if (attackMesh == null)
            {
                attackMesh = new Mesh { name = "Basic attack silhouette" };
                attackMesh.MarkDynamic();
                attackVertices = new Vector3[AttackRows * 2];
                attackUV = new Vector2[AttackRows * 2];
                var triangles = new int[(AttackRows - 1) * 6];
                for (int row = 0; row < AttackRows - 1; row++)
                {
                    int v = row * 2, k = row * 6;
                    triangles[k] = v; triangles[k+1] = v+2; triangles[k+2] = v+1;
                    triangles[k+3] = v+1; triangles[k+4] = v+2; triangles[k+5] = v+3;
                }
                attackMesh.vertices = attackVertices;
                attackMesh.triangles = triangles;
            }
            var rect = attackDrawing.rect;
            var pivot = attackDrawing.pivot;
            float ppu = attackDrawing.pixelsPerUnit;
            if (attackUVSprite != attackDrawing)
            {
                Vector4 uv = DataUtility.GetOuterUV(attackDrawing);
                for (int row = 0; row < AttackRows; row++)
                {
                    float v = Mathf.Lerp(uv.y, uv.w, row / (AttackRows - 1f));
                    attackUV[row*2] = new Vector2(uv.x, v);
                    attackUV[row*2+1] = new Vector2(uv.z, v);
                }
                attackMesh.uv = attackUV;
                attackMesh.uv2 = attackUV;
                attackUVSprite = attackDrawing;
            }
            var matrix = Matrix4x4.TRS(body.transform.localPosition, body.transform.localRotation, body.transform.localScale);
            float flipX = body.flipX ? -1 : 1, flipY = body.flipY ? -1 : 1;
            for (int row = 0; row < AttackRows; row++)
            {
                float y = (row * rect.height / (AttackRows - 1f) - pivot.y) / ppu;
                float waist = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, attackSourceAnchors.w, y));
                float head = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(attackSourceAnchors.w, attackSourceAnchors.y, y));
                float dx = Mathf.Lerp(attackOffset.z * waist, attackOffset.x, head);
                float dy = Mathf.Lerp(attackOffset.w * waist, attackOffset.y, head);
                float left = -pivot.x / ppu + dx;
                attackVertices[row*2] = matrix.MultiplyPoint3x4(new Vector3(left * flipX, (y + dy) * flipY));
                attackVertices[row*2+1] = matrix.MultiplyPoint3x4(new Vector3((left + rect.width/ppu) * flipX, (y + dy) * flipY));
            }
            attackMesh.vertices = attackVertices;
            attackMesh.RecalculateBounds();
            smoothPoseProperties.SetTexture(SmoothSource, attackDrawing.texture);
            smoothPoseProperties.SetTexture(SmoothDestination, attackDrawing.texture);
            smoothFrom = null; // The legacy mesh rebinds its textures when next used.
            ShowPoseMesh(attackMesh, 0f);
        }
    }
}
