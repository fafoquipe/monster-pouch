using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class FafoStudioIntroPlayTests
{
    [UnityTest] public IEnumerator FeathersArriveLeftToRightOnceWithMuteAndCleanExit()
    {
        const string key="monster-pouch.volume";bool existed=PlayerPrefs.HasKey(key);float saved=PlayerPrefs.GetFloat(key);
        var root=new GameObject("Private Fafo intro test",typeof(RectTransform),typeof(Canvas));
        root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        PlayerPrefs.SetFloat(key,0);
        try
        {
            var intro=FafoStudioIntro.Create(root.transform);Assert.IsNotNull(intro);
            var images=intro.GetComponentsInChildren<Image>();
            var feathers=images.Where(x=>x.name.StartsWith("Fafo feather ")).OrderBy(x=>x.name).ToArray();
            Assert.AreEqual(7,feathers.Length);Assert.IsEmpty(intro.GetComponentsInChildren<Text>(),"No studio name is shown.");
            intro.Present(.5f);Assert.AreEqual(1,intro.PresentedFeathers);
            Assert.AreEqual(1,feathers[0].color.a);Assert.AreEqual(0,feathers[1].color.a);
            Assert.AreEqual(Color.white,feathers[0].color);Assert.IsFalse(intro.GetComponent<AudioSource>().isPlaying);
            intro.Present(1.4f);Assert.AreEqual(3,intro.PresentedFeathers);Assert.AreEqual(0,feathers[3].color.a);
            float earlyLight=intro.GetComponentInChildren<FafoSoftGlow>().color.a;
            intro.Present(2.3f);Assert.AreEqual(7,intro.PresentedFeathers);
            Assert.IsTrue(feathers.All(x=>x.color==Color.white));
            Assert.Greater(intro.GetComponentInChildren<FafoSoftGlow>().color.a,earlyLight);
            intro.Present(2.3f);Assert.AreEqual(7,intro.PresentedFeathers,"No duplicate chimes on repeated presentation.");
            intro.Present(3.05f);Assert.AreEqual(1,feathers[0].material.GetFloat("_Reveal"));
            var group=intro.GetComponent<CanvasGroup>();
            intro.Present(FafoStudioIntro.ColorCompleteSeconds);Assert.AreEqual(1,group.alpha);
            Assert.IsTrue(feathers.All(x=>x.material.GetFloat("_Reveal")==1));
            intro.Present(FafoStudioIntro.FadeStartSeconds-.001f);Assert.AreEqual(1,group.alpha,"One full second in complete color.");
            intro.Present(FafoStudioIntro.FadeStartSeconds+FafoStudioIntro.FadeSeconds*.5f);
            Assert.That(group.alpha,Is.EqualTo(.5f).Within(.001f));
            var backdrop=images.Single(x=>x.name=="Fafo dark backdrop").GetComponent<CanvasGroup>();
            Assert.IsTrue(backdrop.ignoreParentGroups,"The fading emblem never reveals the next artwork underneath.");
            Assert.AreEqual(1,backdrop.alpha);
            intro.Present(FafoStudioIntro.Duration);Assert.AreEqual(0,group.alpha);Assert.IsFalse(intro.gameObject.activeSelf);
            Assert.IsFalse(intro.GetComponent<AudioSource>().isPlaying);
            Assert.IsFalse(images.Any(x=>x.raycastTarget));
            Assert.Greater(LoadingArtworkScreen.MinimumDisplaySeconds,FafoStudioIntro.Duration+1);
            var clip=Resources.Load<AudioClip>(FafoStudioIntro.ChimePath);Assert.IsNotNull(clip);Assert.Less(clip.length,.2f);
            yield return null;
        }
        finally { Object.Destroy(root);if(existed)PlayerPrefs.SetFloat(key,saved);else PlayerPrefs.DeleteKey(key); }
        yield return null;
    }

    [UnityTest] public IEnumerator LoadingArtworkWaitsForCompleteEmblemExitAndPauseDoesNotAdvanceIt()
    {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var type=typeof(LoadingArtworkScreen);
        var age=type.GetField("visibleAge",flags);
        var firstFrame=type.GetField("presentedFirstFrame",flags);
        var ready=type.GetField("readyFrame",flags);
        var tick=type.GetMethod("LateUpdate",flags);
        var pause=type.GetMethod("OnApplicationPause",flags);
        LoadingArtworkScreen.Current?.Dismiss();yield return null;
        var screen=LoadingArtworkScreen.Show();Assert.IsNotNull(screen);
        try
        {
            Assert.AreSame(screen,LoadingArtworkScreen.Show(),"Reentry retains one overlay.");
            var content=screen.GetComponentsInChildren<CanvasGroup>().Single(x=>x.name=="Loading artwork content");
            Assert.AreEqual(0,content.alpha);
            screen.CompleteLoading();int readyFrame=(int)ready.GetValue(screen);
            screen.CompleteLoading();Assert.AreEqual(readyFrame,ready.GetValue(screen),"Repeated completion cannot reset readiness.");
            firstFrame.SetValue(screen,true);age.SetValue(screen,FafoStudioIntro.ColorCompleteSeconds);
            tick.Invoke(screen,null);Assert.AreEqual(0,content.alpha);Assert.IsTrue(LoadingArtworkScreen.IsBlocking);
            pause.Invoke(screen,new object[]{true});float before=(float)age.GetValue(screen);
            tick.Invoke(screen,null);Assert.AreEqual(before,age.GetValue(screen));
            pause.Invoke(screen,new object[]{false});tick.Invoke(screen,null);
            Assert.AreEqual(before,age.GetValue(screen),"Resume delta must not consume the hold.");
            age.SetValue(screen,FafoStudioIntro.FadeStartSeconds+.1f);tick.Invoke(screen,null);
            Assert.AreEqual(0,content.alpha,"No loading artwork during the logo fade.");
            Assert.IsTrue(LoadingArtworkScreen.IsBlocking);
            age.SetValue(screen,FafoStudioIntro.Duration);tick.Invoke(screen,null);
            Assert.AreEqual(1,content.alpha);
            var intro=screen.GetComponentInChildren<FafoStudioIntro>(true);Assert.IsFalse(intro.gameObject.activeSelf);
            var label=screen.GetComponentsInChildren<Text>().Single(x=>x.name=="Loading status");
            Assert.AreEqual(FontStyle.Bold,label.fontStyle);
            Assert.GreaterOrEqual(label.fontSize,Mathf.RoundToInt(Mathf.Min(Screen.safeArea.width,Screen.safeArea.height)*.043f));
            Assert.IsTrue(LoadingArtworkScreen.IsBlocking,"The input/audio gate survives the transition into loading.");
            screen.enabled=false;Assert.IsNull(LoadingArtworkScreen.Current);Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        }
        finally {if(screen!=null)screen.Dismiss();}
        yield return null;
        Assert.IsNull(LoadingArtworkScreen.Current);
    }
}
