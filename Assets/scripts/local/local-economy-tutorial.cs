using System;
using System.Globalization;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        string economyTutorialModule;
        RectTransform economyTutorialReturn;
        bool EconomyTutorialActive => !string.IsNullOrEmpty(economyTutorialModule) && Match != null && Match.Phase == MatchPhase.Menu;

        bool StartEconomyTutorial(string module)
        {
            var profile=guestProfile?.ProfileId;var owner=Match;var requestedPage=menuPage;
            return ServiceEntryGuard.RunWhenVerified(()=>this!=null && ReferenceEquals(Match,owner) &&
                guestProfile?.ProfileId==profile && menuPage==requestedPage && StartEconomyTutorialVerified(module));
        }
        bool StartEconomyTutorialVerified(string module)
        {
            if (module != GuestTutorialModules.ProgressionCollection && module != GuestTutorialModules.FirstMachine ||
                Match == null || Match.Phase != MatchPhase.Menu || guestProfileStore == null || guestProfile == null ||
                !guestProfile.CanPlayTutorialModule(module)) return false;
            economyTutorialModule = module; ShowEconomyTutorial(); return true;
        }
        void ClearEconomyTutorialReturn()
        {
            if (economyTutorialReturn == null) return;
            economyTutorialReturn.gameObject.SetActive(false); Destroy(economyTutorialReturn.gameObject); economyTutorialReturn = null;
        }
        void ShowEconomyTutorialReturn()
        {
            ClearEconomyTutorialReturn(); if (!EconomyTutorialActive) return;
            economyTutorialReturn = LobbyButton(CanvasRoot, "Return to economy tutorial", new Rect(76,866,388,70), ShowEconomyTutorial, true);
            LobbyNumber(economyTutorialReturn, GameText.Spanish ? "VOLVER AL TUTORIAL" : "BACK TO TUTORIAL", new Rect(8,8,372,54), 22, LobbyInk);
            economyTutorialReturn.SetAsLastSibling();
        }
        void ExitEconomyTutorial()
        { HideTutorialGlove(); economyTutorialModule = null; ClearEconomyTutorialReturn(); CloseModal(); RenderPage(); }
        void EconomyTutorialError(Action retry)
        {
            HideTutorialGlove();ClearEconomyTutorialReturn();
            var box = LobbyModal("Economy tutorial retry", "TUTORIAL", 250,460,ExitEconomyTutorial);
            LobbyNumber(box, GameText.Spanish ? "No se pudo guardar el progreso." : "Couldn't save progress.", new Rect(24,104,444,100),25,LobbyPaper);
            var button = LobbyButton(box,"Retry economy tutorial",new Rect(84,304,324,82),retry,true);
            LobbyNumber(button,GameText.Spanish?"REINTENTAR":"RETRY",new Rect(8,8,308,66),26,LobbyInk);
        }
        bool ReloadEconomyTutorial()
        {
            guestProfile = guestProfileStore.Reload();
            return !guestProfileStore.NeedsRecovery && guestProfile != null;
        }
        void ShowEconomyTutorial()
        {
            if (!EconomyTutorialActive) return;
            ClearEconomyTutorialReturn();
            if(progressionRoad!=null)progressionRoad.Close();
            try { if (!ReloadEconomyTutorial()) { EconomyTutorialError(ShowEconomyTutorial); return; } }
            catch (Exception error) when (VendingStorageError(error)) { EconomyTutorialError(ShowEconomyTutorial); return; }
            bool collection = economyTutorialModule == GuestTutorialModules.ProgressionCollection;
            var box = LobbyModal("Economy tutorial", collection ? (GameText.Spanish?"TU COLECCIÓN":"YOUR COLLECTION") :
                (GameText.Spanish?"CAMINO DE COPAS":"TROPHY ROAD"),100,744,ExitEconomyTutorial);
            if(collection&&guestProfile.QuickOnboarding)
            {
                string message=guestProfile.QuickTutorialPoolComplete?(GameText.Spanish?"Ya tienes el equipo inicial completo. Este estuche conserva sus recursos.":"Your starter team is complete. This Case keeps its resource reward."):
                    (GameText.Spanish?"Abre tu estuche: un personaje nuevo de Naturalis con sus tres Tricks.":"Open your Case: a new Naturalis character with all three Tricks.");
                var received=guestProfile.TutorialPouches.FirstOrDefault(p=>!string.IsNullOrEmpty(p.OpenedUtc));
                if(received!=null)message=!string.IsNullOrEmpty(received.CharacterId)&&Match.Config.Get(received.CharacterId)?.IsMonster==true?
                    (GameText.Spanish?"Los Monsters son héroes que eliges para liderar tu equipo.":"Monsters are heroes you choose to lead your team."):
                    (GameText.Spanish?"Tu premio está guardado. ¡Ya puedes jugar!":"Your reward is saved. You are ready to play!");
                LobbyNumber(box,message,new Rect(32,130,428,150),25,LobbyPaper);
                bool opened=guestProfile.TutorialPouches.Any(p=>!string.IsNullOrEmpty(p.OpenedUtc));
                var open=TutorialMenuButton(box,"Tutorial blue pouch",opened?"":(GameText.Spanish?"ABRIR ESTUCHE":"OPEN CASE"),320,ShowTutorialPouch,opened);
                if(opened)open.gameObject.SetActive(false);
                var finish=TutorialMenuButton(box,"Continue economy tutorial",GameText.Spanish?"¡A JUGAR!":"LET’S PLAY!",550,FinishEconomyTutorial,false);
                finish.GetComponent<Button>().interactable=guestProfile.TutorialCollectionReady;
                ShowTutorialGlove(guestProfile.TutorialCollectionReady?finish:open);
            }
            else if (collection)
            {
                bool claimed = guestProfile.TutorialPouches.Count != 0;
                bool opened = claimed && !string.IsNullOrEmpty(guestProfile.TutorialPouches[0].OpenedUtc);
                TutorialMenuButton(box,"Tutorial blue pouch",opened?"":
                    claimed?(GameText.Spanish?"ABRIR CASE":"OPEN CASE"):(GameText.Spanish?"RECLAMAR CASE":"CLAIM CASE"),100,ShowTutorialPouch,opened);
                TutorialMenuButton(box,"Tutorial deck",GameText.Spanish?"VER MALETA":"VIEW BRIEF",198,()=>
                { OpenDecks(); if(ObserveEconomyTutorialView("deck")) ShowEconomyTutorialReturn(); },guestProfile.TutorialMenuVisits.Contains("deck"));
                TutorialMenuButton(box,"Tutorial collection",GameText.Spanish?"VER PERSONAJES":"VIEW CHARACTERS",296,()=>
                { OpenCharacterPicker(-2); if(ObserveEconomyTutorialView("collection")) ShowEconomyTutorialReturn(); },guestProfile.TutorialMenuVisits.Contains("collection"));
                TutorialMenuButton(box,"Tutorial abilities",GameText.Spanish?"EXPLORAR HABILIDADES":"EXPLORE ABILITIES",394,()=>
                { ShowAbilityCard(new OwnedUnit(Match.Config.Get(guestProfile.Starter.Deck.Monster)),false,true,-1,ShowEconomyTutorial); },guestProfile.TutorialMenuVisits.Contains("ability"));
                TutorialMenuButton(box,"Tutorial wallet",GameText.Spanish?"VER MONEDAS":"VIEW CURRENCIES",492,ShowTutorialWallet,guestProfile.TutorialMenuVisits.Contains("wallet"));
                var next = TutorialMenuButton(box,"Continue economy tutorial",GameText.Spanish?"CONTINUAR":"CONTINUE",622,FinishEconomyTutorial,false);
                next.GetComponent<Button>().interactable = guestProfile.TutorialCollectionReady;
            }
            else
            {
                LobbyNumber(box,GameText.Spanish?"Avanza por el camino de copas, reclama hitos y descubre los Cases de cada facción.":
                    "Advance along the trophy road, claim milestones and discover each faction's Cases.",new Rect(32,130,428,170),24,LobbyPaper);
                TutorialMenuButton(box,"Tutorial trophy road",GameText.Spanish?"VER CAMINO":"VIEW ROAD",360,()=> {
                    try {OpenProgressionRoad();ShowEconomyTutorialReturn();}
                    catch(Exception error) when(VendingStorageError(error)){EconomyTutorialError(ShowEconomyTutorial);}
                },guestProfile.TutorialMachineReady);
                var next=TutorialMenuButton(box,"Continue road tutorial",GameText.Spanish?"CONTINUAR":"CONTINUE",550,FinishEconomyTutorial,false);
                next.GetComponent<Button>().interactable=guestProfile.TutorialMachineReady;
            }
        }
        RectTransform TutorialMenuButton(Transform parent,string name,string caption,float y,Action action,bool complete)
        {
            var button=LobbyButton(parent,name,new Rect(30,y,432,78),action,true);
            button.GetComponent<Button>().interactable=EconomyTutorialControlAllowed(name);
            if(button.GetComponent<Button>().interactable)ShowTutorialGlove(button);
            LobbyNumber(button,(complete?"✓ ":"")+caption,new Rect(10,8,412,62),23,LobbyInk);
            return button;
        }
        bool ObserveEconomyTutorialView(string view)
        {
            if (!EconomyTutorialActive || economyTutorialModule != GuestTutorialModules.ProgressionCollection) return true;
            try { guestProfile=guestProfileStore.RecordTutorialMenuVisit(view); return true; }
            catch(Exception error) when(VendingStorageError(error))
            { EconomyTutorialError(()=>{if(ObserveEconomyTutorialView(view))ShowEconomyTutorial();}); return false; }
        }
        void ShowTutorialPouch()
        {
            try
            {
                guestProfile=guestProfileStore.ClaimTutorialPouch(Match.Config,PouchRoomConfiguration());
                var pouch=guestProfile.TutorialPouches.Single();
                if(!string.IsNullOrEmpty(pouch.OpenedUtc)){ShowEconomyTutorial();return;}
                ShowCaseOpening(pouch.Id);
                if(modal!=null&&modal.name=="Case opening")
                {
                    ShowTutorialGlove(modal.Find("Articulated case artwork") as RectTransform);
                    var hit=modal.Find("Tap selected case");
                    var flow=hit?.GetComponent<CaseOpeningController>();
                    if(flow!=null)hit.GetComponent<Button>().onClick.AddListener(()=>
                    {
                        if(flow!=null&&flow.Committed)HideTutorialGlove();
                    });
                }
            }
            catch(Exception error) when(VendingStorageError(error)){EconomyTutorialError(ShowTutorialPouch);}
        }
        void ShowTutorialPouchReward()
        {
            var pouch=guestProfile.TutorialPouches.Single();
            var amounts=guestProfile.WalletEvents.Single(e=>e.Id==pouch.Id).Amounts;
            bool character=!string.IsNullOrEmpty(pouch.CharacterId);
            ShowCaseRewardPresentation(character?new[]{pouch.CharacterId}:Array.Empty<string>(),amounts,ShowEconomyTutorial,
                character?(GameText.Spanish?"PERSONAJE DESBLOQUEADO":"CHARACTER UNLOCKED"):
                    (GameText.Spanish?"RECURSOS OBTENIDOS":"RESOURCES RECEIVED"),
                character,"Tutorial pouch reward","Continue tutorial reward");
        }
        void ShowTutorialWallet()
        {
            try
            {
                if(!ReloadEconomyTutorial()){EconomyTutorialError(ShowTutorialWallet);return;}
                var box=LobbyModal("Tutorial wallet",GameText.Spanish?"TUS MONEDAS":"YOUR CURRENCIES",180,620,ShowEconomyTutorial);
                var currencies=new[]{PermanentCurrency.Earthcoins,PermanentCurrency.Suncoins,PermanentCurrency.Saturncoins};
                for(int i=0;i<currencies.Length;i++)
                {
                    HeaderImage(box,VendingCurrencyIcon(currencies[i]),new Rect(64,112+i*104,60,60));
                    LobbyNumber(box,guestProfile.FreeBalance(currencies[i]).ToString(CultureInfo.InvariantCulture),new Rect(140,112+i*104,320,60),26,LobbyPaper,TextAnchor.MiddleLeft);
                }
                LobbyNumber(box,GameText.Spanish?"Se conservan entre partidas.":"Kept between matches.",new Rect(24,432,444,44),22,LobbyPaper);
                TutorialMenuButton(box,"Continue tutorial wallet",GameText.Spanish?"CONTINUAR":"CONTINUE",512,ShowEconomyTutorial,false);
                ObserveEconomyTutorialView("wallet");
            }
            catch(Exception error) when(VendingStorageError(error)){EconomyTutorialError(ShowTutorialWallet);}
        }
        void ShowTutorialPreviousDraw(GuestWalletEvent receipt)
        {
            var catalogue=VendingCatalogueOverride??Resources.Load<PlayerMachineCatalogue>("MonsterPouch/VendingCatalogue");
            var entry=catalogue.Machines.FirstOrDefault(e=>e.Configuration.Definition.MachineId==receipt.MachineId);
            if(entry==null){EconomyTutorialError(ShowEconomyTutorial);return;}
            ShowVendingReward(entry,receipt);
        }
        void ContinueTutorialMachineReward(PlayerMachineEntry entry,GuestWalletEvent receipt)
        {
            if(!EconomyTutorialActive||economyTutorialModule!=GuestTutorialModules.FirstMachine){ShowVendingMachine(entry);return;}
            try { guestProfile=guestProfileStore.RecordTutorialMachineReward(receipt.Id);FinishEconomyTutorial(); }
            catch(Exception error) when(VendingStorageError(error)){EconomyTutorialError(()=>ContinueTutorialMachineReward(entry,receipt));}
        }
        void FinishEconomyTutorial()
        {
            try
            {
                var status=guestProfileStore.CompleteTutorialModule(economyTutorialModule,Match.Config);
                if(status!=LocalGuestProfileStore.TutorialStepResult.Completed&&status!=LocalGuestProfileStore.TutorialStepResult.AlreadyCompleted)
                {EconomyTutorialError(FinishEconomyTutorial);return;}
                guestProfile=guestProfileStore.Reload();economyTutorialModule=null;ClearEconomyTutorialReturn();ContinueTutorialFromMenu();
            }
            catch(Exception error) when(VendingStorageError(error)){EconomyTutorialError(FinishEconomyTutorial);}
        }
    }
}


