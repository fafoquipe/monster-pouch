using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace MonsterPouch.Local
{
    [DefaultExecutionOrder(-31500)]
    public sealed class ServiceStatusGate : MonoBehaviour
    {
        public ServiceStatusPolicy Model { get; private set; }
        public Func<bool> DeferForActiveMatch;
        public bool Blocking=>applies && Model!=null && !Deferred &&
            (Model.BlocksApplication(Now) || !Model.Verified && Model.Phase(Now)=="open" && play!=null && play.Model!=null && play.Model.KnownRequired);
        public bool CanEnter=>!applies || Model!=null && Model.CanEnter(Now);
        public bool EntryStillPermitted=>CanEnter && !suspended && (play==null||!play.Blocking);
        bool Deferred=>DeferForActiveMatch!=null && DeferForActiveMatch();
        static double Now=>Time.realtimeSinceStartupAsDouble;
        bool applies,suspended,entryPending;
        PlayUpdateGate play;
        GameObject surface,full,banner;
        Text message,bannerText;
        Button retry,bannerRetry;
        int installedCode;
        public void Initialize(IServiceStatusProvider provider,bool applies,PlayUpdateGate play,int installedCode)
        {
            this.applies=applies;this.play=play;this.installedCode=installedCode;
            ServiceEntryGuard.Current=this;
            Model=new ServiceStatusPolicy(provider);
            if(!applies)return;
            Build();play.SetPreflightBlocked(true);Model.Check(Now);Synchronize();
        }
        public void InitializeForPlayer(PlayUpdateGate play)
        {
            bool enabled=false;int code=0;IServiceStatusProvider provider=null;
#if UNITY_ANDROID && !UNITY_EDITOR
            enabled=PlayUpdateGateModel.Applies(true,Application.identifier);
            if(enabled)
            {
                try
                {
                    var asset=Resources.Load<TextAsset>("MonsterPouch/Updates/service-status");
                    var config=JsonUtility.FromJson<ServiceStatusClient.Config>(asset.text);
                    provider=new ServiceStatusClient(config.url);
                }
                catch{provider=null;}
                try
                {
                    using(var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using(var activity=player.GetStatic<AndroidJavaObject>("currentActivity"))
                    using(var manager=activity.Call<AndroidJavaObject>("getPackageManager"))
                    using(var info=manager.Call<AndroidJavaObject>("getPackageInfo",Application.identifier,0))code=info.Get<int>("versionCode");
                }
                catch{code=0;}
            }
#endif
            Initialize(provider,enabled,play,code);
        }
        public async Task<bool> WaitForStartupAsync()
        {
            while(this!=null && Blocking)await Task.Yield();
            return this!=null;
        }
        public async Task<bool> VerifyEntryAsync()
        {
            if(!applies)return true;
            if(entryPending||suspended||Deferred)return false;
            entryPending=true;
            try
            {
                Model.Check(Now);Synchronize();
                while(this!=null && Model.Checking)await Task.Yield();
                if(this==null||!CanEnter)return false;
                // Always refresh Play before a new entry, after the maintenance check.
                play.Model.Check(Now);Synchronize();
                if(!await play.WaitForEntryAsync())return false;
                return this!=null && CanEnter && !suspended;
            }
            finally{entryPending=false;}
        }
        void Update(){if(!applies||suspended)return;Model.Tick(Now);Synchronize();}
        void OnApplicationPause(bool paused)
        {
            if(!applies)return;suspended=paused;
            if(paused)Model.Suspend();else Model.Check(Now);
            Synchronize();
        }
        void OnDestroy(){Model?.Suspend();if(ServiceEntryGuard.Current==this)ServiceEntryGuard.Current=null;}
        public void Retry(){if(!applies||suspended)return;Model.Check(Now);Synchronize();}
        void Synchronize()
        {
            if(!applies)return;
            var phase=Model.Phase(Now);
            // A normal refresh must not suspend an already validated Play session.
            // CanEnter remains false until this status query itself succeeds.
            bool quiet=phase=="open" && Model.Checking && !suspended && !play.PreflightBlocked &&
                play.Model!=null && play.Model.State==PlayUpdateGateState.Allowed && !play.Model.KnownRequired;
            bool hold=phase!="open"||(!Model.Verified&&!quiet);
            // Only an explicit draining status waives Play for lobby access.
            // A cached-open response while rechecking must not release a pending UPDATE wait.
            bool allowLobby=Model.Snapshot!=null&&phase=="draining";
            if(Model.Snapshot!=null)play.Model?.SetMinimumRequired(installedCode<Model.Snapshot.minimumAndroidVersionCode);
            play.SetPreflightBlocked(hold,allowLobby);
            bool deferred=Deferred;
            bool block=Blocking && (!Model.Checking || phase=="maintenance");
            bool notice=!block && !deferred && (phase=="draining" || Model.Failed);
            if(full.activeSelf!=block)full.SetActive(block);
            if(banner.activeSelf!=notice)banner.SetActive(notice);
            if(!block && !notice)return;
            bool es=GameText.Spanish;
            if(block)
            {
                message.text=phase=="maintenance"?(es?"Estamos en mantenimiento.\nVuelve a intentarlo en unos minutos.":"We are under maintenance.\nPlease try again in a few minutes."):
                    (es?"No se pudo comprobar la disponibilidad. Comprueba tu conexión a Internet.":"Availability could not be checked. Check your Internet connection.");
                retry.interactable=!Model.Checking;
                if(EventSystem.current!=null&&EventSystem.current.currentSelectedGameObject!=retry.gameObject)
                    EventSystem.current.SetSelectedGameObject(retry.gameObject);
                return;
            }
            long seconds=(Model.RemainingMs(Now)+999)/1000;
            bannerText.text=phase=="draining"?(es?"Mantenimiento en ":"Maintenance in ")+seconds/60+":"+(seconds%60).ToString("00"):
                (es?"Sin conexión. Vuelve a intentarlo.":"Offline. Please try again.");
            if(bannerRetry.gameObject.activeSelf!=Model.Failed)bannerRetry.gameObject.SetActive(Model.Failed);
        }
        void Build()
        {
            surface=new GameObject("Service availability",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));surface.transform.SetParent(transform,false);
            var canvas=surface.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=32766;
            var scale=surface.GetComponent<CanvasScaler>();scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scale.referenceResolution=new Vector2(540,960);scale.matchWidthOrHeight=.5f;
            full=Box(surface.transform,"Maintenance input shield",Vector2.zero,Vector2.one,new Color32(12,28,40,255),true).gameObject;
            message=Label(full.transform,"Maintenance message",new Vector2(.08f,.4f),new Vector2(.92f,.72f),28);
            retry=Action(full.transform,"Retry",new Vector2(.10f,.23f),new Vector2(.90f,.33f),GameText.Spanish?"REINTENTAR":"RETRY");
            banner=Box(surface.transform,"Maintenance notice",new Vector2(.02f,.80f),new Vector2(.98f,.92f),new Color32(12,28,40,245),false).gameObject;
            bannerText=Label(banner.transform,"Notice",new Vector2(.02f,.25f),new Vector2(.98f,.95f),19);
            bannerRetry=Action(banner.transform,"Retry",new Vector2(.25f,.02f),new Vector2(.75f,.32f),GameText.Spanish?"REINTENTAR":"RETRY");
        }
        Button Action(Transform parent,string name,Vector2 min,Vector2 max,string text)
        {
            var image=Box(parent,name,min,max,new Color32(255,202,84,255),true);var button=image.gameObject.AddComponent<Button>();button.targetGraphic=image;
            button.onClick.AddListener(Retry);button.navigation=new Navigation{mode=Navigation.Mode.None};
            var label=Label(image.transform,"Label",Vector2.zero,Vector2.one,24);label.text=text;label.color=new Color32(12,28,40,255);
            RetroButtonMotion.Attach(image.rectTransform,button,image.color,true);return button;
        }
        static Image Box(Transform parent,string name,Vector2 min,Vector2 max,Color color,bool raycast)
        {
            var rect=NewRect(parent,name,min,max);var image=rect.gameObject.AddComponent<Image>();image.color=color;image.raycastTarget=raycast;return image;
        }
        static RectTransform NewRect(Transform parent,string name,Vector2 min,Vector2 max)
        {
            var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();rect.SetParent(parent,false);rect.anchorMin=min;rect.anchorMax=max;rect.offsetMin=rect.offsetMax=Vector2.zero;return rect;
        }
        static Text Label(Transform parent,string name,Vector2 min,Vector2 max,int size)
        {
            var label=NewRect(parent,name,min,max).gameObject.AddComponent<Text>();label.font=Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular")??Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize=size;label.color=Color.white;label.alignment=TextAnchor.MiddleCenter;label.raycastTarget=false;return label;
        }
    }
}
