using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        static readonly Color ReadyGold = new Color32(255, 204, 67, 255);
        static readonly Color ReadyAqua = new Color32(77, 224, 224, 255);
        float readyAmount;
        Image readyFace;
        RectTransform readyFill;
        Text readyWord;
        Button readyButton;

        const float ReadyButtonHeight=48f;

        void RenderReadyButton(RectTransform tray,float height)
        {
            float faceHeight=height-4;
            readyButton = MatchButton(tray, "LISTO", new Rect(400, 3 + BankColumnOffset, 100, height),
                new Rect(0, 0, 100, faceHeight), ReadyGold, new Color32(68, 62, 47, 255),
                () => { CloseModal(); Match.ToggleReady(); }, out var face);
            // Server acknowledgement is a short input lock, not a third colour state.
            if (Match.AuthorityControlled)
            {
                var colors = readyButton.colors;
                colors.disabledColor = colors.normalColor;
                readyButton.colors = colors;
            }
            readyFace = face.GetComponent<Image>();
            readyWord = Label(face, GameText.Ready, new Rect(0, 0, 100, faceHeight), 21,
                new Color32(44, 52, 63, 255), FontStyle.Bold);
            readyFill = HudPlate(face, "Ready green fill", new Rect(72, (faceHeight-24)*.5f, 24, 24),
                new Color32(19, 134, 85, 255));
            readyFill.pivot = Vector2.one * .5f;
            readyFill.anchoredPosition = new Vector2(84, -faceHeight*.5f);
            var check = Label(readyFill, "✓", new Rect(0, -1, 24, 26), 18, Color.white, FontStyle.Bold);
            check.font = symbolFont;
            PaintReady();
        }

        void UpdateReadyMotion()
        {
            if (Match.Phase != MatchPhase.Preparation)
            {
                readyAmount = 0;
                return;
            }
            float next = Mathf.MoveTowards(readyAmount, Match.OnlineReady ? 1f : 0f, Time.unscaledDeltaTime / .24f);
            if (readyButton == null) return;
            if (readyAmount != next)
            {
                readyAmount = next;
                PaintReady();
            }
            readyButton.interactable = Match.CanTogglePreparationReady;
        }

        void PaintReady()
        {
            float eased = Mathf.SmoothStep(0, 1, readyAmount);
            readyFace.color = Color.Lerp(ReadyGold, ReadyAqua, eased);
            readyWord.rectTransform.anchoredPosition = Vector2.left * (12f * eased);
            float tail = eased - 1f;
            float pop = 1f + tail * tail * (2.45f * tail + 1.45f);
            readyFill.localScale = Vector3.one * pop;
            readyButton.interactable = Match.CanTogglePreparationReady;
        }
    }
}
