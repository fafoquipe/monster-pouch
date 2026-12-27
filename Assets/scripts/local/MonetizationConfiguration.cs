using System;
using UnityEngine;

namespace MonsterPouch.Local
{
    [Serializable]
    public sealed class MonetizationConfiguration
    {
        public const string PlayerPackage = "monsters_of_eronya.moe";
        public const string TestRewardedUnit = "ca-app-pub-3940256099942544/5224354917";
        public bool RewardedAdsEnabled = true;
        public bool UseTestAds = true;
        public string AndroidRewardedUnit = "";
        public string CommerceBaseUrl = "";
        public bool PurchasesEnabled;

        public static MonetizationConfiguration Load()
        {
            var text = Resources.Load<TextAsset>("MonsterPouch/Economy/Monetization");
            var config = text == null ? new MonetizationConfiguration { RewardedAdsEnabled = false } :
                JsonUtility.FromJson<MonetizationConfiguration>(text.text);
#if ERONYA_BOT_BETA
            config.AndroidRewardedUnit="ca-app-pub-8103843685739730/7571318814";
            config.PurchasesEnabled=false;
            config.CommerceBaseUrl=string.Empty;
#endif
            return config;
        }
#if ERONYA_BOT_BETA
        // Only the dedicated release bundle requests the beta unit. A sideloaded
        // preview must continue to use the test creative even with the same package.
#if ERONYA_BOT_BETA_STORE && UNITY_ANDROID && !UNITY_EDITOR && !DEVELOPMENT_BUILD
        const bool Distribution = true;
#else
        const bool Distribution = false;
#endif
        public string RewardedUnit => ResolveRewardedUnit(Application.identifier, Application.isEditor || Debug.isDebugBuild);
        public string ResolveRewardedUnit(string applicationIdentifier, bool developmentBuild) =>
            ResolveBetaUnit(applicationIdentifier,developmentBuild,Distribution);
        public string ResolveBetaUnit(string package, bool developmentBuild, bool storeBuild) =>
            storeBuild && !UseTestAds && !developmentBuild && string.Equals(package,"monsters_of_eronya.moe.botbeta",StringComparison.Ordinal)
                ? AndroidRewardedUnit : TestRewardedUnit;
#else
        // Real units are restricted to the signed player package. Editor, DEV and
        // other package variants always request Google's test creative.
        public string RewardedUnit => ResolveRewardedUnit(Application.identifier, Application.isEditor || Debug.isDebugBuild);
        public string ResolveRewardedUnit(string applicationIdentifier, bool developmentBuild) =>
            UseTestAds || developmentBuild || !string.Equals(applicationIdentifier, PlayerPackage, StringComparison.Ordinal)
                ? TestRewardedUnit : AndroidRewardedUnit;
#endif
        public bool CommerceConfigured => PurchasesEnabled && ValidEndpoint(CommerceBaseUrl);
        public static bool ValidEndpoint(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps && !uri.IsLoopback && string.IsNullOrEmpty(uri.UserInfo) &&
            string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);
    }
}
