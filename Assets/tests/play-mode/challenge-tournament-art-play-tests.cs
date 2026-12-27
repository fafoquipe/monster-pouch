using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class ChallengeTournamentArtPlayTests
{
    const string Lobby="MonsterPouch/UI/Lobby/";
    MissionTutorialListPlayTests scene;
    LocalGameUI ui;

    [UnitySetUp] public IEnumerator Setup()
    {
        // This isolated starter-inventory fixture exercises the additive case rewards.
        scene=new MissionTutorialListPlayTests();
        yield return scene.Setup();
        ui=Object.FindFirstObjectByType<LocalGameUI>();
        Assert.IsNotNull(ui);
        ui.NavigateMenu(4);
        yield return Settle();
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null)ui.ChallengeService=null;
        if(scene!=null)yield return scene.Cleanup();
    }

    IEnumerator Settle()
    {
        yield return new WaitForSecondsRealtime(.4f);
        float deadline=Time.realtimeSinceStartup+15;
        while((ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking||MatchEntryLoadingScreen.IsBlocking)
            &&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking||MatchEntryLoadingScreen.IsBlocking);
        Assert.AreEqual("challenges",ui.MenuPage);
        Canvas.ForceUpdateCanvases();
        yield return null;
    }

    RectTransform Named(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name==name);

    static Rect Bounds(RectTransform rect)
    {
        var corners=new Vector3[4];
        rect.GetWorldCorners(corners);
        return Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);
    }

    static Sprite Art(string path)
    {
        var sprite=Resources.Load<Sprite>(path);
        Assert.IsNotNull(sprite,path);
        return sprite;
    }

    Rect CheckHeading(string expected)
    {
        var heading=Named("Challenge heading");
        var sign=heading.GetComponentsInChildren<Image>().Single(i=>i.sprite==Art(Lobby+"challenges-tournament-sign"));
        Assert.IsTrue(sign.preserveAspect);
        Assert.IsFalse(sign.raycastTarget);
        var title=heading.Find("Challenge title").GetComponent<Text>();
        Assert.AreEqual(expected,title.text);
        Assert.AreSame(Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular"),title.font);
        Assert.IsFalse(title.raycastTarget);
        Assert.AreEqual(1,title.cachedTextGenerator.lineCount);
        Assert.GreaterOrEqual(title.cachedTextGenerator.characterCountVisible,expected.Length);
        var art=Bounds(sign.rectTransform);
        var face=Bounds(title.rectTransform);
        Assert.That(face.center.x,Is.EqualTo(art.center.x).Within(.5f));
        Assert.LessOrEqual(face.width,art.width*.68f);
        Assert.GreaterOrEqual(face.yMin,art.yMin+art.height*.29f);
        Assert.LessOrEqual(face.yMax,art.yMin+art.height*.66f);
        Assert.GreaterOrEqual(art.xMin,-.5f);
        Assert.LessOrEqual(art.xMax,Screen.width+.5f);
        Assert.LessOrEqual(art.yMax,Screen.height+.5f);
        var countdown=Named("Challenge countdown");
        Assert.IsTrue(countdown.GetComponentsInChildren<Text>().Any(label=>!string.IsNullOrWhiteSpace(label.text)));
        Assert.GreaterOrEqual(art.yMin+.5f,Bounds(countdown).yMax);
        Assert.Greater(Bounds(countdown).yMin,Bounds(Named("Challenge attempt summary")).yMax);
        return art;
    }

    [UnityTest] public IEnumerator TournamentTitleFitsBothLanguagesAboveTheClock()
    {
        foreach(bool spanish in new[]{true,false})
        {
            GameText.SetLanguage(spanish);
            ui.RenderPage();
            yield return Settle();
            var art=CheckHeading(spanish?"DESAFÍOS":"CHALLENGES");
            Assert.That(art.center.x,Is.EqualTo(Bounds(Named("Challenge heading")).center.x).Within(.5f));
            yield return Capture(spanish?"es":"en");
        }
    }

    // A preview must never initiate a service operation.
    sealed class PreviewOnly : IChallengeLobbyService
    {
        public int Calls;
        Task<ChallengeLobbySnapshot> Unexpected(){Calls++;throw new InvalidOperationException("Unexpected challenge request");}
        public Task<ChallengeLobbySnapshot> ReadAsync()=>Unexpected();
        public Task<ChallengeLobbySnapshot> EnterAsync(string id,string request,ChallengeCurrency payment)=>Unexpected();
        public Task<ChallengeLobbySnapshot> ClaimAsync(string id,int wins)=>Unexpected();
        public Task StartMatchAsync(string id,string entry)=>Unexpected();
    }

    [UnityTest] public IEnumerator CompactTitleLeavesTheRefreshButtonClearWithoutStartingARequest()
    {
        var preview=new PreviewOnly();
        ui.ChallengeService=preview;
        GameText.SetLanguage(false);
        ui.RenderPage();
        yield return Settle();
        var art=CheckHeading("CHALLENGES");
        var action=Named("Refresh challenge");
        Assert.Greater(Bounds(action).xMin,art.xMax);
        Assert.IsTrue(action.GetComponent<Button>().IsInteractable());
        Assert.AreEqual(0,preview.Calls);
        yield return Capture("en-refresh");
    }

    [UnityTest] public IEnumerator TwelveMilestonesShowTheirOwnCoinsAndSeparateBlueCasesWhileScrolling()
    {
        var scroll=Named("Challenge rewards viewport").GetComponent<ScrollRect>();
        Assert.IsTrue(scroll.vertical);
        Assert.AreEqual(ScheduledChallenge.RequiredWins,scroll.content.childCount);
        var blue=Art("MonsterPouch/Cases/Artwork/blue");
        var earth=Art(Lobby+"Header/earthken");
        var sun=Art(Lobby+"Header/sunken");
        var saturn=Art(Lobby+"Header/saturnken");
        var cases=new List<int>();
        for(int wins=1;wins<=ScheduledChallenge.RequiredWins;wins++)
        {
            var card=scroll.content.Find("Challenge reward "+wins);
            Assert.IsNotNull(card);
            var reward=ScheduledChallenge.Reward(wins);
            var expected=new List<(Sprite icon,string amount)>();
            if(reward.GeneralPouches>0)expected.Add((blue,"×"+reward.GeneralPouches));
            if(reward.Earthkens>0)expected.Add((earth,reward.Earthkens.ToString()));
            if(reward.Sunkens>0)expected.Add((sun,reward.Sunkens.ToString()));
            if(reward.Saturnkens>0)expected.Add((saturn,reward.Saturnkens.ToString()));
            var icons=card.GetComponentsInChildren<Image>().Where(i=>i.name=="Art").OrderBy(i=>Bounds(i.rectTransform).center.x).ToArray();
            var amounts=card.GetComponentsInChildren<Text>().Where(t=>t.transform.parent==card).OrderBy(t=>Bounds(t.rectTransform).center.x).ToArray();
            Assert.AreEqual(expected.Count,icons.Length,card.name);
            Assert.AreEqual(expected.Count,amounts.Length,card.name);
            float right=Bounds((RectTransform)card.Find("Challenge milestone")).xMax;
            for(int i=0;i<icons.Length;i++)
            {
                Assert.AreSame(expected[i].icon,icons[i].sprite,card.name);
                Assert.IsTrue(icons[i].preserveAspect);
                Assert.IsFalse(icons[i].raycastTarget);
                Assert.AreEqual(expected[i].amount,amounts[i].text,card.name);
                var icon=Bounds(icons[i].rectTransform);
                var amount=Bounds(amounts[i].rectTransform);
                Assert.Greater(icon.xMin,right,card.name);
                Assert.That(icon.center.x,Is.EqualTo(amount.center.x).Within(.5f),card.name);
                Assert.Greater(icon.yMin,amount.yMax,card.name);
                right=icon.xMax;
                if(icons[i].sprite==blue)cases.Add(wins);
            }
            Assert.Greater(Bounds((RectTransform)card.Find("Claim challenge reward "+wins)).xMin,right);
        }
        CollectionAssert.AreEqual(new[]{3,6,9},cases);
        scroll.verticalNormalizedPosition=0;
        yield return null;
        Canvas.ForceUpdateCanvases();
        Assert.IsTrue(Bounds(scroll.viewport).Contains(Bounds(Named("Challenge reward 12")).center));
        yield return Capture("es-bottom");
    }

    static IEnumerator Capture(string name)
    {
        string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(string.IsNullOrWhiteSpace(folder))yield break;
        Directory.CreateDirectory(folder);
        yield return new WaitForEndOfFrame();
        var frame=ScreenCapture.CaptureScreenshotAsTexture();
        try
        {
            Assert.IsNotNull(frame);
            Assert.AreEqual(Screen.width,frame.width);
            Assert.AreEqual(Screen.height,frame.height);
            File.WriteAllBytes(Path.Combine(folder,"qa16-challenges-"+name+"-"+frame.width+"x"+frame.height+".png"),frame.EncodeToPNG());
        }
        finally{if(frame!=null)Object.Destroy(frame);}
    }
}
