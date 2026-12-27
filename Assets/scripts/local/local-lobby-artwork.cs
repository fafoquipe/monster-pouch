using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // This presentation selection preserves the original preference key and values.
    // The Maps package owns TableStyle/FromMapId; the lobby never aliases Aireola to royal.
    public static class LobbyThemeSelection
    {
        public static string Id => CardTableTheme.MapId(CardTableTheme.Current);
        public static TableStyle BaseStyle(string id) => CardTableTheme.FromMapId(LobbyThemeIdentity.Resolve(id));
        public static string Name(string id) => id == "aireola" ? "AIREOLA" : id == "classic" ?
            (GameText.Spanish ? "PARQUE DE JUEGOS" : "PLAYGROUND") : CardTableTheme.Name(BaseStyle(id));
        public static void Select(string id)
        {
            if (!LobbyThemeIdentity.IsKnown(id)) throw new System.ArgumentException("Unknown lobby cosmetic", nameof(id));
            CardTableTheme.Select(CardTableTheme.FromMapId(id));
        }
    }

    public sealed partial class LocalGameUI
    {
        bool LobbyArtworkForMenuAvailable => LobbyArtwork.Find(LobbyThemeSelection.Id)?.Background != null;

        void ShadeBriefScenery()
        {
            // RenderPage retires the old root with deferred Destroy. Ignore that
            // inactive namesake and attach to the freshly rendered page background.
            RectTransform scenery = null;
            foreach (Transform child in page)
                if (child.name == "Menu background" && child.gameObject.activeSelf)
                    scenery = child as RectTransform;
            if (scenery == null) return;
            var shade = Panel(scenery, "Brief scenery shade", Rect.zero, new Color32(11, 20, 31, 94), false);
            shade.anchorMin = Vector2.zero;
            shade.anchorMax = Vector2.one;
            shade.offsetMin = shade.offsetMax = Vector2.zero;
        }

        bool RenderPaintedLobby()
        {
            var artwork = LobbyArtwork.Find(LobbyThemeSelection.Id);
            if (artwork == null || artwork.Background == null) return false;

            screenBackdrop.sprite = null;
            screenBackdrop.color = Color.black;
            Vector2 lower = ToCanvas(Vector2.zero), upper = ToCanvas(new Vector2(Screen.width, Screen.height));
            Rect visible = Rect.MinMaxRect(lower.x, upper.y, upper.x, lower.y);
            var root = Panel(page, "Menu background", visible, Color.black, false);
            root.gameObject.AddComponent<RectMask2D>();

            // Include the entire physical display behind both the header and navigation.
            var frame = artwork.Frame(visible);
            ResolveLobbyGrounding(artwork, visible, out _, out frame);
            frame.position -= visible.position;
            var plane = Panel(root, "Painted lobby artwork", frame, Color.clear, false);
            var image = plane.gameObject.AddComponent<Image>();
            image.sprite = artwork.Background;
            image.type = UnityEngine.UI.Image.Type.Simple;
            image.preserveAspect = true;
            image.color = Color.white;
            image.raycastTarget = false;
            // The clean scene has no baked pedestal and no palette shader.
            return true;
        }

        bool HasLobbyCharacter(string id) => !string.IsNullOrEmpty(id) && art?.Get(id)?.Portrait != null;

        Rect LobbyCharacterWithGroundClearance()
        {
            Vector2 lower=ToCanvas(Vector2.zero),upper=ToCanvas(new Vector2(Screen.width,Screen.height));
            Rect visible=Rect.MinMaxRect(lower.x,upper.y,upper.x,lower.y);
            ResolveLobbyGrounding(LobbyArtwork.Find(LobbyThemeSelection.Id),visible,out var character,out _);
            return character;
        }

        void ResolveLobbyGrounding(LobbyArtwork artwork,Rect visible,out Rect character,out Rect background)
        {
            character=MenuRect(new Rect(158,322,224,230),552f/960);
            background=artwork!=null?artwork.Frame(visible):visible;
            float depth=114,back=0;
            if(artwork!=null&&artwork.Pedestal!=null)
            {
                var pedestal=artwork.PedestalFrame(Vector2.zero);
                var ground=artwork.PedestalGroundFrame(pedestal);
                depth=Mathf.Max(pedestal.yMax,ground.yMax);back=ground.yMin;
            }
            float maximum=LobbyFooterTop-208-18-depth-character.height;
            character.y=Mathf.Min(character.y,maximum);
            if(artwork==null||artwork.BackgroundFloorStart<=0)return;
            float minimum=background.yMin+background.height*artwork.BackgroundFloorStart-back-character.height;
            if(minimum>maximum)
            {
                // Short screens reveal the floor by translating the backdrop only.
                // Its lower uncovered strip stays behind the opaque navigation;
                // no zoom, character scaling or control displacement is required.
                float covered=Mathf.Max(0,background.yMax-LobbyFooterTop-2);
                float lift=Mathf.Min(minimum-maximum,covered);
                background.y-=lift;minimum-=lift;
            }
            character.y=Mathf.Min(maximum,Mathf.Max(character.y,minimum));
        }

        bool RenderLobbyPedestal(Vector2 feet)
        {
            var artwork = LobbyArtwork.Find(LobbyThemeSelection.Id);
            if (artwork == null || artwork.Pedestal == null) return false;
            var frame = artwork.PedestalFrame(feet);
            var ground = Panel(page,"Home pedestal ground shadow",artwork.PedestalGroundFrame(frame),Color.clear,false);
            ground.gameObject.AddComponent<LobbyPedestalContactShadow>();
            var target = Panel(page, "Home character pedestal", frame, Color.clear, false);
            var image = target.gameObject.AddComponent<Image>();
            image.sprite = artwork.Pedestal;
            image.type = UnityEngine.UI.Image.Type.Simple;
            image.preserveAspect = true;
            image.color = Color.white;
            image.raycastTarget = false;
            return true;
        }
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LobbyPedestalContactShadow : MaskableGraphic
    {
        protected override void Awake(){base.Awake();raycastTarget=false;}
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect=rectTransform.rect;
            const int segments=48;
            var shade=new Color(.025f,.020f,.035f,.56f);
            mesh.AddVert(rect.center,shade,Vector2.zero);
            for(int ring=0;ring<3;ring++)
            {
                float radius=ring==0?.80f:ring==1?.94f:1f;
                shade.a=ring==0?.53f:ring==1?.30f:0f;
                for(int i=0;i<segments;i++)
                {
                    float angle=i*Mathf.PI*2/segments;
                    mesh.AddVert(rect.center+new Vector2(Mathf.Cos(angle)*rect.width*.5f,
                        Mathf.Sin(angle)*rect.height*.5f)*radius,shade,Vector2.zero);
                }
            }
            for(int i=0;i<segments;i++)
            {
                int next=(i+1)%segments;
                mesh.AddTriangle(0,1+i,1+next);
                for(int ring=0;ring<2;ring++)
                {
                    int a=1+ring*segments+i,b=1+ring*segments+next;
                    mesh.AddTriangle(a,a+segments,b);mesh.AddTriangle(b,a+segments,b+segments);
                }
            }
        }
    }
}
