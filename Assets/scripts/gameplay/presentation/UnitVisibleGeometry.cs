using System;
using System.Collections.Generic;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    // Alpha bounds are baked from the imported source pixels. Runtime textures remain
    // non-readable; atlas Sprite instances are identified by image and UV rectangle.
    public static class UnitVisibleGeometry
    {
        [Serializable] sealed class Table { public Row[] Rows; }
        [Serializable] sealed class Row { public string Id,Sprite,Texture; public int Facing; public float[] Rect,Visible; }
        // A combat frame touches a few sprites out of thousands of baked silhouettes.
        static Dictionary<(string id, int facing, string sprite), List<Row>> rows;
        public static void Clear() => rows = null;
        static void Load()
        {
            if (rows != null) return;
            rows = new Dictionary<(string, int, string), List<Row>>();
            var json=Resources.Load<TextAsset>("MonsterPouch/CharacterMotion/visible-geometry");
            var table=json==null?null:JsonUtility.FromJson<Table>(json.text);
            var skinJson=Resources.Load<TextAsset>("MonsterPouch/CharacterSkins/visible-geometry");
            var skinTable=skinJson==null?null:JsonUtility.FromJson<Table>(skinJson.text);
            var authoredRows=new List<Row>(table?.Rows??Array.Empty<Row>());
            authoredRows.AddRange(skinTable?.Rows??Array.Empty<Row>());
            foreach (var row in authoredRows)
            {
                if (row.Rect == null || row.Rect.Length < 4 || row.Visible == null || row.Visible.Length < 4) continue;
                var key = (row.Id, row.Facing, row.Sprite);
                if (!rows.TryGetValue(key, out var matches)) rows.Add(key, matches = new List<Row>(1));
                matches.Add(row);
            }
        }
        public static bool TryBounds(string id,Sprite sprite,out Bounds bounds)=>TryBounds(id,sprite,UnitFacing.South,out bounds);
        public static bool TryBounds(string id,Sprite sprite,UnitFacing facing,out Bounds bounds)
        {
            bounds = default;
            if (id == null || sprite == null) return false;
            Load();
            if (!rows.TryGetValue((id, (int)facing, sprite.name), out var list)) return false;
            var texture = sprite.texture;
            if (texture == null) return false;
            var textureName = texture.name;
            var rect = sprite.rect;
            float tw = texture.width, th = texture.height;
            foreach(var row in list)
            {
                if (row.Texture != textureName) continue;
                if(Mathf.Abs(row.Rect[0]-rect.x/tw)>.002f||Mathf.Abs(row.Rect[1]-rect.y/th)>.002f||
                    Mathf.Abs(row.Rect[2]-rect.width/tw)>.002f||Mathf.Abs(row.Rect[3]-rect.height/th)>.002f)continue;
                var v=row.Visible;float ppu=Mathf.Max(.001f,sprite.pixelsPerUnit);
                Vector3 min=new Vector3((v[0]*rect.width-sprite.pivot.x)/ppu,(v[1]*rect.height-sprite.pivot.y)/ppu,0);
                Vector3 size=new Vector3(v[2]*rect.width/ppu,v[3]*rect.height/ppu,0);
                bounds=new Bounds(min+size*.5f,size);return size.y>0;
            }
            return false; // An unknown custom sprite keeps its authored geometry.
        }
    }
    public sealed partial class UnitPresentation
    {
        // Relative to a medium figure. Broad standing silhouettes contribute modestly:
        // equipment can be wide too. Only the character's base definition supplies health.
        public static float RosterFigureSizeMultiplier(UnitArt art)
        {
            if (art?.CosmeticSizeReference != null) return RosterFigureSizeMultiplier(art.CosmeticSizeReference);
            if (art == null || string.IsNullOrEmpty(art.Id) ||
                !UnitVisibleGeometry.TryBounds(art.Id, art.Idle(UnitFacing.South), out var south))
                return 1f;
            if (art.RosterBaseHealth == 0)
            {
                var definition = art.SizeDefinition != null ? art.SizeDefinition : Resources.Load<MonsterPouch.Gameplay.Characters.CharacterDefinition>(
                    "MonsterPouch/Characters/" + art.Id + "/Character");
                art.RosterBaseHealth = definition != null ? definition.CreateRuntimeDefinition().MaxHealth : -1;
            }
            if (art.RosterBaseHealth < 1) return 1f;
            float build = Mathf.InverseLerp(.65f, 1.30f, south.size.x / south.size.y);
            float vitality = Mathf.InverseLerp(35f, 115f, art.RosterBaseHealth);
            return Mathf.Lerp(.82f, 1.16f, vitality) + Mathf.Lerp(-.06f, .07f, build);
        }

        // All directions use the same world scale and foot baseline. Only grounded idle art
        // calibrates the footprint; lunges, weapons and flight continue to use their authored poses.
        public static float BoardFigureScale(UnitArt art, MonsterPouch.Gameplay.Board.BoardWorldMapper mapper, out float baseline)
        {
            baseline = 0;
            // A costume cannot change the owner's build, editable size, safe-size knee or
            // footprint because a hat, wing or release pose extends its alpha silhouette.
            // Use the canonical body height, then register the costume's own resting feet.
            if (art?.CosmeticSizeReference != null &&
                UnitVisibleGeometry.TryBounds(art.Id, art.Idle(UnitFacing.South), out var costumeBody))
            {
                var canonical=art.CosmeticSizeReference;Bounds canonicalBody=art.CosmeticCanonicalBodyBounds;
                bool registered=art.HasCosmeticBodyReference||
                    UnitVisibleGeometry.TryBounds(canonical.Id,canonical.Idle(UnitFacing.South),out canonicalBody);
                if(registered)
                {
                    float canonicalScale=BoardFigureScale(canonical,mapper,out float canonicalBaseline);
                    float costumeScale=canonicalScale*canonicalBody.size.y/Mathf.Max(.001f,costumeBody.size.y);
                    baseline=canonicalBaseline+canonicalBody.min.y*canonicalScale-costumeBody.min.y*costumeScale;
                    return costumeScale;
                }
            }
            float original = PresentationScale(art, mapper != null ? mapper.CellSize.x : ReferenceTileWidth);
            if (mapper == null || mapper.BoardManager == null || art == null ||
                !UnitVisibleGeometry.TryBounds(art.Id, art.Idle(UnitFacing.South), out var south))
                return original;

            float width = 0, height = 0;
            for (int i = 0; i < 8; i++)
            {
                var direction = (UnitFacing)i;
                if (!UnitVisibleGeometry.TryBounds(art.Id, art.Idle(direction), direction, out var neutral)) continue;
                float normalized = south.size.y / Mathf.Max(.001f, neutral.size.y);
                void Include(Bounds bounds)
                {
                    width = Mathf.Max(width, 2f * Mathf.Max(-bounds.min.x, bounds.max.x) * normalized);
                    height = Mathf.Max(height, bounds.size.y * normalized);
                }
                Include(neutral);
                var idle = art.Animation(direction)?.Idle;
                if (idle == null) continue;
                foreach (var sprite in idle)
                    if (sprite != null && UnitVisibleGeometry.TryBounds(art.Id, sprite, direction, out var bounds)) Include(bounds);
            }
            if (width <= 0 || height <= 0) return original;
            var cell = mapper.CellSize;
            // Feet stay in their own cell. The standing crown can extend into the row
            // behind it. Lateral room is measured across every resting direction.
            float hover = art.TravelMotion == UnitTravelMotion.Flying ? .12f : 0f;
            float row = Mathf.Abs(cell.y);
            if (Mathf.Abs(cell.x) < .001f || row < .001f) return original;
            float limit = Mathf.Min(Mathf.Abs(cell.x) * .96f / width,
                Mathf.Max(.01f, row * 1.25f - hover) / height);
            float requested = original * .89f * RosterFigureSizeMultiplier(art);
            // Retain a monotonic response to the editable size near the safe maximum.
            float knee = limit * .90f;
            float room = limit - knee;
            float scale = requested <= knee ? requested : limit - room / (1f + (requested - knee) / room);
            // Register the visible resting feet to the centre of the cell.
            baseline = -south.min.y * scale;
            return scale;
        }

        float boardBaseline;

        void ApplyBoardFigureOffset()
        {
            visualRoot.localPosition += Vector3.up * boardBaseline;
            // Playground ground depth belongs to the floor. Cancel only its extra
            // vertical stretch on upright art, including the transparent foot padding.
            // The common near-row width is already handled by the existing sizing;
            // taking the ratio leaves every map with equal X/Y compensation untouched.
            if (mapper != null)
            {
                var upright = mapper.UprightArtScale;
                float vertical = upright.x > .0001f ? upright.y / upright.x : 1f;
                if (!Mathf.Approximately(vertical, 1f))
                {
                    var bodyScale = visualRoot.localScale;
                    bodyScale.y *= vertical;
                    visualRoot.localScale = bodyScale;
                    var offset = visualRoot.localPosition;
                    offset.y *= vertical;
                    visualRoot.localPosition = offset;
                }
            }
            // The sprite baseline corrects transparent art padding. The shadow is
            // already on the ground anchor used by both standing and moving units.
            if (boardContact != BoardContact.Neutral || shadow == null || mapper == null) return;
            var cell = mapper.CellSize;
            var size = shadow.sprite.bounds.size;
            var scale = shadow.transform.localScale;
            scale.x = Mathf.Min(scale.x, Mathf.Abs(cell.x) * .9f / size.x);
            scale.y = Mathf.Min(scale.y, Mathf.Abs(cell.y) * .40f / size.y);
            shadow.transform.localScale = scale;
        }

        SpriteRenderer[] geometryParts;
        SpriteRenderer[] GeometryParts=>geometryParts??(geometryParts=new[]{body,torso,leftFoot,rightFoot});
        bool VisibleReference(out Bounds bounds)
        {bounds=default;return art!=null&&UnitVisibleGeometry.TryBounds(art.Id,art.Idle(UnitFacing.South),out bounds);}
        bool TryPartBounds(SpriteRenderer part,out Bounds bounds)
        {
            bounds=default;if(part==null||!part.enabled||part.sprite==null||!UnitVisibleGeometry.TryBounds(art.Id,part.sprite,facing,out var local))return false;
            var matrix=Matrix4x4.TRS(part.transform.localPosition,part.transform.localRotation,part.transform.localScale);
            bool first=true;
            for(int x=0;x<2;x++)for(int y=0;y<2;y++)
            {
                var p=new Vector3(x==0?local.min.x:local.max.x,y==0?local.min.y:local.max.y,0);
                if(part.flipX)p.x=-p.x;if(part.flipY)p.y=-p.y;p=matrix.MultiplyPoint3x4(p);
                if(first){bounds=new Bounds(p,Vector3.zero);first=false;}else bounds.Encapsulate(p);
            }
            return true;
        }
        // Pose-local visible bounds exclude the intentionally authored squash, turn,
        // travel elevation and the designer's overall scale on visualRoot.
        public bool TryVisiblePoseBounds(out Bounds bounds)
        {
            bounds=default;if(art==null)return false;bool any=false;
            foreach(var part in GeometryParts)
            {
                if(part==null||!part.enabled)continue;
                if(!TryPartBounds(part,out var p))return false;
                if(!any){bounds=p;any=true;}else bounds.Encapsulate(p);
            }
            return any;
        }
        public bool TryVisibleWorldBounds(out Bounds bounds)
        {
            bounds=default;if(!TryVisiblePoseBounds(out var pose)||visualRoot==null)return false;
            bool first=true;for(int x=0;x<2;x++)for(int y=0;y<2;y++)
            {
                var p=visualRoot.TransformPoint(new Vector3(x==0?pose.min.x:pose.max.x,y==0?pose.min.y:pose.max.y,0));
                if(first){bounds=new Bounds(p,Vector3.zero);first=false;}else bounds.Encapsulate(p);
            }
            return true;
        }
        void NormalizeRestAndTravelGeometry()
        {
            if(UsesIllustratedMotion||art==null||woodenDummy||dead||reviving||attacking||specialActive||previewActionActive||authoredReaction!=null||
                actionPreparation.Source!=null||displacementActive||backflipMotion||pullMotion||dashMotion||flightMotion||unit!=null&&unit.IsUnderground)return;
            if(!VisibleReference(out var target)||!UnitVisibleGeometry.TryBounds(art.Id,art.Idle(facing),facing,out var reference)||!TryVisiblePoseBounds(out var current))return;
            // Orientation uses its own idle silhouette, not its padded canvas. Pose
            // articulation remains relative to that idle; the travel root is untouched.
            float scale=target.size.y/Mathf.Max(.001f,reference.size.y);
            if (!body.enabled)
                scale = target.size.y / Mathf.Max(.001f, current.size.y);
            else if (moving && current.size.y > .001f)
                // Keep the take-off, crouch and root elevation. Taller travel drawings
                // may extend a little, but cannot enlarge the actor as it changes tiles.
                scale = Mathf.Min(scale, target.size.y * 1.025f / current.size.y);
            float shift=target.min.y-current.min.y*scale;
            foreach(var part in GeometryParts)
            {
                if(part==null||!part.enabled)continue;
                part.transform.localPosition=part.transform.localPosition*scale+Vector3.up*shift;
                part.transform.localScale*=scale;
            }
        }
    }
}
