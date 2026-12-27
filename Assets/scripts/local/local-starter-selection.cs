using System;
using System.Collections;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        string starterSelectionError;
        bool starterSelectionComplete;
        bool tutorialLaunchQueued,tutorialLaunchAttempted;
        bool StarterSelectionOpen=>modal!=null&&modal.name=="Starter selection";
        bool CanResumeFirstContactTutorial=>guestProfile!=null&&guestProfileError==null&&
            guestProfile.OnboardingStage==GuestOnboardingStage.Tutorial&&
            !guestProfile.CompletedTutorialModules.Contains("first-contact")&&starterSelectionComplete;

        bool RenderStarterSelection()
        {
            if(guestProfile==null||!guestProfile.OnboardingRequired||guestProfile.HasLegacyAccess||guestProfileError!=null)
                return false;
            if(starterSelectionComplete){QueuePendingTutorial();return false;}
            // Guests created before this screen may already have customized decks.
            // Their choices take precedence over a new introduction.
            if(guestProfile.CollectionMode==GuestCollectionMode.Legacy&&guestProfile.Starter==null&&deckStorageLoaded&&deckRevision!=0)
            {starterSelectionComplete=true;return false;}
            if(starterSelectionError==null&&PrepareStarterDeck())
            {QueuePendingTutorial();return false;}

            // A write failure must not open a choice screen or silently create
            // a different team. Retry reads the existing receipt before applying it.
            Backdrop(homeBackground);
            CloseModal();
            modal=Panel(CanvasRoot,"Starter selection",new Rect(0,0,540,960),new Color(.015f,.06f,.18f,.97f));
            var box=BluePanel(modal,"Starter recovery",new Rect(16,288,508,384),paper);
            Label(box,GameText.Spanish?"TU EQUIPO":"YOUR TEAM",new Rect(16,24,476,62),29,blueFrame,FontStyle.Bold);
            Label(box,StarterSelectionMessage(),new Rect(24,96,460,136),19,blueFrame);
            var retry=GameButton(box,GameText.Spanish?"REINTENTAR":"RETRY",new Rect(74,266,360,78),()=>
            {
                starterSelectionError=null;CloseModal();RenderPage();
            },true,23,"UI_confirmar");
            retry.name="Retry starter selection";
            return true;
        }

        bool PrepareStarterDeck()
        {
            if(guestProfile.Starter!=null)return TryApplyStarterDeck();
            try
            {
                // ChooseStarter validates the current catalogue, locks the profile
                // and preserves any selection committed by a concurrent session.
                var result=guestProfileStore.ChooseStarter(Match.Config,"cael");
                if(result==LocalGuestProfileStore.SelectionResult.InvalidCatalogue||result==LocalGuestProfileStore.SelectionResult.InvalidStarter)
                {starterSelectionError="catalogue";return false;}
                if(result==LocalGuestProfileStore.SelectionResult.RecoveryRequired)
                {starterSelectionError="recovery";return false;}
                guestProfile=guestProfileStore.Reload();
                if(guestProfileStore.NeedsRecovery){starterSelectionError="recovery";return false;}
                if(result==LocalGuestProfileStore.SelectionResult.NotRequired)
                {starterSelectionComplete=true;return true;}
                if(guestProfile.Starter==null){starterSelectionError="save";return false;}
                return TryApplyStarterDeck();
            }
            catch(Exception error) when(IsDeckStorageError(error))
            {starterSelectionError=error is NotSupportedException?"version":"save";return false;}
        }

        void QueuePendingTutorial()
        {
            if(tutorialLaunchAttempted||guestProfile.OnboardingStage!=GuestOnboardingStage.Tutorial||
                !GuestTutorialModules.IsImplemented(guestProfile.NextTutorialModuleId))return;
            tutorialLaunchAttempted=tutorialLaunchQueued=true;
            StartCoroutine(EnterPendingTutorial());
        }
        IEnumerator EnterPendingTutorial()
        {
            // Leave the menu render before the training session rebuilds the board.
            yield return null;
            tutorialLaunchQueued=false;
            if(Match.Phase==MatchPhase.Menu)StartNextTutorial();
        }

        bool TryApplyStarterDeck()
        {
            try
            {
                if(!deckStorageLoaded)LoadDeckStorage();
                if(!deckStorageLoaded){starterSelectionError="save";return false;}
                var result=deckStore.ApplyStarterSelection(guestProfile.ProfileId,guestProfile.Starter,deckRevision,Match.Config);
                if(result==LocalDeckStore.StarterApplyResult.Applied||result==LocalDeckStore.StarterApplyResult.AlreadyApplied)
                {
                    LoadDeckStorage();ApplyDeck();
                    if(deckStorageError!=null){starterSelectionError="save";return false;}
                    starterSelectionComplete=true;starterSelectionError=null;return true;
                }
                if(result==LocalDeckStore.StarterApplyResult.Conflict)
                {
                    // A pre-existing or concurrently edited deck wins. Do not trap
                    // its owner in a retry loop that can never replace revision 0.
                    deckAvailabilityNeedsConfirmation=true;
                    LoadDeckStorage();ApplyDeck();
                    if(deckStorageError!=null){starterSelectionError="save";return false;}
                    deckStorageError="conflict";starterSelectionComplete=true;
                    starterSelectionError=null;return true;
                }
                starterSelectionError=result==LocalDeckStore.StarterApplyResult.Conflict?"conflict":
                    result==LocalDeckStore.StarterApplyResult.RecoveryRequired?"recovery":"catalogue";
            }
            catch(Exception error) when(IsDeckStorageError(error))
            {starterSelectionError=error is NotSupportedException?"version":"save";}
            return false;
        }

        string StarterSelectionMessage()
        {
            if(starterSelectionError=="conflict")return GameText.Spanish?"Tus mazos cambiaron en otra sesión. Se han conservado.":"Your decks changed in another session. They have been preserved.";
            if(starterSelectionError=="catalogue")return GameText.Spanish?"No se pudo cargar el equipo inicial. Reintenta cuando termine la carga.":"The starter team could not be loaded. Please retry once loading finishes.";
            if(starterSelectionError=="recovery"||starterSelectionError=="version")return GameText.Spanish?"El guardado necesita recuperación o una versión más reciente. Tu elección se conserva.":"Your save needs recovery or a newer version. Your choice is preserved.";
            return GameText.Spanish?"No se pudo guardar. Reintenta para conservar tu elección.":"Saving failed. Retry to keep your choice.";
        }
    }
}
