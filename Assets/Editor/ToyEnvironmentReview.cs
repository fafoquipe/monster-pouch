using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using MonsterPouch.Gameplay.Profiles;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Explicit visual review inside the existing disposable native preview session.
public static class ToyEnvironmentReview
{
    const BindingFlags Hidden = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static string state = "Idle";
    static LocalGameUI UI => Object.FindFirstObjectByType<LocalGameUI>();
    public static string Status() => state;
    public static string Capture(string folder)
    {
        if (state.StartsWith("Running")) throw new InvalidOperationException("Review already running.");
        if (!MonsterPouchNationNativePreview.Status().StartsWith("Ready;"))
            throw new InvalidOperationException("Begin the disposable native preview first.");
        SeedPreviewAccess();
        folder = Path.GetFullPath(folder);
        if (Directory.Exists(folder)) throw new InvalidOperationException("Capture folder already exists.");
        Directory.CreateDirectory(folder);
        state = "Running " + folder;
        UI.StartCoroutine(Guard(Run(folder),folder));
        return state;
    }

    static void SeedPreviewAccess()
    {
        // Synthetic progression belongs exclusively to the temporary preview identity.
        // Its original 600-trophy fixture predates the current 1500-trophy final world.
        var directory = (string)typeof(LocalGameUI).GetProperty("GuestProfileDirectoryOverride",Hidden).GetValue(null);
        var allowed = Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchNativePreview")) + Path.DirectorySeparatorChar;
        if (string.IsNullOrEmpty(directory) || !Path.GetFullPath(directory).StartsWith(allowed,StringComparison.OrdinalIgnoreCase)
            || !Directory.Exists(directory) || Path.GetFileName(directory)!="Guest")
            throw new InvalidOperationException("The temporary preview must own the profile store.");
        var store = new LocalGuestProfileStore(directory);
        var profile = store.Reload();
        if (profile==null || store.NeedsRecovery) throw new InvalidOperationException("Invalid temporary preview profile.");
        int attempts=0;
        while (profile.Trophies < 1500)
        {
            if (++attempts>50) throw new InvalidOperationException("Temporary preview progression did not advance.");
            var result=store.RecordTrophyResult(new GuestTrophyResultRequest {
                MatchId=Guid.NewGuid().ToString("N"),OpponentId="toy-art-preview-fixture",SourceModeId="online",
                VerifiedDigest=new string('A',64),PlayerWins=3,OpponentWins=0
            });
            if (result.Status!=GuestTrophyResultStatus.Applied) throw new InvalidOperationException("Preview fixture failed: "+result.Status);
            profile=result.Profile;
        }
        typeof(LocalGameUI).GetMethod("ReloadGuestAvailability",Hidden).Invoke(UI,null);
    }

