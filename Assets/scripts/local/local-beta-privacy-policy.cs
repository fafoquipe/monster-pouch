#if ERONYA_BOT_BETA
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        const string BetaPolicySpanishResource = "MonsterPouch/Privacy/BetaPolicyEs";
        const string BetaPolicyEnglishResource = "MonsterPouch/Privacy/BetaPolicyEn";

        RectTransform CreateBetaSettingsBody(RectTransform box, float viewportHeight)
        {
            float contentHeight = 796;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DevelopmentAccountActive) contentHeight = 890;
#endif
            var paper = HudPlate(box, "Settings paper", new Rect(16,86,460,viewportHeight),
                new Color32(248,241,221,255),16);
            var viewport = HitArea(paper, "Settings scroll", new Rect(0,0,460,viewportHeight));
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Panel(viewport, "Settings content", new Rect(0,0,460,contentHeight), Color.clear, false);
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport; scroll.content = content;
            scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32;
            return content;
        }

        void ShowBetaSettingsPrivacyActions(RectTransform body)
        {
            float top = 636;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DevelopmentAccountActive) top = 730;
#endif
            BetaPrivacyAction(body, "Privacy policy", GameText.Spanish ? "POLÍTICA DE PRIVACIDAD" : "PRIVACY POLICY",
                new Rect(18,top,424,64), ShowBetaPrivacyPolicy);
            BetaPrivacyAction(body, "Ads privacy", GameText.Spanish ? "PRIVACIDAD DE ANUNCIOS" : "ADS PRIVACY",
                new Rect(18,top+78,424,64), ShowAdPrivacyOptions);
        }

        void BetaPrivacyAction(Transform parent, string name, string caption, Rect bounds, Action action)
        {
            SettingsAction(parent, name, caption, bounds, action);
            var text = parent.Find(name).GetComponentInChildren<Text>();
            text.font = font; text.supportRichText = false;
        }

        static string ReadBetaPrivacyPolicy(bool spanish)
        {
            var asset = Resources.Load<TextAsset>(spanish ? BetaPolicySpanishResource : BetaPolicyEnglishResource);
            if (asset == null || string.IsNullOrWhiteSpace(asset.text))
                return spanish ? "No se pudo cargar la política de privacidad. Vuelve a Ajustes e inténtalo de nuevo." :
                    "The privacy policy could not be loaded. Return to Settings and try again.";
            // Resources decodes the UTF-8 asset. Keep paragraphs and headings verbatim.
            return asset.text.TrimStart('\uFEFF');
        }

        void ShowBetaPrivacyPolicy() => ShowBetaPrivacyPolicyText(GameText.Spanish, ReadBetaPrivacyPolicy(GameText.Spanish));

        void ShowBetaPrivacyPolicyText(bool spanish, string policy)
        {
            var box = LobbyModal("Beta privacy policy", spanish ? "POLÍTICA DE PRIVACIDAD" : "PRIVACY POLICY",
                58,844,ShowSettings);
            var heading = box.GetComponentsInChildren<Text>().First(t => t.transform.parent == box);
            heading.name = "Privacy policy heading";
            heading.font = font; heading.fontSize = 24; heading.supportRichText = false;
            heading.resizeTextForBestFit = true; heading.resizeTextMinSize = 20; heading.resizeTextMaxSize = 24;
            box.GetComponentInChildren<Button>().name = "Close privacy policy";

            PolicyLanguageButton(box, "Privacy Spanish", "ESPAÑOL", new Rect(16,88,224,56), spanish, true);
            PolicyLanguageButton(box, "Privacy English", "ENGLISH", new Rect(252,88,224,56), !spanish, false);

            var paper = HudPlate(box, "Privacy policy paper", new Rect(16,156,460,560),
                new Color32(248,241,221,255),16);
            var viewport = HitArea(paper, "Privacy policy scroll", new Rect(14,14,432,532));
            viewport.gameObject.AddComponent<RectMask2D>();
            var text = LobbyNumber(viewport, "", new Rect(0,0,432,532),22,LobbyInk,TextAnchor.UpperLeft);
            text.name = "Privacy policy text";
            // Assign after Label/GameText.Resolve: policy copy is plain text, not UI translation input.
            text.text = policy ?? "";
            text.supportRichText = false; text.resizeTextForBestFit = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.rectTransform.sizeDelta = new Vector2(432,Mathf.Max(532,text.preferredHeight+12));
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport; scroll.content = text.rectTransform;
            scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32;
            scroll.verticalNormalizedPosition = 1;

            var back = LobbyButton(box,"Privacy policy back",new Rect(56,736,380,72),ShowSettings,true,"UI_volver");
            var backText = LobbyNumber(back,spanish ? "VOLVER A AJUSTES" : "BACK TO SETTINGS",
                new Rect(10,10,360,52),22,LobbyInk);
            backText.name = "Privacy policy back caption";
        }

        void PolicyLanguageButton(RectTransform box, string name, string caption, Rect bounds, bool selected, bool spanish)
        {
            var button = LobbyButton(box,name,bounds,()=>ShowBetaPrivacyPolicyText(spanish,ReadBetaPrivacyPolicy(spanish)),
                selected,"UI_tap_alterno");
            LobbyNumber(button,caption,new Rect(8,6,bounds.width-16,bounds.height-12),22,
                selected ? LobbyInk : LobbyPaper);
        }
    }
}
#endif
