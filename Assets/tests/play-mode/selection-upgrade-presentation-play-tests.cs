using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Reuses the isolated real-scene fixture and restores its Game View/preferences.
public sealed partial class AbilitySummaryCardsPlayTests
{
    [UnityTest] public IEnumerator SelectedMapAndFramedRivalTricksCapture540x960()=>CaptureSelectionAndUpgradeFrames(540,960);
    [UnityTest] public IEnumerator SelectedMapAndFramedRivalTricksCapture1080x2400()=>CaptureSelectionAndUpgradeFrames(1080,2400);

    IEnumerator CaptureSelectionAndUpgradeFrames(int width,int height)
    {
        string resolution=width+"x"+height;
        var preview=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        preview.GetMethod("Resize").Invoke(null,new object[]{resolution});
        for(int i=0;i<120&&(Screen.width!=width||Screen.height!=height);i++)yield return null;
        Assert.AreEqual(new Vector2Int(width,height),new Vector2Int(Screen.width,Screen.height));

        ui.Match.Menu();ui.ShowTableSkins();yield return null;Canvas.ForceUpdateCanvases();
        var gallery=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Map gallery");
        Assert.IsFalse(gallery.GetComponentsInChildren<Text>().Any(t=>t.text=="SELECTED"||t.text=="EN USO"||t.text=="ELEGIDO"));
        yield return new WaitForEndOfFrame();SaveSelectionUpgradeCapture("selected-map-"+resolution);
        typeof(LocalGameUI).GetMethod("ShowMapDetail",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,new object[]{CardTableTheme.Current});
        yield return null;yield return new WaitForEndOfFrame();SaveSelectionUpgradeCapture("selected-map-detail-"+resolution);
        ui.CloseModal();

        var match=ui.Match;
        Assert.IsTrue(match.StartOnlineMatch(BoardSide.Blue,"bugaloo",new[]{"atori"},"popow",new[]{"atori"},741,
            localAccess:AbilityAccessSnapshot.Unrestricted,rivalAccess:AbilityAccessSnapshot.Unrestricted));
        match.Player.AddCombatCoins(1000);match.Bot.AddCombatCoins(1000);
        var peerObject=new GameObject("Isolated rival upgrade journal");
        try
        {
            var board=peerObject.AddComponent<BoardManager>();board.BuildBoard();
            var mapper=peerObject.AddComponent<BoardWorldMapper>();mapper.Configure(board,peerObject.transform,new Vector2(1,-1),Vector2.zero);
            var peer=peerObject.AddComponent<MatchController>();peer.Configure(match.Config,board,mapper);peer.enabled=false;
            Assert.IsTrue(peer.StartOnlineMatch(BoardSide.Red,"popow",new[]{"atori"},"bugaloo",new[]{"atori"},741,
                localAccess:AbilityAccessSnapshot.Unrestricted,rivalAccess:AbilityAccessSnapshot.Unrestricted));
            peer.Player.AddCombatCoins(1000);
            int Offer()=>PresentationOffer(peer,"atori");
            int slot=Offer();Assert.IsTrue(peer.BuyAndPlace(slot,peer.Player.Offers[slot].Token,board.GetCell(4,1)));
            foreach(int index in new[]{0,1,2})
            {slot=Offer();Assert.IsTrue(peer.BuyTrick("atori",index,slot,peer.Player.Offers[slot].Token));}
            Assert.IsTrue(peer.UpgradeMonster(2));
            match.SetReady(true);match.SetOpponentReady(true);
            Assert.IsTrue(match.RevealOpponent(peer.PreparationCommands.ToArray(),match.Round));
            Assert.IsTrue(match.StartOnlineCombat(match.Round));
            var reveal=ui.GetComponent<RoundUpgradeReveal>();Assert.NotNull(reveal);
            float deadline=Time.realtimeSinceStartup+8;
            while(reveal.PresentationAge<.7f&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.That(reveal.PresentationAge,Is.InRange(.7f,1.1f));
            Canvas.ForceUpdateCanvases();
            var rows=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Where(t=>t.name.StartsWith("Round upgrades ")).ToArray();
            Assert.AreEqual(2,rows.Length,"Hero and Whelp expose their real newly bought Tricks.");
            foreach(var row in rows)
            {
                var frames=row.GetComponentsInChildren<LobbyCharacterSkillGraphic>();
                var icons=row.GetComponentsInChildren<Image>();
                Assert.AreEqual(icons.Length,frames.Length);
                Assert.Greater(icons.Length,0);
                foreach(var icon in icons)
                {
                    Assert.IsTrue(icon.preserveAspect);Assert.AreEqual(Color.white,icon.color);
                    Assert.AreEqual(new Vector2(36,36),icon.rectTransform.sizeDelta);
                    string index=icon.name.Substring("Obtained trick ".Length);
                    var frame=frames.Single(f=>f.name=="Obtained trick frame "+index).rectTransform;
                    Assert.AreEqual(new Vector2(46,46),frame.sizeDelta);
                    Assert.AreEqual(new Vector2(5,-5),icon.rectTransform.anchoredPosition-frame.anchoredPosition);
                }
                var actor=match.Actors.Values.Single(a=>row.name=="Round upgrades "+a.GetInstanceID());
                var bar=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="health-"+actor.UnitId);
                var r=new Vector3[4];var b=new Vector3[4];row.GetWorldCorners(r);bar.GetWorldCorners(b);
                Assert.Greater(r[0].y,b[2].y,"Framed upgrades remain above their real health gauge.");
            }
            yield return new WaitForEndOfFrame();SaveSelectionUpgradeCapture("framed-rival-tricks-"+resolution);
        }
        finally{UnityEngine.Object.DestroyImmediate(peerObject);}
    }

    static int PresentationOffer(MatchController match,string id)
    {
        // Three visible offers need not contain the fourth copy or every selected type.
        // Reroll through the controller so an online peer can replay the same journal.
        while(true)
        {
            int slot=Enumerable.Range(0,match.Player.Offers.Count).Where(i=>match.Player.Offers[i]?.UnitId==id).DefaultIfEmpty(-1).First();
            if(slot>=0)return slot;
            Assert.Greater(match.Player.RemainingCopies(id),0,"No remaining copy for presentation fixture: "+id);
            Assert.Greater(match.Player.Rerolls,0,"No legal rerolls left while looking for: "+id);
            Assert.IsTrue(match.Reroll(match.Player.OfferVersion),match.Notice);
        }
    }

    static void SaveSelectionUpgradeCapture(string name)
    {
        string folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","selection-upgrade-presentation");Directory.CreateDirectory(folder);
        var capture=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(folder,name+".png"),capture.EncodeToPNG());}
        finally{UnityEngine.Object.DestroyImmediate(capture);}
    }
}
