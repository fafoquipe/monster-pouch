#if !ERONYA_BOT_BETA
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        Canvas sessionNotice;
        bool SessionBlocksPlay()
        {
            if (!OnlineAuthorityTransport.SessionReplaced)
            {
                if (Application.isFocused && !applicationPaused)
                    OnlineAuthorityTransport.TickSession(Time.realtimeSinceStartup);
                return false;
            }
            if (sessionNotice != null || font == null) return true;
            CancelBoardPointer();
            CancelPendingBriefTap();
            if (Match != null) Match.enabled = false;
            if (online != null) online.enabled = false;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            var root = new GameObject("Account active elsewhere", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            sessionNotice = root.GetComponent<Canvas>();
            sessionNotice.renderMode = RenderMode.ScreenSpaceOverlay;
            sessionNotice.sortingOrder = 32760;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(540,960);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var shade = Panel((RectTransform)root.transform, "Session shield", new Rect(0,0,540,960),
                new Color32(9,20,34,247),true);
            shade.anchorMin = Vector2.zero; shade.anchorMax = Vector2.one;
            shade.offsetMin = shade.offsetMax = Vector2.zero;
            var card = Panel(shade,"Session notice",new Rect(0,0,486,310),new Color32(32,56,91,255),true);
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(.5f,.5f);
            card.anchoredPosition = Vector2.zero;
            var message = LobbyNumber(card, GameText.Spanish ? "Tu cuenta se abrió en otro dispositivo." :
                "Your account was opened on another device.",new Rect(22,20,442,135),28,LobbyPaper);
            message.horizontalOverflow = HorizontalWrapMode.Wrap;
            var refresh = LobbyButton(card,"Reload account",new Rect(35,180,416,92),() =>
            {
                var scene = SceneManager.GetActiveScene();
                if (!scene.IsValid() || scene.buildIndex < 0) return;
                OnlineAuthorityTransport.RequestReload();
                SceneManager.LoadScene(scene.buildIndex,LoadSceneMode.Single);
            },true,"UI_confirmar");
            Label(refresh,GameText.Spanish?"VOLVER A CARGAR":"RELOAD",new Rect(10,7,396,78),26,LobbyInk,FontStyle.Bold);
            return true;
        }
    }
}
#endif