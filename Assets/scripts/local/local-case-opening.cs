using System;
using System.Globalization;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Machines;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        static string CasePercent(decimal percentage)=>percentage.ToString("0.####",CultureInfo.InvariantCulture)+"%";
        string CaseName(GuestCaseOddsSnapshot selected)=>selected.Kind==GuestPouchKind.Character?
            (CanRevealCollectionCharacter(Match.Config.Get(selected.CharacterId))?Match.Config.Get(selected.CharacterId).DisplayName:"CASE"):selected.Kind==GuestPouchKind.Faction?
            selected.WorldId=="royal"?(GameText.Spanish?"CASE REAL":"ROYAL CASE"):"CASE · "+BriefCollectionFilter.Label(selected.WorldId,GameText.Spanish):GameText.Spanish?"CASE BÁSICO":"BASIC CASE";
        Sprite CaseArtwork(GuestCaseOddsSnapshot selected)
            =>CaseArtwork(selected.Kind,selected.WorldId,selected.CharacterId);
        Sprite CaseArtwork(GuestPouchKind kind,string worldId,string characterId)
        {
            if(kind==GuestPouchKind.Character&&CanRevealCollectionCharacter(Match.Config.Get(characterId)))
            {
                // Keep the character's name and odds. Use its collection's
                // articulated illustration instead of the old pixel-art badge.
                var group=BriefCollectionFilter.FactionOf(characterId);
                if(!string.IsNullOrEmpty(group))
                    return CaseArtwork(GuestPouchKind.Faction,group,null);
            }
            return Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/"+(kind==GuestPouchKind.Faction?worldId:"blue"))??
                Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/blue");
        }
        GuestCaseOddsSnapshot SelectedCase(string pouchId)
        {guestProfile=guestProfileStore.Reload();return GuestCaseOdds.ForSelected(guestProfile,Match.Config,pouchId);}
        void ShowCaseOdds(string pouchId,Action back=null)
        {
            try
            {
                var selected=SelectedCase(pouchId);if(selected==null)return;
                if(selected.IsOpened){if(selected.IsTutorial)ShowEconomyTutorial();else ShowPouchRoom();return;}
                var box=LobbyModal("Selected case probabilities",CaseName(selected),58,844,back??ShowPouchRoom);
                box.GetComponentInChildren<Button>().name="Close case probabilities";
                LobbyNumber(box,GameText.Spanish?"PROBABILIDADES DE ESTE CASE":"THIS CASE'S PROBABILITIES",new Rect(16,74,460,44),22,LobbyPaper);
                LobbyNumber(box,GameText.Spanish?"Probabilidades absolutas. Valores redondeados.":"Absolute probabilities. Rounded values.",new Rect(16,118,460,42),16,LobbyPaper);
                var resources=selected.Rows.Where(r=>r.Group==GuestCaseOddsGroup.Resources).GroupBy(r=>new{r.Currency,r.Amount}).ToArray();
                float contentHeight=resources.Length*84+160+(selected.AdditionalResourceOdds.Count>0?60+selected.AdditionalResourceOdds.Count*84:0);
                VendingScroll(box,"Selected case odds",new Rect(16,174,460,638),out var content,Mathf.Max(638,contentHeight));
                float y=8;
                if(selected.CharacterPercentage>0)
                {
                    var card=BluePanel(content,"Selected case odds character",new Rect(6,y,440,76),new Color(.055f,.13f,.2f,.98f));
                    LobbyNumber(card,GameText.Spanish?"PERSONAJE NUEVO":"NEW CHARACTER",new Rect(18,10,276,56),21,LobbyGold,TextAnchor.MiddleLeft);
                    LobbyNumber(card,CasePercent(selected.CharacterPercentage),new Rect(306,20,122,36),17,LobbyPaper);y+=84;
                }
                foreach(var group in resources)
                {
                    var row=group.First();
                    CaseOddsResourceCard(content,row.Currency,row.Amount,group.Sum(r=>r.Percentage),y);
                    y+=84;
                }
                if(selected.AdditionalResourceOdds.Count>0)
                {
                    LobbyNumber(content,GameText.Spanish?"ADEMÁS: UN PREMIO DE RECURSOS":"PLUS: ONE RESOURCE REWARD",new Rect(6,y,440,50),20,LobbyGold,TextAnchor.MiddleLeft);y+=56;
                    foreach(var row in selected.AdditionalResourceOdds)
                    {
                        CaseOddsResourceCard(content,row.Currency,row.Amount,row.Percentage,y);y+=84;
                    }
                }
                if(selected.CharacterPercentage==0)
                    LobbyNumber(content,GameText.Spanish?"Solo recursos · sin personajes elegibles":"Resources only · no eligible characters",new Rect(10,y,430,56),17,LobbyPaper);
            }
            catch(Exception error) when(VendingStorageError(error))
            {ShowLobbyNotice("CASES",GameText.Spanish?"No se pudo leer este Case.":"Couldn't read this Case.");}
        }
        void CaseOddsResourceCard(Transform parent,PermanentCurrency currency,long amount,decimal percentage,float top)
        {
            var card=BluePanel(parent,"Selected case odds resource "+currency+" "+amount,new Rect(6,top,440,76),new Color(.055f,.13f,.2f,.98f));
            ShopCurrencyAmount(card,currency,amount,new Rect(18,10,276,56),LobbyPaper);
            LobbyNumber(card,CasePercent(percentage),new Rect(306,20,122,36),17,LobbyPaper);
        }
        void ShowCaseOpening(string pouchId)
        {
            try
            {
                var selected=SelectedCase(pouchId);if(selected==null)return;
                if(selected.IsOpened){if(selected.IsTutorial)ShowEconomyTutorial();else ShowPouchRoom();return;}
                Action back=selected.IsTutorial?(Action)ShowEconomyTutorial:ShowPouchRoom;
                var daily=guestProfile.Pouches.FirstOrDefault(p=>p.Id==pouchId);
                if(daily!=null)
                {
                    var room=guestProfileStore.ReadPouchRoom(Match.Config,PouchRoomConfiguration(),DateTime.UtcNow);
                    if(room.Profile!=null)guestProfile=room.Profile;
                    if(room.Status!=GuestPouchRoomStatus.Ready||room.Snapshot==null||!room.Snapshot.Slots.Any(s=>s.PouchId==pouchId&&s.CanOpen))
                    {ShowPouchRoom();return;}
                }
                CloseModal();modal=Panel(CanvasRoot,"Case opening",new Rect(0,0,540,960),new Color32(13,29,39,255));CaseBackdrop(modal);
                var glow=CaseGlow(modal,new Rect(10,220,520,520));
                var hit=HitArea(modal,"Tap selected case",new Rect(0,0,540,960));
                var tap=hit.gameObject.AddComponent<Button>();tap.targetGraphic=hit.GetComponent<Image>();
                hit.gameObject.AddComponent<CaseScreenSurface>();
                var picture=Panel(modal,"Articulated case artwork",new Rect(60,255,420,450),Color.clear,false).gameObject.AddComponent<CasePouchGraphic>();picture.Configure(CaseArtwork(selected));
                hit.SetAsLastSibling();
                GuestPouchOpenReceipt receipt=null;
#if !ERONYA_BOT_BETA
                bool fresh=false;
#endif
                var flow=hit.gameObject.AddComponent<CaseOpeningController>();
                flow.Configure(picture,null,hit.GetComponent<Button>(),()=>{
#if ERONYA_BOT_BETA
                    receipt=CommitSelectedCase(pouchId);return receipt!=null;
#else
                    receipt=CommitSelectedCase(pouchId,out fresh);
                    if(receipt!=null&&!fresh&&!selected.IsTutorial)
                    {
                        // A concurrent completion is not a second reveal.
                        receipt=null;ShowPouchRoom();return false;
                    }
                    return receipt!=null;
#endif
                },()=>{
                    RefreshDeckAvailability();RenderPage();
#if ERONYA_BOT_BETA
                    PlaySound(receipt.RewardKind==GuestPouchRewardKind.Character?"UI_desbloquear":"UI_monedas_recibir");
#else
                    if(!fresh||receipt.RewardKind!=GuestPouchRewardKind.Character||!CharacterUnlockFlourish.Supports(Match.Config.Get(receipt.CharacterId)))
                        PlaySound(receipt.RewardKind==GuestPouchRewardKind.Character?"UI_desbloquear":"UI_monedas_recibir");
#endif
                    if(selected.IsTutorial)ShowTutorialPouchReward();else ShowPouchRoomReward(receipt);
#if !ERONYA_BOT_BETA
                    if(fresh&&receipt.RewardKind==GuestPouchRewardKind.Character)CelebrateNewCharacter(receipt.CharacterId);
#endif
                },PlaySound,requiredTaps:1,glow:glow);
                if(!selected.IsTutorial)flow.Tap();
            }
            catch(Exception error) when(VendingStorageError(error))
            {ShowLobbyNotice("CASES",GameText.Spanish?"No se pudo cargar este Case.":"Couldn't load this Case.");}
        }
