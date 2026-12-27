using System;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;

public sealed class EconomyHistoricalAccessTests
{
    string directory;
    MatchConfig catalogue;
    LocalGuestProfileStore store;
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"EconomyHistoricalAccessTests",Guid.NewGuid().ToString("N"));
        catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(catalogue,"cael"));
        store.CreditFreeCurrency("fixture-earth","fixture",PermanentCurrency.Earthcoins,100000);
        store.CreditFreeCurrency("fixture-sun","fixture",PermanentCurrency.Suncoins,100000);
        Assert.AreEqual(GuestPouchRoomStatus.Granted, store.GrantEconomyReward(catalogue,GuestEconomyConfig.LoadDefault(),"fixture-saturn",
            new[]{new PlayerMachineAmount{Currency=PermanentCurrency.Saturncoins,Amount=1000}},Array.Empty<GuestEconomyPouchSpec>(),DateTime.UtcNow).Status);
        Assert.AreEqual(1000,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
    }
    [TearDown] public void Cleanup()
    {
        UnityEngine.Object.DestroyImmediate(catalogue);
        var allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"EconomyHistoricalAccessTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    void Advance(bool legacy,int wins)
    {
        var p=store.Reload();var engine=legacy?GuestTrophyLadder.CreatePreviousEngine():GuestTrophyLadder.CreateEngine();
        p.TrophyLadder=engine.CreateState(p.ProfileId);
        for(int i=0;i<wins;i++)
        {
            var r=new TrophyMatchReceipt{PlayerId=p.ProfileId,OpponentPlayerId="fixture",MatchId=Guid.NewGuid().ToString("N"),SourceModeId="online",
                PlayerTrophiesBefore=p.Trophies,OpponentTrophiesBefore=0,Outcome=TrophyMatchOutcome.Victory,Eligibility=TrophyMatchEligibility.ApprovedCompetitive};
            r.EligibilityEvidenceId="local-online:"+r.MatchId+":3:0:"+new string('A',64);
            var result=engine.Record(p.TrophyLadder,r,p.TrophyLadder.Revision);Assert.AreEqual(TrophyLadderStatus.Applied,result.Status);p.TrophyLadder=result.State;
        }
        p.UpgradeTrophyLadder();p.Revision++;
        typeof(LocalGuestProfileStore).GetMethod("Save",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(store,new object[]{p});
    }
    [TestCase("aquarion",5)] [TestCase("geothar",10)] [TestCase("volkanar",15)] [TestCase("aireola",20)]
    public void HistoricalFactionCanBuyWithEitherCurrencyAndReloadWithoutRepeating(string world,int wins)
    {
        Advance(true,wins);var shop=GuestEconomyConfig.LoadDefault().CreateShopCatalogue(catalogue);
        Assert.Contains(world,GuestProgressionCatalogue.ReachedWorldIds(store.Reload()));
        foreach(var payment in new[]{GuestShopPayment.EarthAndSun,GuestShopPayment.Saturn})
        {
            var quote=store.PreviewShop(catalogue,shop,"faction-"+world);Assert.AreEqual(GuestShopStatus.Ready,quote.Status);
            var request=quote.Request("historic-"+world+"-"+payment,payment);
            var result=store.PurchaseShopCore(catalogue,shop,request,b=>b-1);Assert.AreEqual(GuestShopStatus.Committed,result.Status);
            var p=store.Reload();Assert.AreEqual(result.Profile.Revision,p.Revision);
            Assert.AreEqual(GuestShopStatus.AlreadyApplied,store.PurchaseShop(catalogue,shop,request).Status);
            Assert.AreEqual(p.Revision,store.Reload().Revision);
        }
        Assert.AreEqual(GuestShopStatus.Ready,store.PreviewShop(catalogue,shop,"case-"+world).Status);
        var restricted=shop.Snapshot().Offers.Single(o=>o.Id=="faction-"+world);restricted.RequiredTrophies++;
        Assert.IsFalse(GuestShopRules.HasAccess(store.Reload(),restricted),"Extra offer restrictions are not waived.");
    }
    [TestCase(5,GuestShopStatus.Locked)] [TestCase(10,GuestShopStatus.Ready)]
    public void NewAccountsUseTheNewThreshold(int wins,GuestShopStatus expected)
    {
        Advance(false,wins);var shop=GuestEconomyConfig.LoadDefault().CreateShopCatalogue(catalogue);
        Assert.AreEqual(expected,store.PreviewShop(catalogue,shop,"faction-aquarion").Status);
    }
}
