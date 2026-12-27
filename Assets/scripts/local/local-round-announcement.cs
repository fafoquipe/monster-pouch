using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        RoundAnnouncement roundAnnouncement;
        MatchController announcementOwner;
        string announcementSession;
        int announcementRound,announcementGeneration;
        TableStyle announcementStyle;
        bool announcementPending;
        readonly Vector3[] announcementCorners=new Vector3[4];
        Rect RoundAnnouncementViewport()
        {
            var viewport=sceneryCamera.rect;
            float top=viewport.yMax*Screen.height;
            LowerAnnouncementTop(enemyRoundHud,ref top);
            LowerAnnouncementTop(roundLabelRect,ref top);
            LowerAnnouncementTop(roundClockRect,ref top);
            LowerAnnouncementTop(battlePauseRect,ref top);
            viewport.yMax=Mathf.Max(viewport.yMin,top/Mathf.Max(1,Screen.height));
            return viewport;
        }
        void LowerAnnouncementTop(RectTransform hud,ref float top)
        {
            if(hud==null||!hud.gameObject.activeInHierarchy)return;
            hud.GetWorldCorners(announcementCorners);
            top=Mathf.Min(top,RectTransformUtility.WorldToScreenPoint(null,announcementCorners[0]).y);
        }
        void BeginRecoveredRoundIntroduction()
        {
            if(this==null||!isActiveAndEnabled||CanvasRoot==null||Match==null||!Match.RoundIntroductionPending)return;
            // An awaited draft install may continue inside the curtain's callback.
            // That callback still owns arena application and the normal ROUND queue.
            if(roundMapTransitionPending&&MapTransitionActive)return;
            if(announcementPending||roundAnnouncement!=null&&roundAnnouncement.Visible)return;
            int generation=++roundMapTransitionGeneration;roundMapTransitionPending=true;
            StopMenuSlide();boardGesture.Cancel();EndDragPreview();BlockMapTransitionInput();
            if(!MapTransitionActive)SetArenaStyle(DisplayedArenaStyle);
            QueueRoundAnnouncement(Match.SessionId,Match.Round,generation,DisplayedArenaStyle);
        }
        void QueueRoundAnnouncement(string session,int round,int generation,TableStyle style)
        {
            announcementOwner=Match;announcementOwner.HoldRoundIntroduction();
            announcementSession=session;announcementRound=round;announcementGeneration=generation;
            announcementStyle=style;announcementPending=true;
            // Load the board and font behind the curtain. Show still waits for the new arena.
            if(roundAnnouncement==null)roundAnnouncement=RoundAnnouncement.Create(transform);
        }
        // A reconnect may install an already running preparation. Never cover its playable clock.
        bool RoundAnnouncementStillRelevant=>Match!=null&&Match==announcementOwner&&Match.SessionId==announcementSession&&
            Match.Round==announcementRound&&Match.Phase==MatchPhase.Preparation&&
            (!Match.AuthorityControlled||!Match.AuthorityPreparationOpen&&Match.AuthorityPreparationTargetTicks==0)&&
            announcementGeneration==roundMapTransitionGeneration;
        void CancelRoundAnnouncement()
        {
            announcementOwner?.ReleaseRoundIntroduction(announcementSession,announcementRound);
            announcementPending=false;announcementOwner=null;announcementSession=null;
            if(roundAnnouncement!=null)roundAnnouncement.Hide();
        }
        void UpdateRoundAnnouncementLifetime()
        {
            if(!announcementPending&&(roundAnnouncement==null||!roundAnnouncement.Visible))return;
            if(!RoundAnnouncementStillRelevant){CancelRoundAnnouncement();return;}
            if(roundAnnouncement!=null&&roundAnnouncement.Visible)
            {
                if(MapTransitionActive||MatchEntryLoadingScreen.Current!=null){CancelRoundAnnouncement();return;}
                roundAnnouncement.SetViewport(RoundAnnouncementViewport());
            }
        }
        void PresentPendingRoundAnnouncement()
        {
            if(!announcementPending)return;
            if(!RoundAnnouncementStillRelevant){CancelRoundAnnouncement();return;}
            if(MapTransitionActive||MatchEntryLoadingScreen.Current!=null)return;
            // The actual applied arena, not a requested skin, must match the new round.
            if(renderedArenaStyle!=announcementStyle||DisplayedArenaStyle!=announcementStyle)
            {CancelRoundAnnouncement();return;}
            announcementPending=false;
            roundAnnouncement.SetViewport(RoundAnnouncementViewport());
            var owner=announcementOwner;string session=announcementSession;int round=announcementRound,generation=announcementGeneration;
            // Casual peers have independent clocks. Keep their original timing. In a closed
            // authority round the server waits for both round-ready acknowledgements.
            float? peerHold=owner.IsOnline&&!owner.AuthorityControlled ? .72f : (float?)null;
            roundAnnouncement.Show(round,()=>{
                if(owner!=Match||session!=announcementSession||round!=announcementRound||generation!=roundMapTransitionGeneration)return;
                owner.ReleaseRoundIntroduction(session,round);
                roundMapTransitionPending=false;RestoreMapTransitionInput();
            },peerHold);
        }
    }
}
