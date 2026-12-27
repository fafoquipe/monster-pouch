#if ERONYA_BOT_BETA && UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Local;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class BetaIsolationPlayTests
{
    const BindingFlags Private = BindingFlags.Instance|BindingFlags.NonPublic;

    [Test] public void BetaStorageAndRewardedAdsAreSeparateFromBilling()
    {
        var config=MonetizationConfiguration.Load();
        Assert.IsTrue(config.RewardedAdsEnabled);
        Assert.IsFalse(config.PurchasesEnabled);
        Assert.IsFalse(config.CommerceConfigured);
        Assert.IsEmpty(config.CommerceBaseUrl);
        Assert.AreEqual(MonetizationConfiguration.TestRewardedUnit,config.ResolveRewardedUnit("monsters_of_eronya.moe.botbeta",false));
        Assert.AreEqual(MonetizationConfiguration.TestRewardedUnit,config.ResolveRewardedUnit(MonetizationConfiguration.PlayerPackage,false));
        Assert.AreEqual("ca-app-pub-8103843685739730/7571318814",config.ResolveBetaUnit("monsters_of_eronya.moe.botbeta",false,true));
        Assert.AreEqual("eronya.botbeta.v1.monster-pouch.map-skin",LocalAccountPreferences.Key("monster-pouch.map-skin"));
        var folder=typeof(LocalGameUI).GetMethod("BetaSaveDirectory",BindingFlags.Static|BindingFlags.NonPublic);
        foreach(var leaf in new[]{"GuestProfile","PlayerDailyGifts","PlayerDecks","PlayerProgress"})
            Assert.AreEqual(System.IO.Path.Combine(Application.persistentDataPath,"EronyaBotBeta1",leaf),folder.Invoke(null,new object[]{leaf}));
    }

    [UnityTest] public IEnumerator BetaOffersLocalShopAndPrivacyWithoutPaymentsOrAccountLinking()
    {
        using var account=new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;
        var ui=Object.FindFirstObjectByType<LocalGameUI>();
        float until=Time.realtimeSinceStartup+20;
        while((LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive) && Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive);
        Assert.IsNull(ui.CanonicalLobbyProjection);
        Assert.IsNotNull(ui.GetComponent<BetaInternetGate>());
        Assert.IsNull(ui.GetComponent<ServiceStatusGate>());
        Assert.IsNull(ui.GetComponent<PlayUpdateGate>());
        Assert.IsFalse(GuestPouchRoomPolicy.ProvisionalResetWithoutAd);
        ui.CloseModal();ui.OpenHome();yield return null;
        bool Has(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(x=>x.name==name);
        void Set(string name,object value)=>typeof(LocalGameUI).GetField(name,Private).SetValue(ui,value);
        Set("menuPage","shop");Set("menuTab",0);Set("shopSection",2);
        ui.RenderPage();yield return null;
        Assert.IsTrue(Has("Shop wallet Earthcoins"));
        Assert.IsTrue(Has("Shop tab 2"));
        Assert.IsFalse(Has("Shop Saturn real money"));
        Assert.IsFalse(Has("Shop paid Saturn balance"));
        ui.OpenHome();yield return null;
        typeof(LocalGameUI).GetMethod("ShowLobbySettings",Private).Invoke(ui,null);
        yield return null;
        Assert.IsTrue(Has("Ads privacy"));
        Assert.IsFalse(Has("Google account"));
        Assert.IsFalse(Has("Development add resources"));
        ui.CloseModal();
    }
}
#endif
