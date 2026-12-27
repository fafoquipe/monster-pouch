using System;
using System.Threading;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        bool challengeRestartBusy;
        string challengeRestartRequest,challengeRestartRequestEntry;
        GuestPouchResetAdResult pendingChallengeAdReward;
        string pendingChallengeAdCycle,pendingChallengeAdProfile;
        LocalGuestProfileStore pendingChallengeAdStore;

        void StyleExhaustedChallengeButton(RectTransform button)
        {
            var face=button.GetComponent<LobbyControlFace>();
            face.Fill=new Color32(91,99,105,255);face.Edge=new Color32(42,48,53,255);face.Shine=new Color32(161,170,175,255);
        }
        void ShowChallengeRestart()
        {
            if(challengeRestartBusy||Match==null||Match.Phase!=MatchPhase.Menu)return;
            if(ChallengeService!=null)
            {ShowLobbyNotice(GameText.Spanish?"REINICIAR DESAFÍO":"RESTART CHALLENGE",GameText.Spanish?"El servicio de reinicio no está disponible.":"The restart service is unavailable.");return;}
            if(!ReloadLocalChallengeState()){RenderPage();return;}
            var state=localChallengeState;
            if(state.Progress?.Current?.Losses!=ScheduledChallenge.MaximumLosses){CloseModal();RenderPage();return;}
            var box=LobbyModal("Challenge restart",GameText.Spanish?"REINICIAR DESAFÍO":"RESTART CHALLENGE",250,400,CloseModal);
            Label(box,GameText.Spanish?"Vuelves a 0.\nLos premios cobrados no se repiten.":"Start again at 0.\nClaimed rewards cannot be earned again.",new Rect(24,88,444,68),20,LobbyPaper,FontStyle.Bold);
            bool canAd=state.AdRestartsUsed<GuestChallengePolicy.MaximumAdRestarts;
            float x=canAd?24:130;
            var paid=LobbyButton(box,"Restart challenge with Saturn",new Rect(x,176,212,80),RestartLocalChallengeWithSaturn,true);
            paid.GetComponent<Button>().interactable=state.Window.Phase==ChallengePhase.Active&&!HasPendingChallengeAdReward;
            HeaderImage(paid,"saturnken",new Rect(36,17,46,46));
            Label(paid,GuestChallengePolicy.RestartSaturnCost.ToString(),new Rect(92,14,84,52),30,LobbyInk,FontStyle.Bold);
            if(canAd)
            {
                var ad=LobbyButton(box,"Restart challenge with one ad",new Rect(256,176,212,80),BeginChallengeRestartAd);
                ad.GetComponent<Button>().interactable=state.Window.Phase==ChallengePhase.Active&&(PouchRewardedAdService.Provider.IsAvailable||HasPendingChallengeAdReward);
                Label(ad,HasPendingChallengeAdReward?(GameText.Spanish?"REINTENTAR":"RETRY"):(GameText.Spanish?"▶  1 ANUNCIO":"▶  1 AD"),new Rect(6,12,200,56),20,LobbyPaper,FontStyle.Bold);
                Label(box,(GuestChallengePolicy.MaximumAdRestarts-state.AdRestartsUsed)+(GameText.Spanish?" anuncios restantes":" ads remaining"),new Rect(252,267,216,28),15,LobbyPaper);
            }
            string notice=challengeNotice;
            if(string.IsNullOrEmpty(notice)&&canAd&&!PouchRewardedAdService.Provider.IsAvailable&&!HasPendingChallengeAdReward)
                notice=GameText.Spanish?"No hay anuncios disponibles por ahora.":"No ads available right now.";
            if(!string.IsNullOrEmpty(notice))Label(box,notice,new Rect(24,310,444,60),18,LobbyPaper);
        }
        bool HasPendingChallengeAdReward=>pendingChallengeAdReward!=null&&pendingChallengeAdStore==guestProfileStore&&pendingChallengeAdProfile==guestProfile?.ProfileId;

        void RestartLocalChallengeWithSaturn()
        {
            if(challengeRestartBusy||pendingChallengeOutcome!=null||!ReloadLocalChallengeState())return;
            var state=localChallengeState;string entry=state.Progress?.Current?.EntryId;
            if(state.Progress?.Current?.Losses!=ScheduledChallenge.MaximumLosses)return;
            if(challengeRestartRequestEntry!=entry)
            {challengeRestartRequestEntry=entry;challengeRestartRequest=Guid.NewGuid().ToString("N");}
            challengeRestartBusy=true;
            bool ok;
            try{ok=CommitLocalChallenge(()=>guestProfileStore.RestartChallengeWithSaturn(guestProfile.ProfileId,state.Window.Id,entry,challengeRestartRequest,DateTime.UtcNow),out _);}
            finally{challengeRestartBusy=false;}
            if(ok){challengeRestartRequest=null;challengeRestartRequestEntry=null;CloseModal();RenderPage();}
            else ShowChallengeRestart();
        }

        void BeginChallengeRestartAd()
        {
            if(RequestAdAgeChoice(BeginChallengeRestartAd))return;
            if(challengeRestartBusy||pendingChallengeOutcome!=null)return;
            if(HasPendingChallengeAdReward){CompleteLocalChallengeAd();return;}
            if(!ReloadLocalChallengeState())return;
            var state=localChallengeState;var provider=PouchRewardedAdService.Provider;
            if(state.Progress?.Current?.Losses!=ScheduledChallenge.MaximumLosses||state.AdRestartsUsed>=GuestChallengePolicy.MaximumAdRestarts)return;
            if(!provider.IsAvailable){challengeNotice=LocalChallengeStatusText(GuestChallengeStatus.AdUnavailable);ShowChallengeRestart();return;}
            var context=SynchronizationContext.Current;
            if(context==null){challengeNotice=GameText.Spanish?"No se pudo iniciar el anuncio.":"Couldn't start the ad.";ShowChallengeRestart();return;}
            var store=guestProfileStore;string profile=guestProfile.ProfileId,cycle=state.Window.Id,request=Guid.NewGuid().ToString("N");
            if(!CommitLocalChallenge(()=>store.PrepareChallengeRestartAd(profile,cycle,state.Progress.Current.EntryId,request,DateTime.UtcNow),out _))
            {ShowChallengeRestart();return;}
            challengeRestartBusy=true;CloseModal();
            int consumed=0;
            try
            {
                provider.Show(request,outcome=>{
                    if(Interlocked.Exchange(ref consumed,1)!=0)return;
                    var captured=outcome==null?null:new GuestPouchResetAdResult{RequestId=outcome.RequestId,ProviderId=outcome.ProviderId,RewardReceiptId=outcome.RewardReceiptId,Outcome=outcome.Outcome};
                    context.Post(_=>{
                        if(this==null)return;challengeRestartBusy=false;
                        if(guestProfileStore!=store||guestProfile?.ProfileId!=profile)return;
                        if(captured==null||captured.RequestId!=request)
                        {challengeNotice=GameText.Spanish?"No se pudo confirmar el anuncio.":"Couldn't confirm the ad.";if(menuPage=="challenges")ShowChallengeRestart();return;}
                        pendingChallengeAdReward=captured;pendingChallengeAdStore=store;pendingChallengeAdProfile=profile;pendingChallengeAdCycle=cycle;
                        CompleteLocalChallengeAd();
                    },null);
                });
            }
            catch(Exception)
            {challengeRestartBusy=false;challengeNotice=GameText.Spanish?"No se pudo iniciar el anuncio.":"Couldn't start the ad.";ShowChallengeRestart();}
        }
        void CompleteLocalChallengeAd()
        {
            if(!HasPendingChallengeAdReward||challengeRestartBusy)return;
            challengeRestartBusy=true;bool ok;GuestChallengeResult result;
            try{ok=CommitLocalChallenge(()=>pendingChallengeAdStore.CompleteChallengeRestartAd(pendingChallengeAdProfile,pendingChallengeAdCycle,pendingChallengeAdReward,DateTime.UtcNow),out result);}
            finally{challengeRestartBusy=false;}
            bool retry=!ok&&pendingChallengeAdReward.Outcome==GuestPouchResetAdOutcome.RewardEarned&&(result==null||result.Status==GuestChallengeStatus.PersistenceFailed);
            if(!retry){pendingChallengeAdReward=null;pendingChallengeAdStore=null;pendingChallengeAdProfile=null;pendingChallengeAdCycle=null;}
            if(Match.Phase==MatchPhase.Menu&&menuPage=="challenges")
            {if(ok){CloseModal();RenderPage();}else ShowChallengeRestart();}
        }
    }
}
