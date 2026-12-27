using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class LobbyModalFrost : MonoBehaviour
    {
        static readonly int Axis = Shader.PropertyToID("_BlurAxis");
        CanvasGroup group;
        RawImage background;
        Material blur;
        RenderTexture frozen;
        Coroutine capture;
        Vector2Int screen;
        int requestedFrame;
        float fade;

        internal static void Attach(RectTransform modal)
        {
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var shader = Resources.Load<Shader>("MonsterPouch/UI/LobbyBackdropBlur");
            if (shader == null || !shader.isSupported) return;
            var frost = modal.gameObject.AddComponent<LobbyModalFrost>();
            frost.blur = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            frost.group = modal.GetComponent<CanvasGroup>();
            var child = new GameObject("Fondo difuminado", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            child.transform.SetParent(modal, false);
            child.transform.SetAsFirstSibling();
            frost.background = child.GetComponent<RawImage>();
            frost.background.raycastTarget = false;
            frost.background.color = new Color(.66f, .73f, .78f, 1);
            frost.BeginCapture();
        }

        void BeginCapture()
        {
            // Inactive panels are prepared before display; OnEnable starts their capture.
            if (!isActiveAndEnabled) return;
            screen = new Vector2Int(Mathf.Max(1,Screen.width), Mathf.Max(1,Screen.height));
            requestedFrame = Time.frameCount;
            fade = 0;
            group.alpha = 0;
            background.enabled = false;
            capture = StartCoroutine(CaptureBehindPanel());
        }

        IEnumerator CaptureBehindPanel()
        {
            // The lobby uses ScreenSpaceOverlay. At end of frame the screen includes its
            // scenery, figures and controls, while this modal is still transparent.
            yield return new WaitForEndOfFrame();
            RenderTexture full = null, low = null, horizontal = null;
            var previous = RenderTexture.active;
            try
            {
                float scale = Mathf.Min(1f, 140f / Mathf.Min(screen.x,screen.y), 512f / Mathf.Max(screen.x,screen.y));
                int width = Mathf.Max(1,Mathf.RoundToInt(screen.x*scale));
                int height = Mathf.Max(1,Mathf.RoundToInt(screen.y*scale));
                full = Temporary(screen.x, screen.y);
                low = Temporary(width, height);
                horizontal = Temporary(width, height);
                ReleaseFrozen();
                frozen = Temporary(width, height);
                ScreenCapture.CaptureScreenshotIntoRenderTexture(full);
                Graphics.Blit(full, low);
                blur.SetVector(Axis,new Vector4(2f/width,0,0,0));
                Graphics.Blit(low,horizontal,blur);
                blur.SetVector(Axis,new Vector4(0,2f/height,0,0));
                Graphics.Blit(horizontal,frozen,blur);
                var panel = (RectTransform)transform;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(panel, Vector2.zero, null, out var min);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(panel, screen, null, out var max);
                var rect = background.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
                rect.anchoredPosition = min - panel.rect.min;
                rect.sizeDelta = max - min;
                background.texture = frozen;
                background.enabled = true;
            }
            finally
            {
                RenderTexture.active = previous;
                if (full != null) RenderTexture.ReleaseTemporary(full);
                if (low != null) RenderTexture.ReleaseTemporary(low);
                if (horizontal != null) RenderTexture.ReleaseTemporary(horizontal);
                capture = null;
            }
        }

        static RenderTexture Temporary(int width,int height)
        {
            var rt = RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32);
            rt.filterMode = FilterMode.Bilinear;
            rt.wrapMode = TextureWrapMode.Clamp;
            return rt;
        }

        void LateUpdate()
        {
            if (capture != null)
            {
                // A backgrounded Game View may never present the requested frame.
                if (Time.frameCount - requestedFrame <= 3) return;
                StopCoroutine(capture);
                capture = null;
            }
            if (Screen.width != screen.x || Screen.height != screen.y) { BeginCapture(); return; }
            if (fade >= 1) return;
            fade = Mathf.Min(1, fade + Time.unscaledDeltaTime / .19f);
            group.alpha = Mathf.SmoothStep(0, 1, fade);
        }

        void ReleaseFrozen()
        {
            if (background != null) background.texture = null;
            if (frozen == null) return;
            RenderTexture.ReleaseTemporary(frozen);
            frozen = null;
        }

        void OnEnable() { if (background != null) BeginCapture(); }
        void OnDisable()
        {
            if (capture != null) { StopCoroutine(capture); capture = null; }
            if (group != null) group.alpha = 1;
            ReleaseFrozen();
        }
        void OnDestroy() { if (blur != null) Destroy(blur); }
    }
}
