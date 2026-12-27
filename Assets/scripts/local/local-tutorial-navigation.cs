using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        bool CanResumeTutorial=>guestProfile!=null&&guestProfileError==null&&
            guestProfile.OnboardingStage==GuestOnboardingStage.Tutorial&&starterSelectionComplete&&
            GuestTutorialModules.IsImplemented(guestProfile.NextTutorialModuleId);

        public bool StartNextTutorial()
        {
            if(!CanResumeTutorial||Match==null||Match.Phase!=MatchPhase.Menu)return false;
            string module=guestProfile.NextTutorialModuleId;
            if(module==GuestTutorialModules.ProgressionCollection||module==GuestTutorialModules.FirstMachine)return StartEconomyTutorial(module);
            return module==GuestTutorialModules.FirstContact?StartFirstContactTutorial():StartGuidedTutorial(module);
        }

        // Called only after a completed exercise has committed its receipt. The
        // next module starts in the same session; an ordinary Exit stays in Menu.
        void ContinueTutorialFromMenu()
        {
            HideTutorialGlove();firstContactActive=false;firstContactPlayer=null;
            CloseModal();CloseBankContents();SelectedId=null;
            Match.Menu();
            if(!StartNextTutorial())RenderPage();
        }

        void ShowTutorialReviewMenu()=>ShowLobbyMissions();
    }
}
