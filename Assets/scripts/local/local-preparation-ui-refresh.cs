using System.Collections.Generic;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        MatchController preparationPageMatch;
        PouchState preparationPagePlayer;
        MatchConfig preparationPageConfig;
        string preparationPageSession;
        int preparationPageRound;
        bool preparationPageOnline,preparationPageAdmission;
        Rect preparationPageSafeArea;
        Vector2Int preparationPageScreen;
        TableStyle preparationPageStyle;
        readonly List<BattleUnit> retiredPreparationViews=new List<BattleUnit>();

        void RememberPreparationPage()
        {
            preparationPagePlayer=Match.Phase==MatchPhase.Preparation&&!Match.IsTraining?Match.Player:null;
            preparationPageMatch=Match;
            preparationPageConfig=Match.Config;
            preparationPageSession=Match.SessionId;
            preparationPageRound=Match.Round;
            preparationPageOnline=Match.IsOnline;
            preparationPageAdmission=Match.OnlineAdmissionPrepared;
            preparationPageSafeArea=Screen.safeArea;
            preparationPageScreen=new Vector2Int(Screen.width,Screen.height);
            preparationPageStyle=DisplayedArenaStyle;
        }

        // During a single private field upgrade there is at most one spent
        // offer. Hide it in place until reconciliation instead of rebuilding
        // the entire tray twice for one press. A new receipt goes through the
        // regular path to restore a rejection or bind the new offer tokens.
        bool KeepPendingUpgradeTray()
        {
            if(Match.AuthorityPlacementPreview==null || rerollBusy || bankExpanded ||
                briefContents==null || !briefContents.gameObject.activeInHierarchy ||
                selectedOfferSlot>=0 || compactCabinet!=null || Match.OnlineReady)return false;
            var draft=Match.AuthorityPlacementPreview;
            var player=Match.Player;
            if(draft.Rerolls!=player.Rerolls || draft.Coins>player.Coins)return false;
            bool upgrade=false;
            foreach(var owner in player.Owned.Values)
                if(!ReferenceEquals(owner,VisibleUpgrade(owner))){upgrade=true;break;}
            if(!upgrade)return false;
            int consumed=-1;
            for(int slot=0;slot<player.Offers.Count;slot++)
            {
                var old=player.Offers[slot];var next=draft.Offers[slot];
                if(old?.UnitId==next?.UnitId)continue;
                if(old==null || next!=null || consumed>=0)return false;
                consumed=slot;
            }
            if(consumed<0)return true;
            var card=briefContents.Find("offer-"+consumed);
            if(card==null)return false;
            card.gameObject.SetActive(false);
            return true;
        }

        // InputSystem routes pointer-up to the original object. Keep it alive
        // until release; the normal command path revalidates tokens/ownership.
        // A phase change, lock, modal, round replacement or resize still wins.
        PointerGesture pressedCard;
        internal void TrackPreparationPress(PointerGesture gesture)=>pressedCard=gesture;
        bool PressInFlight => dragGhost!=null || pressedCard?.Active==true ||
            (boardGesture.Active && pressedUnit!=null && !pressedEnemy);
        bool HoldingPreparationTray => PressInFlight && UnitHoldAllowed &&
            !Match.PreparationLocked && !Match.OnlineReady && SamePreparationPage();
        bool SamePreparationPage()
        {
            // A command receipt or selection changes the tray, not the identities,
            // clock or every unit's gauges. Keep these live objects and their
            // animation state until the surrounding page actually changes.
            if(Match==null||Match.Phase!=MatchPhase.Preparation||Match.IsTraining||Match.Paused||
                !ReferenceEquals(preparationPageMatch,Match)||!ReferenceEquals(preparationPagePlayer,Match.Player)||
                !ReferenceEquals(preparationPageConfig,Match.Config)||preparationPageSession!=Match.SessionId||
                preparationPageRound!=Match.Round||preparationPageOnline!=Match.IsOnline||
                preparationPageAdmission!=Match.OnlineAdmissionPrepared||preparationPageStyle!=DisplayedArenaStyle||
                MapTransitionActive||roundMapTransitionPending||preparationPageSafeArea!=Screen.safeArea||
                preparationPageScreen.x!=Screen.width||preparationPageScreen.y!=Screen.height||
                page==null||battleSafeHud==null||battleSafeHud.parent!=page||
                battleTrayRoot==null||battleTrayRoot.parent!=page)return false;
            return true;
        }

        bool TryRefreshPreparationPage()
        {
            if(!SamePreparationPage())return false;
            if(PressInFlight && UnitHoldAllowed && !Match.PreparationLocked && !Match.OnlineReady)
            {
                // Coalesce same-round updates; do not restart the drag or
                // toggle the card off for a frame when a receipt arrives.
                rebuild=true;
                return true;
            }

#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
            double qa14Tray=UnityEngine.Time.realtimeSinceStartupAsDouble;
#endif
            rebuild=false;
            UpdateScreenAwakePolicy();
            UpdateEdgeToEdgeVisibility();
            EndDragPreview();
            // Deactivate synchronously: queued Destroy must not leave two sets of
            // offer hit targets or pictures active for the rest of this frame.
            if(!KeepPendingUpgradeTray())
            {
                battleTrayRoot.gameObject.SetActive(false);
                Destroy(battleTrayRoot.gameObject);
                currencyText=null;currencyCounter=currencyIcon=null;
                RenderBrief();
            }
            RefreshPreparationVitals();
            UpdateRoundHud();
            RenderOpponentEchoes();
            RefreshHighlights();
            RefreshPlacementExchangeVisibility();
#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
            UnityEngine.Debug.LogFormat(UnityEngine.LogType.Log,UnityEngine.LogOption.NoStacktrace,null,"[EronyaQA] Tray {0}ms",
                (int)((UnityEngine.Time.realtimeSinceStartupAsDouble-qa14Tray)*1000));
#endif
            return true;
        }

        void RefreshPreparationVitals()
        {
            retiredPreparationViews.Clear();
            foreach(var pair in bars)
                if(pair.Key==null||pair.Value==null||!barViews.TryGetValue(pair.Key,out var cached)||
                    !Match.Actors.TryGetValue(cached.owned,out var actor)||!ReferenceEquals(actor,pair.Key))
                    retiredPreparationViews.Add(pair.Key);
            foreach(var actor in retiredPreparationViews)
            {
                if(bars.TryGetValue(actor,out var bar)&&bar!=null)
                {bar.gameObject.SetActive(false);Destroy(bar.gameObject);}
                bars.Remove(actor);barViews.Remove(actor);
            }
            retiredPreparationViews.Clear();
            foreach(var pair in visuals)if(pair.Key==null)retiredPreparationViews.Add(pair.Key);
            foreach(var actor in retiredPreparationViews)visuals.Remove(actor);
            retiredPreparationViews.Clear();
            vitalsDepth.Clear();
            foreach(var pair in Match.Actors)CreateBar(pair.Value,pair.Key);
        }
    }
}
