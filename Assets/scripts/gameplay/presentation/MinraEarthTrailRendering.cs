using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public readonly struct MinraEarthPose
    {
        public readonly Vector2 Offset,Size;
        public readonly Color Tint;
        public readonly float Rotation;
        public readonly int Cycle,Variant;
        public MinraEarthPose(Vector2 offset,Vector2 size,Color tint,float rotation,int cycle,int variant=0)
        {Offset=offset;Size=size;Tint=tint;Rotation=rotation;Cycle=cycle;Variant=variant;}
    }

    // Legacy sprite-preview API. Kept for existing editor callers/serialized tools.
    // The field uses MinraEarthMoundMesh below; it never requests this legacy atlas.
    // Coordinates are design pixels: 50 pixels = one board tile. No combat RNG.
    public static class MinraEarthTrailRendering
    {
        public const int FragmentsPerEmitter=3,MaximumEmitters=8;
        public const float Lifetime=.62f;
        static readonly Sprite[] rocks=new Sprite[3];
        static Sprite fracture;
        public static int EmitterCount(float value)=>float.IsNaN(value)||float.IsInfinity(value)?3:Mathf.Clamp(Mathf.RoundToInt(value),0,MaximumEmitters);
        public static float ParticleSize(float value)=>float.IsNaN(value)||float.IsInfinity(value)?1:Mathf.Max(0,value);
        public static int ParticleCount(int emitters)=>Mathf.Clamp(emitters,0,MaximumEmitters)*FragmentsPerEmitter;
        static float Hash(int value)
        {
            unchecked{uint h=(uint)value+0x9e3779b9u;h=(h^(h>>16))*0x85ebca6bu;h=(h^(h>>13))*0xc2b2ae35u;return (h^(h>>16))%65536/65535f;}
        }
        // Mathf.SmoothStep interpolates endpoints; these are threshold edges instead.
        static float Ramp(float edge0,float edge1,float value)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(edge0,edge1,value));
        static float Clock(int index,int emitters,float time)=>Mathf.Max(0,float.IsNaN(time)||float.IsInfinity(time)?0:time)+index/3*Lifetime/Mathf.Max(1,emitters)+(index%3)*.035f;
        public static int Cycle(int index,int emitters,float time)=>Mathf.FloorToInt(Clock(index,emitters,time)/Lifetime);
        public static MinraEarthPose Sample(int index,int emitters,float time,float width,float size)
        {
            emitters=Mathf.Clamp(emitters,0,MaximumEmitters);size=ParticleSize(size);width=CharacterVfxGeometry.Width(width);
            float clock=Clock(index,emitters,time),phase=Mathf.Repeat(clock,Lifetime)/Lifetime;
            int cycle=Mathf.FloorToInt(clock/Lifetime),key=unchecked(index*139+cycle*977);
            float seed=Hash(key),side=Hash(key+11)*2-1;
            float origin=(index/3-(emitters-1)*.5f)*9+(index%3-1)*2;
            float x=(origin+side*(5+seed*12)*phase)*width*size;
            float y=(4*phase*(1-phase)*(13+Hash(key+29)*10))*size;
            float diameter=(5.5f+Hash(key+47)*3.5f)*size;
            float alpha=emitters==0||size==0?0:Mathf.SmoothStep(0,1,phase/.045f)*(1-Ramp(.56f,1,phase));
            return new MinraEarthPose(new Vector2(x,y),new Vector2(diameter,diameter*(.72f+seed*.18f)),
                new Color(.66f+seed*.12f,.40f+seed*.14f,.20f+seed*.10f,alpha),side*35+phase*(side<0?-240:240),cycle,(int)(Hash(key+63)*2.999f));
        }
        public static MinraEarthPose Fracture(int emitter,int emitters,float time,float width,float size)
        {
            size=ParticleSize(size);float phase=Mathf.Repeat(Clock(emitter*3,emitters,time),Lifetime)/Lifetime;
            float fade=emitters==0?0:(1-Ramp(.12f,.72f,phase))*.58f;
            return new MinraEarthPose(new Vector2((emitter-(emitters-1)*.5f)*9*CharacterVfxGeometry.Width(width)*size,0),
                new Vector2((12+phase*6)*CharacterVfxGeometry.Width(width),4)*size,new Color(.32f,.19f,.10f,fade),0,Cycle(emitter*3,emitters,time));
        }
        public static Sprite RockSprite(int variant)
        {EnsureAtlas();return rocks[Mathf.Clamp(variant,0,2)];}
        public static Sprite FractureSprite{get{EnsureAtlas();return fracture;}}
        static void EnsureAtlas()
        {
            if(fracture!=null&&rocks[0]!=null)return;
            const int width=128,height=64,n=32;var pixels=new Color[width*height];
            for(int variant=0;variant<3;variant++)for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {
                float dx=(x+.5f)/n*2-1,dy=(y+.5f)/n*2-1;
                float shape=Mathf.Max(Mathf.Abs(dx)*.9f+Mathf.Abs(dy)*.48f,Mathf.Abs(dy)*.93f+Mathf.Abs(dx)*.28f);
                float alpha=1-Ramp(.72f,.79f,shape+Mathf.Max(0,dx-dy)*(.035f+variant*.018f));
                float shade=dy>dx*.45f+.12f?.95f:dx<-.08f?.55f:.75f;
                if(Mathf.Abs(dy-dx*.45f-.12f)<.065f)shade=1;
                pixels[y*width+x+variant*n]=new Color(shade,shade,shade,alpha);
            }
            for(int y=0;y<16;y++)for(int x=0;x<64;x++)
            {
                float dx=(x+.5f)/64*2-1,dy=(y+.5f)/16*2-1;
                float line=.13f*Mathf.Sin(dx*17)+.14f*Mathf.Sin(dx*7);
                float main=1-Ramp(.08f,.20f,Mathf.Abs(dy-line));
                float branch=1-Ramp(.07f,.18f,Mathf.Abs(Mathf.Abs(dy)-Mathf.Abs(dx*.9f-.2f)));
                float a=Mathf.Max(main,branch*.6f)*(1-Ramp(.7f,1,Mathf.Abs(dx)));
                pixels[(y+40)*width+x]=new Color(1,1,1,a);
            }
            // One tiny atlas keeps all stones and ground fractures batch-compatible.
            var texture=new Texture2D(width,height,TextureFormat.RGBA32,false){name="Minra fractured earth atlas",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
            texture.SetPixels(pixels);texture.Apply(false,true);
            for(int variant=0;variant<3;variant++)rocks[variant]=Make(texture,new Rect(variant*n,0,n,n),n,"Minra fractured stone "+variant);
            fracture=Make(texture,new Rect(0,40,64,16),64,"Minra ground fracture");
        }
        static Sprite Make(Texture2D texture,Rect rect,float pixelsPerUnit,string name)
        {
            var sprite=Sprite.Create(texture,rect,Vector2.one*.5f,pixelsPerUnit);sprite.name=name;sprite.hideFlags=HideFlags.HideAndDontSave;return sprite;
        }
    }

    // Presentation only. A fixed path buffer and a single connected earth surface.
    // No particles, textures, gameplay callbacks, wall clock, or per-frame allocations.
    public sealed class MinraEarthMoundMesh
    {
        public const int HistoryCapacity = 32;
        public const float SettleSeconds = .62f, ExitSeconds = .28f, EnterSeconds = .12f;
        const int Columns = 7, MaxRows = HistoryCapacity + 8;
        const float SpacingCells = .07f;
        readonly Vector3[] history = new Vector3[HistoryCapacity];
        readonly float[] born = new float[HistoryCapacity];
        readonly Vector2[] centers = new Vector2[MaxRows];
        readonly float[] ages = new float[MaxRows];
        // Capacities include the front/rear caps and up to eight embedded stones.
        public readonly Vector2[] Vertices = new Vector2[MaxRows * Columns + 8 * 7];
        public readonly Color32[] Colors = new Color32[MaxRows * Columns + 8 * 7];
        public readonly int[] Indices = new int[(MaxRows - 1) * (Columns - 1) * 6 + 8 * 18];
        public int VertexCount { get; private set; }
        public int IndexCount { get; private set; }
        public int HistoryCount => count;
        public Vector3 Head { get; private set; }
        public float Clock { get; private set; }
        public bool Started { get; private set; }
        public bool Finishing { get; private set; }
        public bool Finished => Finishing && Clock - finish >= SettleSeconds;
        int next, count;
        float start, finish, remainder, worldCell = 1;
        Vector3 heading = Vector3.right;
        static readonly float[] Across = { -1.08f, -1, -.65f, -.12f, .53f, 1, 1.08f };
        static readonly float[] Lift = { 0, 0, .68f, 1, .65f, 0, 0 };
        static readonly Vector2[] StoneEdge = {
            new Vector2(1,0), new Vector2(.5f,.8660254f), new Vector2(-.5f,.8660254f),
            new Vector2(-1,0), new Vector2(-.5f,-.8660254f), new Vector2(.5f,-.8660254f)
        };
        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }
        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        static Vector2 Project(Vector3 value, Vector2 x, Vector2 y) => x * value.x + y * value.y;
        static Vector2 Wide(Vector2 value, float width) => new Vector2(value.x * width, value.y);

        public void Clear()
        {
            count = next = VertexCount = IndexCount = 0;
            remainder = 0; Started = Finishing = false;
        }

        // Call with the combat presentation clock and the ground anchor (never the hop/body).
        // Rewinds and discontinuities start a fresh mound instead of drawing a long bridge.
        public void Advance(Vector3 ground, float clock, float cellWorldSize, bool paused = false)
        {
            if (paused || !Finite(ground) || !Finite(clock) || !Finite(cellWorldSize)) return;
            clock = Mathf.Max(0, clock);
            if (Started && clock == Clock) return;
            cellWorldSize = Mathf.Max(.001f, Mathf.Abs(cellWorldSize));
            if (!Started || clock < Clock || Mathf.Abs(cellWorldSize - worldCell) > worldCell * .05f ||
                (ground - Head).sqrMagnitude > cellWorldSize * cellWorldSize * 2.25f)
            {
                Clear(); Started = true; Head = ground; Clock = start = Mathf.Max(0, clock);
                worldCell = cellWorldSize; heading = Vector3.right; Push(ground, Clock); return;
            }
            if (clock <= Clock) return;
            if (Finishing) { Clock = clock; return; }
            Vector3 delta = ground - Head;
            float distance = delta.magnitude, spacing = worldCell * SpacingCells;
            if (distance > .00001f)
            {
                Vector3 direction = delta / distance;
                // Keep the actual corner. Do not cut across an orthogonal turn.
                if (Vector3.Dot(direction, heading) < .94f && count > 1)
                { Push(Head, Clock); remainder = 0; }
                float along = spacing - remainder;
                for (int i = 0; i < HistoryCapacity && along <= distance; i++, along += spacing)
                    Push(Head + delta * (along / distance), Mathf.Lerp(Clock, clock, along / distance));
                remainder = Mathf.Repeat(remainder + distance, spacing);
                heading = direction;
            }
            Head = ground; Clock = clock;
        }

        void Push(Vector3 position, float time)
        {
            history[next] = position; born[next] = time;
            next = (next + 1) % HistoryCapacity; count = Mathf.Min(count + 1, HistoryCapacity);
        }

        public void BeginExit()
        {
            if (!Started || Finishing) return;
            Finishing = true; finish = Clock;
        }

        public Vector3 HistoryPosition(int newestIndex) => history[(next - 1 - newestIndex + HistoryCapacity) % HistoryCapacity];

        // Axes are canvas pixels per world unit. Historical points remain in world space,
        // so camera/viewport changes reproject the entire trail without inventing movement.
        public void Build(Vector2 worldX, Vector2 worldY, float cellPixels, float width, float size, int density)
        {
            VertexCount = IndexCount = 0;
            if (!Started || Finished || !Finite(cellPixels) || cellPixels <= 0 ||
                !Finite(worldX.x) || !Finite(worldX.y) || !Finite(worldY.x) || !Finite(worldY.y)) return;
            density = MinraEarthTrailRendering.EmitterCount(density);
            size = MinraEarthTrailRendering.ParticleSize(size);
            if (density == 0 || size <= 0) return;
            // Visual safety cap; the existing zero/off and width contracts are preserved.
            size = Mathf.Min(size, 5); width = CharacterVfxGeometry.Width(width);
            float pixelSize = cellPixels * size;
            float entry = Smooth((Clock - start) / EnterSeconds);
            float exit = Finishing ? 1 - Smooth((Clock - finish) / ExitSeconds) : 1;
            Vector2 direction = Project(heading, worldX, worldY).normalized;
            if (direction.sqrMagnitude < .01f) direction = Vector2.right;
            float headAge = Finishing ? Clock - finish : 0;

            // Rows are assembled newest -> oldest, then emitted tail -> nose.
            int rows = 1; centers[0] = Vector2.zero; ages[0] = headAge;
            for (int i = 0; i < count && rows < HistoryCapacity + 1; i++)
            {
                int slot = (next - 1 - i + HistoryCapacity) % HistoryCapacity;
                float age = Clock - born[slot];
                if (age >= SettleSeconds) break;
                Vector2 p = Project(history[slot] - Head, worldX, worldY);
                if ((p - centers[rows - 1]).sqrMagnitude < cellPixels * cellPixels * .0001f) continue;
                centers[rows] = p; ages[rows++] = age;
            }
            // A stationary Minra still has one grounded mound. No periodic emissions.
            if (rows == 1)
            {
                centers[rows] = Wide(-direction * pixelSize * .17f, width); ages[rows++] = headAge;
            }
            Vector2 rearDirection = rows > 1 ? (centers[rows - 2] - centers[rows - 1]).normalized : direction;
            if (rearDirection.sqrMagnitude < .01f) rearDirection = direction;
            AddRow(centers[rows - 1] - Wide(rearDirection * pixelSize * .16f, width), rearDirection, 0, 0, 0, width);
            for (int i = rows - 1; i >= 0; i--)
            {
                Vector2 tangent = i == 0 ? direction : (centers[i - 1] - centers[i]).normalized;
                if (i > 0 && i < rows - 1)
                {
                    Vector2 incoming = (centers[i] - centers[i + 1]).normalized;
                    if (Vector2.Dot(incoming, tangent) > -.5f) tangent = (incoming + tangent).normalized;
                }
                if (tangent.sqrMagnitude < .01f) tangent = direction;
                float age = ages[i], settle = 1 - Smooth(age / SettleSeconds);
                float alpha = (1 - Smooth((age - .10f) / (SettleSeconds - .10f))) * entry;
                float mound = i == 0 ? exit : settle;
                // Broad attached clods, low relief, then flatten into the board before fading.
                float radius = pixelSize * .31f * (i == 0 ? .65f + .35f * exit : settle);
                float relief = pixelSize * .19f * mound * mound * entry;
                AddRow(centers[i], tangent, radius, relief, alpha * (i == 0 ? exit : 1), width);
            }
            AddRow(Wide(direction * pixelSize * .15f, width), direction, pixelSize * .245f * exit,
                pixelSize * .115f * exit * exit * entry, entry * exit, width);
            AddRow(Wide(direction * pixelSize * .28f, width), direction, pixelSize * .105f * exit,
                pixelSize * .025f * exit * exit * entry, entry * exit * .85f, width);
            AddRow(Wide(direction * pixelSize * .32f, width), direction, 0, 0, 0, width);
            AddStones(direction, pixelSize, width, entry * exit, exit * exit * entry, density);
        }

        void AddRow(Vector2 center, Vector2 tangent, float radius, float relief, float alpha, float width)
        {
            int first = VertexCount;
            Vector2 normal = new Vector2(-tangent.y, tangent.x);
            for (int c = 0; c < Columns; c++)
            {
                Vector2 offset = normal * (Across[c] * radius) + Vector2.up * (Lift[c] * relief);
                // EarthTrailWidth stretches local earth only; it never moves the path/anchor.
                offset.x *= width;
                float shade = .80f + .20f * Lift[c] - .09f * normal.x * Across[c];
                Color soil = new Color(.48f * shade, .325f * shade, .205f * shade,
                    alpha * (c == 0 || c == Columns - 1 ? 0 : 1));
                AddVertex(center + offset, soil);
            }
            if (first == 0) return;
            for (int c = 0; c < Columns - 1; c++)
            {
                int a = first - Columns + c, b = first + c;
                Triangle(a, b, a + 1); Triangle(a + 1, b, b + 1);
            }
        }

        void AddStones(Vector2 direction, float pixels, float width, float alpha, float relief, int density)
        {
            if (alpha <= .001f) return;
            Vector2 across = new Vector2(-direction.y, direction.x);
            // These small faces are embedded in the same head, never emitted or thrown.
            for (int stone = 0; stone < Mathf.Min(density + 1, 8); stone++)
            {
                float side = (stone % 3 - 1) * .115f;
                float along = (stone / 3) * .065f - .045f;
                Vector2 p = across * (side * pixels) + direction * (along * pixels) + Vector2.up * (.13f * pixels * relief);
                p.x *= width;
                float radius = pixels * (stone % 2 == 0 ? .046f : .036f);
                int center = VertexCount;
                AddVertex(p + Vector2.up * radius * .15f, new Color(.47f, .36f, .255f, alpha * .85f));
                for (int n = 0; n < 6; n++)
                {
                    Vector2 edge = new Vector2(StoneEdge[n].x * radius * width, StoneEdge[n].y * radius * .58f * relief);
                    float shade = n < 3 ? 1 : .83f;
                    AddVertex(p + edge, new Color(.45f * shade, .335f * shade, .23f * shade, alpha * .85f));
                }
                for (int n = 0; n < 6; n++) Triangle(center, center + 1 + n, center + 1 + (n + 1) % 6);
            }
        }

        void AddVertex(Vector2 position, Color tint)
        { Vertices[VertexCount] = position; Colors[VertexCount++] = tint; }
        void Triangle(int a, int b, int c)
        { Indices[IndexCount++] = a; Indices[IndexCount++] = b; Indices[IndexCount++] = c; }
    }
}
