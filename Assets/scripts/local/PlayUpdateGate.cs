using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    [DefaultExecutionOrder(-31000)]
    public sealed class PlayUpdateGate : MonoBehaviour
    {
        public PlayUpdateGateModel Model { get; private set; }
        public Func<bool> DeferForActiveMatch;
        public bool PreflightBlocked { get; private set; }
        bool preflightAllowsEntry;
        public bool Blocking => (PreflightBlocked ? !preflightAllowsEntry : Model!=null && Model.Blocking) && !Deferred;
        bool Deferred => DeferForActiveMatch!=null && DeferForActiveMatch();
        GameObject surface;
        Image backdrop;
        Text message,caption;
        Button button,storeButton;
        RectTransform safe;
        bool suspended,wasDeferred,visible;
        // The maintenance coordinator may hold this before Initialize, then release it.
        // No Play query or prompt is launched while the higher-priority gate is held.
        public void SetPreflightBlocked(bool blocked,bool allowEntry=false)
        {
            preflightAllowsEntry=allowEntry;
            if(PreflightBlocked==blocked){Refresh();return;}
            PreflightBlocked=blocked;
            if(blocked)Model?.Suspend();
            else if(Model!=null&&!suspended&&!Deferred)Model.Check(Time.realtimeSinceStartupAsDouble,resume:true);
            Refresh();
        }
        public async System.Threading.Tasks.Task<bool> WaitForEntryAsync()
        {
            while(this!=null && Blocking)await System.Threading.Tasks.Task.Yield();
            return this!=null;
        }
        public void Initialize(IPlayUpdateProvider provider,bool applies)
        {
            if(Model!=null)throw new InvalidOperationException("Update gate already initialized");
            Model=new PlayUpdateGateModel(provider,applies);
            if(applies){BuildSurface();if(!PreflightBlocked)Model.Check(Time.realtimeSinceStartupAsDouble,resume:true);Refresh();}
        }
        public void InitializeForPlayer()
        {
            bool applies=false;
            IPlayUpdateProvider provider=null;
#if UNITY_ANDROID && !UNITY_EDITOR
            applies=PlayUpdateGateModel.Applies(true,Application.identifier);
            if(applies)
            {
                // Constructor failures are represented as query failures, never a release bypass.
                try{provider=new GooglePlayUpdateProvider();}catch{provider=null;}
            }
#endif
            Initialize(provider,applies);
        }
        void Update()
        {
            if(Model==null)return;
            if(PreflightBlocked){wasDeferred=Deferred;Refresh();return;}
            bool deferred=Deferred;
            // Leaving an uninterrupted match is not an Android resume. A suspended
            // or mandatory check still has to finish before a new admission.
            if(wasDeferred&&!deferred&&!suspended && Model.State!=PlayUpdateGateState.Allowed)
                Model.Check(Time.realtimeSinceStartupAsDouble,resume:true);
            wasDeferred=deferred;
            if(!suspended)Model.Tick(Time.realtimeSinceStartupAsDouble);
            Refresh();
        }
        void OnApplicationPause(bool paused)
        {
            if(Model==null)return;
            suspended=paused;
            if(paused)Model.Suspend();
            else if(!PreflightBlocked&&!Deferred)Model.Check(Time.realtimeSinceStartupAsDouble,resume:true);
            Refresh();
        }
        void Refresh()
        {
            if(surface==null)return;
            bool show=Blocking&&!PreflightBlocked;
            if(surface.activeSelf!=show)surface.SetActive(show);
            if(!show){visible=false;return;}
            bool es=GameText.Spanish;
            var state=Model.State;
            // Keep the input shield while loading. Only an actionable update
            // or failure should ever paint over the game's loading illustration.
            bool checking=state==PlayUpdateGateState.Checking;
            if(safe.gameObject.activeSelf==checking)safe.gameObject.SetActive(!checking);
            backdrop.color=checking?Color.clear:new Color32(12,28,40,255);
            if(checking){visible=false;return;}
            message.text=state==PlayUpdateGateState.Updating ? (es?"Completa la actualización en Google Play para continuar.":"Complete the Google Play update to continue.") :
                state==PlayUpdateGateState.Error ? (es?"No se pudo completar la comprobación o actualización. Comprueba tu conexión a Internet y vuelve a intentarlo.":"The check or update could not be completed. Check your Internet connection and try again.") :
                (es?"Hay una nueva versión disponible. Actualiza Monsters of Eronya para continuar.":"A new version is available. Update Monsters of Eronya to continue.");
            caption.text=state==PlayUpdateGateState.Required?(es?"ACTUALIZAR":"UPDATE"):(es?"REINTENTAR":"RETRY");
            button.interactable=Model.CanPress;
            storeButton.gameObject.SetActive(Model.MinimumRequired && (Model.ImmediateUnavailable || state==PlayUpdateGateState.Error) && !Model.QueryPending && !Model.NativeFlowPending);
            if(EventSystem.current!=null && (!visible || EventSystem.current.currentSelectedGameObject!=button.gameObject))
                EventSystem.current.SetSelectedGameObject(button.gameObject);
            visible=true;
            var area=Screen.safeArea;
            if(Screen.width>0&&Screen.height>0&&area.width>0&&area.height>0)
            {safe.anchorMin=new Vector2(area.xMin/Screen.width,area.yMin/Screen.height);safe.anchorMax=new Vector2(area.xMax/Screen.width,area.yMax/Screen.height);}
        }
        void BuildSurface()
        {
            surface=new GameObject("Google Play required update",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            surface.transform.SetParent(transform,false);
            var canvas=surface.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=32767;
            var scaler=surface.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(540,960);scaler.matchWidthOrHeight=.5f;
            var back=Rect(surface.transform,"Background",Vector2.zero,Vector2.one);backdrop=back.gameObject.AddComponent<Image>();backdrop.color=Color.clear;
            safe=Rect(back,"Safe area",Vector2.zero,Vector2.one);
            var title=Label(safe,"Title",new Vector2(.08f,.65f),new Vector2(.92f,.80f),38);
            title.text=GameText.Spanish?"ACTUALIZAR":"UPDATE";
            message=Label(safe,"Message",new Vector2(.09f,.39f),new Vector2(.91f,.65f),25);
            var rect=Rect(safe,"Update",new Vector2(.10f,.23f),new Vector2(.90f,.33f));
            var image=rect.gameObject.AddComponent<Image>();image.color=new Color32(255,202,84,255);
            button=rect.gameObject.AddComponent<Button>();button.targetGraphic=image;button.onClick.AddListener(()=>{Model.Press(Time.realtimeSinceStartupAsDouble);Refresh();});
            button.navigation=new Navigation{mode=Navigation.Mode.None};
            RetroButtonMotion.Attach(rect,button,image.color,true);
            caption=Label(rect,"Label",Vector2.zero,Vector2.one,29);caption.color=new Color32(12,28,40,255);
            var store=Rect(safe,"Official Google Play listing",new Vector2(.10f,.10f),new Vector2(.90f,.19f));
            var storeImage=store.gameObject.AddComponent<Image>();storeImage.color=new Color32(46,89,104,255);
            storeButton=store.gameObject.AddComponent<Button>();storeButton.targetGraphic=storeImage;storeButton.navigation=new Navigation{mode=Navigation.Mode.None};
            storeButton.onClick.AddListener(()=>Application.OpenURL("market://details?id="+PlayUpdateGateModel.ProductionPackage));
            Label(store,"Label",Vector2.zero,Vector2.one,23).text=GameText.Spanish?"ABRIR GOOGLE PLAY":"OPEN GOOGLE PLAY";
            var events=FindFirstObjectByType<EventSystem>();
            if(events==null)new GameObject("EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
            else if(events.GetComponent<BaseInputModule>()==null)events.gameObject.AddComponent<InputSystemUIInputModule>();
        }
        static RectTransform Rect(Transform parent,string name,Vector2 min,Vector2 max)
        {
            var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();rect.SetParent(parent,false);
            rect.anchorMin=min;rect.anchorMax=max;rect.offsetMin=rect.offsetMax=Vector2.zero;return rect;
        }
        static Text Label(Transform parent,string name,Vector2 min,Vector2 max,int size)
        {
            var label=Rect(parent,name,min,max).gameObject.AddComponent<Text>();
            label.font=Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular")??Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize=size;label.alignment=TextAnchor.MiddleCenter;label.color=Color.white;label.raycastTarget=false;return label;
        }
    }
}
