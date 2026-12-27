using System;
using System.Globalization;
using System.Linq;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        GuestShopOddsRow[] CompleteEconomyAmountRows(GuestEconomyTable table,GuestShopOddsRow[] rows)
        {
            if(table==null)return rows;
            return rows.Concat(Enumerable.Range(4,3).Where(c=>table.Weights[c]>0).SelectMany(c=>
                (c==6?table.SaturnAmounts:table.SoftAmounts).Distinct().Where(amount=>!rows.Any(r=>string.IsNullOrEmpty(r.CharacterId)&&r.Currency==(PermanentCurrency)(c-4)&&r.Amount==amount))
                    .Select(amount=>new GuestShopOddsRow{Currency=(PermanentCurrency)(c-4),Amount=amount,Numerator=0,Denominator=1}))).ToArray();
        }
        float EconomyOddsHeight(GuestShopOddsRow[] nominal,GuestShopOddsRow[] effective) =>
            220+52*(4+nominal.Concat(effective).Where(r=>string.IsNullOrEmpty(r.CharacterId)).Select(r=>new{r.Currency,r.Amount}).Distinct().Count());

        void DrawEconomyOdds(Transform content,GuestShopOddsRow[] nominal,GuestShopOddsRow[] effective,string explanation)
        {
            LobbyNumber(content,explanation,new Rect(8,0,436,88),17,LobbyPaper);
            LobbyNumber(content,GameText.Spanish?"PREMIO       NOMINAL / EFECTIVA":"REWARD       NOMINAL / EFFECTIVE",new Rect(8,96,436,34),17,LobbyGold);
            int index=0;
            foreach(EconomyCharacterCategory category in Enum.GetValues(typeof(EconomyCharacterCategory)))
            {
                decimal n=nominal.Where(r=>!string.IsNullOrEmpty(r.CharacterId)&&EconomyCharacterCatalog.CategoryOf(Match.Config.Get(r.CharacterId))==category).Sum(r=>r.Percentage);
                decimal e=effective.Where(r=>!string.IsNullOrEmpty(r.CharacterId)&&EconomyCharacterCatalog.CategoryOf(Match.Config.Get(r.CharacterId))==category).Sum(r=>r.Percentage);
                string name=category==EconomyCharacterCategory.Leader?(GameText.Spanish?"Líder":"Leader"):category.ToString();
                LobbyNumber(content,name,new Rect(12,140+index*52,180,44),20,LobbyPaper,TextAnchor.MiddleLeft);
                LobbyNumber(content,CasePercent(n)+" / "+CasePercent(e),new Rect(190,140+index++*52,250,44),19,LobbyPaper);
            }
            var resources=nominal.Concat(effective).Where(r=>string.IsNullOrEmpty(r.CharacterId)).Select(r=>new{r.Currency,r.Amount}).Distinct().OrderBy(r=>r.Currency).ThenBy(r=>r.Amount);
            foreach(var item in resources)
            {
                decimal n=nominal.Where(r=>string.IsNullOrEmpty(r.CharacterId)&&r.Currency==item.Currency&&r.Amount==item.Amount).Sum(r=>r.Percentage);
                decimal e=effective.Where(r=>string.IsNullOrEmpty(r.CharacterId)&&r.Currency==item.Currency&&r.Amount==item.Amount).Sum(r=>r.Percentage);
                ShopCurrencyAmount(content,item.Currency,item.Amount,new Rect(12,140+index*52,178,44),LobbyPaper);
                LobbyNumber(content,CasePercent(n)+" / "+CasePercent(e),new Rect(190,140+index++*52,250,44),19,LobbyPaper);
            }
            LobbyNumber(content,GameText.Spanish?"Probabilidades por apertura. Un premio aleatorio.\nEl pool incluye sólo personajes elegibles no poseídos.":"Probabilities per opening. One random reward.\nThe pool includes eligible unowned characters only.",new Rect(8,146+index*52,436,70),16,LobbyPaper);
        }

        void ConfirmEconomyIap(string productId)
        {
            var service=GooglePlayShopService.Instance;string price=service.Price(productId);
            if(!service.CanBuy(productId)||string.IsNullOrEmpty(price)){ShowShopMessage(GameText.Spanish?"PRÓXIMAMENTE":"COMING SOON");return;}
            var box=LobbyModal("Confirm Saturn purchase",GameText.Spanish?"CONFIRMAR COMPRA":"CONFIRM PURCHASE",230,480,CloseModal);
            LobbyNumber(box,price,new Rect(24,100,444,60),30,LobbyPaper);
            LobbyNumber(box,GameText.Spanish?"SatK pagados: sólo mapas compatibles.\nSaldo separado del local.":"Paid SatK: compatible maps only.\nBalance separate from local currency.",new Rect(24,178,444,100),21,LobbyPaper);
            var confirm=LobbyButton(box,"Confirm localized IAP",new Rect(48,332,396,82),()=>{
                if(!service.CanBuy(productId)||service.Price(productId)!=price){ShowShopMessage(GameText.Spanish?"Revisa el precio actualizado.":"Review the updated price.");return;}
                CloseModal();service.Buy(productId);
            },true);
            LobbyNumber(confirm,GameText.Spanish?"CONFIRMAR":"CONFIRM",new Rect(8,8,380,66),24,LobbyInk);
        }

        Sprite EconomyPouchSprite(GuestEconomyPouch pouch) =>
            Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/"+(pouch.Table.Id=="royal"?"royal":pouch.Table.Id=="faction"?pouch.Instance.WorldId:"blue"))??CaseArtwork(GuestPouchKind.Blue,null,null);

        void ShowEconomyPouchOdds(string pouchId)
        {
            if(guestProfile.EconomyOpenings.Any(o=>o.PouchId==pouchId)){ShowOtherPouchRewards();return;}
            var pouch=guestProfile.EconomyPouches.Single(p=>p.Instance.Id==pouchId);
            var odds=GuestEconomyRewards.Odds(guestProfile,pouch);
            var box=LobbyModal("Economy pouch odds",GameText.Spanish?"PROBABILIDADES":"PROBABILITIES",64,832,ShowOtherPouchRewards);
            VendingScroll(box,"Economy pouch odds rows",new Rect(18,94,456,686),out var content,EconomyOddsHeight(odds.Nominal,odds.Effective));
            DrawEconomyOdds(content,odds.Nominal,odds.Effective,GameText.Spanish?"Las categorías agotadas se convierten en EK o SK. Sin garantía de personaje.":"Exhausted categories convert into EK or SK. No guaranteed character.");
        }

        void OpenEconomyRewardPouch(string pouchId)
        {
            if(pouchRoomBusy)return;pouchRoomBusy=true;
            try
            {
                if(!pendingPouchOpenRequests.TryGetValue(pouchId,out var request))
                {request=Guid.NewGuid().ToString("N");pendingPouchOpenRequests.Add(pouchId,request);}
                var result=guestProfileStore.OpenEconomyPouch(Match.Config,pouchId,request,DateTime.UtcNow);
                if(result.Profile!=null)guestProfile=result.Profile;
                if(result.Status!=GuestPouchRoomStatus.Opened&&result.Status!=GuestPouchRoomStatus.AlreadyApplied)
                {ShowFirstWeekSaveError();return;}
                pendingPouchOpenRequests.Remove(pouchId);RefreshDeckAvailability();RenderPage();
                if(result.Status==GuestPouchRoomStatus.AlreadyApplied){ShowOtherPouchRewards();return;}
                var receipt=result.OpenReceipt;
                if(receipt==null||receipt.PouchId!=pouchId){ShowFirstWeekSaveError();return;}
                var pouch=guestProfile.EconomyPouches.Single(p=>p.Instance.Id==pouchId);
                var store=guestProfileStore;
                string account=guestProfile.ProfileId;
                RectTransform owner=null;
                ShowClaimedCaseOpening(EconomyPouchSprite(pouch),()=>{
                    if(!ViewingCases(owner)||guestProfileStore!=store||guestProfile?.ProfileId!=account)return;
                    bool character=!string.IsNullOrEmpty(receipt.CharacterId);
                    ShowCaseRewardPresentation(character?new[]{receipt.CharacterId}:Array.Empty<string>(),receipt.Amounts,
                        ShowOtherPouchRewards,GameText.Spanish?"PREMIO":"REWARD",false,"Economy committed reward","Close economy reward");
#if !ERONYA_BOT_BETA
                    if(character)CelebrateNewCharacter(receipt.CharacterId);
#endif
                });
                owner=modal;
            }
            catch(Exception error) when(VendingStorageError(error)){ShowFirstWeekSaveError();}
            finally{pouchRoomBusy=false;}
        }

        void ShowEconomyBundle(string sourceId,Action back)
        {
            var receipt=guestProfile.EconomyRewardReceipts.SingleOrDefault(r=>r.SourceId==sourceId);
            if(receipt==null){ShowFirstWeekSaveError();return;}
            var box=LobbyModal("Economy reward components",GameText.Spanish?"PREMIOS OBTENIDOS":"REWARDS RECEIVED",150,660,back);
            int i=0;
            foreach(var amount in receipt.Amounts)
                ShopCurrencyAmount(box,amount.Currency,amount.Amount,new Rect(92,100+i++*82,320,64),LobbyPaper);
            foreach(string id in receipt.PouchIds)
            {
                var pouch=guestProfile.EconomyPouches.Single(p=>p.Instance.Id==id);
                Image(box,EconomyPouchSprite(pouch),new Rect(90,100+i*82,64,64),pouch.Table.Id=="royal"?new Color32(192,130,238,255):Color.white);
                LobbyNumber(box,pouch.Table.Id=="royal"?(GameText.Spanish?"ESTUCHE REAL ×1":"ROYAL CASE ×1"):
                    pouch.Table.Id=="faction"?FactionCaseName(pouch.Instance.WorldId)+" ×1":(GameText.Spanish?"ESTUCHE GENERAL ×1":"GENERAL CASE ×1"),new Rect(166,100+i++*82,216,64),20,LobbyPaper);
            }
            if(receipt.PouchIds.Length>0)LobbyNumber(box,GameText.Spanish?"Monedas recibidas. El estuche añade otro premio al abrirlo en Otros premios.":"Coins received. Open the case in Other rewards for an additional prize.",new Rect(24,446,444,64),18,LobbyPaper);
            var inventory=LobbyButton(box,"Open reward inventory",new Rect(48,530,396,82),receipt.PouchIds.Length>0?(Action)ShowOtherPouchRewards:back,true);
            LobbyNumber(inventory,receipt.PouchIds.Length>0?(GameText.Spanish?"VER ESTUCHES":"VIEW CASES"):(GameText.Spanish?"CONTINUAR":"CONTINUE"),new Rect(8,8,380,66),23,LobbyInk);
        }

        void DrawEconomyRewardComponents(Transform parent,PlayerMachineAmount[] amounts,string product,string world,Rect bounds)
        {
            bool pouch=!string.IsNullOrEmpty(product);int count=amounts.Length+(pouch?1:0);
            if(count==0)return;float width=bounds.width/count;int index=0;
            foreach(var amount in amounts)
            {
                float x=bounds.x+index++*width;
                HeaderImage(parent,VendingCurrencyIcon(amount.Currency),new Rect(x+(width-38)/2,bounds.y+2,38,38));
                Label(parent,amount.Amount.ToString(CultureInfo.InvariantCulture),new Rect(x,bounds.y+43,width,30),19,LobbyPaper,FontStyle.Bold);
            }
            if(pouch)
            {
                float x=bounds.x+index*width;
                var sprite=Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/"+(product=="faction"&&world!=null?world:"blue"))??CaseArtwork(GuestPouchKind.Blue,null,null);
                Image(parent,sprite,new Rect(x+(width-42)/2,bounds.y,42,42));
                Label(parent,"×1",new Rect(x,bounds.y+43,width,30),19,LobbyPaper,FontStyle.Bold);
                if(product=="faction"&&world==null)Label(parent,GameText.Spanish?"Facción":"Faction",new Rect(x,bounds.y+66,width,16),11,LobbyPaper,FontStyle.Bold);
            }
        }

        void DrawEconomyPouchSlot(Transform parent,GuestEconomyPouch pouch,Rect bounds)
        {
            string id=pouch.Instance.Id;
            if(guestProfile?.EconomyOpenings.Any(o=>o.PouchId==id)==true)return;
            DrawReadyCase(parent,bounds,"Economy pouch "+id,"Economy pouch artwork "+id,"Economy pouch probabilities",
                EconomyPouchSprite(pouch),pouch.Table.Id=="royal"?new Color32(192,130,238,255):Color.white,
                ()=>OpenEconomyRewardPouch(id),()=>ShowEconomyPouchOdds(id));
        }

        string RoadRewardDetails(GuestProgressionMilestoneSnapshot milestone)
        {
            var prior=guestProfile.ProgressionClaims.SingleOrDefault(c=>c.MilestoneId==milestone.Id);
            if(prior!=null&&prior.RewardVersion!=2)
                return prior.RewardAmounts?.Length>0?string.Join("\n",prior.RewardAmounts.Select(a=>a.Amount+" "+RoadCurrencyName(a.Currency))):
                    (GameText.Spanish?"Premio histórico reclamado. Su recibo y tabla original se conservan.":"Historical reward claimed. Its receipt and original table are preserved.");
            if(milestone.Reward.Kind==GuestRoadRewardKind.Currency)
                return milestone.Reward.Amount+" "+RoadCurrencyName(milestone.Reward.Currency);
            string product=milestone.Reward.Kind==GuestRoadRewardKind.RoyalPouch?"royal":milestone.Reward.Kind==GuestRoadRewardKind.FactionPouch?"faction":"general";
            var config=GuestEconomyConfig.LoadDefault();var table=config.Table(product);
            var worlds=EconomyCharacterCatalog.Worlds.Where(w=>product=="faction"?w.Id==milestone.WorldId:
                config.AllowDropsFromLockedFactions||GuestProgressionCatalogue.ReachedWorldIds(guestProfile).Contains(w.Id));
            var pool=worlds.SelectMany(w=>w.CharacterIds).Select(id=>new GuestEconomyCharacter{Id=id,Category=(int)EconomyCharacterCatalog.CategoryOf(Match.Config.Get(id))}).ToArray();
            var pending=pool.Where(p=>!guestProfile.OwnsCharacter(p.Id)).Select(p=>p.Id).ToArray();
            var nominal=GuestEconomyResolver.Odds(table,pool,pending,false,true);var effective=GuestEconomyResolver.Odds(table,pool,pending);
            string text=GameText.Spanish?"×1 · Nominal / efectiva actual\n":"×1 · Nominal / current effective\n";
            for(int c=0;c<4;c++)
            {
                int category=c;
                decimal n=nominal.Where(r=>pool.Any(p=>p.Id==r.CharacterId&&p.Category==category)).Sum(r=>r.Percentage);
                decimal e=effective.Where(r=>pool.Any(p=>p.Id==r.CharacterId&&p.Category==category)).Sum(r=>r.Percentage);
                string label=c==1?(GameText.Spanish?"Líder":"Leader"):((EconomyCharacterCategory)c).ToString();
                text+=label+": "+CasePercent(n)+" / "+CasePercent(e)+"\n";
            }
            foreach(var currency in new[]{PermanentCurrency.Earthcoins,PermanentCurrency.Suncoins})
            foreach(var amount in table.SoftAmounts)
            {
                decimal n=nominal.Where(r=>string.IsNullOrEmpty(r.CharacterId)&&r.Currency==currency&&r.Amount==amount).Sum(r=>r.Percentage);
                decimal e=effective.Where(r=>string.IsNullOrEmpty(r.CharacterId)&&r.Currency==currency&&r.Amount==amount).Sum(r=>r.Percentage);
                text+=(currency==PermanentCurrency.Earthcoins?"EK ":"SK ")+amount+": "+CasePercent(n)+" / "+CasePercent(e)+"\n";
            }
            return text+(GameText.Spanish?"Sin garantía. Pool fijado al recibir.":"No guarantee. Pool fixed on acquisition.");
        }

        string RoadClaimTitle(GuestProgressionMilestoneSnapshot milestone)
        {
            var prior=guestProfile.ProgressionClaims.SingleOrDefault(c=>c.MilestoneId==milestone.Id);
            return milestone.Reward.Kind==GuestRoadRewardKind.Currency&&prior?.RewardAmounts?.Length>0?
                prior.RewardAmounts[0].Amount.ToString(CultureInfo.InvariantCulture):RoadRewardTitle(milestone);
        }

        bool HasArchivedChallengeRewards(string current) => guestProfile?.Challenges.Any(c=>c.Progress.ChallengeId!=current&&
            Enumerable.Range(1,c.Progress.BestWins).Any(w=>!c.Progress.ClaimedWins.Contains(w)))==true;

        void ShowArchivedChallengeRewards()
        {
            string current=MonsterPouch.Gameplay.Challenges.ScheduledChallenge.At(ChallengeNow).Id;
            var rewards=guestProfile.Challenges.Where(c=>c.Progress.ChallengeId!=current)
                .SelectMany(c=>Enumerable.Range(1,c.Progress.BestWins).Where(w=>!c.Progress.ClaimedWins.Contains(w))
                    .Select(w=>new{Cycle=c.Progress.ChallengeId,Wins=w})).ToArray();
            var box=LobbyModal("Archived challenge rewards",GameText.Spanish?"PREMIOS PENDIENTES":"PENDING REWARDS",64,832,()=>{CloseModal();RenderPage();});
            VendingScroll(box,"Archived challenge claims",new Rect(18,98,456,680),out var content,Math.Max(680,rewards.Length*100));
            int index=0;
            foreach(var item in rewards)
            {
                var reward=MonsterPouch.Gameplay.Challenges.ScheduledChallenge.Reward(item.Wins);
                var card=ChallengeRewardPlate(content,"Archived reward "+item.Cycle+":"+item.Wins,new Rect(0,index++*100,448,92));
                Label(card,item.Wins.ToString(),new Rect(6,27,32,36),20,LobbyGold,FontStyle.Bold);
                var amounts=new[]{new PlayerMachineAmount{Currency=PermanentCurrency.Earthcoins,Amount=reward.Earthkens},
                    new PlayerMachineAmount{Currency=PermanentCurrency.Suncoins,Amount=reward.Sunkens},
                    new PlayerMachineAmount{Currency=PermanentCurrency.Saturncoins,Amount=reward.Saturnkens}}.Where(a=>a.Amount>0).ToArray();
                DrawEconomyRewardComponents(card,amounts,reward.GeneralPouches>0?"general":null,null,new Rect(44,3,276,82));
                var claim=LobbyButton(card,"Claim archived challenge",new Rect(328,18,112,56),()=>{
                    if(!CommitLocalChallenge(()=>guestProfileStore.ClaimChallenge(Match.Config,guestProfile.ProfileId,item.Cycle,item.Wins,DateTime.UtcNow),out var result))return;
                    if(!string.IsNullOrEmpty(result.EconomyRewardId))ShowEconomyBundle(result.EconomyRewardId,ShowArchivedChallengeRewards);
                    else ShowArchivedChallengeRewards();
                },true);
                LobbyNumber(claim,GameText.Spanish?"COBRAR":"CLAIM",new Rect(2,2,108,52),16,LobbyInk);
            }
            if(rewards.Length==0)LobbyNumber(box,GameText.Spanish?"No hay premios pendientes":"No pending rewards",new Rect(24,300,444,80),23,LobbyPaper);
        }
    }
}
