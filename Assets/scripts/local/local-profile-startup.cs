using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        GameObject profileStartupSurface;
        bool profileStartupRetrying;
        bool playerStartupContinued;
        bool ProfileReadyForStartup => guestProfile!=null&&guestProfileStore!=null&&guestProfileError==null;

        // Also usable by the Google selection gate with its own retry callback. This
        // screen has no dependency on Match, menu, progression, decks or online state.
        void ShowProfileStartupFailure(Action retry)
        {
            if(profileStartupSurface!=null)Destroy(profileStartupSurface);
            LoadingArtworkScreen.Current?.Dismiss();
            profileStartupSurface=new GameObject("Profile storage unavailable",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            profileStartupSurface.transform.SetParent(transform,false);
            var canvas=profileStartupSurface.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=32000;
            var scaler=profileStartupSurface.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(540,960);scaler.matchWidthOrHeight=.5f;
            var backdrop=StartupRect(profileStartupSurface.transform,"Background",Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            backdrop.gameObject.AddComponent<Image>().color=new Color32(12,28,40,255);
            var safe=StartupRect(backdrop,"Safe area",Vector2.zero,Vector2.one,new Vector2(24,24),new Vector2(-24,-24));
            Rect area=Screen.safeArea;
            if(area.width>0&&area.height>0&&Screen.width>0&&Screen.height>0)
            {safe.anchorMin=new Vector2(area.xMin/Screen.width,area.yMin/Screen.height);safe.anchorMax=new Vector2(area.xMax/Screen.width,area.yMax/Screen.height);}
            var message=StartupRect(safe,"Storage message",new Vector2(0,.4f),new Vector2(1,.78f),Vector2.zero,Vector2.zero);
            var text=message.gameObject.AddComponent<Text>();text.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize=25;text.color=Color.white;text.alignment=TextAnchor.MiddleCenter;
            text.text=GameText.Spanish?
                "No se pudo abrir tu progreso. Tus datos se conservan.\n\nLibera espacio o comprueba el almacenamiento y vuelve a intentarlo. Si el problema continúa, cierra el juego y contacta con asistencia.":
                "Your progress could not be opened. Your data is preserved.\n\nFree some space or check storage and try again. If the problem continues, close the game and contact support.";
            StartupButton(safe,"Retry",.25f,GameText.Spanish?"REINTENTAR":"RETRY",()=>
            {
                if(profileStartupRetrying||playerStartupContinued)return;
                profileStartupRetrying=true;
                try{retry();}
                finally{profileStartupRetrying=false;}
            });
            StartupButton(safe,"Close",.12f,GameText.Spanish?"CERRAR":"CLOSE",()=>Application.Quit());
            var events=FindFirstObjectByType<EventSystem>();
            if(events==null)new GameObject("EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
            else if(events.GetComponent<InputSystemUIInputModule>()==null)
            {var old=events.GetComponent<BaseInputModule>();if(old!=null)Destroy(old);events.gameObject.AddComponent<InputSystemUIInputModule>();}
        }
        void RetryProfileStartup()
        {
            if(!TryReloadGuestProfile()){ShowProfileStartupFailure(RetryProfileStartup);return;}
            ContinuePlayerStartup();
        }
        void ClearProfileStartupFailure()
        {
            if(profileStartupSurface==null)return;
            profileStartupSurface.SetActive(false);Destroy(profileStartupSurface);profileStartupSurface=null;
        }
        static RectTransform StartupRect(Transform parent,string name,Vector2 min,Vector2 max,Vector2 offsetMin,Vector2 offsetMax)
        {
            var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();rect.SetParent(parent,false);
            rect.anchorMin=min;rect.anchorMax=max;rect.offsetMin=offsetMin;rect.offsetMax=offsetMax;return rect;
        }
        static void StartupButton(Transform parent,string name,float y,string caption,Action action)
        {
            var rect=StartupRect(parent,name,new Vector2(.08f,y),new Vector2(.92f,y+.085f),Vector2.zero,Vector2.zero);
            rect.gameObject.AddComponent<Image>().color=new Color32(46,89,104,255);
            var button=rect.gameObject.AddComponent<Button>();button.onClick.AddListener(()=>action());
            RetroButtonMotion.Attach(rect,button,new Color32(46,89,104,255),true);
            var label=StartupRect(rect,"Label",Vector2.zero,Vector2.one,new Vector2(8,4),new Vector2(-8,-4)).gameObject.AddComponent<Text>();
            label.font=Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular")??Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");label.raycastTarget=false;label.fontSize=25;label.alignment=TextAnchor.MiddleCenter;label.color=Color.white;label.text=caption;
        }
    }
}
