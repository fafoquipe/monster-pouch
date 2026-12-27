using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        MatchEntryLoadingScreen duelSearchScreen;
        bool duelErrorDisplayed;
        AutomaticDuelState lastAudibleDuelState;
        bool friendlyOpponentPresent;

        void ObserveDuelSounds()
        {
            var state=online.DuelState;
            if(lastAudibleDuelState!=state)
            {
                lastAudibleDuelState=state;
                if(state==AutomaticDuelState.Searching)PlaySound("UI_partida_buscar");
                else if(state==AutomaticDuelState.Matched)PlaySound("UI_rival_encontrado");
            }
            bool opponent=online.Active&&!online.AutomaticDuel&&online.HasOpponent;
            if(opponent&&!friendlyOpponentPresent)PlaySound("UI_rival_encontrado");
            friendlyOpponentPresent=opponent;
        }

        long ReadAutomaticDuelTrophies()
        {
            if (!ReloadGuestAvailability() || !TrophyProfileReady || TrophySavePending)
                throw new InvalidOperationException("Trophy profile is not ready.");
            return AccountTrophies;
        }
#if ERONYA_BOT_BETA
        public void OpenAutomaticDuel() { }
#else
        public async void OpenAutomaticDuel()
        {
            if (enteringOfflineMatch||Match==null||Match.IsOnline||Match.Phase!=MonsterPouch.Gameplay.Match.MatchPhase.Menu) return;
            if (online.DuelPending&&online.DuelState!=AutomaticDuelState.Failed) { ShowAutomaticDuelSearch(); return; }
            if (online.Active || online.Busy) return;
            // Recovery runs before validating a new local deck. A saved server
            // reservation must survive local collection/deck changes.
            SyncDuelDeck();
            string teamOwner=ViewingDuelDeck?duelRoster.Owner:string.Empty;
            ShowAutomaticDuelSearch();
            try { await online.SearchCanonicalDuel(chosen,chosenWhelps.ToArray(),teamOwner,!duelDeckEdited); }
            catch(Exception error)
            {
                if(this==null||!isActiveAndEnabled)return;
                Debug.LogWarning("Duel entry failed: "+error.GetType().Name);
                ShowAutomaticDuelFailure();
            }
        }
        void LinkPlayGamesForDuel()
        {
            if(online==null||online.Busy||online.Active||online.DuelPending||googleAccountBusy||
                online.DuelState!=AutomaticDuelState.Failed||!online.CanonicalDuelSelected||
                !OnlineRoom.RequiresPlayGamesLink(online.DuelFailureCode))return;
            CancelDuelSearch();
            if(!GoogleAccountSafeMenu||!new Accounts.EronyaGooglePlayGames(googlePlayConfigured).Available)
            {ShowGoogleAccountMenu();return;}
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(DevelopmentAccountActive){ShowGoogleAccountMenu();return;}
#endif
            GoogleOperation(async () =>
            {
                await GoogleAccounts.LinkGuestAsync();
                await RefreshCanonicalLobbyAfterGoogleLinkAsync();
                if(this==null||!isActiveAndEnabled||applicationPaused||!GoogleAccountSafeMenu||
                    online==null||online.DuelState!=AutomaticDuelState.Idle||enteringOfflineMatch)return;
                OpenAutomaticDuel();
            });
        }
