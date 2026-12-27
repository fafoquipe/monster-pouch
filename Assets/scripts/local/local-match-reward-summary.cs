using System.Collections.Generic;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        CanvasGroup finalMatchRewardGroup;
        RectTransform finalMatchRewardRoot;
        readonly Text[] finalMatchRewardAmounts = new Text[5];
        readonly RectTransform[] finalMatchRewardSlots = new RectTransform[5];
        readonly HashSet<string> shownServerRewardResults = new HashSet<string>(System.StringComparer.Ordinal);
        LocalGuestProfile displayedRewardProfile;
        OnlineServerResult displayedServerReward;
        int displayedPendingRewards = -1;
        string displayedRewardSession;
        bool displayedRewardError;
        long displayedRewardRevision;
#if !ERONYA_BOT_BETA
        bool mikoLockedAtEntry;
        RectTransform mikoPrize;
        void UpdateMikoPrize(MatchRewardSummary summary)
        {
            bool earned=mikoLockedAtEntry&&matchVictoryMode=="bot"&&matchVictorySession==Match.SessionId&&
                !Match.IsOnline&&!Match.IsTraining&&Match.PlayerWins==3&&guestProfileError==null&&
                guestProfile!=null&&guestProfile.ProfileId==matchVictoryProfile&&guestProfile.CanPlayMiko()&&
                summary!=null&&!summary.Pending&&summary.Earthkens>0&&summary.Sunkens>0;
            if(!earned)
            {
                if(mikoPrize!=null)mikoPrize.gameObject.SetActive(false);
                return;
            }
            if(mikoPrize==null)
            {
                mikoPrize=Panel(finalMatchRewardRoot,"Miko first bot win",new Rect(16,89,364,83),new Color32(18,47,51,236),false);
                var icon=Resources.Load<Sprite>("MonsterPouch/UI/CharacterIcons/miko");
                Image(mikoPrize,icon,new Rect(4,1,81,81));
                Label(mikoPrize,"MIKO",new Rect(86,3,272,38),26,gold,FontStyle.Bold);
                var heading=Label(mikoPrize,CharacterUnlockFlourish.Heading(Match.Config.Get("miko"),GameText.Spanish),
                    new Rect(86,41,272,35),18,Color.white,FontStyle.Bold);
                FitLobbyAmount(heading,18,13);
            }
            mikoPrize.gameObject.SetActive(true);
            int count=0;
            foreach(var slot in finalMatchRewardSlots)if(slot.gameObject.activeSelf)count++;
            float cell=finalMatchRewardRoot.rect.width/Mathf.Max(3,count);
            int i=0;
            foreach(var slot in finalMatchRewardSlots)
            {
                if(!slot.gameObject.activeSelf)continue;
                slot.anchoredPosition=new Vector2((396-cell*count)/2+cell*(i++ +.5f)-66,0);
            }
        }
