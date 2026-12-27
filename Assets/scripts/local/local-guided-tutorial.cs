using System;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        string guidedModuleId,guidedSaveError,guidedWhelpId;
#if !ERONYA_BOT_BETA
        string freshTutorialMonster;
#endif
        bool guidedActive,guidedCompleted,guidedSaved;
        readonly bool[] guidedActions=new bool[StarterActionCount];
        PouchState guidedPlayer;
        int guidedInitialRerolls,guidedBankCoins,guidedBankCost,guidedBankCopies,guidedBankTricks;
        public bool GuidedTutorialActive=>guidedActive&&Match!=null&&Match.IsTraining&&
            Match.Phase!=MatchPhase.Menu&&ReferenceEquals(Match.Player,guidedPlayer);

        public bool StartGuidedTutorial(string moduleId)
        {
            var profile=guestProfile?.ProfileId;var owner=Match;var requestedPage=menuPage;
            return ServiceEntryGuard.RunWhenVerified(()=>this!=null && ReferenceEquals(Match,owner) &&
                guestProfile?.ProfileId==profile && menuPage==requestedPage && StartGuidedTutorialVerified(moduleId));
        }
        bool StartGuidedTutorialVerified(string moduleId)
        {
            if(!TryGuidedLesson(moduleId,out var lesson)||guestProfile==null||guestProfile.HasLegacyAccess||
                guestProfileError!=null||guestProfileStore==null||guestProfile.Starter==null||
                Match==null||Match.Phase!=MatchPhase.Menu||
                !guestProfile.CanPlayTutorialModule(moduleId))return false;
            CloseModal();CloseBankContents();SelectedId=null;selectedOfferSlot=-1;
            guidedActive=false;guidedCompleted=guidedSaved=false;guidedSaveError=null;Array.Clear(guidedActions,0,guidedActions.Length);
#if !ERONYA_BOT_BETA
            freshTutorialMonster=null;
#endif
            var starter=guestProfile.Starter.Deck;
            guidedStarterCombat=guestProfile.QuickOnboarding&&lesson==TrainingLesson.SimpleCombat;
            bool started=guidedStarterCombat?Match.StartStarterTraining(starter.Monster,starter.Whelps,starterHeroCell):
                Match.StartTraining(starter.Monster,starter.Whelps,lesson);
            starterHeroCell=null;
            if(!started)return false;
            guidedModuleId=moduleId;guidedPlayer=Match.Player;guidedActive=true;
            guidedWhelpId=Match.TrainingWhelpId;guidedInitialRerolls=Match.Player.Rerolls;
            RenderPage();return true;
        }

        static bool TryGuidedLesson(string id,out TrainingLesson lesson)
        {
            switch(id)
            {
                case "positioning":lesson=TrainingLesson.Positioning;return true;
                case "attacks-health":lesson=TrainingLesson.AttacksHealth;return true;
                case "simple-combat":lesson=TrainingLesson.SimpleCombat;return true;
                case "preparation-economy":lesson=TrainingLesson.PreparationEconomy;return true;
                case "tactical-bank":lesson=TrainingLesson.TacticalBank;return true;
                default:lesson=TrainingLesson.FirstContact;return false;
            }
        }

        bool GuidedUsesBrief=>guidedStarterCombat&&Match.Phase==MatchPhase.Preparation||guidedModuleId=="preparation-economy"||guidedModuleId=="tactical-bank";
        int GuidedActionCount=>guidedStarterCombat?StarterActionCount:guidedModuleId=="attacks-health"?4:3;
        int GuidedCompletedActions
        {
            get{int done=0;for(int i=0;i<GuidedActionCount;i++)if(guidedActions[i])done++;return done;}
        }
        int GuidedNextAction
        {
            get{for(int i=0;i<GuidedActionCount;i++)if(!guidedActions[i])return i;return GuidedActionCount;}
        }

        bool RenderGuidedTutorial()
        {
            if(!GuidedTutorialActive)return false;
            foreach(var pair in Match.Actors)CreateBar(pair.Value,pair.Key);
            if(GuidedUsesBrief)
            {
                RenderBrief();
                if(readyButton!=null)readyButton.gameObject.SetActive(false);
            }
            var header=Panel(page,"Guided tutorial",new Rect(16,14,508,82),ink,false);
            Label(header,GuidedTitle(),new Rect(12,8,260,66),21,gold,FontStyle.Bold,TextAnchor.MiddleLeft);
            var restart=GameButton(header,GameText.Spanish?"REPETIR":"RESTART",new Rect(280,7,106,68),RestartGuidedTutorial,false,16);
            restart.name="Restart guided tutorial";
            var exit=GameButton(header,GameText.Spanish?"SALIR":"EXIT",new Rect(390,7,106,68),ExitGuidedTutorial,false,17);
            exit.name="Exit guided tutorial";
            // Economy exercises keep the actual Brief and bank in their usual
            // positions; their instructions occupy the unused opposing half.
            float top=GuidedUsesBrief?100:CardTableArena.BriefTop+4;
            var guide=Panel(page,"Guided tutorial instructions",new Rect(16,top,508,204),ink,false);
            bool showMonster=!GuidedUsesBrief&&Match.Player.Monster.Location==UnitLocation.Brief;
            if(showMonster)
            {
                var monster=Match.Player.Monster;
                var card=HitArea(guide,"Guided tutorial Monster",new Rect(12,12,100,112));
                Portrait(card,monster.Definition.Id,new Rect(6,0,88,88));AddUnitGesture(card,monster,false);
                Label(card,monster.Definition.DisplayName,new Rect(0,90,100,22),16,gold,FontStyle.Bold);
                if(SelectedId==monster.Definition.Id)PixelBorder(card,gold,2);
            }
            var copy=Label(guide,GuidedInstruction(),new Rect(showMonster?132:16,8,showMonster?360:476,110),20,Color.white,FontStyle.Normal,TextAnchor.MiddleLeft);
            BeginTutorialHint(copy.rectTransform);
            Label(guide,GuidedCompletedActions+" / "+GuidedActionCount,new Rect(16,144,84,40),19,gold,FontStyle.Bold);
            if(guidedCompleted)
            {
                string completedLabel=CanResumeTutorial?(GameText.Spanish?"CONTINUAR":"CONTINUE"):
                    (GameText.Spanish?"VOLVER AL MENÚ":"BACK TO MENU");
                var finish=GameButton(guide,guidedSaved?completedLabel:
                    (GameText.Spanish?"REINTENTAR GUARDADO":"RETRY SAVE"),new Rect(132,128,360,68),()=>
                    {
                        if(guidedSaved)FinishQuickGuidedTutorial();
                        else{SaveGuidedCompletion();RenderPage();}
                    },true,18);
                finish.name=guidedSaved?"Continue guided tutorial":"Retry guided tutorial";
                SetTutorialHint(finish);
            }
            else if((guidedModuleId=="attacks-health"&&guidedActions[0]&&guidedActions[1]||
                guidedModuleId=="simple-combat"&&CanBeginGuidedDuel)&&Match.Phase==MatchPhase.Preparation)
            {
                var begin=GameButton(guide,GameText.Spanish?"COMENZAR COMBATE":"START COMBAT",new Rect(132,128,360,68),BeginGuidedCombat,true,18);
                begin.name="Begin guided combat";
                SetTutorialHint(begin);
            }
            else if(guidedModuleId=="simple-combat"&&Match.TrainingCombatFinished&&!Match.TrainingCombatWon)
            {
                var retry=GameButton(guide,GameText.Spanish?"VOLVER A INTENTAR":"TRY AGAIN",new Rect(132,128,360,68),RestartGuidedTutorial,true,18);
                retry.name="Retry guided combat";
                SetTutorialHint(retry);
            }
            else if(Match.Phase==MatchPhase.Preparation)GuideCurrentAction(guide,restart);
            return true;
        }

        string GuidedTitle()
        {
            switch(guidedModuleId)
            {
                case "positioning":return GameText.Spanish?"2 · POSICIONAMIENTO":"2 · POSITIONING";
                case "attacks-health":return GameText.Spanish?"3 · ATAQUES Y VIDA":"3 · ATTACKS AND HP";
                case "simple-combat":if(GuidedUsesBrief)return GameText.Spanish?"TU EQUIPO":"YOUR TEAM";
                    return GameText.Spanish?"COMBATE AUTOMÁTICO":"AUTO BATTLE";
                case "preparation-economy":return GameText.Spanish?"5 · PREPARACIÓN":"5 · PREPARATION";
                default:return GameText.Spanish?"6 · BANCO TÁCTICO":"6 · TACTICAL BANK";
            }
        }

        string GuidedInstruction()
        {
            if(guidedCompleted&&guestProfile.QuickOnboarding&&guidedSaveError==null)
            {
                if(guidedStarterCombat&&!CanResumeTutorial)return GameText.Spanish?"¡Victoria! Has completado el repaso.":"Victory! You completed the review.";
                if(guidedStarterCombat)return GameText.Spanish?"¡Victoria! Continúa para abrir tu estuche de Naturalis.":"Victory! Continue to open your Naturalis Case.";
#if !ERONYA_BOT_BETA
                if(freshTutorialMonster!=guidedModuleId)return GameText.Spanish?"¡Repaso completado!":"Review complete!";
#endif
                var prize=guestProfile.CharacterUnlocks.FirstOrDefault(r=>r.ReceiptId==LocalGuestProfile.QuickTutorialReceipt(guidedModuleId));
                if(prize!=null&&Match.Config.Get(prize.CharacterId)?.IsMonster==true)return GameText.Spanish?
                    "¡Monster desbloqueado! Los Monsters son héroes que eliges para liderar tu equipo.":
                    "Monster unlocked! Monsters are heroes you choose to lead your team.";
                return GameText.Spanish?"¡Práctica completada! Tu recompensa está guardada.":"Practice complete! Your reward is saved.";
            }
            if(guidedCompleted)
                return guidedSaveError!=null?(GameText.Spanish?"Práctica completada. No se pudo guardar; reintenta sin repetir las acciones.":
                    "Practice completed. Saving failed; retry without repeating the actions."):
                    (CanResumeTutorial?(GameText.Spanish?"Módulo completado. Puedes continuar con el siguiente paso.":"Module completed. You can continue to the next step."):
                        (GameText.Spanish?"Práctica completada. Puedes repasarla desde Ayuda.":"Practice completed. You can review it from Help."));
            int step=GuidedNextAction;
            if(guidedStarterCombat&&Match.Phase==MatchPhase.Preparation)return StarterInstruction(step);
            switch(guidedModuleId)
            {
                case "positioning":
                    if(step==0)return GameText.Spanish?"Arrastra tu Monster a otra casilla de tu zona.":"Drag your Monster to another tile on your side.";
                    if(step==1)return GameText.Spanish?"Intenta arrastrarlo a la zona enemiga. El tablero rechazará ese destino.":"Try dragging it into the opposing zone. The board will reject that destination.";
                    return GameText.Spanish?"Arrastra tu Monster sobre tu Whelp. Intercambian casillas: nunca se apilan dos unidades.":"Drag your Monster onto your Whelp. They swap tiles: two units never stack.";
                case "attacks-health":
                    if(Match.Player.Monster.Location!=UnitLocation.Field)return GameText.Spanish?"Arrastra tu Monster a una casilla libre de tu zona para colocarlo y ver su alcance.":"Drag your Monster onto an empty tile on your side to place it and see its range.";
                    if(step==0)return GameText.Spanish?"Toca tu Monster en el tablero para ver su alcance de ataque.":"Tap your Monster on the board to see its attack range.";
                    if(step==1)return GameText.Spanish?"Toca tu Monster para consultar su habilidad y cuándo se activa automáticamente.":"Tap your Monster to inspect its ability and when it activates automatically.";
                    if(step==2)return GameText.Spanish?"Cierra la información y comienza el combate. El objetivo de práctica no te atacará.":"Close the information and start combat. The practice target will not attack you.";
                    return GameText.Spanish?"Observa la vida del objetivo y la energía de tu Monster. Al llenarse, su habilidad se activa automáticamente.":"Watch the target's HP and your Monster's energy. When it fills, its ability activates automatically.";
                case "simple-combat":
                    if(Match.TrainingCombatFinished&&!Match.TrainingCombatWon)return GameText.Spanish?"Puedes volver a practicar. Cambia la posición de tu equipo antes del combate.":"You can try again. Change your team's position before combat.";
                    if(step==0)return GameText.Spanish?"Coloca tu Monster en una casilla válida para preparar el enfrentamiento.":"Place your Monster on a valid tile to prepare for the fight.";
                    if(step==1)return GameText.Spanish?"Comienza el combate contra el rival de entrenamiento.":"Start combat against the training opponent.";
                    return GameText.Spanish?"Tu equipo combate automáticamente. Gana el enfrentamiento para completar la práctica.":"Your team fights automatically. Win the encounter to complete the practice.";
                case "preparation-economy":
                    return EconomyPracticeInstruction(step);
                default:
                    return BankPracticeInstruction();
            }
        }

        void FinishQuickGuidedTutorial()
        {
            HideTutorialGlove();string module=guidedModuleId;guidedActive=false;guidedPlayer=null;
            var prize=guestProfile.QuickOnboarding?guestProfile.CharacterUnlocks.FirstOrDefault(r=>r.ReceiptId==LocalGuestProfile.QuickTutorialReceipt(module)):null;
#if !ERONYA_BOT_BETA
            // A repeated lesson has a receipt but no new grant. Do not display the old prize as new.
            if(freshTutorialMonster!=module){freshTutorialMonster=null;ContinueTutorialFromMenu();return;}
#endif
            if(prize==null){ContinueTutorialFromMenu();return;}
            ShowCaseRewardPresentation(new[]{prize.CharacterId},Array.Empty<MonsterPouch.Gameplay.Machines.PlayerMachineAmount>(),ContinueTutorialFromMenu,
                GameText.Spanish?"PERSONAJE DESBLOQUEADO":"CHARACTER UNLOCKED",true,"Mini tutorial reward","Continue mini tutorial reward");
#if !ERONYA_BOT_BETA
            bool justEarned=freshTutorialMonster==module;
            freshTutorialMonster=null;
            if(justEarned)CelebrateNewCharacter(prize.CharacterId);
#endif

        }
        void BeginGuidedCombat()
        {
            if(!GuidedTutorialActive||guidedCompleted||!TutorialAllows(TutorialAction.Begin))return;
            int index=guidedStarterCombat?StarterBegin:guidedModuleId=="attacks-health"?2:1;
            if(guidedModuleId=="attacks-health"&&(!guidedActions[0]||!guidedActions[1])||
                guidedModuleId=="simple-combat"&&!CanBeginGuidedDuel)return;
            CloseModal();SelectedId=null;
            if(Match.BeginTrainingCombat()){guidedActions[index]=true;rebuild=true;}
        }

        void UpdateGuidedTutorial()
        {
            if(FirstContactTutorialActive||GuidedTutorialActive)RefreshTutorialHint();
            if(!GuidedTutorialActive||guidedCompleted)return;
            int before=GuidedCompletedActions;
            if(guidedStarterCombat)UpdateStarterCombat();
            else if(guidedModuleId=="attacks-health")
            {
                // Range inspection is completed by the accepted tap, once per instruction.
                if(guidedActions[2]&&Match.TrainingAttackCount>0&&Match.TrainingDamageDealt>0&&Match.TrainingAbilityCount>0)guidedActions[3]=true;
            }
            else if(guidedModuleId=="simple-combat")
            {
                if(guidedActions[1]&&Match.TrainingCombatFinished&&Match.TrainingCombatWon)guidedActions[2]=true;
            }
            else if(guidedModuleId=="preparation-economy")
            {
                if(Match.Player.Owned.TryGetValue(guidedWhelpId,out var unit)&&unit.Location==UnitLocation.Field)
                {
                    if(unit.Copies>=1)guidedActions[0]=true;
                    if(unit.Copies>=2&&unit.TrickCount>0)guidedActions[2]=true;
                }
                if(Match.Player.Rerolls<guidedInitialRerolls)guidedActions[1]=true;
            }
            else if(guidedModuleId=="tactical-bank"&&guidedActions[0]&&bankExpanded&&bankExpansion>=.999f&&
                Match.Player.FindOwned(guidedWhelpId,true) is OwnedUnit stored&&BankCopiesSuppressed(stored))
                guidedActions[1]=true;
            if(GuidedCompletedActions==GuidedActionCount)
            {
                guidedCompleted=true;
                // AbilityUsed marks the real start of the Super. Let the passive
                // target exercise keep running so its animation can finish.
                if(guidedModuleId!="attacks-health")Match.Pause(true);
                SaveGuidedCompletion();rebuild=true;
            }
            else if(GuidedCompletedActions!=before)rebuild=true;
        }

        void ShowInspectionFromGuidedTutorialTap(OwnedUnit unit,bool enemy)
        {
            int step=GuidedTutorialActive?GuidedNextAction:-1;
            ShowInspectionFromFirstContactTap(unit,enemy);
            if(GuidedTutorialActive&&!guidedCompleted&&guidedModuleId=="attacks-health"&&!enemy&&
                ReferenceEquals(unit,Match.Player.Monster)&&ReferenceEquals(inspected,unit)&&modal!=null)
            {if(step==0)guidedActions[0]=true;else if(step==1)guidedActions[1]=true;rebuild=true;}
        }

        public void DropWithGuidedTutorialGesture(OwnedUnit unit,Vector2 screen,GestureResult gesture)
        {
            if(TutorialRestricted&&(gesture!=GestureResult.Drag||!TutorialAllowsDrop(unit,screen)))return;
            bool watched=GuidedTutorialActive&&!guidedCompleted&&unit!=null;
            var location=unit?.Location??UnitLocation.Brief;
            var previous=unit?.Deployment??default;
            int coins=Match.Player?.Coins??0,copies=unit?.Copies??0,tricks=unit?.TrickCount??0;
            int bankRefund=unit?.SaleRefund??0;
            BoardCell target=null;OwnedUnit occupant=null;
            if(watched&&Match.Mapper.TryGetCell(BoardVisualProjection.ScreenToWorldPlane(GameCamera, screen),out target))
                occupant=Match.Player.Owned.Values.FirstOrDefault(other=>other!=unit&&other.Location==UnitLocation.Field&&other.Deployment==target.Coordinates);
            DropWithFirstContactGesture(unit,screen,gesture);
            if(!watched||!GuidedTutorialActive||gesture!=GestureResult.Drag&&gesture!=GestureResult.Tap)return;
            if(guidedModuleId=="positioning"&&ReferenceEquals(unit,Match.Player.Monster)&&gesture==GestureResult.Drag)
            {
                if(location==UnitLocation.Field&&unit.Location==UnitLocation.Field&&unit.Deployment!=previous&&
                    Match.Config.IsDeploymentLegal(Match.LocalSide,unit.Deployment))guidedActions[0]=true;
                if(target!=null&&!Match.Config.IsDeploymentLegal(Match.LocalSide,target.Coordinates)&&unit.Location==location&&unit.Deployment==previous)
                    guidedActions[1]=true;
                if(occupant!=null&&target!=null&&unit.Deployment==target.Coordinates&&occupant.Deployment==previous&&
                    Match.Player.Owned.Values.Where(other=>other.Location==UnitLocation.Field).Select(other=>other.Deployment).Distinct().Count()==
                    Match.Player.Owned.Values.Count(other=>other.Location==UnitLocation.Field))guidedActions[2]=true;
            }
            else if(guidedModuleId=="simple-combat"&&!guidedStarterCombat&&ReferenceEquals(unit,Match.Player.Monster)&&unit.Location==UnitLocation.Field&&
                (location!=UnitLocation.Field||unit.Deployment!=previous)&&Match.Config.IsDeploymentLegal(Match.LocalSide,unit.Deployment))
                guidedActions[0]=true;
            else if((guidedStarterCombat||guidedModuleId=="tactical-bank")&&unit.Definition.Id==guidedWhelpId&&gesture==GestureResult.Drag)
            {
                int offset=guidedStarterCombat?StarterStore:0;
                if(location==UnitLocation.Field&&unit.Location==UnitLocation.Bench&&coins+bankRefund==Match.Player.Coins&&
                    copies==unit.Copies&&tricks==unit.TrickCount&&BankCopiesSuppressed(unit)&&
                    (!guidedStarterCombat||tricks>0&&GuidedNextAction>=StarterStore))
                {
                    guidedBankCoins=Match.Player.Coins;guidedBankCost=Match.Player.GetDeploymentCost(unit);
                    guidedBankCopies=copies;guidedBankTricks=tricks;guidedActions[offset]=true;
                    guidedActions[offset+1]=guidedActions[offset+2]=false;
                }
                if(guidedActions[offset]&&location==UnitLocation.Bench&&unit.Location==UnitLocation.Field)
                {
                    if(guidedActions[offset+1]&&Match.Player.Coins==guidedBankCoins-guidedBankCost&&
                        unit.Copies==guidedBankCopies&&unit.TrickCount==guidedBankTricks)
                        guidedActions[offset+2]=true;
                    else guidedActions[offset]=guidedActions[offset+1]=false;
                }
            }
            UpdateGuidedTutorial();rebuild=true;
        }

        bool BankCopiesSuppressed(OwnedUnit unit)=>Match.Player.BankedUnits.Count(other=>other.Definition.Id==unit.Definition.Id)==1&&
            Match.Player.Offers.All(offer=>offer==null||offer.UnitId!=unit.Definition.Id);

        void SaveGuidedCompletion()
        {
            if(!GuidedTutorialActive||!guidedCompleted||guidedSaved)return;
            guidedSaveError=null;
            try
            {
                var result=guestProfileStore.CompleteTutorialModule(guidedModuleId,Match.Config);
#if !ERONYA_BOT_BETA
                freshTutorialMonster=result==LocalGuestProfileStore.TutorialStepResult.Completed?guidedModuleId:null;
#endif
                if(result==LocalGuestProfileStore.TutorialStepResult.Completed||result==LocalGuestProfileStore.TutorialStepResult.AlreadyCompleted)
                {guestProfile=guestProfileStore.OpenOrCreate(false);guidedSaved=true;return;}
                guidedSaveError="save";
            }
            catch(Exception error) when(IsDeckStorageError(error)){guidedSaveError="save";}
        }

        void ExitGuidedTutorial()
        {
            HideTutorialGlove();guidedActive=false;guidedPlayer=null;CloseModal();CloseBankContents();SelectedId=null;Match.Menu();RenderPage();
        }
        void RestartGuidedTutorial()
        {
            if(!GuidedTutorialActive)return;
            string module=guidedModuleId;ExitGuidedTutorial();StartGuidedTutorial(module);
        }
    }
}
