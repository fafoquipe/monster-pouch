using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed class BriefFigureLight : MonoBehaviour
    {
        const float Rise = .075f, Fall = .34f;
        static Material lightMaterial;
        Graphic drawing;
        Material originalMaterial;
        Color originalColor;
        float elapsed;
        public bool IsPlaying { get; private set; }

        public void Play(Graphic graphic)
        {
            if (lightMaterial == null)
            {
                var shader = Resources.Load<Shader>("MonsterPouch/UI/BriefFigureLight");
                if (shader == null || !shader.isSupported) return;
                lightMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (!IsPlaying)
            {
                drawing = graphic;
                originalMaterial = drawing.material;
                originalColor = drawing.color;
                drawing.material = lightMaterial;
            }
            elapsed = 0;
            IsPlaying = enabled = true;
            Tint(.28f);
        }

        void Update()
        {
            if (!IsPlaying) return;
            elapsed += Time.unscaledDeltaTime;
            if (elapsed >= Rise + Fall) { enabled = false; return; }
            float amount = elapsed < Rise ? Mathf.SmoothStep(.28f,.82f,elapsed / Rise)
                                          : Mathf.SmoothStep(.82f,0,(elapsed - Rise) / Fall);
            Tint(amount);
        }

        void Tint(float amount)
        {
            // The shared shader reads the red channel as the per-figure light intensity.
            drawing.color = new Color(amount, 1, 1, originalColor.a);
        }

        void OnDisable()
        {
            if (!IsPlaying) return;
            IsPlaying = false;
            if (drawing == null) return;
            drawing.material = originalMaterial;
            drawing.color = originalColor;
        }
    }

    public sealed partial class LocalGameUI
    {
        partial void OnBriefOccupantChanged(RectTransform slot, string id)
        {
            Graphic drawing = slot.GetComponentInChildren<LobbyFrameGraphic>();
            if (drawing == null || !drawing.isActiveAndEnabled)
            {
                var artRoot = slot.Find("Art");
                drawing = artRoot != null ? artRoot.GetComponent<Image>() : null;
            }
            if (drawing == null || !drawing.isActiveAndEnabled) return;
            var light = drawing.GetComponent<BriefFigureLight>() ?? drawing.gameObject.AddComponent<BriefFigureLight>();
            light.Play(drawing);
        }
    }
}
