using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local.Updates
{
    // A separate canvas stays readable above the supplied startup artwork and blocks input while updating.
    public sealed class ContentUpdateOverlay : MonoBehaviour
    {
        static ContentUpdateOverlay current;
        Text status, bytes;
        Image fill, backdrop;
        Button retry, local, install;
        RectTransform panel;

        public static void Show()
        {
            if (current != null) { current.gameObject.SetActive(true); current.Refresh(); return; }
            var root = new GameObject("Content update status", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(root);
            var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32760;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(540, 960);
            current = root.AddComponent<ContentUpdateOverlay>();
            current.Build(); ContentUpdateClient.Changed += current.Refresh; current.Refresh();
        }

        void Build()
        {
            backdrop = Box(transform, "Input shield", new Color(0, 0, 0, .7f));
            Stretch(backdrop.rectTransform);
            panel = Box(transform, "Update panel", new Color(.035f, .07f, .12f, 1)).rectTransform;
            panel.anchorMin = panel.anchorMax = new Vector2(.5f, .5f); panel.sizeDelta = new Vector2(500, 290);
            status = Label(panel, "Status", new Vector2(0, 65), new Vector2(460, 100), 22);
            bytes = Label(panel, "Bytes", new Vector2(0, -5), new Vector2(460, 35), 17);
            var track = Box(panel, "Progress", new Color(.13f, .19f, .25f));
            track.rectTransform.sizeDelta = new Vector2(460, 10); track.rectTransform.anchoredPosition = new Vector2(0, -33);
            fill = Box(track.transform, "Downloaded", new Color(.2f, .8f, .65f));
            Stretch(fill.rectTransform); fill.rectTransform.anchorMax = new Vector2(0, 1);
            retry = Action(panel, GameText.Spanish ? "REINTENTAR" : "RETRY", -154, async () => await ContentUpdateClient.RetryAsync());
            local = Action(panel, GameText.Spanish ? "CONTINUAR" : "CONTINUE", 0, () => { gameObject.SetActive(false); });
            install = Action(panel, GameText.Spanish ? "ACTUALIZAR" : "UPDATE", 154, ContentUpdateClient.OpenInstaller);
        }

        void Refresh()
        {
            bool busy = ContentUpdateClient.Busy;
            if (ContentUpdateClient.State == ContentUpdateState.Ready) { gameObject.SetActive(false); return; }
            gameObject.SetActive(true);
            status.text = ContentUpdateClient.Message;
            bytes.gameObject.SetActive(busy);
            fill.transform.parent.gameObject.SetActive(busy);
            bytes.text = busy ? (ContentUpdateClient.DownloadedBytes / 1048576d).ToString("0.0") + " / " +
                (ContentUpdateClient.TotalBytes / 1048576d).ToString("0.0") + " MB" : string.Empty;
            panel.sizeDelta = new Vector2(500, busy ? 290 : 250);
            status.rectTransform.anchoredPosition = new Vector2(0, busy ? 65 : 40);
            foreach (var action in new[] { retry, local, install })
            {
                var rect = (RectTransform)action.transform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, busy ? -95 : -65);
            }
            fill.rectTransform.anchorMax = new Vector2(ContentUpdateClient.TotalBytes > 0 ?
                Mathf.Clamp01((float)((double)ContentUpdateClient.DownloadedBytes / ContentUpdateClient.TotalBytes)) : 0, 1);
            retry.gameObject.SetActive(!busy && ContentUpdateClient.CanRetry);
            local.gameObject.SetActive(!busy);
            install.gameObject.SetActive(ContentUpdateClient.State == ContentUpdateState.AppRequired && ContentUpdateClient.CanOpenInstaller);
            backdrop.raycastTarget = true;
        }

        static Image Box(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>(); image.color = color; return image;
        }
        static void Stretch(RectTransform rect)
        { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        static Text Label(Transform parent, string name, Vector2 position, Vector2 size, int fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text)); go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize; text.color = Color.white; text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false; text.rectTransform.sizeDelta = size; text.rectTransform.anchoredPosition = position;
            return text;
        }
        static Button Action(Transform parent, string name, float x, UnityEngine.Events.UnityAction action)
        {
            var image = Box(parent, name, new Color(.12f, .28f, .35f));
            image.rectTransform.sizeDelta = new Vector2(146, 56); image.rectTransform.anchoredPosition = new Vector2(x, -95);
            var button = image.gameObject.AddComponent<Button>(); button.targetGraphic = image; button.onClick.AddListener(action);
            RetroButtonMotion.Attach(image.rectTransform,button,new Color(.12f,.28f,.35f),true);
            var caption=Label(image.transform,name,Vector2.zero,new Vector2(140,50),16);caption.text=name;
            caption.font=Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular")??caption.font;
            return button;
        }
        void OnDestroy() { ContentUpdateClient.Changed -= Refresh; if (current == this) current = null; }
    }
}
