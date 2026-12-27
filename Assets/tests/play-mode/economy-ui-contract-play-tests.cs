using System;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Component-level PlayMode checks. They do not start a scene, network service or real account.
public sealed class EconomyUiContractPlayTests
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    GameObject root;LocalGameUI ui;RectTransform content;MatchConfig catalogue;bool spanish;
    [SetUp] public void Setup()
    {
        spanish=GameText.Spanish;
        root=new GameObject("Economy UI isolated fixture");root.SetActive(false);
        ui=root.AddComponent<LocalGameUI>();var match=root.AddComponent<MatchController>();
        catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        typeof(MatchController).GetProperty("Config").SetValue(match,catalogue);
        typeof(LocalGameUI).GetProperty("Match").SetValue(ui,match);
        content=new GameObject("Content",typeof(RectTransform)).GetComponent<RectTransform>();content.SetParent(root.transform,false);
    }
    [TearDown] public void Cleanup()
    {GameText.SetLanguage(spanish);Object.DestroyImmediate(root);Object.DestroyImmediate(catalogue);}
    object Call(string name,params object[] args)=>typeof(LocalGameUI).GetMethod(name,Private).Invoke(ui,args);
    Text[] Texts=>content.GetComponentsInChildren<Text>(true);

    [TestCase(true)] [TestCase(false)] public void OddsShowEveryCategoryAndCoinAmountWithNominalAndEffective(bool es)
    {
        GameText.SetLanguage(es);
        var table=GuestEconomyConfig.LoadDefault().Table("faction");
        var pool=EconomyCharacterCatalog.Worlds[0].CharacterIds.Select(id=>new GuestEconomyCharacter{Id=id,Category=(int)EconomyCharacterCatalog.CategoryOf(catalogue.Get(id))}).ToArray();
        // Exhaust one category: UI must retain its nominal probability and show zero effective.
        var eligible=pool.Where(p=>p.Category!=0).Select(p=>p.Id).ToArray();
        var nominal=GuestEconomyResolver.Odds(table,pool,eligible,false,true);var effective=GuestEconomyResolver.Odds(table,pool,eligible);
        Call("DrawEconomyOdds",content,nominal,effective,"Fixture explanation");
        foreach(string label in new[]{"Erony",es?"Líder":"Leader","Whelp","Monster"})Assert.IsTrue(Texts.Any(t=>t.text==label),label);
        Assert.IsTrue(Texts.Any(t=>t.text=="2.6% / 0%"),"Exhausted Eronys must not be hidden or reassigned to another character category.");
        foreach(long amount in table.SoftAmounts)Assert.AreEqual(2,Texts.Count(t=>t.text==amount.ToString()),"EK and SK each need the amount row.");
        float height=(float)Call("EconomyOddsHeight",nominal,effective);
        foreach(var text in Texts)Assert.LessOrEqual(-text.rectTransform.anchoredPosition.y+text.rectTransform.rect.height,height+1,"Odds cannot be clipped below their scroll content.");
    }
    [TestCase(3,100)] [TestCase(6,150)] [TestCase(9,200)] public void ChallengePouchAndBothCurrenciesAreIndependent(int wins,int amount)
    {
        var reward=ScheduledChallenge.Reward(wins);Call("RenderChallengeRewardIcons",content,reward);
        Assert.AreEqual(1,Texts.Count(t=>t.text=="×1"));Assert.AreEqual(2,Texts.Count(t=>t.text==amount.ToString()));
        Assert.GreaterOrEqual(content.GetComponentsInChildren<Image>(true).Count(i=>i.sprite!=null),3);
    }
    [Test] public void RecurrentDay28ShowsCaseAndBonusAsSeparateComponents()
    {
        var reward=GuestDailyGifts.Reward(28);
        Call("DrawEconomyRewardComponents",content,reward.Amounts,reward.ProductId,"naturalis",new Rect(0,0,334,80));
        Assert.IsTrue(Texts.Any(t=>t.text=="2"));Assert.IsTrue(Texts.Any(t=>t.text=="×1"));
        Assert.AreEqual(2,content.GetComponentsInChildren<Image>(true).Count(i=>i.sprite!=null));
    }
    [Test] public void GuaranteedMachineRetainsAllTwelveZeroChanceCoinAmountRowsInScrollableContent()
    {
        var table=GuestEconomyConfig.LoadDefault().Table("machine");
        var pool=EconomyCharacterCatalog.Worlds[0].CharacterIds.Select(id=>new GuestEconomyCharacter{Id=id,Category=(int)EconomyCharacterCatalog.CategoryOf(catalogue.Get(id))}).ToArray();
        var guaranteed=GuestEconomyResolver.Odds(table,pool,pool.Select(p=>p.Id).ToArray(),true);
        var rows=(GuestShopOddsRow[])Call("CompleteEconomyAmountRows",table,guaranteed);
        Assert.AreEqual(12,rows.Count(r=>string.IsNullOrEmpty(r.CharacterId)));
        Assert.IsTrue(rows.Where(r=>string.IsNullOrEmpty(r.CharacterId)).All(r=>r.Percentage==0));
        Call("DrawEconomyOdds",content,rows,rows,"Guaranteed fifth draw");
        float height=(float)Call("EconomyOddsHeight",rows,rows);
        Assert.Greater(height,602);
        foreach(var text in Texts)Assert.LessOrEqual(-text.rectTransform.anchoredPosition.y+text.rectTransform.rect.height,height+1);
    }
    [Test] public void RoyalInventoryCaseUsesArtAndASeparateOddsIconWithoutRowText()
    {
        GameText.SetLanguage(false);
        var pouch=new GuestEconomyPouch{Table=GuestEconomyConfig.LoadDefault().Table("royal"),Instance=new GuestPouchInstance{Id="royal-ui-fixture",Kind=GuestPouchKind.Royal}};
        Call("DrawEconomyPouchSlot",content,pouch,new Rect(0,0,216,164));
        Assert.IsEmpty(Texts);
        var buttons=content.GetComponentsInChildren<Button>(true);
        Assert.AreEqual(2,buttons.Length);
        Assert.IsTrue(buttons.Any(b=>b.name=="Economy pouch royal-ui-fixture"));
        var info=buttons.Single(b=>b.name=="Economy pouch probabilities");
        Assert.GreaterOrEqual(info.GetComponent<RectTransform>().rect.width,48);
        Assert.IsNotNull(info.transform.Find("Dot"));
        Assert.IsNotNull(info.transform.Find("Stem"));
        Assert.IsTrue(content.GetComponentsInChildren<Image>(true).Any(i=>i.sprite!=null&&i.color==new Color32(192,130,238,255)));
    }
}
