using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed class CaseRewardArrival : MonoBehaviour
    {
        RectTransform figure;CanvasGroup opacity;Vector2 rest;Vector3 restScale;
        float age,delay;CaseCelebrationGraphic glow;Button next;bool initialized;
#if !ERONYA_BOT_BETA
        CharacterUnlockFlourish intro;
        internal void BeforeReward(CharacterUnlockFlourish scene)
        {
            intro=scene;delay=scene.Length;age=0;Present(-delay);
        }
#endif
        public void Configure(RectTransform target,float stagger,CaseCelebrationGraphic light,Button continueButton=null)
        {
            figure=target;rest=target.anchoredPosition;restScale=target.localScale;delay=stagger;glow=light;next=continueButton;
            opacity=target.GetComponent<CanvasGroup>();
            if(opacity==null)opacity=target.gameObject.AddComponent<CanvasGroup>();
            opacity.alpha=0;if(next!=null)next.interactable=false;initialized=true;Present(0);
        }
        void Update()
        {
            if(!initialized||figure==null)return;
#if ERONYA_BOT_BETA
            age+=Mathf.Min(.1f,Time.unscaledDeltaTime);Present(age-delay);
#else
            age+=Mathf.Min(.1f,Time.unscaledDeltaTime);
            if(intro!=null)
            {
                if(intro.isActiveAndEnabled)intro.Sample(age);
                if(!intro.isActiveAndEnabled)intro=null;
            }
            Present(age-delay);
#endif
            if(age>=delay+.9f){if(next!=null)next.interactable=true;enabled=false;}
        }
        void Present(float time)
        {
            float t=Mathf.Clamp01(time/.56f);float rise=1-Mathf.Pow(1-t,3);
            float settle=Mathf.Sin(t*Mathf.PI)*Mathf.Sin(t*Mathf.PI*2)*9;
            figure.anchoredPosition=rest+new Vector2(0,-85*(1-rise)+settle);
            float scale=1-.18f*(1-rise)+Mathf.Sin(t*Mathf.PI)*.055f;
            figure.localScale=restScale*scale;opacity.alpha=Mathf.SmoothStep(0,1,Mathf.Clamp01(time/.16f));
            if(glow!=null)glow.Present(Mathf.Max(0,time),.72f);
        }
        void OnDisable()
        {
            if(figure!=null){figure.anchoredPosition=rest;figure.localScale=restScale;}
            if(opacity!=null)opacity.alpha=1;
        }
    }
}
