using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;

public sealed class AndroidPlayAssetDeliveryRecipeTests
{
    static Type Builder => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("MonsterPouchAndroidBuild")).First(t => t != null);
    static Type RequestType => Builder.GetNestedType("Request", BindingFlags.Public);
    static void Set(object request, string name, object value) => RequestType.GetField(name).SetValue(request, value);
    static object Request(string channel)
    {
        var r = Activator.CreateInstance(RequestType);
        Set(r,"channel",channel); Set(r,"format",channel=="Play"?"AAB":"APK");
        Set(r,"applicationIdentifier",channel=="DevUpgrade"?"monsters_of_eronya.moe.devbuild":"monsters_of_eronya.moe");
        Set(r,"expectedApplicationIdentifier",RequestType.GetField("applicationIdentifier").GetValue(r));
        Set(r,"development",channel=="DevUpgrade"); Set(r,"unlockAllContent",channel=="DevUpgrade");
        Set(r,"versionName","0.1.3"); Set(r,"versionCode",channel=="Legacy"?0:4);
        Set(r,"lastPublishedVersionCode",channel=="Legacy"?-1:3); Set(r,"uploadKeyConfigured",channel=="Play");
        return r;
    }
    static void Validate(object request) => Builder.GetMethod("ValidateRecipe").Invoke(null,new[]{request});
    [TestCase("Legacy")]
    [TestCase("Beta")]
    [TestCase("DevUpgrade")]
    public void ApkChannelsCannotRequestAssetPacksOrAccidentallyCreateAnObb(string channel)
    {
        var r=Request(channel); Validate(r);
        Set(r,"playAssetDelivery",true);
        Assert.IsInstanceOf<ArgumentException>(Assert.Throws<TargetInvocationException>(()=>Validate(r)).InnerException);
    }
    [Test] public void PlayAssetPacksAreExplicitAndDoNotChangeReleaseIdentityOrUnlocks()
    {
        var r=Request("Play"); Assert.AreEqual(false,RequestType.GetField("playAssetDelivery").GetValue(r)); Validate(r);
        Set(r,"playAssetDelivery",true); Validate(r);
        Assert.AreEqual(false,RequestType.GetField("development").GetValue(r));
        Assert.AreEqual(false,RequestType.GetField("unlockAllContent").GetValue(r));
        Assert.AreEqual("monsters_of_eronya.moe",RequestType.GetField("applicationIdentifier").GetValue(r));
    }
    [Test] public void BuildSnapshotRestoresThePriorSplitSettingInBothDirections()
    {
        bool original=PlayerSettings.Android.splitApplicationBinary;
        try
        {
            var type=Builder.GetNestedType("SettingsSnapshot",BindingFlags.NonPublic);
            foreach(bool initial in new[]{false,true})
            {
                PlayerSettings.Android.splitApplicationBinary=initial;
                var snapshot=Activator.CreateInstance(type,true);
                PlayerSettings.Android.splitApplicationBinary=!initial;
                type.GetMethod("Restore").Invoke(snapshot,null);
                Assert.AreEqual(initial,PlayerSettings.Android.splitApplicationBinary);
            }
        }
        finally {PlayerSettings.Android.splitApplicationBinary=original;}
    }
}