#endif
        void RenderFinalMatchRewards()
        {
            finalMatchRewardRoot = Panel(roundTransitionRoot,"Match reward breakdown",new Rect(72,621,396,176),Color.clear,false);
            finalMatchRewardGroup = finalMatchRewardRoot.gameObject.AddComponent<CanvasGroup>();
            finalMatchRewardGroup.interactable=finalMatchRewardGroup.blocksRaycasts=false;
            CreateMatchRewardIcons(finalMatchRewardRoot,396,176,finalMatchRewardSlots,finalMatchRewardAmounts);
#if !ERONYA_BOT_BETA
            mikoPrize=null;
#endif
            displayedPendingRewards=-1;displayedRewardSession=null;
            UpdateFinalMatchRewards();
        }
        // Build once. Receipt refreshes update only changed amounts and active slots.
        void CreateMatchRewardIcons(Transform parent,float width,float height,RectTransform[] slots,Text[] amounts)
        {
            for(int i=0;i<5;i++)
            {
                slots[i]=Panel(parent,"Match reward "+i,new Rect(0,0,width/3,height/2),Color.clear,false);
                Sprite sprite=i==0?ResolveLobbyTrophyIcon(AccountTrophies):
                    i==4?CaseArtwork(GuestPouchKind.Blue,null,null):
                    Resources.Load<Sprite>("MonsterPouch/UI/Lobby/Header/"+(i==1?"earthken":i==2?"sunken":"saturnken"));
                bool onBoard=parent==finalMatchRewardRoot;
                if(onBoard)
                    ResultPlate(slots[i],"Reward counter",new Rect(4,14,width/3-8,60),
                        new Color32(42,73,90,255),new Color32(21,37,53,255),new Color32(118,172,177,255));
                Image(slots[i],sprite,onBoard?new Rect(10,20,44,44):new Rect((width/3-44)/2,0,44,44));
                var amountBounds=onBoard?new Rect(54,20,width/3-64,44):new Rect(2,44,width/3-4,height/2-44);
                amounts[i]=Label(slots[i],"",amountBounds,24,LobbyPaper,FontStyle.Bold);
                amounts[i].name="Match reward amount "+i;
                amounts[i].supportRichText=false;
                FitLobbyAmount(amounts[i],24,12);
            }
        }
        static void UpdateMatchRewardIcons(RectTransform root,RectTransform[] slots,Text[] amounts,MatchRewardSummary summary)
        {
            int count=1;
            if(summary.Earthkens>0)count++;if(summary.Sunkens>0)count++;
            if(summary.Saturnkens>0)count++;if(summary.Cases>0)count++;
            int visible=0;
            for(int i=0;i<5;i++)
            {
                long value=i==0?summary.TrophyDelta:i==1?summary.Earthkens:i==2?summary.Sunkens:i==3?summary.Saturnkens:summary.Cases;
                bool active=i==0||value>0;
                if(slots[i].gameObject.activeSelf!=active)slots[i].gameObject.SetActive(active);
                if(!active)continue;
                string number=i==0&&summary.Pending?"…":MatchRewardSummary.Signed(value);
                if(amounts[i].text!=number)amounts[i].text=number;
                int row=visible/3,rowCount=Mathf.Min(3,count-row*3);
                float cell=root.rect.width/3;
                slots[i].anchoredPosition=new Vector2((root.rect.width-cell*rowCount)/2+(visible%3)*cell,
                    -(count>3?row*root.rect.height/2:root.rect.height/4));
                visible++;
            }
        }
        void RenderMatchRewardIcons(Transform parent,Rect bounds,MatchRewardSummary summary)
        {
            if(summary==null)return;
            var root=Panel(parent,"Match reward breakdown",bounds,Color.clear,false);
            var slots=new RectTransform[5];var amounts=new Text[5];
            CreateMatchRewardIcons(root,bounds.width,bounds.height,slots,amounts);
            UpdateMatchRewardIcons(root,slots,amounts,summary);
        }
        bool WaitingForAuthoritativeResult => Match!=null && (Match.IsOnline||Match.OnlineAdmissionPrepared) &&
            online!=null && (online.AutomaticDuel||online.Mode==OnlineRoomMode.Authoritative) && !online.AwaitingResultDismissal;
        void UpdateFinalMatchRewards()
        {
            if(finalMatchRewardRoot==null||Match==null||Match.Phase!=MatchPhase.MatchResult)return;
            var server=online!=null&&online.AwaitingResultDismissal?online.LastServerResult:null;
            bool error=guestProfileError!=null;
            if(displayedRewardSession==Match.SessionId&&displayedRewardProfile==guestProfile&&displayedServerReward==server&&
                displayedPendingRewards==pendingMatchVictoryAwards.Count&&displayedRewardError==error&&
                displayedRewardRevision==(guestProfile?.Revision??-1))return;
            displayedRewardSession=Match.SessionId;displayedRewardProfile=guestProfile;displayedServerReward=server;
            displayedPendingRewards=pendingMatchVictoryAwards.Count;displayedRewardError=error;
            displayedRewardRevision=guestProfile?.Revision??-1;
            MatchRewardSummary summary;
            if(server!=null)summary=MatchRewardSummary.FromAuthoritative(server,online.LastServerLocalSeat);
            else if(Match.IsOnline||Match.OnlineAdmissionPrepared||Match.IsTraining)
                summary=MatchRewardSummary.FromGuest(null,null,null,WaitingForAuthoritativeResult);
            else
            {
                bool pending=false;
                for(int i=0;i<pendingMatchVictoryAwards.Count;i++)
                    if(pendingMatchVictoryAwards[i].Request.MatchId==Match.SessionId&&
                        pendingMatchVictoryAwards[i].Request.ProfileId==guestProfile?.ProfileId){pending=true;break;}
                summary=MatchRewardSummary.FromGuest(error?null:guestProfile,guestProfile?.ProfileId,Match.SessionId,pending);
            }
            if(summary!=null)UpdateMatchRewardIcons(finalMatchRewardRoot,finalMatchRewardSlots,finalMatchRewardAmounts,summary);
#if !ERONYA_BOT_BETA
            UpdateMikoPrize(summary);
#endif
        }
    }
}
