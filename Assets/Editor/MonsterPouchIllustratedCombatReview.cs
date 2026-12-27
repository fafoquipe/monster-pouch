using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Presentation;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using Object = UnityEngine.Object;

// Offline review only. No character assets, import settings or opened match are changed.
// Capture(output) reviews all characters, all facings and available actions.
// CaptureRepresentative(output) reviews all 44 in SE with eight phases per action.
// CaptureSelection(output,"dagata,drayven",CaptureMode.BoardSheets,new[]{UnitFacing.SouthEast})
// CaptureSelection(output,"korran",CaptureMode.BoardFrames,null,new[]{"basic","super"})
// BoardFrames writes numbered PNGs at 30 fps, suitable for an external movie encoder.
public static class MonsterPouchIllustratedCombatReview
{
    public enum CaptureMode { BoardSheets, BoardFrames, DetailSheets }
    const int Width=256, Height=256, Fps=30, Columns=8, PageFrames=32;
    [Serializable] class Take
    {
        public string action, effect, direction, scope="body-and-preview-vfx; no projectile-flight";
        public int count, blendedFrames, clippedBodyFrames, pages;
        public float duration, contactProgress;
        public List<string> files=new List<string>();
        public List<string> bodySprites;
    }
    [Serializable] class Entry
    {
        public string id, name;
        public bool hasOwnSuper;
        public List<Take> takes=new List<Take>();
    }
    [Serializable] class Review
    {
        public int cellWidth=Width,cellHeight=Height,fps=Fps,columns=Columns,pageFrames=PageFrames;
        public string mode, note="Sheets: eight evenly timed phases per complete action, not a 30 fps movie. Frames: 30 fps. Each take is isolated. Conditional profiles are manual previews, not simulated triggers. Stacks are not super actions. No projectile emission/arrival validation.";
        public float orthographicSize, worldTileWidth=UnitPresentation.ReferenceTileWidth;
        public List<Entry> characters=new List<Entry>();
    }
    sealed class ActionSpec
    {
        public string label,effect;public CharacterActionAnimation profile;
        public ActionSpec(string label,string effect,CharacterActionAnimation profile=null)
        {this.label=label;this.effect=effect;this.profile=profile;}
    }

