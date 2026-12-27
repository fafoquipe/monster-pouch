#if UNITY_ANDROID
using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Android;

// The launcher is the final manifest merger. Do not modify a shared plugin or a source manifest.
// Clear our markers on normal builds in case the generated Gradle project is reused.
public sealed class EronyaBetaAndroidManifest : IPostGenerateGradleAndroidProject
{
    const string BetaIcon="@mipmap/eronya_bot_beta";
    const string Art="Assets/Editor/Branding/MoE/beta-play.png";
    const string ArtHash="c08cad6477f3190941d3d0b2ff9e1456cc23647b1a73f88d452ab52a6a160cbb";
    public int callbackOrder => 9900;
    public void OnPostGenerateGradleAndroidProject(string path)
    {
        string file=Path.GetFullPath(Path.Combine(path,"..","launcher","src","main","AndroidManifest.xml"));
        bool beta=SessionState.GetBool("Eronya.Build.BotBeta",false);
        if(!File.Exists(file))
        {
            if(beta)throw new FileNotFoundException("Missing generated launcher manifest.",file);
            return;
        }
        var document=XDocument.Load(file);
        WriteLauncherResources(Path.Combine(Path.GetDirectoryName(file),"res"),beta);
        if(Apply(document,beta))document.Save(file);
    }

    // Share the exact Play image between the flat and adaptive launcher icons.
    // The Android adaptive mask shows the central 72 dp of a 108 dp layer.
    public static void WriteLauncherResources(string res,bool beta)
    {
        string png=Path.Combine(res,"drawable-nodpi","eronya_bot_beta_art.png");
        string legacy=Path.Combine(res,"mipmap","eronya_bot_beta.xml");
        string adaptive=Path.Combine(res,"mipmap-anydpi-v26","eronya_bot_beta.xml");
        string colors=Path.Combine(res,"values","eronya_bot_beta_colors.xml");
        if(!beta)
        {
            foreach(string f in new[]{png,legacy,adaptive,colors}) if(File.Exists(f))File.Delete(f);
            return;
        }
        byte[] bytes=File.ReadAllBytes(Art);
        using(var sha=System.Security.Cryptography.SHA256.Create())
            if(!string.Equals(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-",""),ArtHash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The beta launcher must match the approved Play listing icon.");
        foreach(string f in new[]{png,legacy,adaptive,colors})Directory.CreateDirectory(Path.GetDirectoryName(f));
        File.WriteAllBytes(png,bytes);
        XNamespace a="http://schemas.android.com/apk/res/android";
        const string art="@drawable/eronya_bot_beta_art";
        new XElement("resources",new XElement("color",new XAttribute("name","eronya_bot_beta_background"),
            "#EFB34D")).Save(colors);
        new XElement("bitmap",new XAttribute(XNamespace.Xmlns+"android",a.NamespaceName),
            new XAttribute(a+"src",art),new XAttribute(a+"gravity","fill"),new XAttribute(a+"filter",true)).Save(legacy);
        new XElement("adaptive-icon",new XAttribute(XNamespace.Xmlns+"android",a.NamespaceName),
            new XElement("background",new XAttribute(a+"drawable","@color/eronya_bot_beta_background")),
            new XElement("foreground",new XElement("inset",new XAttribute(a+"drawable",art),
                new XAttribute(a+"inset","16.666667%")))).Save(adaptive);
    }

    public static bool Apply(XDocument document,bool beta)
    {
        var root=document.Root;
        var app=root?.Element("application");
        if(app==null)throw new InvalidDataException("Missing Android application element.");
        XNamespace android="http://schemas.android.com/apk/res/android";
        XNamespace tools="http://schemas.android.com/tools";
        const string stamp=" EronyaBotBeta ";
        bool changed=false;
        foreach(var marker in document.DescendantNodes().OfType<XComment>().Where(c=>c.Value==stamp).ToList())
        {
            var item=marker.NodesAfterSelf().OfType<XElement>().FirstOrDefault();
            if(item!=null && ((string)item.Attribute(tools+"node")=="remove" ||
                ((string)item.Attribute(android+"name")=="com.google.android.gms.ads.APPLICATION_ID" &&
                 (string)item.Attribute(tools+"replace")=="android:value")))item.Remove();
            marker.Remove();changed=true;
        }
        foreach(string key in new[]{"icon","roundIcon"})
        {
            var attr=app.Attribute(android+key);
            if(beta)app.SetAttributeValue(android+key,BetaIcon);
            else if(attr?.Value==BetaIcon)
            {
                attr.Value=key=="icon"?"@mipmap/app_icon":"@mipmap/app_icon_round";
                changed=true;
            }
        }
        if(!beta)return changed;
        root.SetAttributeValue(XNamespace.Xmlns+"tools",tools.NamespaceName);
        void Remove(XElement parent,string type,string name)
        {
            parent.Add(new XComment(stamp),new XElement(type,new XAttribute(android+"name",name),new XAttribute(tools+"node","remove")));
        }
        app.Add(new XComment(stamp),new XElement("meta-data",
            new XAttribute(android+"name","com.google.android.gms.ads.APPLICATION_ID"),
            new XAttribute(android+"value","ca-app-pub-8103843685739730~7513423158"),
            new XAttribute(tools+"replace","android:value")));
        Remove(root,"uses-permission","com.android.vending.BILLING");
        Remove(app,"provider","com.google.android.gms.games.provider.PlayGamesInitProvider");
        Remove(app,"meta-data","com.google.android.gms.games.APP_ID");
        Remove(app,"meta-data","com.google.android.gms.games.unityVersion");
        return true;
    }
}
#endif
