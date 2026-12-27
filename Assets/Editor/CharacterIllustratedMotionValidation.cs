using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

public static class CharacterIllustratedMotionValidation
{
    [Serializable]public sealed class CharacterReport
    {
        public string id,name,mode,strip;
        public string[] sourcePaths,sourceHashes;
        public int drawings,renderedPoses,clipDirections,directionChecks,idleReturnChecks;
    }
    [Serializable]public sealed class Report
    {public int characters,drawings,renderedPoses;public string[] failures;public CharacterReport[] entries;public string contactSheet;}
    [MenuItem("Monster Pouch/Validation/Render 44 illustrated character motions")]
    public static void Run()
    {
        string output=Environment.GetEnvironmentVariable("MONSTER_POUCH_MOTION_QA_OUTPUT");
        if(string.IsNullOrWhiteSpace(output))output=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs/local-validation/illustrated-character-motion");
        var report=ValidateAll44(output);Debug.Log(JsonUtility.ToJson(report,true));
        if(report.failures.Length>0)throw new InvalidOperationException(string.Join(" | ",report.failures));
    }
    public static Report ValidateAll44(string output)
    {
        output=Path.GetFullPath(output);Directory.CreateDirectory(output);CharacterMotionCatalog.Clear();
        var characters=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters").OrderBy(c=>c.Id,StringComparer.Ordinal).ToArray();
        var failures=new List<string>();var entries=new List<CharacterReport>();var idles=new List<Texture2D>();
        var owners=new Dictionary<string,string>();var fileHashes=new Dictionary<string,string>(StringComparer.Ordinal);
        var report=new Report{characters=characters.Length};if(characters.Length!=44)failures.Add("Expected 44 actual character assets");
        try
        {
            // One bounded check per actor. The separate 352-view audit is never called here.
            foreach(var c in characters)
            {
                var entry=ValidateCharacter(c,output,failures,owners,fileHashes,out var idle);entries.Add(entry);
                report.drawings+=entry.drawings;report.renderedPoses+=entry.renderedPoses;
                if(idle!=null)idles.Add(idle);
            }
            if(idles.Count>0)
            {
                int w=idles[0].width,h=idles[0].height,rows=Mathf.CeilToInt(idles.Count/8f);
                var sheet=new Texture2D(w*8,h*rows,TextureFormat.RGBA32,false);
                try
                {
                    for(int i=0;i<idles.Count;i++)sheet.SetPixels(i%8*w,(rows-1-i/8)*h,w,h,idles[i].GetPixels());
                    sheet.Apply();report.contactSheet="all-44-illustrated-idles.png";File.WriteAllBytes(Path.Combine(output,report.contactSheet),sheet.EncodeToPNG());
                }
                finally{Object.DestroyImmediate(sheet);}
            }
        }
        finally{foreach(var idle in idles)Object.DestroyImmediate(idle);}
        report.entries=entries.ToArray();report.failures=failures.ToArray();
        File.WriteAllText(Path.Combine(output,"illustrated-motion-validation.json"),JsonUtility.ToJson(report,true));return report;
    }
    // Single-character entry point for focused native tests; it does not reload or render the full roster.
    public static CharacterReport ValidateCharacter(CharacterDefinition character,string output,List<string> failures)
    {
        Directory.CreateDirectory(output);
        var result=ValidateCharacter(character,output,failures,new Dictionary<string,string>(),new Dictionary<string,string>(),out var idle);
        if(idle!=null)Object.DestroyImmediate(idle);return result;
    }
    static CharacterReport ValidateCharacter(CharacterDefinition c,string output,List<string> failures,
        Dictionary<string,string> owners,Dictionary<string,string> fileHashes,out Texture2D idleImage)
    {
        idleImage=null;
        var entry=new CharacterReport{id=c?.Id,name=c?.General.DisplayName,mode=c?.Visuals?.PreferDirectionalClips==true?"directional":"legacy"};
        var paths=new List<string>();var hashes=new List<string>();var samples=new List<Texture2D>();
        var sprites=new HashSet<Sprite>();var sourcePaths=new HashSet<string>(StringComparer.Ordinal);
        try
        {
            if(c?.Visuals==null){failures.Add((c?.Id??"null")+": missing character visuals");return entry;}
            bool directional=c.Visuals.PreferDirectionalClips;
            CharacterMotionSet motion=null;
            if(directional)ValidateDirectionalSources();
            else
            {
                motion=CharacterMotionCatalog.Load(c.Id);
                if(motion==null){failures.Add(c.Id+": missing legacy illustrated motion");return entry;}
                foreach(string pose in CharacterMotionCatalog.PoseNames)
                {
                    var sprite=motion.Sprite(pose,UnitFacing.SouthEast);
                    if(sprite==null){failures.Add(c.Id+" / "+pose+": missing legacy drawing");continue;}
                    Register(sprite,true,pose);
                }
            }
            using(var preview=new CharacterMotionPreview())
            {
                foreach(string pose in CharacterMotionCatalog.PoseNames)
                {
                    string kind=pose=="idle"||pose=="breath"?CharacterMotionPreview.Idle:pose.StartsWith("basic")?CharacterMotionPreview.Basic:
                        pose.StartsWith("main")?"visual-passive":pose=="hop"?CharacterMotionPreview.Move:CharacterMotionPreview.Defeat;
                    float progress=pose=="idle"?0:pose=="breath"?.7f:pose.EndsWith("windup")?.2f:pose.EndsWith("hit")?.5f:.4f;
                    var profile=directional?(pose.StartsWith("basic")?c.Animations?.Basic:c.Animations?.Main):new CharacterActionAnimation{VisualDuration=1};
                    if(pose=="breath")
                    {
                        preview.Render(c,UnitFacing.SouthEast,kind,profile,0,true);var cadence=preview.Presentation.IdlePose;
                        progress=(cadence.Pause+cadence.Duration*.5f)/preview.Duration;
                    }
                    var image=directional&&pose=="basic-hit"?preview.RenderContact(c,UnitFacing.SouthEast,kind,profile):
                        preview.RenderSample(c,UnitFacing.SouthEast,kind,profile,progress);
                    var body=preview.Presentation;
                    if(directional)
                    {
                        if(body.UsesIllustratedMotion)failures.Add(c.Id+" / "+pose+": legacy overlay replaced directional art");
                    }
                    else
                    {
                        // Aniku deliberately retains his authored two-leg hop in legacy mode as well.
                        bool authoredHop=pose=="hop"&&c.Id=="anuik"&&c.Visuals.TravelMotion==UnitTravelMotion.WholeBodyHop&&
                            c.Visuals.WholeBodyHopUsesPoses&&c.Visuals.Animation(UnitFacing.SouthEast)?.HopLeft?.Length>=3;
                        if(authoredHop)
                        {
                            if(body.UsesIllustratedMotion||!c.Visuals.Animation(UnitFacing.SouthEast).HopLeft.Contains(body.Renderer.sprite))
                                failures.Add(c.Id+" / hop: authored two-leg hop was replaced");
                        }
                        else if(!body.UsesIllustratedMotion||body.IllustratedMotionPose!=pose||body.Renderer.sprite!=motion.Sprite(pose,UnitFacing.SouthEast))
                            failures.Add(c.Id+" / "+pose+": native UnitPresentation consumed "+body.IllustratedMotionPose);
                    }
                    samples.Add(Readback(image));entry.renderedPoses++;
                }
                if(directional)
                {
                    Probe(UnitFacing.SouthEast,null);
                    Probe(UnitFacing.SouthWest,UnitFacing.SouthEast);
                    Probe(UnitFacing.North,UnitFacing.South);
                }
                else
                {
                    LegacyProbe(UnitFacing.North,.2f,c.Animations?.Basic);
                    LegacyProbe(UnitFacing.SouthWest,.5f,new CharacterActionAnimation{VisualDuration=1});
                }
                void Probe(UnitFacing facing,UnitFacing? otherView)
                {
                    var profile=c.Animations?.Basic;preview.RenderContact(c,facing,CharacterMotionPreview.Basic,profile);
                    var view=preview.Presentation;var clip=c.Visuals.Animation(facing);var expected=BasicFrames(c,facing);
                    entry.directionChecks++;
                    if(view.Facing!=facing||view.UsesIllustratedMotion||!expected.Contains(view.Renderer.sprite))
                        failures.Add(c.Id+" / "+facing+": basic did not consume this direction's frames");
                    if(view.Renderer.flipX!=(clip?.FlipX??false))failures.Add(c.Id+" / "+facing+": unexpected runtime mirror");
                    if(otherView.HasValue&&BasicFrames(c,otherView.Value).Contains(view.Renderer.sprite))
                        failures.Add(c.Id+" / "+facing+": shared opposite-view sprite; expected an authentic direction");
                    // The actor quantizes inherited windup to a combat tick; the preview's fallback duration can be raw.
                    // Advance the actual view, avoiding the panel's automatic action-repeat timer during this check.
                    float remaining=preview.Duration*(1-preview.Progress)+CombatSimulation.TickDuration+.01f;
                    while(remaining>.000001f){float dt=Mathf.Min(.1f,remaining);view.AdvancePreview(dt);remaining-=dt;}
                    if(view.IsPreviewingAction||view.IsAttacking||view.IsUsingAbility)
                        failures.Add(c.Id+" / "+facing+": basic did not finish without forcing an idle action");
                    // Reset only the idle phase, not the action/state, to check its neutral drawing deterministically.
                    view.RestartIdleCadence();view.AdvancePreview(0);entry.idleReturnChecks++;
                    if(view.Renderer.sprite!=c.Visuals.Idle(facing)||view.UsesIllustratedMotion||view.Renderer.flipX!=(clip?.FlipX??false))
                        failures.Add(c.Id+" / "+facing+": basic did not return to directional idle");
                }
                void LegacyProbe(UnitFacing facing,float progress,CharacterActionAnimation profile)
                {
                    preview.RenderSample(c,facing,CharacterMotionPreview.Basic,profile,progress);entry.directionChecks++;
                    bool available=motion.Sample(facing,CharacterMotionAction.Basic,progress,0,profile,out var expected,out bool mirror,out _);
                    var view=preview.Presentation;
                    if(available)
                    {
                        if(!view.UsesIllustratedMotion||view.Renderer.sprite!=expected||view.Renderer.flipX!=mirror)
                            failures.Add(c.Id+" / "+facing+": legacy source/mirror differs from the catalog");
                    }
                    else if(view.UsesIllustratedMotion)failures.Add(c.Id+" / "+facing+": unsupported view was replaced by legacy frontal art");
                }
            }
            if(samples.Count>0)
            {
                int w=samples[0].width,h=samples[0].height;var strip=new Texture2D(w*samples.Count,h,TextureFormat.RGBA32,false);
                try
                {
                    for(int i=0;i<samples.Count;i++)strip.SetPixels(i*w,0,w,h,samples[i].GetPixels());strip.Apply();
                    entry.strip=c.Id+"-8-poses.png";File.WriteAllBytes(Path.Combine(output,entry.strip),strip.EncodeToPNG());
                }
                finally{Object.DestroyImmediate(strip);}
                idleImage=Object.Instantiate(samples[0]);
            }
        }
        catch(Exception error){failures.Add((c?.Id??"null")+": native render "+error.Message);}
        finally
        {
            entry.sourcePaths=paths.ToArray();entry.sourceHashes=hashes.ToArray();entry.drawings=sprites.Count;
            foreach(var sample in samples)Object.DestroyImmediate(sample);
        }
        return entry;

        void Register(Sprite sprite,bool legacy,string label)
        {
            if(sprite==null){failures.Add(c.Id+" / "+label+": null sprite");return;}
            if(!sprites.Add(sprite)){if(legacy)failures.Add(c.Id+" / "+label+": reused legacy sprite");return;}
            string path=AssetDatabase.GetAssetPath(sprite);var importer=AssetImporter.GetAtPath(path) as TextureImporter;
            if(string.IsNullOrEmpty(path)||!File.Exists(path)){failures.Add(c.Id+" / "+label+": missing imported sprite source");return;}
            if(importer==null||importer.textureType!=TextureImporterType.Sprite||importer.mipmapEnabled||
                (legacy?importer.spriteImportMode!=SpriteImportMode.Single:
                    importer.spriteImportMode!=SpriteImportMode.Single&&importer.spriteImportMode!=SpriteImportMode.Multiple))
                failures.Add(c.Id+" / "+label+": invalid "+(legacy?"legacy single-sprite":"directional sprite/atlas")+" importer");
            if(legacy&&(!path.Replace('\\','/').StartsWith("Assets/resources/MonsterPouch/CharacterMotion/"+c.Id+"/",StringComparison.OrdinalIgnoreCase)||Path.GetFileNameWithoutExtension(path)!=label))
                failures.Add(c.Id+" / "+label+": wrong legacy character/pose source "+path);
            if(!fileHashes.TryGetValue(path,out var hash))fileHashes[path]=hash=Hash(File.ReadAllBytes(path));
            if(sourcePaths.Add(path)){paths.Add(path);hashes.Add(hash);}
            // Reusing an atlas for many sub-sprites is expected. Keep the old per-drawing hash check only for legacy PNGs.
            if(legacy)
            {
                if(owners.TryGetValue(hash,out var duplicate))failures.Add(c.Id+" / "+label+": identical source image to "+duplicate);
                else owners[hash]=c.Id+" / "+label;
            }
        }
        void ValidateDirectionalSources()
        {
            for(int d=0;d<8;d++)
            {
                var facing=(UnitFacing)d;var clip=c.Visuals.Animation(facing);entry.clipDirections++;
                if(clip==null){failures.Add(c.Id+" / "+facing+": missing directional clip");continue;}
                Frames(clip.Idle,"Idle",true);Frames(BasicFrames(c,facing),"Basic",true);Frames(clip.Death,"Death",true);
                Frames(clip.Special,"Main",false);Frames(clip.HopLeft,"HopLeft",false);Frames(clip.HopRight,"HopRight",false);
                void Frames(Sprite[] frames,string action,bool required)
                {
                    if(frames==null||frames.Length==0){if(required)failures.Add(c.Id+" / "+facing+" / "+action+": empty frames");return;}
                    foreach(var sprite in frames)Register(sprite,false,facing+" / "+action);
                }
            }
        }
    }
    static Sprite[] BasicFrames(CharacterDefinition c,UnitFacing facing)
    {
        var frames=c.Animations?.Basic?.Frames(facing);
        return frames?.Length>0?frames:c.Visuals.Animation(facing)?.Attack??Array.Empty<Sprite>();
    }
    static Texture2D Readback(Texture image)
    {
        var target=(RenderTexture)image;var old=RenderTexture.active;var copy=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
        try{RenderTexture.active=target;copy.ReadPixels(new Rect(0,0,target.width,target.height),0,0);copy.Apply();return copy;}finally{RenderTexture.active=old;}
    }
    static string Hash(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
}
