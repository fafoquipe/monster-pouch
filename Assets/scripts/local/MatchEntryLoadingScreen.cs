using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace MonsterPouch.Local
{
    // One match-entry surface, shared by search and admission. No gameplay clock ownership.
    public sealed class MatchEntryLoadingScreen : MonoBehaviour
    {
        public static MatchEntryLoadingScreen Current {get;private set;}
        public static bool IsBlocking=>Current!=null&&Current.isActiveAndEnabled&&!Current.fading;
        public const float OfflineMinimumVisibleSeconds=.7f;
        public const float OfflineFadeSeconds=.2f;
        Text status,elapsed,cancelLabel;
        RectTransform art,label,plate,timer;
        Button cancelButton;
        CanvasGroup group;
        Sprite sprite;
        Vector2Int size;
        Rect safeArea;
        EventSystem events;
        bool navigation,waiting,fading,cancelRequested;
        Action cancelAction;
        double shownAt,fadeAt;
        int readyFrame,elapsedSecond=-1;
        public event Action PreparedViewPresented;
        public string StatusText=>status!=null?status.text:"";
        public bool IsFading=>fading;
        public bool CanCancel=>cancelAction!=null&&!cancelRequested&&!fading;
        public static MatchEntryLoadingScreen Show(string message,Action onCancel=null,bool showElapsed=false)
        {
            var screen=Current;
            if(screen==null)
            {
                var root=new GameObject("Match entry loading",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster),typeof(CanvasGroup));
                var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=31990;
                root.GetComponent<CanvasScaler>().uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;
                screen=root.AddComponent<MatchEntryLoadingScreen>();Current=screen;screen.group=root.GetComponent<CanvasGroup>();
                screen.shownAt=Time.realtimeSinceStartupAsDouble;
                var background=Image(root.transform,"Match loading background");background.color=new Color32(11,30,29,255);
                background.rectTransform.anchorMin=Vector2.zero;background.rectTransform.anchorMax=Vector2.one;
                background.rectTransform.offsetMin=background.rectTransform.offsetMax=Vector2.zero;background.raycastTarget=true;
                var image=Image(root.transform,"Match loading artwork");screen.sprite=Resources.Load<Sprite>(LoadingArtworkScreen.ResourcePath);
                image.sprite=screen.sprite;image.preserveAspect=true;screen.art=image.rectTransform;
                screen.art.anchorMin=screen.art.anchorMax=screen.art.pivot=Vector2.zero;
                var plate=Image(root.transform,"Match loading status plate");plate.color=new Color32(10,26,30,226);screen.plate=plate.rectTransform;
                screen.status=Label(root.transform,"Match loading status",Color.white);screen.label=screen.status.rectTransform;
                screen.elapsed=Label(root.transform,"Match loading elapsed",new Color32(228,202,143,255));screen.timer=screen.elapsed.rectTransform;
                var button=Image(root.transform,"Cancel match search");button.color=new Color32(238,199,107,255);button.raycastTarget=true;
                screen.cancelButton=button.gameObject.AddComponent<Button>();screen.cancelButton.targetGraphic=button;
                screen.cancelButton.navigation=new Navigation{mode=Navigation.Mode.None};
                screen.cancelButton.onClick.AddListener(screen.RequestCancellation);
                screen.cancelLabel=Label(button.transform,"Cancel search label",new Color32(22,38,42,255));
                var rect=screen.cancelLabel.rectTransform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
            }
            // A fresh status/reconnection can supersede a pending fade without another canvas/group.
            screen.fading=false;screen.group.alpha=1;screen.group.blocksRaycasts=true;
            screen.waiting=showElapsed;screen.elapsedSecond=-1;
            screen.SetStatus(message);screen.SetCancellation(onCancel);screen.Layout();screen.BlockNavigation();return screen;
        }
        static Image Image(Transform parent,string name)
        {
            var child=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));child.transform.SetParent(parent,false);
            var image=child.GetComponent<Image>();image.raycastTarget=false;return image;
        }
        static Text Label(Transform parent,string name,Color color)
        {
            var child=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer),typeof(Text));child.transform.SetParent(parent,false);
            var text=child.GetComponent<Text>();text.font=Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold")??Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.alignment=TextAnchor.MiddleCenter;text.color=color;text.raycastTarget=false;text.supportRichText=false;
            var outline=child.AddComponent<Outline>();outline.effectColor=new Color(0,0,0,.65f);outline.effectDistance=new Vector2(1,-1);return text;
        }
        public void SetCancellation(Action action)
        {
            cancelAction=action;cancelRequested=false;
            cancelButton.gameObject.SetActive(action!=null);cancelButton.interactable=action!=null;
            cancelLabel.text=GameText.Spanish?"CANCELAR":"CANCEL";
        }
        public void RequestCancellation()
        {
            if(!CanCancel)return;
            cancelRequested=true;cancelButton.interactable=false;
            SetStatus(GameText.Spanish?"Confirmando cancelación…":"Confirming cancellation…");
            cancelAction?.Invoke();
        }
        // Called only after a real prepared view/verified recovery. Never delays server ready/ACK.
        public void BeginFadeToPreparedMatch()
        {
            if(fading||Current!=this||!isActiveAndEnabled)return;
            fading=true;readyFrame=Time.frameCount;fadeAt=-1;
            SetCancellation(null);
            // The new preparation remains interactive while the artwork fades out.
            group.blocksRaycasts=false;
            RestoreNavigation();
        }
        public IEnumerator FadeToPreparedMatch()
        {
            BeginFadeToPreparedMatch();
            while(this!=null&&Current==this&&isActiveAndEnabled&&fading)yield return null;
        }
        public void SetStatus(string message){if(status!=null)status.text=message;}
        void Layout()
        {
            size=new Vector2Int(Screen.width,Screen.height);safeArea=Screen.safeArea;
            var fit=LoadingArtworkScreen.CoverArtwork(size,sprite!=null?sprite.rect.size:new Vector2(540,960));
            art.anchoredPosition=fit.position;art.sizeDelta=fit.size;
            var safe=safeArea.width>0&&safeArea.height>0?safeArea:new Rect(0,0,size.x,size.y);float unit=Mathf.Min(safe.width,safe.height);
            float bottom=safe.yMin+unit*.035f;
            Place(plate,new Vector2(safe.center.x,bottom+unit*.21f),new Vector2(safe.width*.9f,unit*.42f));
            Place(label,new Vector2(safe.center.x,bottom+unit*.30f),new Vector2(safe.width*.84f,unit*.20f));
            Place(timer,new Vector2(safe.center.x,bottom+unit*.17f),new Vector2(safe.width*.84f,unit*.055f));
            Place(cancelButton.GetComponent<RectTransform>(),new Vector2(safe.center.x,bottom+unit*.068f),new Vector2(Mathf.Min(safe.width*.68f,unit*.68f),Mathf.Max(44,unit*.105f)));
            status.fontSize=Mathf.Max(14,Mathf.RoundToInt(unit*.043f));elapsed.fontSize=Mathf.Max(12,Mathf.RoundToInt(unit*.03f));cancelLabel.fontSize=Mathf.Max(14,Mathf.RoundToInt(unit*.038f));
            elapsed.gameObject.SetActive(waiting);
        }
        static void Place(RectTransform rect,Vector2 center,Vector2 dimensions)
        {rect.anchorMin=rect.anchorMax=Vector2.zero;rect.pivot=new Vector2(.5f,.5f);rect.anchoredPosition=center;rect.sizeDelta=dimensions;}
        void BlockNavigation()
        {
            if(events==EventSystem.current)return;
            if(events!=null)events.sendNavigationEvents=navigation;
            events=EventSystem.current;if(events==null)return;navigation=events.sendNavigationEvents;events.sendNavigationEvents=false;
        }
        void RestoreNavigation()
        {if(events!=null)events.sendNavigationEvents=navigation;events=null;}
        void Update()
        {
            // Pointer clicks work with sendNavigationEvents=false; Back/Escape is handled here.
            if(CanCancel&&(Keyboard.current?.escapeKey.wasPressedThisFrame==true||Gamepad.current?.buttonEast.wasPressedThisFrame==true))RequestCancellation();
        }
        void LateUpdate()
        {
            if(!fading)BlockNavigation();
            if(size.x!=Screen.width||size.y!=Screen.height||safeArea!=Screen.safeArea)Layout();
            if(waiting)
            {
                int second=(int)Math.Max(0,Time.realtimeSinceStartupAsDouble-shownAt);
                if(second!=elapsedSecond){elapsedSecond=second;elapsed.text=(second/60).ToString("00")+":"+(second%60).ToString("00");}
            }
            if(!fading||Time.frameCount<=readyFrame)return;
            if(fadeAt<0)fadeAt=Time.realtimeSinceStartupAsDouble;
            float progress=(float)((Time.realtimeSinceStartupAsDouble-fadeAt)/OfflineFadeSeconds);
            group.alpha=1-Mathf.SmoothStep(0,1,progress);
            if(progress>=1)
            {
                var presented=PreparedViewPresented;PreparedViewPresented=null;
                try{presented?.Invoke();}catch{} // Timing observers do not own the transition.
                Dismiss();
            }
        }
        public void Dismiss(){if(Current==this)Current=null;gameObject.SetActive(false);Destroy(gameObject);}
        void OnDisable()
        {
            fading=false;cancelAction=null;PreparedViewPresented=null;
            RestoreNavigation();if(Current==this)Current=null;
        }
    }
}
