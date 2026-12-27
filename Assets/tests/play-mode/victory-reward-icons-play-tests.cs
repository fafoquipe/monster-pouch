using System.Linq;
using System.Reflection;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

#if ERONYA_BOT_BETA
using System.IO;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;

// Run the native controller through three rounds. The inactive UI receives the same
// events with a temporary account and never starts authentication or loads player data.
public sealed class GuestBotBetaRewardsPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static FieldInfo Field(string name)=>typeof(LocalGameUI).GetField(name,Hidden);
    static MethodInfo Handler(string name)=>typeof(LocalGameUI).GetMethod(name,Hidden);

    [TestCase(true)][TestCase(false)]
    public void LocalBo5UpdatesCounterAndSignedRewardRowsOnlyOnce(bool won)
    {
        var directory=Path.Combine(Path.GetTempPath(),"GuestBotBetaRewardsPlayTests",System.Guid.NewGuid().ToString("N"));
        float scale=Time.timeScale;
        var root=new GameObject("Local bot reward fixture");
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        try
        {
            var store=new LocalGuestProfileStore(directory);
            string id=store.OpenOrCreate(false).ProfileId;
            Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(config,"cael"));
            // Give the defeat fixture exactly 300 to exercise a nonzero deduction.
            if(!won)for(int i=0;i<10;i++)
            {
                var request=new GuestMatchVictoryRequest {MatchId=System.Guid.NewGuid().ToString("N"),ProfileId=id,
                    SourceModeId="bot",TrophyPolicyId=GuestTrophyLadder.BotPolicyId,PlayerWins=3,OpponentWins=1};
                Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(request).Status);
                Assert.AreEqual(GuestVendingStatus.Committed,store.RetryMatchVictoryRewards(id,config).Status);
            }
            var before=store.Reload();
            var board=root.AddComponent<BoardManager>();board.BuildBoard();
            var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,new Vector2(1,-1),Vector2.zero);
            var match=root.AddComponent<MatchController>();match.Configure(config,board,mapper);match.enabled=false;
            var view=new GameObject("Isolated results",typeof(RectTransform));view.SetActive(false);view.transform.SetParent(root.transform,false);
            var ui=view.AddComponent<LocalGameUI>();
            typeof(LocalGameUI).GetProperty("Match").SetValue(ui,match);
            Field("guestProfileStore").SetValue(ui,store);Field("guestProfile").SetValue(ui,before);
            var capture=Handler("UpdateMatchVictoryRewards");var cases=Handler("UpdatePouchRoomVictory");
            System.Action observe=()=>{capture.Invoke(ui,null);cases.Invoke(ui,new object[]{true});};
            match.Changed+=observe;
            Assert.IsTrue(match.StartMatch("cael",before.Starter.Deck.Whelps,417,"naturalis","naturalis"),match.Notice);
            Assert.AreEqual(3,match.WinsToWin);
            for(int round=1;round<=3;round++)
            {
                match.Ready();
                for(int tick=0;tick<400&&match.Phase==MatchPhase.Combat;tick++)
                {
                    var loser=won?match.RivalSide:match.LocalSide;
                    foreach(var actor in match.Actors.Values.Concat(match.Simulation.CombatOnlyUnits)
                        .Where(a=>a!=null&&a.IsAlive&&a.Side==loser).Distinct().ToArray())actor.ApplyDamage(actor.CurrentHealth);
                    match.Advance(.1f);
                }
                Assert.AreEqual(round,won?match.PlayerWins:match.BotWins);
                if(round==3)break;
                Assert.AreEqual(MatchPhase.RoundResult,match.Phase);
                Assert.AreEqual(before.Revision,store.Reload().Revision,"No partial round reward.");
                match.NextRound();
            }
            Assert.AreEqual(MatchPhase.MatchResult,match.Phase);
            Assert.AreEqual(won?30:295,ui.AccountTrophies);
            var exact=File.ReadAllText(Path.Combine(directory,"guest-profile.json"));
            var panel=view.GetComponent<RectTransform>();panel.sizeDelta=new Vector2(396,176);
            Field("finalMatchRewardRoot").SetValue(ui,panel);
            var slots=(RectTransform[])Field("finalMatchRewardSlots").GetValue(ui);
            var amounts=(Text[])Field("finalMatchRewardAmounts").GetValue(ui);
            for(int i=0;i<slots.Length;i++)
            {
                slots[i]=new GameObject("Slot",typeof(RectTransform)).GetComponent<RectTransform>();
                slots[i].SetParent(panel,false);
                amounts[i]=new GameObject("Amount",typeof(RectTransform),typeof(CanvasRenderer),typeof(Text)).GetComponent<Text>();
                amounts[i].transform.SetParent(slots[i],false);
            }
            for(int n=0;n<3;n++){observe();Handler("UpdateFinalMatchRewards").Invoke(ui,null);}
            Assert.AreEqual(won?"+30":"-5",amounts[0].text);
            Assert.AreEqual(won?4:1,slots.Count(slot=>slot.gameObject.activeSelf));
            if(won){Assert.AreEqual("+20",amounts[1].text);Assert.AreEqual("+20",amounts[2].text);Assert.AreEqual("+1",amounts[4].text);}
            var after=new LocalGuestProfileStore(directory).Reload();
            Assert.AreEqual(before.Revision+1,after.Revision);
            Assert.AreEqual(before.Pouches.Count+(won?1:0),after.Pouches.Count);
            Assert.AreEqual(exact,File.ReadAllText(Path.Combine(directory,"guest-profile.json")));
            match.Changed-=observe;
        }
        finally
        {
            Object.DestroyImmediate(root);Object.DestroyImmediate(config);Time.timeScale=scale;
            var prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"GuestBotBetaRewardsPlayTests"))+Path.DirectorySeparatorChar;
            Assert.IsTrue(Path.GetFullPath(directory).StartsWith(prefix,System.StringComparison.OrdinalIgnoreCase));
            if(Directory.Exists(directory))Directory.Delete(directory,true);
        }
    }
}
#endif
// Pure native widgets: no accounts, scene load, grant, LocalGameUI.Awake or network.
public sealed class VictoryRewardIconsPlayTests
{
    static readonly MethodInfo UpdateRows=typeof(LocalGameUI).GetMethod("UpdateMatchRewardIcons",BindingFlags.Static|BindingFlags.NonPublic);
    static OnlineServerResult Receipt(int seat,string outcome,long cups,long earth,long sun)=>new OnlineServerResult{
        users=new[]{"ugs:Blue","ugs:Red"},awards=new[]{new OnlineServerAward{userId=seat==0?"ugs:Blue":"ugs:Red",
            outcome=outcome,delta=cups,earthkensDelta=earth,sunkensDelta=sun}}};
    [TestCase(0,"victory",30,20,20,3)]
    [TestCase(1,"defeat",-5,0,0,1)]
    [TestCase(1,"no_contest",0,0,0,1)]
    [TestCase(0,"victory",0,20,20,3)]
    public void PrivateReceiptShowsOnlySignedNumbersAndUpdatesExistingWidgetsWithoutFlicker(int seat,string outcome,long cups,long earth,long sun,int count)
    {
        var receipt=Receipt(seat,outcome,cups,earth,sun);
        var summary=MatchRewardSummary.FromAuthoritative(receipt,seat);
        Assert.IsNotNull(summary);Assert.IsNotNull(UpdateRows);
        var root=new GameObject("Reward fixture",typeof(RectTransform)).GetComponent<RectTransform>();
        root.sizeDelta=new Vector2(396,176);
        var slots=new RectTransform[5];var texts=new Text[5];
        try
        {
            for(int i=0;i<5;i++)
            {
                slots[i]=new GameObject("Reward "+i,typeof(RectTransform)).GetComponent<RectTransform>();slots[i].SetParent(root,false);
                texts[i]=new GameObject("Amount "+i,typeof(RectTransform),typeof(CanvasRenderer),typeof(Text)).GetComponent<Text>();texts[i].transform.SetParent(slots[i],false);
            }
            UpdateRows.Invoke(null,new object[]{root,slots,texts,summary});
            Assert.AreEqual(count,slots.Count(s=>s.gameObject.activeSelf));
            Assert.AreEqual(MatchRewardSummary.Signed(cups),texts[0].text);
            if(earth>0)Assert.AreEqual("+"+earth,texts[1].text);
            if(sun>0)Assert.AreEqual("+"+sun,texts[2].text);
            Assert.IsFalse(texts.Any(t=>t.text.Any(char.IsLetter)),"Resource names must never be visible in reward rows.");
            var identities=texts.Select(t=>t.GetInstanceID()).ToArray();var positions=slots.Select(s=>s.anchoredPosition).ToArray();
            for(int frame=0;frame<120;frame++)UpdateRows.Invoke(null,new object[]{root,slots,texts,summary});
            CollectionAssert.AreEqual(identities,texts.Select(t=>t.GetInstanceID()).ToArray());
            CollectionAssert.AreEqual(positions,slots.Select(s=>s.anchoredPosition).ToArray());
            Assert.AreEqual(count,slots.Count(s=>s.gameObject.activeSelf));
            Assert.AreEqual(cups,receipt.awards[0].delta);Assert.AreEqual(earth,receipt.awards[0].earthkensDelta);
        }
        finally{Object.DestroyImmediate(root.gameObject);}
    }
    [Test]public void WrongSeatAndUnfilteredAwardsNeverBecomeIconAmounts()
    {
        var receipt=Receipt(1,"victory",30,20,20);
        Assert.IsNull(MatchRewardSummary.FromAuthoritative(receipt,0));
        Assert.IsNull(MatchRewardSummary.FromAuthoritative(receipt,-1));
        receipt.awards=new[]{receipt.awards[0],receipt.awards[0]};
        Assert.IsNull(MatchRewardSummary.FromAuthoritative(receipt,1));
    }
    [Test]public void OriginalLobbyAndCaseSpritesAreAvailable()
    {
        foreach(string resource in new[]{"MonsterPouch/UI/Lobby/Header/earthken","MonsterPouch/UI/Lobby/Header/sunken",
            "MonsterPouch/UI/Lobby/Header/saturnken","MonsterPouch/Cases/Artwork/blue"})
            Assert.IsNotNull(Resources.Load<Sprite>(resource),resource);
    }
}
