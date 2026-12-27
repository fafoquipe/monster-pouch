using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // The starter uses the existing simple-combat receipt. Individual actions
        // are local practice, never extra profile modules or sources of rewards.
        const int StarterInspect=0,StarterBuy=1,StarterReroll=2,StarterUpgrade=3,
            StarterStore=4,StarterOpen=5,StarterReturn=6,StarterBegin=7,StarterWin=8,StarterActionCount=9;
        Vector2Int? starterHeroCell;
        bool guidedStarterCombat;

        bool CanBeginGuidedDuel=>guidedStarterCombat?
            GuidedNextAction==StarterBegin&&GuidedFieldUnit!=null&&GuidedFieldUnit.TrickCount>0:
            guidedActions[0];
        OwnedUnit GuidedFieldUnit=>Match.Player.Owned.TryGetValue(guidedWhelpId,out var unit)&&
            unit.Location==UnitLocation.Field?unit:null;
        OwnedUnit GuidedBankUnit=>Match.Player.FindOwned(guidedWhelpId,true);
        string GuidedPieceName=>Match.Config.Get(guidedWhelpId).DisplayName;
        int GuidedOfferSlot
        {
            get
            {
                for(int slot=0;slot<Match.Player.Offers.Count;slot++)
                    if(Match.Player.Offers[slot]?.UnitId==guidedWhelpId)return slot;
                return -1;
            }
        }

        partial void ObserveTutorialOfferInspection(string unitId)
        {
            if(!GuidedTutorialActive||!guidedStarterCombat||guidedCompleted||unitId!=guidedWhelpId||
                modal==null||inspected?.Definition.Id!=unitId||guidedActions[StarterInspect])return;
            guidedActions[StarterInspect]=true;rebuild=true;
        }

        partial void ObserveTutorialOfferUpgrade(OwnedUnit owned)
        {
            if(!GuidedTutorialActive||!guidedStarterCombat||guidedCompleted||owned==null||
                !ReferenceEquals(owned,GuidedFieldUnit)||owned.Copies<2||owned.TrickCount<1)return;
            guidedActions[StarterUpgrade]=true;rebuild=true;
        }

        void UpdateStarterCombat()
        {
            if(Match.Phase==MatchPhase.Combat)
            {
                if(guidedActions[StarterBegin]&&Match.TrainingCombatFinished&&Match.TrainingCombatWon)
                    guidedActions[StarterWin]=true;
                return;
            }
            var unit=GuidedFieldUnit;
            var banked=GuidedBankUnit;
            if(unit!=null)guidedActions[StarterBuy]=true;
            if(Match.Player.Rerolls<guidedInitialRerolls)guidedActions[StarterReroll]=true;
            if(guidedActions[StarterStore]&&!guidedActions[StarterOpen]&&banked!=null&&bankExpanded&&bankExpansion>=.999f&&BankCopiesSuppressed(banked))
                guidedActions[StarterOpen]=true;
            // Recompute the remaining work if a learner sells the piece, moves it
            // early or takes it out of the compact bank without opening the tray.
            if(unit==null&&banked==null)
            {
                guidedActions[StarterBuy]=guidedActions[StarterUpgrade]=false;
                guidedActions[StarterStore]=guidedActions[StarterOpen]=guidedActions[StarterReturn]=false;
            }
            if(unit!=null&&banked==null&&guidedActions[StarterStore]&&!guidedActions[StarterReturn])
                guidedActions[StarterStore]=guidedActions[StarterOpen]=false;
        }

        string StarterInstruction(int step)
        {
            if(GuidedBankUnit!=null)return BankPracticeInstruction();
            if(bankExpanded)return GameText.Spanish?"Toca la maleta pequeña para volver a las ofertas.":"Tap the small case to return to the offers.";
            if(step==StarterBegin)return GameText.Spanish?
                "¡Listos! Tu equipo lucha solo. Toca Comenzar combate.":"Ready! Your team fights automatically. Tap Start combat.";
            if(step>=StarterStore)return BankPracticeInstruction();
            if(step==StarterInspect&&GuidedOfferSlot<0)return EconomyPracticeInstruction(0);
            if(step==StarterInspect)return GameText.Spanish?
                $"Toca una vez a {GuidedPieceName} en la maleta para ver su ficha. Luego ciérrala con la X.":
                $"Tap {GuidedPieceName} in the case once to view the details. Close them with the X.";
            return EconomyPracticeInstruction(step-StarterBuy);
        }

        string EconomyPracticeInstruction(int step)
        {
            if(GuidedBankUnit!=null)return BankPracticeInstruction();
            if(bankExpanded)return GameText.Spanish?"Toca la maleta pequeña para volver a las ofertas.":"Tap the small case to return to the offers.";
            if(step==1||GuidedOfferSlot<0&&Match.Player.Rerolls>0)return GameText.Spanish?
                $"Toca la flecha de reroll. Renueva las ofertas y gasta un giro. Te quedan {Match.Player.Rerolls}.":
                $"Tap the reroll arrow. It refreshes the offers and uses one charge. You have {Match.Player.Rerolls} left.";
            int price=Match.Player.GetOfferCost(GuidedOfferSlot);
            if(price<0||price>Match.Player.Coins)return GameText.Spanish?
                "No quedan copias que puedas pagar. Toca Repetir para recuperar las ofertas de práctica.":
                "No affordable copies left. Tap Restart to restore your practice offers.";
            if(step==0)return GameText.Spanish?
                $"Tienes {Match.Player.Coins} Moonkens para esta partida. Arrastra a {GuidedPieceName} al campo para comprarlo por {price}.":
                $"You have {Match.Player.Coins} Moonkens for this match. Drag {GuidedPieceName} onto the field to buy for {price}.";
            return GameText.Spanish?
                $"Toca dos veces seguidas una copia de {GuidedPieceName} en la maleta. Por {price} Moonkens gana un Trick.":
                $"Double-tap a copy of {GuidedPieceName} in the case. Spend {price} Moonkens to add a Trick.";
        }

        string BankPracticeInstruction()
        {
            var banked=GuidedBankUnit;
            if(banked!=null)
            {
                if(!bankExpanded)return GameText.Spanish?
                    "Toca el Banco para abrir sus tres espacios. Las copias de las piezas guardadas no aparecen en la maleta.":
                    "Tap the Bank to open its three slots. Copies of stored pieces stay out of the case.";
                int cost=Match.Player.GetDeploymentCost(banked);
                if(cost<0||cost>Match.Player.Coins)return GameText.Spanish?
                    "No puedes retirar esta pieza. Toca Repetir para restaurar la práctica.":
                    "You can't deploy this piece. Tap Restart to reset the practice.";
                if(cost==0)return GameText.Spanish?
                    $"Arrastra a {GuidedPieceName} del Banco a tu campo. Esta pieza de práctica vuelve gratis.":
                    $"Drag {GuidedPieceName} from the Bank onto your field. This practice piece returns for free.";
                return GameText.Spanish?
                    $"Arrastra a {GuidedPieceName} del Banco a tu campo. Pagas {cost} Moonkens y conserva sus Tricks.":
                    $"Drag {GuidedPieceName} from the Bank to your field. Pay {cost} Moonkens and keep its Tricks.";
            }
            if(bankExpanded)return GameText.Spanish?"Toca la maleta pequeña para volver a las ofertas.":"Tap the small case to return to the offers.";
            var unit=GuidedFieldUnit;
            if(unit==null)return GameText.Spanish?"Toca Repetir para recuperar la pieza de práctica.":"Tap Restart to restore the practice piece.";
            if(unit.SaleRefund==0)return GameText.Spanish?
                $"Arrastra a {GuidedPieceName} al Banco. Recuperas lo que pagaste. Esta pieza de práctica es gratis.":
                $"Drag {GuidedPieceName} to the Bank. You get back what you paid. This practice piece was free.";
            return GameText.Spanish?
                $"Arrastra a {GuidedPieceName} al Banco. Recuperas {unit.SaleRefund} Moonkens y conserva sus Tricks.":
                $"Drag {GuidedPieceName} to the Bank. Get {unit.SaleRefund} Moonkens back and keep its Tricks.";
        }

        RectTransform tutorialTarget,tutorialDestination,tutorialInstructions,tutorialSourceAnchor,tutorialDropAnchor;
        TutorialGloveGesture tutorialGesture;
        float tutorialPointAtCoins;
        BoardCell tutorialDestinationCell;
        OwnedUnit tutorialSourceUnit;

        void BeginTutorialHint(RectTransform instructions)
        {
            tutorialInstructions=instructions;tutorialPointAtCoins=0;
            tutorialTarget=tutorialDestination=tutorialSourceAnchor=tutorialDropAnchor=null;
            tutorialSourceUnit=null;tutorialDestinationCell=null;
        }
        void SetTutorialHint(RectTransform target,TutorialGloveGesture gesture=TutorialGloveGesture.Tap,RectTransform destination=null)
        {
            tutorialTarget=target;tutorialGesture=gesture;tutorialDestination=destination;
            RefreshTutorialHint();
        }
        RectTransform TutorialUnitTarget(OwnedUnit unit)
        {
            if(unit==null)return null;
            tutorialSourceUnit=unit;
            return tutorialSourceAnchor=Panel(page,"Tutorial unit target",new Rect(),Color.clear,false);
        }
        RectTransform TutorialCellTarget(bool enemy=false,OwnedUnit occupied=null)
        {
            if(occupied!=null)
                tutorialDestinationCell=Match.Board.GetCell(occupied.Deployment.x,occupied.Deployment.y);
            else
            {
                // Choose a visible, central free cell in the requested half. The
                // player may still use any valid tile under normal board rules.
                int best=int.MaxValue;
                foreach(var cell in Match.Board.GetAllCells())
                {
                    if(cell.IsBlocked||cell.OccupiedBy!=null||cell.ReservedBy!=null||
                        Match.Config.IsDeploymentLegal(Match.LocalSide,cell.Coordinates)==enemy)continue;
                    int distance=Mathf.Abs(cell.X-BoardManager.Width/2)+Mathf.Abs(cell.Y-(enemy?4:6));
                    if(distance>=best)continue;
                    best=distance;tutorialDestinationCell=cell;
                }
            }
            if(tutorialDestinationCell==null)return null;
            return tutorialDropAnchor=Panel(page,"Tutorial tile target",new Rect(),Color.clear,false);
        }

        void RefreshTutorialHint()
        {
            if(modal!=null)
            {
                var close=modal.Find("Unit sheet/CERRAR") as RectTransform;
                if(close!=null)ShowTutorialGlove(close);else HideTutorialGlove();
                return;
            }
            if(tutorialTarget==null||!tutorialTarget.gameObject.activeInHierarchy||dragGhost!=null||
                tutorialGesture==TutorialGloveGesture.Drag&&tutorialDestination==null||
                GuidedTutorialActive&&GuidedUsesBrief&&!guidedCompleted&&!BriefReady)
            {HideTutorialGlove();return;}
            if(tutorialSourceAnchor!=null&&tutorialSourceUnit!=null&&Match.Actors.TryGetValue(tutorialSourceUnit,out var actor))
                PositionTutorialAnchor(tutorialSourceAnchor,actor.transform.position+Vector3.up*.45f);
            if(tutorialDropAnchor!=null&&tutorialDestinationCell!=null)
                PositionTutorialAnchor(tutorialDropAnchor,Match.Mapper.GetWorldPosition(tutorialDestinationCell));
            if(tutorialPointAtCoins>0&&currencyCounter!=null)
            {
                tutorialPointAtCoins-=Time.unscaledDeltaTime;
                ShowTutorialGlove(currencyCounter,TutorialGloveGesture.Point,null,tutorialInstructions);
            }
            else ShowTutorialGlove(tutorialTarget,tutorialGesture,tutorialDestination,tutorialInstructions);
        }

        void PositionTutorialAnchor(RectTransform anchor,Vector3 world)
        {
            var center=WorldToPortrait(world);
            anchor.anchoredPosition=new Vector2(center.x,-center.y);
        }

        void GuideCurrentAction(RectTransform guide,RectTransform restart)
        {
            var hero=Match.Player.Monster;
            int step=GuidedNextAction;
            if(!GuidedUsesBrief)
            {
                if(hero.Location!=UnitLocation.Field)
                    SetTutorialHint(guide.Find("Guided tutorial Monster") as RectTransform,TutorialGloveGesture.Drag,TutorialCellTarget());
                else if(guidedModuleId=="positioning")
                    SetTutorialHint(TutorialUnitTarget(hero),TutorialGloveGesture.Drag,
                        TutorialCellTarget(step==1,step==2?GuidedFieldUnit:null));
                else SetTutorialHint(TutorialUnitTarget(hero));
                return;
            }

            var banked=GuidedBankUnit;
            if(banked!=null)
            {
                if(!bankExpanded){SetTutorialHint(benchDrop);return;}
                int cost=Match.Player.GetDeploymentCost(banked);
                if(cost<0||cost>Match.Player.Coins){SetTutorialHint(restart);return;}
                SetTutorialHint(bankContents.Find("bank-unit-"+guidedWhelpId) as RectTransform,
                    TutorialGloveGesture.Drag,TutorialCellTarget());
                return;
            }
            if(bankExpanded){SetTutorialHint(bankReturnDrop);return;}
            if(guidedModuleId=="tactical-bank"||guidedStarterCombat&&step>=StarterStore)
            {
                if(GuidedFieldUnit==null){SetTutorialHint(restart);return;}
                SetTutorialHint(TutorialUnitTarget(GuidedFieldUnit),TutorialGloveGesture.Drag,benchDrop);
                return;
            }
            int slot=GuidedOfferSlot;
            int action=guidedStarterCombat?step-StarterBuy:step;
            if(action==1||slot<0&&Match.Player.Rerolls>0)
            {SetTutorialHint(rerollButton.transform as RectTransform);return;}
            int price=Match.Player.GetOfferCost(slot);
            if(price<0||price>Match.Player.Coins){SetTutorialHint(restart);return;}
            var card=briefContents.Find("offer-"+slot) as RectTransform;
            if(action<0)SetTutorialHint(card);
            else if(action==0)
            {
                tutorialPointAtCoins=.95f;
                SetTutorialHint(card,TutorialGloveGesture.Drag,TutorialCellTarget());
            }
            else SetTutorialHint(card,TutorialGloveGesture.DoubleTap);
        }
    }
}
