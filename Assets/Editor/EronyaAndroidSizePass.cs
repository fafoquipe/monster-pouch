using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Policy = MonsterPouchAndroidTexturePolicy;

// Manual, manifest-driven pass. Only modifies Android overrides of reviewed artwork.
public static class EronyaAndroidSizePass
{
    [Serializable] public class Plan { public Row[] jobs; }
    [Serializable] public class Row
    {
        public string path,guid,fmt,group,status;
        public int max,old,width,height,w,h,frames;
        public string format,previous;
        public bool mips;
        public string[] ids;
    }
    static string[] Frames(Row a) => AssetDatabase.LoadAllAssetsAtPath(a.path).OfType<Sprite>()
        .Select(s=>s.name).OrderBy(s=>s,StringComparer.Ordinal).ToArray();
    static Policy.EncodingPlan Encoding(Row a)
    {
        switch(a.fmt)
        {
            case "etc":return new Policy.EncodingPlan(TextureImporterFormat.ETC2_RGBA8Crunched,80,true);
            case "astc4":return new Policy.EncodingPlan(TextureImporterFormat.ASTC_4x4,50,false);
            case "best":return new Policy.EncodingPlan(TextureImporterFormat.ASTC_4x4,100,false);
            case "astc6":return new Policy.EncodingPlan(TextureImporterFormat.ASTC_6x6,50,false);
            default:throw new InvalidDataException(a.path);
        }
    }
    static void Apply(string dir)
    {
        var p=JsonUtility.FromJson<Plan>(File.ReadAllText(Path.Combine(dir,"plan.json")));
        if(p.jobs==null||p.jobs.Length==0||p.jobs.Select(x=>x.guid).Distinct().Count()!=p.jobs.Length||
            EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android||BuildPipeline.isBuildingPlayer)
            throw new InvalidDataException("Expected an explicit Android plan and idle editor");
        string output=Path.Combine(dir,"import-"+DateTime.UtcNow.ToString("yyyyMMddHHmmss")+".json");
        for(int start=0;start<p.jobs.Length;start+=10)
        {
            var batch=p.jobs.Skip(start).Take(10).ToArray();
            foreach(var a in batch)
            {
                if(!a.path.EndsWith(".png",StringComparison.OrdinalIgnoreCase)||AssetDatabase.AssetPathToGUID(a.path)!=a.guid)
                    throw new InvalidDataException("Changed path "+a.path);
                var imp=(TextureImporter)AssetImporter.GetAtPath(a.path);
                var skip=Policy.SkipReason(a.path,imp,a.group=="ground"&&Policy.IsSelectedBackground(a.path));
                if(skip!=null){a.status=skip;continue;}
                var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(a.path);
                a.width=tex.width;a.height=tex.height;a.previous=tex.format.ToString();a.mips=imp.mipmapEnabled;
                a.ids=Frames(a);a.frames=a.ids.Length;
                if(a.max!=a.old && (a.frames>1||imp.spriteImportMode==SpriteImportMode.Multiple||
                    (a.max!=512&&a.max!=1024)||a.old<a.max||a.group=="skin"))
                { a.status="Preserve original sprite geometry"; continue; }
                if(Policy.EffectiveMaximum(imp)!=a.old && Policy.EffectiveMaximum(imp)!=a.max)
                    throw new InvalidDataException("Unexpected size cap "+a.path);
                if(a.fmt=="etc"&&(a.width%4!=0||a.height%4!=0||a.mips)){a.status="Preserve non-block shape";continue;}
                a.status="queued";
            }
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach(var a in batch.Where(x=>x.status=="queued"))
                {
                    var imp=(TextureImporter)AssetImporter.GetAtPath(a.path);
                    imp.userData=Policy.EnrollUserData(imp.userData,a.max,Encoding(a));
                    Policy.Configure(imp);
                    EditorUtility.SetDirty(imp);
                    if(AssetDatabase.WriteImportSettingsIfDirty(a.path))
                        AssetDatabase.ImportAsset(a.path,ImportAssetOptions.ForceUpdate);
                }
            } finally { AssetDatabase.StopAssetEditing(); }
            foreach(var a in batch.Where(x=>x.status=="queued"))
            {
                var imp=(TextureImporter)AssetImporter.GetAtPath(a.path);
                var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(a.path);
                a.w=tex.width;a.h=tex.height;a.format=tex.format.ToString();
                bool stable=a.max==a.old?a.w==a.width&&a.h==a.height:
                    Mathf.Max(a.w,a.h)<=a.max&&Mathf.Abs(a.w-a.h*(a.width/(float)a.height))<3;
                a.status=stable&&a.mips==imp.mipmapEnabled&&!imp.isReadable&&a.guid==AssetDatabase.AssetPathToGUID(a.path)&&
                    a.ids.SequenceEqual(Frames(a))&&Policy.EffectiveMaximum(imp)==a.max&&
                    tex.format==Encoding(a).NativeFormat?"ok":"verify";
            }
            File.WriteAllText(output,JsonUtility.ToJson(p,true));
            Debug.Log("Eronya size pass "+(start+batch.Length)+"/"+p.jobs.Length);
            EditorUtility.UnloadUnusedAssetsImmediate();
        }
        if(p.jobs.Any(a=>a.status=="verify"))throw new InvalidDataException("Inspect format or sprite differences in "+output);
    }
    public static void Run()
    {
        try { Apply(Environment.GetEnvironmentVariable("ERONYA_SIZE_PLAN_DIR"));EditorApplication.Exit(0); }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
