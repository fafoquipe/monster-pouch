using System.Linq;
using UnityEngine.UI;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
namespace MonsterPouch.Local
{
 // Captured at pointer down and compared without allocating a string on every drag frame.
 internal readonly struct TutorialInputStamp
 {
  readonly (string module,int step,bool completed,PouchState player,MatchPhase phase,int round) lesson;
  readonly (bool bank,RectTransform modal,bool paused,int offers,int epoch) controls;
  internal TutorialInputStamp(string module,int step,bool completed,MatchController match,bool bank,RectTransform modal,int epoch)
  {
   lesson=(module,step,completed,match.Player,match.Phase,match.Round);
   controls=(bank,modal,match.Paused,match.Player?.OfferVersion??0,epoch);
  }
  public bool Matches(TutorialInputStamp other)=>lesson.Equals(other.lesson)&&controls.Equals(other.controls);
 }

 public sealed partial class LocalGameUI
 {
  void InvokeTutorialControl(Transform control,System.Action action,string sound)
  {
   if(TutorialControlReady(control))ClickWithSound(action,sound);
  }
  bool TutorialControlReady(Transform control)
  {
   if(!TutorialRestricted)return true;
   return TutorialAllowsControl(control)&&(!control.TryGetComponent<TutorialControlGate>(out var gate)||gate.ReleaseContextValid);
  }
  Selectable[] tutorialControls;
  void RefreshTutorialControlGates()
  {
   if(!TutorialRestricted)
   {
    tutorialControls=null;
    return;
   }
   // Use Unity's registry of active controls. Avoid walking all sprites, labels and
   // other children of the canvas and allocating an array on every frame.
   int count=Selectable.allSelectableCount;
   if(tutorialControls==null||tutorialControls.Length<count)
    tutorialControls=new Selectable[Mathf.NextPowerOfTwo(Mathf.Max(count,16))];
   int written=Selectable.AllSelectablesNoAlloc(tutorialControls);
   for(int i=0;i<written;i++)
   {
    var button=tutorialControls[i] as Button;
    tutorialControls[i]=null;
    if(button==null||!button.transform.IsChildOf(CanvasRoot))continue;
    if(!button.TryGetComponent<TutorialControlGate>(out var gate))gate=button.gameObject.AddComponent<TutorialControlGate>();
    gate.Owner=this;
   }
  }
  enum TutorialAction { None, Move, RejectEnemy, Swap, InspectHero, InspectOffer, Buy, Reroll, Upgrade, Store, OpenBank, Return, Begin }
  int tutorialInputEpoch;
  bool BattleTutorial => FirstContactTutorialActive||GuidedTutorialActive;
  internal bool TutorialRestricted => BattleTutorial||EconomyTutorialActive;
  internal TutorialInputStamp? TutorialInputContext
  {
   get
   {
    if(!TutorialRestricted)return null;
    return new TutorialInputStamp(FirstContactTutorialActive?"first":GuidedTutorialActive?guidedModuleId:economyTutorialModule,
     FirstContactTutorialActive?firstContactStep:GuidedTutorialActive?GuidedNextAction:0,
     GuidedTutorialActive&&guidedCompleted,Match,bankExpanded,modal,tutorialInputEpoch);
   }
  }
  internal bool TutorialContextValid(TutorialInputStamp? context)
  {
   var current=TutorialInputContext;
   return context.HasValue==current.HasValue&&(!context.HasValue||context.Value.Matches(current.Value));
  }
  TutorialAction RequiredTutorialAction
  {
   get
   {
    if(!BattleTutorial||Match.Phase!=MatchPhase.Preparation||modal!=null)return TutorialAction.None;
    if(FirstContactTutorialActive)return firstContactStep==0||firstContactStep==2?TutorialAction.Move:firstContactStep==1?TutorialAction.InspectHero:TutorialAction.None;
    if(guidedCompleted)return TutorialAction.None;
    int step=GuidedNextAction;
    if(guidedModuleId=="positioning")return step==0?TutorialAction.Move:step==1?TutorialAction.RejectEnemy:step==2?TutorialAction.Swap:TutorialAction.None;
    if(guidedModuleId=="attacks-health")return Match.Player.Monster.Location!=UnitLocation.Field?TutorialAction.Move:step<2?TutorialAction.InspectHero:step==2?TutorialAction.Begin:TutorialAction.None;
    if(guidedModuleId=="simple-combat"&&!guidedStarterCombat)return step==0?TutorialAction.Move:step==1?TutorialAction.Begin:TutorialAction.None;
    if(guidedStarterCombat)
    {
     switch(step){case StarterInspect:return TutorialAction.InspectOffer;case StarterBuy:return TutorialAction.Buy;case StarterReroll:return TutorialAction.Reroll;case StarterUpgrade:return TutorialAction.Upgrade;case StarterStore:return TutorialAction.Store;case StarterOpen:return TutorialAction.OpenBank;case StarterReturn:return TutorialAction.Return;case StarterBegin:return TutorialAction.Begin;default:return TutorialAction.None;}
    }
    if(guidedModuleId=="preparation-economy")return step==0?TutorialAction.Buy:step==1?TutorialAction.Reroll:step==2?TutorialAction.Upgrade:TutorialAction.None;
    if(guidedModuleId=="tactical-bank")return step==0?TutorialAction.Store:step==1?TutorialAction.OpenBank:step==2?TutorialAction.Return:TutorialAction.None;
    return TutorialAction.None;
   }
  }
  bool TutorialAllows(TutorialAction action)=>!TutorialRestricted||BattleTutorial&&RequiredTutorialAction==action;
  internal bool TutorialAllowsUnit(OwnedUnit unit,bool enemy,bool drag)
  {
   if(!TutorialRestricted)return true;
   if(!BattleTutorial||enemy||unit==null)return false;
   var action=RequiredTutorialAction;
   if(action==TutorialAction.OpenBank)return !drag&&ReferenceEquals(unit,GuidedBankUnit);
   if(action==TutorialAction.Store)return drag&&ReferenceEquals(unit,GuidedFieldUnit)&&unit.Location==UnitLocation.Field;
   if(action==TutorialAction.Return)return drag&&bankExpanded&&bankExpansion>=.999f&&ReferenceEquals(unit,GuidedBankUnit)&&unit.Location==UnitLocation.Bench;
   if(!ReferenceEquals(unit,Match.Player.Monster))return false;
   return drag?action==TutorialAction.Move||action==TutorialAction.RejectEnemy||action==TutorialAction.Swap:action==TutorialAction.InspectHero;
  }
  bool TutorialAllowsDrop(OwnedUnit unit,Vector2 screen)
  {
   if(!TutorialRestricted)return true;
   if(!TutorialAllowsUnit(unit,false,true)||!InBattleInteractionViewport(screen))return false;
   var action=RequiredTutorialAction;
   if(action==TutorialAction.Store)return IsBankReceptionPoint(screen);
   if(IsBankReceptionPoint(screen)||Contains(briefDrop,screen)||IsBriefGapReturnPoint(screen)||Contains(bankReturnDrop,screen))return false;
   if(!Match.Mapper.TryGetCell(BoardVisualProjection.ScreenToWorldPlane(GameCamera,screen),out var cell)||cell.IsBlocked)return false;
   bool legal=Match.Config.IsDeploymentLegal(Match.LocalSide,cell.Coordinates);
   if(action==TutorialAction.RejectEnemy)return !legal;
   if(!legal||unit.Location==UnitLocation.Field&&unit.Deployment==cell.Coordinates)return false;
   var occupant=Match.Player.Owned.Values.FirstOrDefault(other=>other!=unit&&other.Location==UnitLocation.Field&&other.Deployment==cell.Coordinates);
   return action==TutorialAction.Swap?occupant!=null&&ReferenceEquals(occupant,GuidedFieldUnit):occupant==null&&cell.OccupiedBy==null&&cell.ReservedBy==null;
  }
  bool TutorialAllowsOffer(int slot,long token,TutorialAction action)
  {
   if(!TutorialRestricted)return true;
   return TutorialAllows(action)&&BriefReady&&slot==GuidedOfferSlot&&CurrentOffer(slot,token,out var offer)&&offer.UnitId==guidedWhelpId;
  }
  internal bool TutorialMayPressOffer(int slot,long token)=>TutorialAllowsOffer(slot,token,TutorialAction.InspectOffer)||TutorialAllowsOffer(slot,token,TutorialAction.Buy)||TutorialAllowsOffer(slot,token,TutorialAction.Upgrade);
  bool TutorialAllowsOfferDrop(int slot,long token,Vector2 screen)
  {
   if(!TutorialRestricted)return true;
   if(!TutorialAllowsOffer(slot,token,TutorialAction.Buy)||!InBattleInteractionViewport(screen)||IsBankReceptionPoint(screen)||Contains(briefDrop,screen)||IsBriefGapReturnPoint(screen))return false;
   return Match.Mapper.TryGetCell(BoardVisualProjection.ScreenToWorldPlane(GameCamera,screen),out var cell)&&Match.Config.IsDeploymentLegal(Match.LocalSide,cell.Coordinates)&&!cell.IsBlocked&&cell.OccupiedBy==null&&cell.ReservedBy==null;
  }
  internal bool TutorialAllowsControl(Transform control)
  {
   if(!TutorialRestricted)return true;
   if(control==null)return false;
   if(EconomyTutorialActive)
   {
    if(economyTutorialReturn!=null&&control==economyTutorialReturn)return true;
    if(modal==null||!control.IsChildOf(modal))return false;
    string name=control.name;
    if(name=="×" && modal.name=="Economy tutorial retry")return true;
    if(name=="Retry economy tutorial"||name=="Continue tutorial wallet"||name=="Continue tutorial reward"||name=="Tap selected case")return true;
    if(modal.name=="Character details"&&(name=="ability-0"||name=="ability-1"||name=="ability-2"))return true;
    if(modal.name=="Economy tutorial")return name=="×"||EconomyTutorialControlAllowed(name);
    return name=="CERRAR"||name=="Close"||name=="Close brief selection"||name=="character-details-back"||name=="Continue after pouch reward";
   }
   if(control.name=="Exit first contact tutorial"||control.name=="Exit guided tutorial"||control.name=="Restart guided tutorial")return true;
   if(modal!=null)return control.IsChildOf(modal)&&(control.name=="CERRAR"||control.name=="Close");
   // A freshly redrawn Brief can replace its button a frame before the glove rebinds.
   if(rerollButton!=null && control==rerollButton.transform)
    return BriefReady&&RequiredTutorialAction==TutorialAction.Reroll;
   return tutorialTarget!=null&&(control==tutorialTarget||tutorialTarget.IsChildOf(control));
  }
  bool EconomyTutorialControlAllowed(string name)
  {
   if(economyTutorialModule==GuestTutorialModules.FirstMachine)return name==(guestProfile.TutorialMachineReady?"Continue road tutorial":"Tutorial trophy road");
   if(name=="Continue tutorial wallet")return true;
   if(guestProfile.QuickOnboarding)return name==(guestProfile.TutorialCollectionReady?"Continue economy tutorial":"Tutorial blue pouch");
   if(!guestProfile.TutorialPouches.Any(p=>!string.IsNullOrEmpty(p.OpenedUtc)))return name=="Tutorial blue pouch";
   foreach(string view in new[]{"deck","collection","ability","wallet"})if(!guestProfile.TutorialMenuVisits.Contains(view))return name=="Tutorial "+(view=="ability"?"abilities":view);
   return name=="Continue economy tutorial";
  }
 }
}
