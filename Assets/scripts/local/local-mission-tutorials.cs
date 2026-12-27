using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Presentation only. Tutorial runners and the profile store retain authority
    // over prerequisites, objective completion and reward receipts.
    public static class LobbyTutorialMissions
    {
        public static bool Completed(LocalGuestProfile profile,string id)=>profile!=null&&
            (profile.CompletedTutorialModules.Contains(id)||profile.CompletedMiniTutorialModules.Contains(id));
        public static string[] Ordered(LocalGuestProfile profile)=>GuestTutorialModules.OrderedIds
            .Where(GuestTutorialModules.IsImplemented).OrderBy(id=>Completed(profile,id)?1:0).ToArray();
        public static bool CanStart(LocalGuestProfile profile,string id)=>profile!=null&&!profile.HasLegacyAccess&&
            profile.Starter!=null&&GuestTutorialModules.IsImplemented(id)&&profile.CanPlayTutorialModule(id)&&
            (id!=GuestTutorialModules.FirstContact||profile.OnboardingStage==GuestOnboardingStage.Tutorial||
                profile.QuickOnboarding&&Completed(profile,id));
        public static bool CharacterReward(LocalGuestProfile profile,string id)=>profile!=null&&profile.QuickOnboarding&&
            GuestTutorialModules.CharacterMiniIds.Contains(id);
    }

    public sealed partial class LocalGameUI
    {
        void ShowMissionTutorials()
        {
            if(Match==null||Match.Phase!=MatchPhase.Menu)return;
            // Use the existing guarded read path, without completing objectives
            // or claiming any reward from this presentation.
            bool ready=ReloadGuestAvailability()&&guestProfileError==null;
            var box=LobbyModal("Lobby missions panel",GameText.Spanish?"MISIONES":"MISSIONS",62,828,CloseModal);
            string explanation=GameText.Spanish?"Aprende a jugar. Repetir no duplica los premios.":"Learn to play. Replaying does not duplicate rewards.";
            if(!ready)explanation=GameText.Spanish?"No se pudo leer tu progreso. Cierra y vuelve a intentarlo.":"Could not read your progress. Close and try again.";
            else if(guestProfile.HasLegacyAccess||guestProfile.Starter==null)
                explanation=GameText.Spanish?"Estos ejercicios requieren el equipo del tutorial inicial. Tu perfil conserva su progreso.":"These exercises require the starter tutorial team. Your profile keeps its progress.";
            LobbyNumber(box,explanation,new Rect(24,82,444,82),18,LobbyPaper);
            var viewport=HitArea(box,"Mission tutorials viewport",new Rect(16,174,460,626));
            viewport.gameObject.AddComponent<RectMask2D>();
            var ids=LobbyTutorialMissions.Ordered(guestProfile);
            int complete=ids.Count(id=>LobbyTutorialMissions.Completed(guestProfile,id));
            float height=ids.Length*154+(complete>0?56:0);
            var content=Panel(viewport,"Mission tutorials content",new Rect(0,0,460,Mathf.Max(626,height)),Color.clear,false);
            var scroll=viewport.gameObject.AddComponent<ScrollRect>();scroll.viewport=viewport;scroll.content=content;
            scroll.horizontal=false;scroll.vertical=true;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=35;
            float y=0;bool completedHeading=false;
            foreach(string id in ids)
            {
                bool done=LobbyTutorialMissions.Completed(guestProfile,id);
                if(done&&!completedHeading)
                {
                    LobbyNumber(content,GameText.Spanish?"MISIONES COMPLETADAS":"COMPLETED MISSIONS",new Rect(8,y,444,48),22,LobbyGold);
                    y+=56;completedHeading=true;
                }
                bool available=ready&&LobbyTutorialMissions.CanStart(guestProfile,id)&&guestProfileStore!=null;
                var row=LobbyButton(content,"Review tutorial "+id,new Rect(8,y,444,144),()=>StartMissionTutorial(id),true);
                row.GetComponent<Button>().interactable=available;
                Label(row,MissionTutorialTitle(id),new Rect(16,12,292,54),20,LobbyInk,FontStyle.Bold,TextAnchor.MiddleLeft);
                string state=done?(GameText.Spanish?"COMPLETADA · REPETIR":"COMPLETED · REPLAY"):
                    available?(GameText.Spanish?"JUGAR":"PLAY"):(GameText.Spanish?"PENDIENTE":"PENDING");
                LobbyNumber(row,state,new Rect(16,98,292,32),16,LobbyInk,TextAnchor.MiddleLeft);
                MissionTutorialReward(row,id);
                y+=154;
            }
            scroll.verticalNormalizedPosition=1;
        }
        void StartMissionTutorial(string id)
        {
            if(!ReloadGuestAvailability()||guestProfileError!=null||!LobbyTutorialMissions.CanStart(guestProfile,id))
            {ShowMissionTutorials();return;}
            bool started=id==GuestTutorialModules.FirstContact?StartFirstContactTutorial():
                id==GuestTutorialModules.ProgressionCollection||id==GuestTutorialModules.FirstMachine?StartEconomyTutorial(id):StartGuidedTutorial(id);
            if(!started)ShowMissionTutorials();
        }
        void MissionTutorialReward(Transform row,string id)
        {
            bool character=LobbyTutorialMissions.CharacterReward(guestProfile,id);
            bool collection=id==GuestTutorialModules.ProgressionCollection&&guestProfile!=null&&!guestProfile.HasLegacyAccess;
            if(!character&&!collection)return;
            // Minis award a Naturalis character directly; this artwork represents
            // that existing reward, and does not manufacture an inventory pouch.
            string world=guestProfile.QuickOnboarding?"naturalis":null;
            var art=Panel(row,"Mission reward "+id,new Rect(322,10,108,90),Color.clear,false).gameObject.AddComponent<Image>();
            art.sprite=CaseArtwork(guestProfile.QuickOnboarding?GuestPouchKind.Faction:GuestPouchKind.Blue,world,null);
            art.color=Color.white;art.preserveAspect=true;art.raycastTarget=false;
        }
        static string MissionTutorialTitle(string id)
        {
            switch(id)
            {
                case GuestTutorialModules.FirstContact:return GameText.Spanish?"PRIMER CONTACTO":"FIRST CONTACT";
                case GuestTutorialModules.Positioning:return GameText.Spanish?"POSICIONAMIENTO":"POSITIONING";
                case GuestTutorialModules.AttacksHealth:return GameText.Spanish?"ATAQUES Y VIDA":"ATTACKS AND HEALTH";
                case GuestTutorialModules.SimpleCombat:return GameText.Spanish?"COMBATE SENCILLO":"SIMPLE COMBAT";
                case GuestTutorialModules.PreparationEconomy:return GameText.Spanish?"PREPARACIÓN Y ECONOMÍA":"PREPARATION AND ECONOMY";
                case GuestTutorialModules.TacticalBank:return GameText.Spanish?"BANCO TÁCTICO":"TACTICAL BANK";
                case GuestTutorialModules.ProgressionCollection:return GameText.Spanish?"COLECCIÓN Y ESTUCHE":"COLLECTION AND CASE";
                default:return GameText.Spanish?"CAMINO DE COPAS":"TROPHY ROAD";
            }
        }
    }
}
