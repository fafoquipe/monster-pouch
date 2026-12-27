using System;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using NUnit.Framework;
public class BetaBuildRecipeTests
{
    static Type Find(string name)=>AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType(name)).First(t=>t!=null);
    [TestCase("Beta","monsters_of_eronya.moe.botbeta",false,true)]
    [TestCase("Play","monsters_of_eronya.moe",true,false)]
    [TestCase("Play","monsters_of_eronya.moe",false,false)]
    [TestCase("Beta","monsters_of_eronya.moe",false,false)]
    [TestCase("DevUpgrade","monsters_of_eronya.moe.devbuild",false,false)]
    [TestCase("Play","monsters_of_eronya.moe.botbeta",true,true)]
    [TestCase("Play","monsters_of_eronya.moe.botbeta",false,false)]
    public void PackageIsolation(string channel,string id,bool delivery,bool allowed)
    {
        var builder=Find("MonsterPouchAndroidBuild");
        var type=builder.GetNestedType("Request");
        var request=Activator.CreateInstance(type);
        void Set(string field,object value)=>type.GetField(field).SetValue(request,value);
        Set("channel",channel); Set("applicationIdentifier",id);Set("expectedApplicationIdentifier",id);
        Set("versionCode",5);Set("lastPublishedVersionCode",3);Set("versionName","0.1.4-beta.1");
        Set("format",channel=="Play"?"AAB":"APK"); Set("development",channel=="DevUpgrade");
        Set("unlockAllContent",channel=="DevUpgrade"); Set("uploadKeyConfigured",channel=="Play");
        Set("useStoredUploadKey",channel=="Play");Set("playAssetDelivery",delivery);Set("botBeta",true);
        void Validate()=>builder.GetMethod("ValidateRecipe").Invoke(null,new[]{request});
        if(allowed)Validate();
        else Assert.IsInstanceOf<ArgumentException>(Assert.Throws<TargetInvocationException>(Validate).InnerException);
    }
#if UNITY_ANDROID
    [Test] public void BetaLauncherUsesOneStoreImageAndDoesNotLeakToNormalBuilds()
    {
        const string title="Monsters of Eronya Beta";
        Assert.AreEqual(title,Find("MonsterPouchAndroidBuild").GetField("BotBetaTitle").GetRawConstantValue());
        var method=Find("EronyaBetaAndroidManifest").GetMethod("WriteLauncherResources");
        string dir=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"eronya-icons-"+Guid.NewGuid().ToString("N"));
        void Generate(bool beta)=>method.Invoke(null,new object[]{dir,beta});
        try
        {
            Generate(true); Generate(true);
            XNamespace a="http://schemas.android.com/apk/res/android";
            var legacy=XElement.Load(System.IO.Path.Combine(dir,"mipmap","eronya_bot_beta.xml"));
            var adaptive=XElement.Load(System.IO.Path.Combine(dir,"mipmap-anydpi-v26","eronya_bot_beta.xml"));
            var inset=adaptive.Element("foreground").Element("inset");
            var color=XElement.Load(System.IO.Path.Combine(dir,"values","eronya_bot_beta_colors.xml")).Element("color");
            Assert.AreEqual("#EFB34D",color.Value);
            Assert.AreEqual("@color/"+(string)color.Attribute("name"),(string)adaptive.Element("background").Attribute(a+"drawable"));
            Assert.AreEqual("@drawable/eronya_bot_beta_art",(string)legacy.Attribute(a+"src"));
            Assert.AreEqual((string)legacy.Attribute(a+"src"),(string)inset.Attribute(a+"drawable"));
            Assert.AreEqual("16.666667%",(string)inset.Attribute(a+"inset"));
            var image=System.IO.File.ReadAllBytes(System.IO.Path.Combine(dir,"drawable-nodpi","eronya_bot_beta_art.png"));
            CollectionAssert.AreEqual(System.IO.File.ReadAllBytes("Assets/Editor/Branding/MoE/beta-play.png"),image);
            Generate(false);
            Assert.IsEmpty(System.IO.Directory.GetFiles(dir,"*",System.IO.SearchOption.AllDirectories));
        }
        finally { if(System.IO.Directory.Exists(dir))System.IO.Directory.Delete(dir,true); }
    }

    [Test] public void ReusedLauncherNeverInheritsTemporaryMergeRules()
    {
        var apply=Find("EronyaBetaAndroidManifest").GetMethod("Apply");
        var xml=XDocument.Parse("<manifest xmlns:android='http://schemas.android.com/apk/res/android'><application/><uses-permission android:name='android.permission.INTERNET'/></manifest>");
        void Change(bool beta)=>apply.Invoke(null,new object[]{xml,beta});
        Change(true);Change(true);
        XNamespace a="http://schemas.android.com/apk/res/android";
        var app=xml.Root.Element("application");
        Assert.AreEqual("@mipmap/eronya_bot_beta",(string)app.Attribute(a+"icon"));
        Assert.AreEqual("@mipmap/eronya_bot_beta",(string)app.Attribute(a+"roundIcon"));
        var result=xml.ToString();
        StringAssert.Contains("com.android.vending.BILLING",result);
        StringAssert.Contains("PlayGamesInitProvider",result);
        Assert.AreEqual(4,xml.Descendants().Count(e=>e.Attributes().Any(a=>a.Value=="remove")));
        Assert.AreEqual(1,xml.Descendants().Count(e=>e.Attributes().Any(a=>a.Value=="ca-app-pub-8103843685739730~7513423158")));
        Change(false);
        Assert.AreEqual("@mipmap/app_icon",(string)app.Attribute(a+"icon"));
        Assert.AreEqual("@mipmap/app_icon_round",(string)app.Attribute(a+"roundIcon"));
        StringAssert.DoesNotContain("ca-app-pub-",xml.ToString());
        StringAssert.DoesNotContain("BILLING",xml.ToString());
        StringAssert.DoesNotContain("PlayGamesInitProvider",xml.ToString());
        StringAssert.Contains("android.permission.INTERNET",xml.ToString());
    }
#endif
}
