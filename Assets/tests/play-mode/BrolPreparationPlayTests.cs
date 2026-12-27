using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

public sealed class BrolPreparationPlayTests
{
    LocalGameUI ui;MatchController match;EronyaMapTestAccount account;InteractionCaptureGameView gameView;
    [UnitySetUp]public IEnumerator LoadNormalView()
    {
        account=new EronyaMapTestAccount(0);gameView=new InteractionCaptureGameView();yield return gameView.Open();
        var layout=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);layout.GetMethod("Resize").Invoke(null,new object[]{"393x852"});
        for(int i=0;i<120&&(Screen.width!=393||Screen.height!=852);i++)yield return null;
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);match=ui.Match;match.enabled=false;
        float deadline=Time.realtimeSinceStartup+15;while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);match.Config.RoundIncome=new[]{100};
    }
    [UnityTearDown]public IEnumerator Restore()
    {if(match!=null)match.Menu();if(ui!=null){ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);}yield return null;account?.Dispose();if(gameView!=null){gameView.RestoreSelection();yield return gameView.WaitForRestoration();}}
    BattleUnit OwnDecoy()=>match.Actors.Values.SingleOrDefault(a=>a.UnitId==match.LocalSide+"-arboreo/brol-tree-decoy");
    void Reveal(PreparationCommand[] commands)
    {match.Ready();match.SetOpponentReady();Assert.IsTrue(match.RevealOpponent(commands,match.Round));Assert.IsTrue(match.StartOnlineCombat(match.Round));}
    [UnityTest]public IEnumerator BothOrientationsRenderOwnTreeVisibleRivalFiguresAndSameTreeInCombat()
    {
        foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})
        {
            if(match.IsOnline)match.Menu();
            Assert.IsTrue(match.StartOnlineMatch(side,"alveyr",new[]{"arboreo"},"cael",new[]{"arboreo"},71541,"naturalis","naturalis"));
            int y=side==BoardSide.Blue?6:3,x=side==BoardSide.Blue?1:4,otherY=side==BoardSide.Blue?3:6,otherX=side==BoardSide.Blue?4:1;
            int slot=Enumerable.Range(0,match.Player.Offers.Count).First(i=>match.Player.Offers[i]?.UnitId=="arboreo");
            Assert.IsTrue(match.BuyAndPlace(slot,match.Player.Offers[slot].Token,match.Board.GetCell(x,y)),match.Notice);
            int rivalSlot=Enumerable.Range(0,match.Bot.Offers.Count).First(i=>match.Bot.Offers[i]?.UnitId=="arboreo");
            Reveal(new[]{new PreparationCommand{kind="buy-place",slot=rivalSlot,x=otherX,y=otherY}});
            foreach(var actor in match.Actors.Values)typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor,true);
            for(int i=0;i<405&&match.Phase==MatchPhase.Combat;i++)match.Advance(.1f);
            Assert.AreEqual(MatchPhase.RoundResult,match.Phase);Assert.IsTrue(match.NextOnlineRound(1));yield return null;yield return null;
            Assert.IsNull(OwnDecoy());yield return new WaitForEndOfFrame();Capture(side+"-before-move");
            int finalX=side==BoardSide.Blue?2:3;Assert.IsTrue(match.Place("arboreo",match.Board.GetCell(finalX,y)),match.Notice);
            var tree=OwnDecoy();Assert.NotNull(tree);Assert.IsTrue(tree.IsCombatSummon);Assert.AreEqual(new Vector2Int(x,y),tree.CurrentCell.Coordinates);
            yield return null;yield return null;var view=tree.GetComponent<UnitPresentation>();Assert.NotNull(view);Assert.AreSame(BrolTreeArtwork.Art.Portrait,view.Renderer.sprite);Assert.IsTrue(view.Renderer.enabled);Assert.IsFalse(view.Renderer.forceRenderingOff);
            var rivalHero=match.Bot.Monster.Deployment;int rivalFinalX=side==BoardSide.Blue?3:2;
            var shadows=new[]{new PreparationShadowPosition{Token=1,X=rivalHero.x,Y=rivalHero.y,FigureId="cael"},new PreparationShadowPosition{Token=2,X=rivalFinalX,Y=otherY,FigureId="arboreo"},new PreparationShadowPosition{Token=3,X=otherX,Y=otherY,FigureId=BrolReworkDefinition.Tree}};
            Assert.IsTrue(match.ApplyOpponentPreparationShadows(2,1,shadows));yield return null;yield return null;
            var markers=ui.CanvasRoot.GetComponentsInChildren<OpponentEchoView>().Where(v=>v.gameObject.activeInHierarchy).ToArray();Assert.AreEqual(3,markers.Length);Assert.IsTrue(markers.Any(m=>m.SnapshotPosition==new Vector2Int(otherX,otherY)));Assert.IsTrue(markers.All(m=>m.Renderer.sprite==UnitPresentation.ContactShadowSprite));Assert.IsTrue(markers.All(m=>m.Figure!=null&&!m.Figure.Renderer.forceRenderingOff));Assert.IsTrue(markers.All(m=>m.Renderer.color.a>=.76f&&m.Renderer.color.a<=.95f));
            yield return new WaitForEndOfFrame();Capture(side+"-preparation-tree-and-visible-rival");
            Assert.IsTrue(match.Place("arboreo",match.Board.GetCell(x,y)));Assert.IsNull(OwnDecoy());yield return null;yield return new WaitForEndOfFrame();Capture(side+"-returned-to-origin");
            Assert.IsTrue(match.Place("arboreo",match.Board.GetCell(finalX,y)));tree=OwnDecoy();Assert.NotNull(tree);
            Reveal(new[]{new PreparationCommand{kind="place",unit="arboreo",x=rivalFinalX,y=otherY}});yield return null;yield return null;
            Assert.AreSame(tree,OwnDecoy());Assert.AreEqual(2,match.Actors.Values.Count(a=>a.IsCombatSummon));Assert.AreEqual(1,match.Actors.Values.Count(a=>a.UnitId==tree.UnitId));Assert.AreEqual(40,tree.CurrentHealth);
            match.Advance(.1f);Assert.AreEqual(2,match.Actors.Values.Count(a=>a.IsCombatSummon));yield return new WaitForEndOfFrame();Capture(side+"-combat-same-tree");
        }
    }
    void Capture(string name)
    {
        string folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs/local-validation/brol-preparation");Directory.CreateDirectory(folder);
        var image=ScreenCapture.CaptureScreenshotAsTexture();try{File.WriteAllBytes(Path.Combine(folder,name+".png"),image.EncodeToPNG());}finally{Object.DestroyImmediate(image);}
        File.WriteAllText(Path.Combine(folder,name+".txt"),"phase="+match.Phase+" local="+match.LocalSide+" round="+match.Round+"\n"+string.Join("\n",match.Actors.Values.Select(a=>a.UnitId+" hp="+a.PreciseHealth+" summon="+a.IsCombatSummon+" cell="+a.CurrentCell?.Coordinates)));
    }
}
