using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed partial class GuidedTutorialPlayTests
{
 int TutorialStep=>(int)typeof(LocalGameUI).GetProperty("GuidedNextAction",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
 void RejectReroll()
 {
  int rolls=ui.Match.Player.Rerolls,version=ui.Match.Player.OfferVersion,coins=ui.Match.Player.Coins;
  ui.RequestReroll(version);
  Assert.AreEqual(rolls,ui.Match.Player.Rerolls);Assert.AreEqual(version,ui.Match.Player.OfferVersion);Assert.AreEqual(coins,ui.Match.Player.Coins);
 }
 void RejectHeroMove()
 {
  var hero=ui.Match.Player.Monster;var where=hero.Deployment;var location=hero.Location;
  ui.DropWithGuidedTutorialGesture(hero,CellPoint(FreeCell()),GestureResult.Drag);
  Assert.AreEqual(where,hero.Deployment);Assert.AreEqual(location,hero.Location);
 }
 [UnityTest] public IEnumerator TutorialRestrictionsPositioningRejectWrongActionSourceDestinationAndTransition()
 {
  yield return LoadModule("positioning");
  var hero=ui.Match.Player.Monster;var ally=ui.Match.Player.Owned.Values.First(u=>!u.Definition.IsMonster&&u.Location==UnitLocation.Field);
  var origin=hero.Deployment;var other=ally.Deployment;var free=CellPoint(FreeCell());
  RejectReroll();ui.ShowInspection(hero,false);Assert.IsFalse(HasButton("CERRAR"));
  ui.DropWithGuidedTutorialGesture(ally,free,GestureResult.Drag);Assert.AreEqual(other,ally.Deployment);
  ui.DropWithGuidedTutorialGesture(hero,free,GestureResult.Tap);Assert.AreEqual(origin,hero.Deployment);
  ui.DropWithGuidedTutorialGesture(hero,UnitPoint(ally),GestureResult.Drag);Assert.AreEqual(origin,hero.Deployment);Assert.AreEqual(0,TutorialStep);
  Assert.IsTrue(ui.BeginBoardPointer(UnitPoint(hero)));ui.CloseModal();ui.EndBoardPointer(free);
  Assert.AreEqual(origin,hero.Deployment,"A press cannot survive a modal/context transition.");
  DragUnit(hero,free);yield return null;yield return null;Assert.AreEqual(1,TutorialStep);
  origin=hero.Deployment;ui.DropWithGuidedTutorialGesture(hero,CellPoint(FreeCell()),GestureResult.Drag);
  Assert.AreEqual(origin,hero.Deployment);Assert.AreEqual(1,TutorialStep);RejectReroll();
  var enemy=ui.Match.Board.GetAllCells().First(c=>!ui.Match.Config.IsDeploymentLegal(ui.Match.LocalSide,c.Coordinates));
  DragUnit(hero,CellPoint(enemy));yield return null;yield return null;Assert.AreEqual(2,TutorialStep);
  ui.DropWithGuidedTutorialGesture(hero,CellPoint(FreeCell()),GestureResult.Drag);Assert.AreEqual(origin,hero.Deployment);Assert.AreEqual(2,TutorialStep);
  DragUnit(hero,CellPoint(ui.Match.Board.GetCell(other.x,other.y)));yield return null;yield return null;
  Assert.AreEqual(3,TutorialStep);Assert.AreEqual(other,hero.Deployment);Assert.AreEqual(origin,ally.Deployment);AssertSaved("positioning");
  RejectHeroMove();RejectReroll();
 }
 [UnityTest] public IEnumerator TutorialRestrictionsStarterRejectsEarlyBuyHoldTapPlacementAndReroll()
 {
  yield return LoadScene();Assert.IsTrue(ui.FirstContactTutorialActive);
  var hero=ui.Match.Player.Monster;var card=ui.CanvasRoot.GetComponentsInChildren<UnitCardGesture>().Single();
  var pointer=PointerAt((RectTransform)card.transform);card.OnPointerDown(pointer);
  // A context reset while pressed must cancel release, even if the visible step is unchanged.
  ui.CloseModal();pointer.position=CellPoint(FreeCell());card.OnDrag(pointer);card.OnPointerUp(pointer);
  Assert.AreEqual(UnitLocation.Brief,hero.Location);
  ui.DropWithGuidedTutorialGesture(hero,CellPoint(FreeCell()),GestureResult.Tap);Assert.AreEqual(UnitLocation.Brief,hero.Location);
  yield return PlaceMonsterFromCardDrag();ButtonNamed("Finish first contact tutorial").onClick.Invoke();yield return WaitForBrief();
  var player=ui.Match.Player;int coins=player.Coins;var offer=player.Offers[0];
  ui.DropOffer(0,offer.Token,CellPoint(FreeCell()));ui.SelectOffer(0,offer.Token);RejectReroll();RejectHeroMove();
  Assert.AreEqual(coins,player.Coins);Assert.AreEqual(0,TutorialStep);Assert.IsFalse(player.Owned.ContainsKey(offer.UnitId));
  var gesture=ui.CanvasRoot.GetComponentsInChildren<BriefOfferGesture>().First(g=>g.UnitId==offer.UnitId);
  pointer=PointerAt((RectTransform)gesture.transform);gesture.OnPointerDown(pointer);
  yield return new WaitForSecondsRealtime(.8f);gesture.OnPointerUp(pointer);
  Assert.AreEqual(0,TutorialStep);Assert.IsFalse(HasButton("CERRAR"),"Holding cannot replace the instructed single tap.");
  pointer=PointerAt((RectTransform)gesture.transform);gesture.OnPointerDown(pointer);gesture.OnPointerUp(pointer);
  yield return new WaitForSecondsRealtime(.4f);Assert.IsTrue(HasButton("CERRAR"));Assert.AreEqual(1,TutorialStep);
  ui.DropOffer(0,offer.Token,CellPoint(FreeCell()));Assert.AreEqual(coins,player.Coins,"The sheet blocks purchases until closed.");
  ButtonNamed("CERRAR").onClick.Invoke();yield return null;yield return null;
  ui.SelectOffer(0,offer.Token);RejectReroll();Assert.AreEqual(coins,player.Coins);
  yield return DragOfferToField(0,FreeCell());Assert.AreEqual(2,TutorialStep);
  var piece=player.Owned[offer.UnitId];var cell=piece.Deployment;
  ui.DropWithGuidedTutorialGesture(piece,RectCenter("Bench drop"),GestureResult.Drag);
  Assert.AreEqual(UnitLocation.Field,piece.Location);Assert.AreEqual(cell,piece.Deployment);
  ui.SelectOffer(0,offer.Token);Assert.AreEqual(1,piece.Copies,"Upgrade must wait for reroll.");
 }
 [UnityTest] public IEnumerator TutorialRestrictionsNormalPreparationKeepsItsActions()
 {
  yield return LoadModule("positioning");ButtonNamed("Exit guided tutorial").onClick.Invoke();yield return null;
  Assert.IsFalse(ui.GuidedTutorialActive);Assert.IsFalse(ui.FirstContactTutorialActive);
  // Ordinary practice has no active tutorial observer or action policy.
  var deck=ReadGuest().Starter.Deck;Assert.IsTrue(ui.Match.StartTraining(deck.Monster,deck.Whelps));yield return null;
  var hero=ui.Match.Player.Monster;
  ui.ShowInspection(hero,false);Assert.IsTrue(HasButton("CERRAR"));ui.CloseModal();
 }
}
