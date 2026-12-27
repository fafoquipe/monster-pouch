using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // Lives on the UI owner, not on the rebuilt page. Rebuilding for income,
        // pause, loading or a layout change must never restart a case's entrance.
        object briefPhaseOwner;
        float briefPhaseVisibility;
        int briefPhaseFrame=-1;
        RectTransform phaseBriefRoot,phaseBankRoot;
        CanvasGroup phaseBriefGroup,phaseBankGroup;
        Vector2 phaseBriefRest,phaseBankRest;

        internal const float CombatCurrencyTop = 872f;
        internal bool BriefCasesExiting => briefPhaseOwner == Match.Player && briefPhaseVisibility > 0f;

        void BindBriefPhaseVisibility(RectTransform tray,RectTransform mainBrief,Rect safe)
        {
            bool preparation=Match.Phase==MatchPhase.Preparation;
            if(briefPhaseOwner!=Match.Player)
            {
                briefPhaseOwner=Match.Player;
                briefPhaseVisibility=0;
            }
            phaseBriefRoot=mainBrief;
            phaseBankRoot=benchDrop;
            phaseBriefRest=mainBrief.anchoredPosition;
            phaseBankRest=benchDrop.anchoredPosition;
            phaseBriefGroup=mainBrief.gameObject.AddComponent<CanvasGroup>();
            phaseBankGroup=benchDrop.gameObject.AddComponent<CanvasGroup>();
            if(!preparation)
            {
                // Keep this live icon reference: in-flight income resolves its
                // actual transform every frame, including after page rebuilds.
                currencyCounter.SetParent(page,false);
                LayoutBattleTray(safe);
            }
            // The driver stays active after both cases leave the screen.
            tray.gameObject.AddComponent<BriefPhaseVisibilityDriver>().Configure(this);
            ApplyBriefPhaseVisibility();
        }

        internal void TickBriefPhaseVisibility()
        {
            if(Match==null || phaseBriefRoot==null || phaseBankRoot==null)return;
            if(briefPhaseFrame!=Time.frameCount)
            {
                briefPhaseFrame=Time.frameCount;
                if(!Match.Paused)
                {
                    // A slow page rebuild or a resumed app can report a whole
                    // transition in one delta. Keep intermediate poses visible.
                    const float duration=.18f;
                    float step=Mathf.Min(Time.unscaledDeltaTime/duration,.25f);
                    briefPhaseVisibility=Mathf.MoveTowards(briefPhaseVisibility,
                        Match.Phase==MatchPhase.Preparation?1:0,step);
                }
            }
            ApplyBriefPhaseVisibility();
        }

        void ApplyBriefPhaseVisibility()
        {
            float visible=Mathf.SmoothStep(0,1,briefPhaseVisibility);
            bool interactive=Match.Phase==MatchPhase.Preparation && !Match.Paused &&
                !Match.OnlineReady && briefPhaseVisibility>0;
            ApplyCasePhasePose(phaseBriefRoot,phaseBriefGroup,phaseBriefRest,visible,interactive);
            ApplyCasePhasePose(phaseBankRoot,phaseBankGroup,phaseBankRest,visible,interactive);
            phaseBankRoot.anchoredPosition=phaseBankRest+Vector2.down*(1-visible)*10;
            phaseBankRoot.localScale=new Vector3(1,Mathf.Lerp(.88f,1,visible),1);
            bankOpen=visible;
        }

        static void ApplyCasePhasePose(RectTransform root,CanvasGroup group,Vector2 rest,
            float visible,bool interactive)
        {
            root.gameObject.SetActive(visible>0);
            group.alpha=visible;
            group.interactable=group.blocksRaycasts=interactive;
            root.anchoredPosition=rest+Vector2.down*(1-visible)*72;
        }
    }

    public sealed class BriefPhaseVisibilityDriver : MonoBehaviour
    {
        LocalGameUI owner;
        public void Configure(LocalGameUI ui){owner=ui;}
        void LateUpdate(){if(owner!=null)owner.TickBriefPhaseVisibility();}
    }
}
