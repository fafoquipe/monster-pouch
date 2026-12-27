using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Native screenshots of an isolated preview account, plus screen-space geometry.
public static class MobileSceneZoomReview
{
    const BindingFlags Hidden=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    static LocalGameUI UI => Object.FindFirstObjectByType<LocalGameUI>();
    static readonly string[] Maps={"classic","royal","naturalis","aquarion","geothar","volkanar","aireola","lounge","casino-night"};
    static string state="Idle";
    public static string Status()=>state;
    public static string Capture(string folder)
    {
        if(state.StartsWith("Running")) throw new InvalidOperationException("Review already running.");
        if(!MonsterPouchNationNativePreview.Status().StartsWith("Ready;")) throw new InvalidOperationException("Begin isolated preview first.");
        typeof(ToyEnvironmentReview).GetMethod("SeedPreviewAccess",Hidden).Invoke(null,null);
        folder=Path.GetFullPath(folder);
        if(Directory.Exists(folder)) throw new InvalidOperationException("Capture folder exists.");
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(Path.Combine(folder,"antes"));
        Directory.CreateDirectory(Path.Combine(folder,"despues"));
        state="Running "+folder;
        UI.StartCoroutine(Guard(Run(folder),folder));
        return state;
    }
    static IEnumerator Guard(IEnumerator routine,string folder)
    {
        var stack=new Stack<IEnumerator>(); stack.Push(routine);
        EditorApplication.LockReloadAssemblies();
        try
        {
            while(stack.Count>0)
            {
                bool more;object next=null;
                try {more=stack.Peek().MoveNext();if(more)next=stack.Peek().Current;}
                catch(Exception error){state="Failed "+error;File.WriteAllText(Path.Combine(folder,"ERROR.txt"),state);yield break;}
                if(!more)stack.Pop();else if(next is IEnumerator nested)stack.Push(nested);else yield return next;
            }
            state="Complete "+folder;File.WriteAllText(Path.Combine(folder,"COMPLETE.txt"),state);
        }
        finally {EditorApplication.UnlockReloadAssemblies();}
    }
    static IEnumerator Settle()
    {
        yield return null;yield return null;
        float deadline=Time.realtimeSinceStartup+45;
        while((LoadingArtworkScreen.IsBlocking||UI.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        if(LoadingArtworkScreen.IsBlocking||UI.MapTransitionActive)throw new InvalidOperationException("Transition pending.");
        yield return new WaitForSecondsRealtime(2f);Canvas.ForceUpdateCanvases();
    }
    [Serializable] sealed class Points {public string name;public Vector2[] pixels;}
    [Serializable] sealed class Evidence {public int width,height;public string map,phase,session;public Vector4 paintingCoverage;public Points[] geometry;}
    static Vector2 Pixel(Vector3 world)
    {
        var p=UI.GameCamera.WorldToScreenPoint(world);return new Vector2(p.x,Screen.height-p.y);
    }
    static Vector2[] Quad(Vector3 min,Vector3 max,Transform owner=null)
    {
        return new[]{new Vector3(min.x,max.y,0),new Vector3(max.x,max.y,0),new Vector3(max.x,min.y,0),new Vector3(min.x,min.y,0)}
            .Select(p=>Pixel(owner==null?p:owner.TransformPoint(p))).ToArray();
    }
    static IEnumerator Shot(string folder,string map,string phase)
    {
        yield return new WaitForEndOfFrame();
        if(Screen.width!=812||Screen.height!=1760)throw new InvalidOperationException("Wrong phone framebuffer.");
        var arena=UI.Match.Mapper.GetComponent<CardTableArena>();
        var scenery=UI.Match.Mapper.GetComponent<NationArenaScenery>();
        var points=new List<Points>{new Points{name="board",pixels=Quad(arena.BoardWorldBounds.min,arena.BoardWorldBounds.max)}};
        var painting=scenery.EnvironmentRenderer;
        var paintingVP=UI.GameCamera.projectionMatrix*UI.GameCamera.worldToCameraMatrix*painting.sharedMaterial.GetMatrix("_BoardWorldUnwarp");
        var area=UI.GameCamera.pixelRect;
        var bounds=painting.sprite.bounds;
        points.Add(new Points{name="painting-texels",pixels=new[]{new Vector2(.25f,.25f),new Vector2(.75f,.25f),new Vector2(.25f,.75f),new Vector2(.75f,.75f),new Vector2(.5f,.5f)}.Select(uv=>{
            var world=painting.transform.TransformPoint(new Vector3(Mathf.Lerp(bounds.min.x,bounds.max.x,uv.x),Mathf.Lerp(bounds.min.y,bounds.max.y,uv.y),0));
            var p=paintingVP.MultiplyPoint(world);return new Vector2(area.x+(p.x+1)*area.width*.5f,Screen.height-area.y-(p.y+1)*area.height*.5f);
        }).ToArray()});
        foreach(var piece in scenery.GetComponentsInChildren<SpriteRenderer>().Where(p=>p.enabled&&p.sprite!=null))
            points.Add(new Points{name=piece.name,pixels=Quad(piece.sprite.bounds.min,piece.sprite.bounds.max,piece.transform)});
        var rim=scenery.RegisteredFrameRenderer?.GetComponent<MeshFilter>();
        if(rim!=null)points.Add(new Points{name="frame",pixels=rim.sharedMesh.vertices.Select(p=>Pixel(rim.transform.TransformPoint(p))).ToArray()});
        foreach(var rect in UI.CanvasRoot.GetComponentsInChildren<RectTransform>().Where(r=>r.gameObject.activeInHierarchy&&new[]{"Enemy round HUD","Player round HUD","Clock","Brief tray","Battle resources"}.Contains(r.name)))
        {
            var world=new Vector3[4];rect.GetWorldCorners(world);
            points.Add(new Points{name="HUD:"+rect.name,pixels=world.Select(p=>{var v=RectTransformUtility.WorldToScreenPoint(null,p);return new Vector2(v.x,Screen.height-v.y);}).ToArray()});
        }
        var evidence=new Evidence{width=Screen.width,height=Screen.height,map=map,phase=phase,session=MonsterPouchNationNativePreview.Status(),paintingCoverage=painting.sharedMaterial.GetVector("_BoardPaintingCoverage"),geometry=points.ToArray()};
        string name=map+"-"+phase;
        var frame=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(folder,name+".png"),frame.EncodeToPNG());}finally{Object.Destroy(frame);}
        File.WriteAllText(Path.Combine(folder,name+".json"),JsonUtility.ToJson(evidence,true));
        state="Running "+name;File.WriteAllText(Path.Combine(folder,"progress.txt"),name);
    }
    static IEnumerator Run(string folder)
    {
        foreach(string map in Maps)
        {
            MonsterPouchNationNativePreview.Preparation(map);yield return Settle();yield return Compare(folder,map,"preparacion");
            UI.Match.Ready();yield return Settle();yield return Compare(folder,map,"combate");
        }
    }
    static IEnumerator Compare(string folder,string map,string phase)
    {
        var projection=UI.GameCamera.GetComponent<BoardVisualProjection>();
        var zoom=typeof(BoardVisualProjection).GetProperty("ArtworkReviewSceneZoom",Hidden);
        if(zoom==null)throw new InvalidOperationException("Scene zoom review hook unavailable.");
        foreach(var label in new[]{"antes","despues"})
        {
            zoom.SetValue(projection,label=="antes"?1f:1.4f);projection.Refresh();
            yield return null;yield return null;
            yield return Shot(Path.Combine(folder,label),map,phase);
        }
    }
    public static string RunTests()
    {
        var names=new[]{"BoardVisualProjectionPlayTests","FinalMobileMapCombatCapturePlayTests.CaptureNineMapsAt1080x1920DuringNaturalCombat"};
        return (string)typeof(SharedSequencesValidation).GetMethod("RunMapTests",Hidden).Invoke(null,new object[]{names});
    }
}