    static IEnumerator Guard(IEnumerator routine, string folder)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(routine);
        EditorApplication.LockReloadAssemblies();
        try
        {
            while (stack.Count > 0)
            {
                bool more;
                object next = null;
                try
                {
                    more = stack.Peek().MoveNext();
                    if (more) next = stack.Peek().Current;
                }
                catch (Exception error)
                {
                    state = "Failed " + error;
                    File.WriteAllText(Path.Combine(folder,"ERROR.txt"),state);
                    yield break;
                }
                if (!more) stack.Pop();
                else if (next is IEnumerator nested) stack.Push(nested);
                else yield return next;
            }
            state = "Complete " + folder;
            File.WriteAllText(Path.Combine(folder,"COMPLETE.txt"),state);
        }
        finally { EditorApplication.UnlockReloadAssemblies(); }
    }

    static IEnumerator Settle()
    {
        yield return null;
        yield return null;
        float deadline = Time.realtimeSinceStartup + 30;
        while ((LoadingArtworkScreen.IsBlocking || UI.MapTransitionActive) && Time.realtimeSinceStartup < deadline)
            yield return null;
        if (LoadingArtworkScreen.IsBlocking || UI.MapTransitionActive)
            throw new InvalidOperationException("The artwork transition has not finished.");
        yield return new WaitForSecondsRealtime(.5f);
        Canvas.ForceUpdateCanvases();
    }

    [Serializable] sealed class Drawing
    {
        public string name, source;
        public Rect screen;
    }
    [Serializable] sealed class Evidence
    {
        public int width, height;
        public string map, page, session;
        public Drawing[] drawings;
        public Grounding grounding;
    }
    [Serializable] sealed class Grounding
    {
        public Rect pedestal, shadow, character, controls;
        public float controlGap, gapInDesignUnits;
        public bool shadowBehindPedestal, shadowBlocksInput;
    }
    static Rect Bounds(RectTransform transform)
    {
        var corners=new Vector3[4];transform.GetWorldCorners(corners);
        var pixels=corners.Select(point=>RectTransformUtility.WorldToScreenPoint(null,point)).ToArray();
        return Rect.MinMaxRect(pixels.Min(v=>v.x),Screen.height-pixels.Max(v=>v.y),
            pixels.Max(v=>v.x),Screen.height-pixels.Min(v=>v.y));
    }
    static Grounding InspectGrounding()
    {
        var shadows=UI.CanvasRoot.GetComponentsInChildren<LobbyPedestalContactShadow>();
        if(shadows.Length!=1)throw new InvalidOperationException("Expected one pedestal ground shadow.");
        var shadow=shadows[0];
        var pedestal=UI.CanvasRoot.GetComponentsInChildren<Image>().Single(image=>image.name=="Home character pedestal");
        var buttons=UI.CanvasRoot.GetComponentsInChildren<Button>();
        var controls=buttons.Single(button=>button.name=="Selected battle mode");
        var character=buttons.Single(button=>button.name=="Choose featured Monster");
        var result=new Grounding {
            pedestal=Bounds(pedestal.rectTransform),shadow=Bounds(shadow.rectTransform),
            character=Bounds((RectTransform)character.transform),controls=Bounds((RectTransform)controls.transform),
            shadowBehindPedestal=shadow.transform.GetSiblingIndex()<pedestal.transform.GetSiblingIndex(),
            shadowBlocksInput=shadow.raycastTarget
        };
        result.controlGap=result.controls.yMin-Mathf.Max(result.shadow.yMax,result.pedestal.yMax);
        result.gapInDesignUnits=result.controlGap/(result.pedestal.width/256f);
        if(result.gapInDesignUnits<17.9f || result.shadowBlocksInput || !result.shadowBehindPedestal)
            throw new InvalidOperationException("Pedestal ground/contact or controls clearance failed.");
        return result;
    }
    static Drawing Inspect(Image image)
    {
        var corners = new Vector3[4];
        image.rectTransform.GetWorldCorners(corners);
        var pixels = corners.Select(point => RectTransformUtility.WorldToScreenPoint(null,point)).ToArray();
        return new Drawing {
            name=image.name,source=AssetDatabase.GetAssetPath(image.sprite),
            screen=Rect.MinMaxRect(pixels.Min(v=>v.x),Screen.height-pixels.Max(v=>v.y),
                pixels.Max(v=>v.x),Screen.height-pixels.Min(v=>v.y))
        };
    }
    static IEnumerator Shot(string folder,string name,Transform surface)
    {
        yield return new WaitForEndOfFrame();
        if (Screen.width != 1080 || Screen.height != 1920)
            throw new InvalidOperationException("Unexpected framebuffer dimensions.");
        var evidence = new Evidence {
            width=Screen.width,height=Screen.height,map=LobbyThemeSelection.Id,
            page=UI.MenuPage,session=MonsterPouchNationNativePreview.Status(),
            drawings=surface.GetComponentsInChildren<Image>().Where(image=>image.sprite!=null).Select(Inspect).ToArray()
        };
        if(name.StartsWith("lobby-"))evidence.grounding=InspectGrounding();
        var frame = ScreenCapture.CaptureScreenshotAsTexture();
        try { File.WriteAllBytes(Path.Combine(folder,name+".png"),frame.EncodeToPNG()); }
        finally { Object.Destroy(frame); }
        File.WriteAllText(Path.Combine(folder,name+".json"),JsonUtility.ToJson(evidence,true));
        state = "Running " + name;
        File.WriteAllText(Path.Combine(folder,"progress.txt"),name);
    }

    static IEnumerator Run(string folder)
    {
        foreach (string id in MapMiniatureArtwork.MapIds)
        {
            typeof(MonsterPouchNationNativePreview).GetMethod("ShowLobby",Hidden)
                .Invoke(null,new object[] {CardTableTheme.FromMapId(id),"bugaloo"});
            yield return Settle();
            var images=UI.CanvasRoot.GetComponentsInChildren<Image>();
            var background=images.Single(image=>image.name=="Painted lobby artwork");
            var pedestal=images.Single(image=>image.name=="Home character pedestal");
            var art=MonsterPouch.Gameplay.Presentation.LobbyArtwork.Find(id);
            if (background.sprite!=art.Background || pedestal.sprite!=art.Pedestal)
                throw new InvalidOperationException("Lobby identity mismatch " + id);
            yield return Shot(folder,"lobby-"+id,UI.CanvasRoot);
            UI.CanvasRoot.GetComponentsInChildren<Button>().Single(button=>button.name=="Choose featured Monster").onClick.Invoke();
            yield return Settle();
            if(UI.MenuPage!="decks" || UI.CanvasRoot.GetComponentsInChildren<LobbyPedestalContactShadow>().Length!=0)
                throw new InvalidOperationException("The hero selection must open the shelf without a home pedestal shadow.");
            yield return Shot(folder,"estanteria-"+id,UI.CanvasRoot);
            UI.ShowMapSkins();
            yield return Settle();
            var choice=UI.CanvasRoot.GetComponentsInChildren<Button>().Single(button=>button.name=="Skin "+id);
            choice.onClick.Invoke();
            yield return Settle();
            var miniature=UI.CanvasRoot.GetComponentsInChildren<Image>().Single(image=>image.name=="Map detail miniature");
            if (miniature.sprite!=MapMiniatureArtwork.Get(id))
                throw new InvalidOperationException("Miniature identity mismatch " + id);
            yield return Shot(folder,"minimapa-"+id,UI.CanvasRoot);
            UI.CloseModal();
        }
        UI.OpenHome();
        yield return Settle();
        UI.OpenProgressionRoad();
        yield return Settle();
        var road=Object.FindFirstObjectByType<ProgressionRoadScreen>();
        if (road==null) throw new InvalidOperationException("Trophy road did not open.");
        try
        {
            var scroll=road.RoadScroll;
            foreach (var world in road.State.Worlds)
            {
                var section=scroll.content.GetComponentsInChildren<RectTransform>().Single(rect=>rect.name=="Biome "+world.BoardId);
                scroll.StopMovement();
                scroll.content.anchoredPosition=new Vector2(0,Mathf.Clamp(-section.anchoredPosition.y,0,
                    Mathf.Max(0,scroll.content.rect.height-scroll.viewport.rect.height)));
                yield return Settle();
                yield return Shot(folder,"camino-"+world.BoardId,road.transform);
            }
        }
        finally { road.Close(); }
        UI.OpenHome();
    }
}