#endif
        void ShowAutomaticDuelSearch()
        {
            roomView = null;
            CloseModal(); joinPanel = null; keyboardShift = 0;
            roomView = "duel"; duelErrorDisplayed = false;
            // The modal owns search lifetime; the single artwork canvas owns presentation.
            modal = Panel(CanvasRoot, "Automatic duel", new Rect(0, 0, 540, 960), Color.clear);
            duelSearchScreen=MatchEntryLoadingScreen.Show(GameText.Spanish?"Comprobando tu partida…":"Checking your match…",CancelDuelSearch,true);
            modal.gameObject.AddComponent<AutomaticDuelScreenLifetime>().Closed = () =>
            {
                if (this==null||Match==null||roomView != "duel" || Match.IsOnline) return;
                DismissAutomaticDuelLoading();
                if(online.CanonicalDuelSelected){online.CancelCanonicalDuel();return;}
                roomView = null; online.Leave();
            };
        }
        void DismissAutomaticDuelLoading()
        {
            if(duelSearchScreen!=null)duelSearchScreen.Dismiss();
            duelSearchScreen=null;
        }
        void CancelDuelSearch()
        {
            if(online.CanonicalDuelSelected&&(online.DuelPending||online.DuelState==AutomaticDuelState.Failed))
            {online.CancelCanonicalDuel();return;}
            if(online.DuelPending && online.DuelState==AutomaticDuelState.Searching)PlaySound("UI_partida_cancelar");
            roomView = null; DismissAutomaticDuelLoading();online.Leave(); CloseModal();
        }
        void HandleOnlineFailure()
        {
            if (online.AutomaticDuel) ShowAutomaticDuelFailure();
            else if(roomView=="join"&&joinPanel!=null&&modal!=null)RefreshOnlineRoom();
            else OpenOnline();
        }
        void ShowAutomaticDuelFailure()
        {
            DismissAutomaticDuelLoading();
            roomView = null; duelErrorDisplayed = true;
            var box = RoomModal("Automatic duel", GameText.Spanish ? "DUELO" : "DUEL", 290, 380, CancelDuelSearch);
            roomView = "duel";
            Label(box, online.CanonicalDuelSelected?OnlineRoom.CanonicalFailureText(online.DuelFailureCode):
                GameText.Spanish ? "No se pudo conectar con un rival. Vuelve a intentarlo." : "Could not connect to an opponent. Please try again.", new Rect(24, 82, 444, 138), 20, Color.white);
#if !ERONYA_BOT_BETA
            if(online.CanonicalDuelSelected&&!online.DuelPending&&OnlineRoom.RequiresPlayGamesLink(online.DuelFailureCode))
            {
                GameButton(box,GameText.Spanish?"VINCULAR Y JUGAR":"LINK AND PLAY",new Rect(84,232,324,68),LinkPlayGamesForDuel,true,22,null);
                return;
            }
#endif
            bool transfer = online.CanonicalDuelSelected && !online.DuelPending && OnlineRoom.RequiresProgressTransfer(online.DuelFailureCode);
            if(online.CanonicalDuelSelected && !online.DuelPending && OnlineRoom.RequiresTeamReview(online.DuelFailureCode))
            {
                GameButton(box,GameText.Spanish?"MALETÍN":"BRIEF",new Rect(84,232,324,68),()=>
                { CancelDuelSearch();OpenDecks(); },true,25,null);
                return;
            }
            string action = transfer ? GameText.Back : (GameText.Spanish ? "REINTENTAR" : "RETRY");
            GameButton(box, action, new Rect(84, 232, 324, 68), transfer ? (Action)CancelDuelSearch : OpenAutomaticDuel, true, 25, null);
        }
        // The room can stay silent for the rest of the match. Commit is a Match
        // event. Release only the search owner, leaving the fade on its own canvas.
        void RetireCommittedDuelSearch()
        {
            if(roomView!="duel"||Match==null||!Match.IsOnline)return;
            if(duelSearchScreen!=null)duelSearchScreen.SetCancellation(null);
            duelSearchScreen=null;
            roomView=null;
            if(modal!=null&&modal.name=="Automatic duel")CloseModal();
        }
        bool RefreshAutomaticDuel()
        {
            if (roomView != "duel") return false;
            if(online.DuelState==AutomaticDuelState.Matched||online.AdmissionPending||Match.IsOnline)
            {
                // Transfer the SAME canvas to authority; closing search cannot dismiss it.
                if(duelSearchScreen!=null)duelSearchScreen.SetCancellation(null);
                if(Match.IsOnline)RetireCommittedDuelSearch();
                return true;
            }
            if (modal == null || modal.name != "Automatic duel")
            {
                if(online.CanonicalDuelSelected&&online.DuelPending){ShowAutomaticDuelSearch();return true;}
                // Closing/replacing the screen cannot leave an invisible search.
                roomView = null;DismissAutomaticDuelLoading();online.Leave(); return true;
            }
            if (online.DuelState == AutomaticDuelState.Failed && (!online.DuelPending||online.CanonicalDuelSelected))
            {
                if (!duelErrorDisplayed) ShowAutomaticDuelFailure();
                return true;
            }
            if (online.DuelState == AutomaticDuelState.Idle && !online.DuelPending)
            { roomView = null;DismissAutomaticDuelLoading();CloseModal();return true; }
            if (duelSearchScreen != null && !duelErrorDisplayed)
                duelSearchScreen.SetStatus(online.DuelState == AutomaticDuelState.Cancelling ?
                    (GameText.Spanish ? "Confirmando cancelación…" : "Confirming cancellation…") : online.CanonicalDuelSelected?GameText.Resolve(online.Status):
                    (GameText.Spanish ? "Esperando rival…" : "Waiting for an opponent…"));
            return true;
        }
    }

    sealed class AutomaticDuelScreenLifetime : MonoBehaviour
    {
        public Action Closed;
        void OnDisable() { Closed?.Invoke(); }
    }
}
