using System;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Machines;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        int dailyGiftDisplayedOrdinal;
        void ShowLobbyDailyGift()
        {
            ReadLobbyDailyGifts();
            int claimed=guestProfile?.FirstWeekClaimedDays??0;
            if(claimed>=7){ShowContinuingDailyGift();return;}
            var box=DailyGiftModal(86,788);
            firstWeekProfileId=guestProfile?.ProfileId;
            firstWeekDisplayedDay=Math.Min(7,claimed+1);
            bool canClaim=dailyGiftError==null&&guestProfile!=null&&guestProfile.CanClaimFirstWeek(DateTime.UtcNow);
            Label(box,GameText.Spanish?"PRIMERA SEMANA":"FIRST WEEK",new Rect(22,72,330,28),19,LobbyPaper,FontStyle.Bold,TextAnchor.MiddleLeft);
            LobbyNumber(box,claimed+" / 7",new Rect(368,69,98,34),22,LobbyGold);
            HudPlate(box,"First week cream calendar",new Rect(14,115,464,522),LobbyPaper,18);
            for(int day=1;day<=7;day++)
            {
                bool done=day<=claimed,current=day==claimed+1;
                float width=day<=4?104:141,x=day<=4?26+(day-1)*112:26+(day-5)*151,y=day<=4?128:382;
                Color tint=day==7?new Color32(123,89,151,255):day==3?new Color32(64,127,151,255):new Color32(62,100,126,255);
                var card=DailyRewardCard(box,"First week day "+day,new Rect(x,y,width,242),tint,current&&canClaim,done,day==7);
                string title=current&&canClaim?(GameText.Spanish?"HOY":"TODAY"):(GameText.Spanish?"DÍA ":"DAY ")+day;
                Label(card,title,new Rect(3,13,width-6,30),20,LobbyPaper,FontStyle.Bold);
                var existing=guestProfile?.WalletEvents.FirstOrDefault(e=>e.Id==GuestFirstWeek.Id(day));
                var committed=existing?.SourceId==GuestFirstWeek.Approval?guestProfile.EconomyRewardReceipts.SingleOrDefault(r=>r.SourceId=="welcome-v3-day-"+day):null;
                var amounts=committed?.Amounts??existing?.Amounts??GuestFirstWeek.Amounts(day);
                if(day==3)
                {
                    if(!done||guestProfile.EconomyRewardReceipts.Any(r=>r.SourceId=="welcome-v3-day-3"))
                    {
                        Image(card,CaseArtwork(GuestPouchKind.Blue,null,null),new Rect((width-70)/2,48,70,70));
                        Label(card,"×1",new Rect(7,118,width-14,30),20,LobbyPaper,FontStyle.Bold);
                    }
                    DailyRewardAmount(card,amounts[0],new Rect(7,164,width-14,30));
                    DailyRewardAmount(card,amounts[1],new Rect(7,201,width-14,30));
                }
                else if(day==7)
                {
                    FactionImage(card,CardTableTheme.MiniWorld(CardTableTheme.FromMapId("classic")),new Rect(4,50,width-8,130),"First week Playground miniature");
                    DailyRewardQuantity(card,"1",new Rect(17,190,width-34,40));
                }
                else
                {
                    HeaderImage(card,VendingCurrencyIcon(amounts[0].Currency),new Rect((width-86)/2,67,86,86));
                    DailyRewardQuantity(card,amounts[0].Amount.ToString(),new Rect(9,180,width-18,44));
                }
                if(done)
                {
                    var stamp=HudPlate(card,"Claimed check",new Rect(width-29,43,24,24),new Color32(56,136,101,255),8);
                    Label(stamp,"✓",new Rect(0,-1,24,24),20,Color.white,FontStyle.Bold);
                }
                if(current&&canClaim)
                {
                    var face=card.GetComponent<LobbyControlFace>();face.raycastTarget=true;
                    var tap=card.gameObject.AddComponent<Button>();face.Motion=RetroButtonMotion.Bind(card,tap,face);
                    tap.onClick.AddListener(ClaimEconomyDailyGift);
                }
            }
            string status=dailyGiftError!=null?(GameText.Spanish?"No se pudo cargar. Reabre para reintentar.":"Could not load. Reopen to retry."):
                canClaim?(GameText.Spanish?"Un regalo al día. Tus premios no caducan.":"One gift a day. Your rewards never expire."):
                (GameText.Spanish?"Siguiente regalo a las 00:00 UTC":"Next gift at 00:00 UTC");
            LobbyNumber(box,status,new Rect(20,644,452,24),16,LobbyPaper);
            BindDailyGiftCountdown(box,canClaim);
            DailyGiftClaimButton(box,canClaim,713);
        }

        RectTransform DailyGiftModal(float top,float height)
        {
            var box=LobbyModal("Daily gift panel",GameText.Spanish?"REGALOS DIARIOS":"DAILY GIFTS",top,height,CloseModal);
            var close=box.GetComponentInChildren<Button>();
            SetRect((RectTransform)close.transform,new Rect(410,12,64,60));
            SetRect(close.GetComponentInChildren<Text>().rectTransform,new Rect(0,0,64,60));
            var heading=box.GetComponentsInChildren<Text>().First(t=>t.transform.parent==box);
            SetRect(heading.rectTransform,new Rect(22,18,374,44));heading.alignment=TextAnchor.MiddleLeft;heading.fontSize=27;
            return box;
        }

        RectTransform DailyRewardCard(Transform parent,string name,Rect bounds,Color tint,bool current,bool claimed,bool special=false)
        {
            var shadow=bounds;shadow.y+=4;
            HudPlate(parent,name+" shadow",shadow,new Color(0.04f,.08f,.11f,.22f),14);
            var card=Panel(parent,name,bounds,Color.clear,false);
            var face=card.gameObject.AddComponent<LobbyControlFace>();face.raycastTarget=false;
            face.Fill=claimed?Color.Lerp(tint,new Color32(100,116,118,255),.7f):tint;
            face.Edge=current?new Color32(45,143,98,255):special?new Color32(164,122,47,255):new Color32(30,52,66,255);
            face.Shine=current?new Color32(143,247,179,255):special?new Color32(255,226,146,255):new Color32(146,187,192,255);
            if(current)
            {
                // A quiet green rim highlights the available reward without replacing its material.
                var rim=HudPlate(parent,name+" available rim",new Rect(bounds.x-3,bounds.y-3,bounds.width+6,bounds.height+6),new Color32(107,207,145,255),16);
                rim.SetSiblingIndex(card.GetSiblingIndex());
            }
            return card;
        }

        void DailyRewardQuantity(Transform parent,string amount,Rect rect)
        {
            var plate=HudPlate(parent,"Reward quantity",rect,new Color32(34,56,70,255),10);
            Label(plate,amount,new Rect(2,0,rect.width-4,rect.height),30,LobbyPaper,FontStyle.Bold);
        }

        void DailyRewardAmount(Transform parent,PlayerMachineAmount amount,Rect rect)
        {
            var plate=HudPlate(parent,"Reward amount",rect,new Color32(34,56,70,255),9);
            HeaderImage(plate,VendingCurrencyIcon(amount.Currency),new Rect(4,2,26,26));
            Label(plate,amount.Amount.ToString(),new Rect(32,0,rect.width-35,rect.height),21,LobbyPaper,FontStyle.Bold);
        }

        void DailyGiftClaimButton(Transform box,bool canClaim,float y)
        {
            var claim=LobbyButton(box,"Claim daily gift",new Rect(44,y,404,60),ClaimEconomyDailyGift,true,null);
            claim.GetComponent<Button>().interactable=canClaim;
            Label(claim,canClaim?(GameText.Spanish?"RECLAMAR":"CLAIM"):(GameText.Spanish?"RECLAMADO HOY":"CLAIMED TODAY"),new Rect(8,0,388,60),27,LobbyInk,FontStyle.Bold);
        }

        void ShowContinuingDailyGift()
        {
            firstWeekProfileId=guestProfile?.ProfileId;firstWeekDisplayedDay=8;
            dailyGiftDisplayedOrdinal=(guestProfile?.DailyGiftClaimedCount??0)+1;
            bool canClaim=dailyGiftError==null&&guestProfile?.CanClaimDailyGift(DateTime.UtcNow)==true;
            try
            {
                if(canClaim&&dailyGiftDisplayedOrdinal%7==0)
                {
                    var planned=guestProfileStore.PrepareDailyGift(Match.Config,firstWeekProfileId,dailyGiftDisplayedOrdinal,DateTime.UtcNow);
                    if(planned.Profile!=null)guestProfile=planned.Profile;
                    canClaim=guestProfile.DailyGiftPlan?.Ordinal==dailyGiftDisplayedOrdinal;
                }
                var box=DailyGiftModal(86,788);
                int completed=guestProfile.DailyGiftClaimedCount,dayIndex=completed%7;
                Label(box,GameText.Spanish?"REGALOS SEMANALES":"WEEKLY GIFTS",new Rect(22,72,330,28),19,LobbyPaper,FontStyle.Bold,TextAnchor.MiddleLeft);
                LobbyNumber(box,dayIndex+" / 7",new Rect(368,69,98,34),22,LobbyGold);
                VendingScroll(box,"Weekly gift calendar",new Rect(18,112,456,526),out var content,7*100);
                int start=completed-dayIndex;
                for(int day=1;day<=7;day++)
                {
                    int ordinal=start+day;var reward=GuestDailyGifts.Reward(ordinal);
                    bool current=day==dayIndex+1,done=day<=dayIndex;
                    var card=DailyRewardCard(content,"Recurring gift day "+day,new Rect(4,(day-1)*100,444,92),new Color32(43,59,75,255),current&&canClaim,done);
                    Label(card,(GameText.Spanish?"DÍA ":"DAY ")+day+(done?" ✓":""),new Rect(8,8,84,70),18,LobbyPaper,FontStyle.Bold);
                    string product=reward.ProductId,world=null;
                    if(current&&guestProfile.DailyGiftPlan?.Ordinal==ordinal){product=guestProfile.DailyGiftPlan.ProductId;world=guestProfile.DailyGiftPlan.WorldId;}
                    var amounts=reward.Amounts;
                    var previous=done?guestProfile.DailyGiftReceipts.FirstOrDefault(r=>r.Ordinal==ordinal):null;
                    if(previous!=null)
                    {
                        amounts=previous.RewardVersion==2?previous.Amounts:Array.Empty<PlayerMachineAmount>();
                        product=previous.RewardVersion==2?previous.ProductId:"faction";
                        world=previous.RewardVersion==2?previous.WorldId:previous.Pouch.WorldId;
                    }
                    DrawEconomyRewardComponents(card,amounts,product,world,new Rect(100,6,334,80));
                    if(current&&canClaim)
                    {
                        var face=card.GetComponent<LobbyControlFace>();face.raycastTarget=true;
                        var tap=card.gameObject.AddComponent<Button>();tap.targetGraphic=face;tap.onClick.AddListener(ClaimEconomyDailyGift);
                    }
                }
                LobbyNumber(box,canClaim?(GameText.Spanish?"Un regalo al día. Tus premios no caducan.":"One gift a day. Your rewards never expire."):
                    (GameText.Spanish?"Siguiente regalo a las 00:00 UTC":"Next gift at 00:00 UTC"),new Rect(20,644,452,24),16,LobbyPaper);
                BindDailyGiftCountdown(box,canClaim);
                LobbyNumber(box,(GameText.Spanish?"BONUS SATK: ":"SATK BONUS: ")+(completed%28)+" / 28",new Rect(20,696,452,20),15,LobbyGold);
                DailyGiftClaimButton(box,canClaim,721);
            }
            catch(Exception error) when(VendingStorageError(error)){ShowFirstWeekSaveError();}
        }

        void ClaimEconomyDailyGift()
        {
            if(firstWeekBusy||dailyGiftError!=null||guestProfileStore==null||firstWeekProfileId==null)return;
            firstWeekBusy=true;
            try
            {
                if(firstWeekDisplayedDay>7){ClaimContinuingDailyGift(firstWeekProfileId,dailyGiftDisplayedOrdinal);return;}
                var result=guestProfileStore.ClaimFirstWeek(Match.Config,firstWeekProfileId,firstWeekDisplayedDay,DateTime.UtcNow);
                if(result.Profile!=null)guestProfile=result.Profile;
                if(result.Status!=GuestFirstWeekStatus.Claimed&&result.Status!=GuestFirstWeekStatus.AlreadyApplied){ShowFirstWeekSaveError();return;}
                PlaySound("UI_recompensa_reclamar");RenderPage();
                if(!string.IsNullOrEmpty(result.EconomyRewardId))ShowEconomyBundle(result.EconomyRewardId,ShowLobbyDailyGift);
                else if(result.Receipt!=null)ShowFirstWeekReward(result.Receipt);
            }
            catch(Exception error) when(VendingStorageError(error)){ShowFirstWeekSaveError();}
            finally{firstWeekBusy=false;}
        }

        void DrawDailyFactionPouch(Transform parent,string world,Rect bounds)
        {
            var picture=Panel(parent,"Daily pouch "+world,bounds,Color.clear,false).gameObject.AddComponent<CasePouchGraphic>();
            picture.Configure(CaseArtwork(GuestPouchKind.Faction,world,null));picture.raycastTarget=false;
        }

        void ClaimContinuingDailyGift(string profileId,int ordinal)
        {
            var result=guestProfileStore.ClaimDailyGift(Match.Config,PouchRoomConfiguration(),profileId,ordinal,DateTime.UtcNow);
            if(result.Profile!=null)guestProfile=result.Profile;
            if(result.Status!=GuestDailyGiftStatus.Claimed&&result.Status!=GuestDailyGiftStatus.AlreadyApplied)
            {ShowFirstWeekSaveError();return;}
            PlaySound("UI_recompensa_reclamar");RenderPage();
            if(!string.IsNullOrEmpty(result.EconomyRewardId))ShowEconomyBundle(result.EconomyRewardId,ShowLobbyDailyGift);
            else if(result.OpenReceipt!=null)ShowContinuingGiftReward(result.OpenReceipt);
            else ShowLobbyDailyGift();
#if !ERONYA_BOT_BETA
            if(result.Status==GuestDailyGiftStatus.Claimed&&string.IsNullOrEmpty(result.EconomyRewardId))
                CelebrateNewCharacter(result.OpenReceipt?.CharacterId);
#endif
        }

        void ShowContinuingGiftReward(GuestPouchOpenReceipt receipt)
        {
            RenderPage();
            ShowCaseRewardPresentation(string.IsNullOrEmpty(receipt.CharacterId)?Array.Empty<string>():new[]{receipt.CharacterId},
                receipt.Amounts,ShowLobbyDailyGift,GameText.Spanish?"REGALO DIARIO":"DAILY GIFT",false,"Daily gift reward","Close daily gift reward");
        }
    }
}