    // Called on the editor thread. A saved XML can precede the test runner's scene restoration.
    static bool EditorOccupied()
    {
        var active=typeof(TestRunnerApi).GetMethod("IsRunActive",BindingFlags.Static|BindingFlags.NonPublic);
        if(active==null)throw new MissingMethodException(nameof(TestRunnerApi),"IsRunActive");
        return EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||
            EditorApplication.isUpdating||(bool)active.Invoke(null,null);
    }
    public static string TryEditTests(string names)
    {
        if(EditorOccupied())return "busy";
        MonsterPouchValidation.FocusedTests(names);
        return "started";
    }
    public static string TryPlayTests(string names)
    {
        if(EditorOccupied())return "busy";
        MonsterPouchLayoutPreview.FocusedTests(names);
        return "started";
    }
    public static string Capture(string output)=>EditorOccupied()?"busy":CaptureSelection(output,null,CaptureMode.BoardSheets);
    public static string InspectCharacter(string request)
    {
        if(EditorOccupied())return "busy";
        var args=request.Split('|');
        if(args.Length!=2||string.IsNullOrWhiteSpace(args[0])||args[0].Any(c=>!char.IsLetterOrDigit(c)&&c!='-'))
            throw new ArgumentException("A character ID and output folder are required.");
        var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+args[0]+"/Character");
        if(character==null||character.Id!=args[0])throw new ArgumentException("Unknown character.");
        string output=Path.GetFullPath(args[1]);
        if((output+Path.DirectorySeparatorChar).StartsWith(Path.GetFullPath(Application.dataPath)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a review folder outside Assets.");
        Directory.CreateDirectory(output);
        var report=new Review{mode="RuntimePoseSamples",note="Eight timed samples of the live presentation per action and direction. No camera rendering or image readback."};
        var entry=new Entry{id=character.Id,name=character.General.DisplayName,hasOwnSuper=NativeEightFrameAnimation.HasSuper(character.Id)};
        report.characters.Add(entry);
        using(var preview=new CharacterMotionPreview())
        foreach(UnitFacing direction in Enum.GetValues(typeof(UnitFacing)))
        foreach(var spec in Actions(character,direction))
        {
            preview.Advance(character,direction,spec.effect,spec.profile,0,true);
            var take=new Take{action=spec.label,effect=spec.effect,direction=direction.ToString(),count=8,
                duration=preview.Duration,contactProgress=preview.ContactProgress,bodySprites=new List<string>()};
            float elapsed=0;
            for(int i=0;i<take.count;i++)
            {
                float time=take.duration*i/(take.count-1);
                while(time-elapsed>.00001f)
                {
                    float delta=Mathf.Min(.1f,time-elapsed);
                    preview.Advance(character,direction,spec.effect,spec.profile,delta,false);
                    elapsed+=delta;
                }
                var sprite=preview.Presentation.Renderer.sprite;
                take.bodySprites.Add(sprite!=null?sprite.name:"");
                if(preview.Presentation.IsInterpolatingPose)take.blendedFrames++;
            }
            entry.takes.Add(take);
        }
        File.WriteAllText(Path.Combine(output,"captura.json"),JsonUtility.ToJson(report,true));
        return "Revisado "+character.Id;
    }
    public static string CaptureRepresentative(string output)=>CaptureSelection(output,null,CaptureMode.BoardSheets,new[]{UnitFacing.SouthEast});

    public static string CaptureSelection(string output,string ids,CaptureMode mode,UnitFacing[] directions=null,string[] actions=null)
    {
        output=Path.GetFullPath(output);
        // Require a dedicated export directory outside Assets; never write into Resources/art.
        string assets=Path.GetFullPath(Application.dataPath).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if((output+Path.DirectorySeparatorChar).StartsWith(assets,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Use a review output directory outside Assets.",nameof(output));
        Directory.CreateDirectory(output);
        if(Directory.EnumerateFileSystemEntries(output).Any())
            throw new ArgumentException("Use an empty output directory to keep review runs separate.",nameof(output));
        var selected=string.IsNullOrWhiteSpace(ids)?null:new HashSet<string>(ids.Split(',').Select(id=>id.Trim()),StringComparer.Ordinal);
        var roster=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters")
            .Where(c=>c!=null&&(selected==null||selected.Contains(c.Id))).OrderBy(c=>c.Id).ToArray();
        if(roster.Length==0)throw new ArgumentException("No matching characters.",nameof(ids));
        if(selected!=null&&selected.Except(roster.Select(c=>c.Id)).Any())throw new ArgumentException("Unknown character id.",nameof(ids));
        var facings=directions??(UnitFacing[])Enum.GetValues(typeof(UnitFacing));
        if(facings.Length==0||facings.Any(dir=>(int)dir<0||(int)dir>7))throw new ArgumentException("Select facings 0 through 7.",nameof(directions));
        // Same camera and world units for every character; Detail is a second fixed preset.
        var review=new Review{mode=mode.ToString(),orthographicSize=mode==CaptureMode.DetailSheets?1.9f:3.4f};
        try
        {
            foreach(var character in roster)
            {
                var entry=new Entry{id=character.Id,name=character.General.DisplayName,hasOwnSuper=NativeEightFrameAnimation.HasSuper(character.Id)};
                review.characters.Add(entry);
                foreach(var direction in facings.Distinct())
                foreach(var action in Actions(character,direction))
                {
                    if(actions!=null&&!actions.Contains(action.label))continue;
                    // A fresh private preview per take prevents emission/VFX/death state leaking.
                    var take=CaptureTake(output,character,direction,action,mode,review.orthographicSize);
                    entry.takes.Add(take);
                    File.WriteAllText(Path.Combine(output,"captura.json"),JsonUtility.ToJson(review,true));
                }
            }
        }
        finally{File.WriteAllText(Path.Combine(output,"captura.json"),JsonUtility.ToJson(review,true));}
        return "Renderizados "+review.characters.Count+" personajes a "+Fps+" muestras por segundo: "+output;
    }
    static IEnumerable<ActionSpec> Actions(CharacterDefinition character,UnitFacing direction)
    {
        yield return new ActionSpec("idle",CharacterMotionPreview.Idle);
        yield return new ActionSpec("move",CharacterMotionPreview.Move);
        yield return new ActionSpec("basic",CharacterMotionPreview.Basic,character.Animations?.Basic);
        string effect=character.CreateRuntimeDefinition().BaseAbility?.EffectId;
        if(NativeEightFrameAnimation.HasSuper(character.Id)&&!string.IsNullOrEmpty(effect)&&character.Visuals.Animation(direction)?.Special?.Length>0)
        {
            var main=character.Animations?.Main;
            yield return new ActionSpec("super",effect,main?.HasBodyEdits(direction)==true?main:null);
        }
        var passive=character.Animations?.Passive;
        if(passive?.Frames(direction)?.Length>0)
            yield return new ActionSpec("conditional-passive","visual-passive",passive);
        for(int index=0;index<3;index++)
        {
            var trick=character.Animations?.Trick(index);
            if(trick?.Frames(direction)?.Length>0)
                yield return new ActionSpec("conditional-trick-"+index,"visual-trick-"+index,trick);
        }
        yield return new ActionSpec("defeat",CharacterMotionPreview.Defeat);
    }
    static Take CaptureTake(string output,CharacterDefinition character,UnitFacing direction,ActionSpec action,CaptureMode mode,float size)
    {
        string prefix=character.Id+"/"+direction+"/"+action.label;
        Directory.CreateDirectory(Path.Combine(output,prefix));
        var take=new Take{action=action.label,effect=action.effect,direction=direction.ToString()};
        using(var preview=new CharacterMotionPreview())
        {
            preview.Advance(character,direction,action.effect,action.profile,0,true);
            var camera=preview.Presentation.transform.root.GetComponentInChildren<Camera>();
            var old=camera.targetTexture;
            var target=RenderTexture.GetTemporary(Width,Height,24,RenderTextureFormat.ARGB32);
            var read=new Texture2D(Width,Height,TextureFormat.RGB24,false);
            Texture2D sheet=null;
            var previous=RenderTexture.active;
            try
            {
                take.duration=preview.Duration;take.contactProgress=preview.ContactProgress;
                take.count=mode==CaptureMode.BoardFrames?Math.Max(2,Mathf.CeilToInt(take.duration*Fps)+1):8;
                camera.targetTexture=target;
                float elapsed=0;int pageRows=0;
                for(int i=0;i<take.count;i++)
                {
                    float timestamp=mode==CaptureMode.BoardFrames?Mathf.Min(take.duration,i/(float)Fps):take.duration*i/(take.count-1);
                    while(timestamp-elapsed>.00001f)
                    {
                        float delta=Mathf.Min(.1f,timestamp-elapsed);
                        preview.Advance(character,direction,action.effect,action.profile,delta,false);elapsed+=delta;
                    }
                    // Override preview auto-framing after every Advance, retaining native body scale.
                    camera.orthographic=true;camera.orthographicSize=size;camera.aspect=1;
                    camera.transform.position=new Vector3(0,.45f,-10);
                    foreach(var renderer in preview.Presentation.GetComponentsInChildren<Renderer>())
                    {
                        if(!renderer.enabled||renderer.forceRenderingOff)continue;
                        var min=camera.WorldToViewportPoint(renderer.bounds.min);
                        var max=camera.WorldToViewportPoint(renderer.bounds.max);
                        if(min.x<0||min.y<0||max.x>1||max.y>1){take.clippedBodyFrames++;break;}
                    }
                    camera.Render();RenderTexture.active=target;
                    read.ReadPixels(new Rect(0,0,Width,Height),0,0,false);read.Apply(false,false);
                    if(preview.Presentation.IsInterpolatingPose)take.blendedFrames++;
                    if(mode==CaptureMode.BoardFrames)
                    {
                        string file=prefix+"/frame-"+i.ToString("D5")+".png";
                        File.WriteAllBytes(Path.Combine(output,file),read.EncodeToPNG());take.files.Add(file);
                    }
                    else
                    {
                        int cell=i%PageFrames;
                        if(cell==0)
                        {
                            pageRows=Mathf.CeilToInt(Mathf.Min(PageFrames,take.count-i)/(float)Columns);
                            sheet=new Texture2D(Columns*Width,pageRows*Height,TextureFormat.RGB24,false);
                        }
                        sheet.SetPixels32(cell%Columns*Width,(pageRows-1-cell/Columns)*Height,Width,Height,read.GetPixels32());
                        if(cell==PageFrames-1||i==take.count-1)
                        {
                            sheet.Apply(false,false);
                            string file=prefix+"/page-"+(i/PageFrames).ToString("D3")+".png";
                            File.WriteAllBytes(Path.Combine(output,file),sheet.EncodeToPNG());take.files.Add(file);take.pages++;
                            Object.DestroyImmediate(sheet);sheet=null;
                        }
                    }
                }
            }
            finally
            {
                camera.targetTexture=old;RenderTexture.active=previous;
                if(sheet!=null)Object.DestroyImmediate(sheet);
                Object.DestroyImmediate(read);RenderTexture.ReleaseTemporary(target);
            }
        }
        return take;
    }
}
