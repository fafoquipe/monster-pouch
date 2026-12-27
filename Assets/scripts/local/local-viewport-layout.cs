using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        Camera sceneryCamera;
        Image screenBackdrop;
        float menuExtraHeight;
        Rect appliedSafeArea;
        Rect fittedPlayArea;
        RectTransform arenaMargins, leftMargin, rightMargin;
        static readonly Color32 ArenaMarginBlue = new Color32(22, 73, 133, 255);

        RectTransform modalScreenShield,modalScreenBackdrop;

        Rect LobbySafeCanvasBounds
        {
            get
            {
                Vector2 lower=ToCanvas(appliedSafeArea.min),upper=ToCanvas(appliedSafeArea.max);
                return Rect.MinMaxRect(lower.x,upper.y,upper.x,lower.y);
            }
        }

        Rect MenuTransitionClipBounds
        {
            get
            {
                Vector2 lower=ToCanvas(Vector2.zero),upper=ToCanvas(new Vector2(Screen.width,Screen.height));
                // Keep horizontal page clipping/gesture width unchanged, while
                // allowing safe-edge header/footer controls over the full height.
                return Rect.MinMaxRect(0,upper.y,CanvasRoot.rect.width,lower.y);
            }
        }

        void BuildEdgeToEdgeBackdrop()
        {
            // The centered portrait owns all artwork; unused display space stays neutral.
            var cameraObject=new GameObject("Full screen scenery",typeof(Camera));
            cameraObject.transform.SetParent(transform,false);
            sceneryCamera=cameraObject.GetComponent<Camera>();
            var background=Panel(fullCanvas,"Full screen menu background",new Rect(),PixelScenery.MarginColor,false);
            background.SetAsFirstSibling();background.anchorMin=Vector2.zero;background.anchorMax=Vector2.one;
            background.offsetMin=background.offsetMax=Vector2.zero;
            screenBackdrop=background.GetComponent<Image>();

            // Match the transition's independent, screen-space overlay. Its renderer
            // and raycaster then use the same physical pixel space on every display.
            var overlay = new GameObject("Arena side margins", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            overlay.transform.SetParent(transform, false);
            arenaMargins = (RectTransform)overlay.transform;
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.targetDisplay = fullCanvas.GetComponent<Canvas>().targetDisplay;
            canvas.sortingOrder = MapIrisTransition.CanvasOrder + 1;
            leftMargin = CreateArenaMargin("Left blue margin");
            rightMargin = CreateArenaMargin("Right blue margin");
        }

        RectTransform CreateArenaMargin(string label)
        {
            var rect = Panel(arenaMargins, label, new Rect(), ArenaMarginBlue, false);
            rect.GetComponent<Image>().raycastTarget = true;
            return rect;
        }

        static void SetMarginBounds(RectTransform margin, float left, float right)
        {
            margin.anchorMin = new Vector2(left, 0);
            margin.anchorMax = new Vector2(right, 1);
            margin.offsetMin = margin.offsetMax = Vector2.zero;
        }

        void ApplyViewportLayout(Rect safe)
        {
            // Resolve the old geometry before changing scale or safe-area placement.
            if(page!=null)StopMenuSlide();
            var screen=new Vector2(Screen.width,Screen.height);
            appliedSafeArea=PortraitViewport.NormalizeSafeArea(screen,safe);
            var viewport=PortraitViewport.Fit(screen,appliedSafeArea,out float scale);
            fittedPlayArea = viewport;
            canvasScaler.scaleFactor=scale;
            canvasScaler.GetComponent<Canvas>().scaleFactor=scale;
            CanvasRoot.anchoredPosition=(viewport.center-new Vector2(Screen.width*.5f,Screen.height*.5f))/scale;
            CanvasRoot.sizeDelta=new Vector2(540,960);
            GameCamera.rect=new Rect(viewport.x/Screen.width,viewport.y/Screen.height,viewport.width/Screen.width,viewport.height/Screen.height);
            // Preserve the board/central content composition. Lobby chrome uses
            // the safe screen bounds separately, without changing this viewport.
            menuExtraHeight=0;
            GameCamera.aspect=PortraitViewport.Width/PortraitViewport.Height;
            GameCamera.ResetProjectionMatrix();
            sceneryCamera.CopyFrom(GameCamera);
            Rect arena = PortraitViewport.ArenaPixels(screen, appliedSafeArea);
            sceneryCamera.rect = Rect.MinMaxRect(arena.xMin / screen.x, 0, arena.xMax / screen.x, 1);
            sceneryCamera.aspect = arena.width / arena.height;
            sceneryCamera.ResetProjectionMatrix();
            sceneryCamera.depth=GameCamera.depth-1;
            sceneryCamera.clearFlags=CameraClearFlags.SolidColor;
            sceneryCamera.backgroundColor=PixelScenery.MarginColor;
            sceneryCamera.cullingMask=GameCamera.cullingMask;
            sceneryCamera.orthographicSize=GameCamera.orthographicSize*Screen.height/viewport.height;
            var offset=(arena.center-viewport.center)*(2*GameCamera.orthographicSize/viewport.height);
            sceneryCamera.transform.SetPositionAndRotation(GameCamera.transform.position+new Vector3(offset.x,offset.y),GameCamera.transform.rotation);
            SetMarginBounds(leftMargin, 0, sceneryCamera.rect.xMin);
            SetMarginBounds(rightMargin, sceneryCamera.rect.xMax, 1);
            BoardVisualProjection.Connect(GameCamera, sceneryCamera);
            UpdateEdgeToEdgeVisibility();
            if(page!=null&&Match.Phase==MonsterPouch.Gameplay.Match.MatchPhase.Menu)rebuild=true;
            Canvas.ForceUpdateCanvases();
        }

        void UpdateEdgeToEdgeVisibility()
        {
            bool menu=Match.Phase==MonsterPouch.Gameplay.Match.MatchPhase.Menu;
            UpdatePlaygroundAperture(menu);
            screenBackdrop.gameObject.SetActive(menu);
            sceneryCamera.enabled=!menu;
            arenaMargins.gameObject.SetActive(!menu && (sceneryCamera.rect.xMin > 0 || sceneryCamera.rect.xMax < 1));
            if (mapTransition != null) mapTransition.SetViewport(menu ? new Rect(0, 0, 1, 1) : sceneryCamera.rect);
            if(menuSwipeSurface!=null)
            {
                menuSwipeSurface.gameObject.SetActive(menu);
                if(menu)
                {
                    Vector2 lower=ToCanvas(Vector2.zero),upper=ToCanvas(new Vector2(Screen.width,Screen.height));
                    SetRect(menuSwipeSurface,Rect.MinMaxRect(lower.x,upper.y,upper.x,lower.y));
                }
            }
        }

        void UpdatePlaygroundAperture(bool menu)
        {
            if (fittedPlayArea.height <= 0 || sceneryCamera == null) return;
            Rect area = fittedPlayArea;
            if (!menu && renderedArenaStyle == TableStyle.Default)
            {
                Rect outer = sceneryCamera.pixelRect;
                float centre = area.center.x;
                float half = Mathf.Min(centre - Mathf.Max(outer.xMin, appliedSafeArea.xMin),
                    Mathf.Min(outer.xMax, appliedSafeArea.xMax) - centre);
                area.xMin = centre - half;
                area.xMax = centre + half;
            }
            Rect normalized = new Rect(area.x / Screen.width, area.y / Screen.height,
                area.width / Screen.width, area.height / Screen.height);
            if (GameCamera.rect == normalized) return;
            GameCamera.rect = normalized;
            GameCamera.aspect = area.width / area.height;
            GameCamera.ResetProjectionMatrix();
            BoardVisualProjection.Connect(GameCamera, sceneryCamera);
        }

        Rect MenuRect(Rect rect,float anchor)
        {
            rect.y+=(anchor-.5f)*menuExtraHeight;
            return rect;
        }

        // Taller menus extend past the compact board layout. Modals must still
        // intercept touches over the entire physical display.
        void UpdateModalScreenShield()
        {
            if(modal==null)return;
            if(modalScreenBackdrop==null||modalScreenBackdrop.parent!=modal)
            {
                var original=modal.GetComponent<Image>();
                modalScreenBackdrop=Panel(modal,"Full screen modal shade",new Rect(),original!=null?original.color:Color.clear,false);
                modalScreenBackdrop.SetAsFirstSibling();if(original!=null)original.color=Color.clear;
            }
            // Coordinates relative to the stationary root keep this backdrop attached
            // to its page during a swipe, while covering tall phones edge to edge.
            Vector2 lower=ToCanvas(Vector2.zero),upper=ToCanvas(new Vector2(Screen.width,Screen.height));
            SetRect(modalScreenBackdrop,Rect.MinMaxRect(lower.x,upper.y,upper.x,lower.y));
            if(modalScreenShield==null||modalScreenShield.parent!=modal)
            {
                modalScreenShield=HitArea(modal,"Full screen modal touch shield",new Rect());
                modalScreenShield.SetAsFirstSibling();
            }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(modal,Vector2.zero,null,out var bottom);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(modal,new Vector2(Screen.width,Screen.height),null,out var top);
            modalScreenShield.anchorMin=modalScreenShield.anchorMax=modalScreenShield.pivot=Vector2.zero;
            modalScreenShield.anchoredPosition=bottom-modal.rect.min;
            modalScreenShield.sizeDelta=top-bottom;
        }

        Vector2 WorldToPortrait(Vector3 world)
        {
            return ToCanvas(GameCamera.WorldToScreenPoint(world));
        }
    }
}