#if ERONYA_BOT_BETA
        GuestPouchOpenReceipt CommitSelectedCase(string pouchId)
        {
#else
        GuestPouchOpenReceipt CommitSelectedCase(string pouchId,out bool fresh)
        {
            fresh=false;
#endif
            if(pouchRoomBusy)return null;pouchRoomBusy=true;
            try
            {
                if(guestProfile.TutorialPouches.Any(p=>p.Id==pouchId))
                {
#if !ERONYA_BOT_BETA
                    bool wasOpen=guestProfile.TutorialPouches.Any(p=>p.Id==pouchId&&!string.IsNullOrEmpty(p.OpenedUtc));
#endif
                    guestProfile=guestProfileStore.OpenTutorialPouch(Match.Config);
                    var wallet=guestProfile.WalletEvents.Single(e=>e.Id==pouchId);
                    var character=guestProfile.TutorialPouches.Single(p=>p.Id==pouchId).CharacterId;
#if !ERONYA_BOT_BETA
                    fresh=!string.IsNullOrEmpty(character)&&!wasOpen;
#endif
                    return new GuestPouchOpenReceipt{PouchId=pouchId,CharacterId=character,
                        RewardKind=string.IsNullOrEmpty(character)?GuestPouchRewardKind.Resources:GuestPouchRewardKind.Character,Amounts=wallet.Amounts};
                }
                if(guestProfile.ProgressionPouches.Any(p=>p.Id==pouchId))
                {
                    var result=guestProfileStore.OpenProgressionPouch(Match.Config,PouchRoomConfiguration(),pouchId,DateTime.UtcNow);
#if !ERONYA_BOT_BETA
                    fresh=result.Status==GuestProgressionStatus.Opened;
#endif
                    if(result.Profile!=null)guestProfile=result.Profile;
                    if((result.Status==GuestProgressionStatus.Opened||result.Status==GuestProgressionStatus.AlreadyApplied)&&result.OpenReceipt!=null)
                        return new GuestPouchOpenReceipt{PouchId=pouchId,CharacterId=result.OpenReceipt.CharacterId,RewardKind=result.OpenReceipt.RewardKind,Amounts=result.OpenReceipt.Amounts};
                    return null;
                }
                if(!pendingPouchOpenRequests.TryGetValue(pouchId,out var request))
                {request=Guid.NewGuid().ToString("N");pendingPouchOpenRequests.Add(pouchId,request);}
                var opened=guestProfileStore.OpenPouch(Match.Config,PouchRoomConfiguration(),pouchId,request,DateTime.UtcNow);
#if !ERONYA_BOT_BETA
                fresh=opened.Status==GuestPouchRoomStatus.Opened;
#endif
                if(opened.Profile!=null)guestProfile=opened.Profile;
                if((opened.Status==GuestPouchRoomStatus.Opened||opened.Status==GuestPouchRoomStatus.AlreadyApplied)&&opened.OpenReceipt!=null)
                {pendingPouchOpenRequests.Remove(pouchId);return opened.OpenReceipt;}
            }
            catch(Exception error) when(VendingStorageError(error)){}
            finally{pouchRoomBusy=false;}
            return null;
        }
    }
}
