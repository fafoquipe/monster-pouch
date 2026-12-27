using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Presentation only: its owner retains the comparison clock.
    [RequireComponent(typeof(Image))]
    public sealed class TiebreakBannerArtwork : MonoBehaviour
    {
        public const string ResourcePath = "MonsterPouch/UI/Lobby/TiebreakBoard";
        public void Configure(Text caption)
        {
            var image = GetComponent<Image>();
            image.sprite = Resources.Load<Sprite>(ResourcePath);
            image.color = Color.white;
            image.preserveAspect = true;
            image.raycastTarget = false;
            image.enabled = image.sprite != null;
            if (caption == null) return;
            var rect = caption.rectTransform;
            rect.anchorMin = new Vector2(.16f, .25f);
            rect.anchorMax = new Vector2(.84f, .67f);
            rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            caption.alignment = TextAnchor.MiddleCenter;
            caption.alignByGeometry = true;
            caption.resizeTextForBestFit = true;
            caption.resizeTextMinSize = 19;
            caption.resizeTextMaxSize = 40;
            caption.horizontalOverflow = HorizontalWrapMode.Wrap;
            caption.verticalOverflow = VerticalWrapMode.Truncate;
            caption.supportRichText = false;
            caption.raycastTarget = false;
            var outline = caption.GetComponent<Outline>() ?? caption.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color32(6, 29, 37, 230);
            outline.effectDistance = new Vector2(1, -1);
        }
    }
}
