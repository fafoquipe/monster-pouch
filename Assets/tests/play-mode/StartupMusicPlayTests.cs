using System.Collections;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class StartupMusicPlayTests
{
    const string Key="monster-pouch.music-volume";
    float saved;
    bool hadKey;
    LoadingArtworkScreen screen;
    [UnitySetUp] public IEnumerator Prepare()
    {
        hadKey=PlayerPrefs.HasKey(Key);saved=PlayerPrefs.GetFloat(Key);
        LoadingArtworkScreen.Current?.Dismiss();yield return null;
        PlayerPrefs.SetFloat(Key,.65f);
        screen=LoadingArtworkScreen.Show();Assert.IsNotNull(screen);
    }
    [UnityTearDown] public IEnumerator Restore()
    {
        if(screen!=null)screen.Dismiss();
        if(hadKey)PlayerPrefs.SetFloat(Key,saved);else PlayerPrefs.DeleteKey(Key);
        yield return null;
    }
    [UnityTest] public IEnumerator SignaturePlaysOnceAfterFafoAndFinishesWhileLoadingRemains()
    {
        var music=screen.GetComponent<StartupMusicPlayer>();Assert.IsNotNull(music);
        Assert.IsNotNull(music.Voice.clip);Assert.IsFalse(music.Voice.loop);
        Assert.That(music.Voice.clip.length,Is.InRange(2f,3f));
        Assert.IsFalse(music.HasStarted);Assert.IsFalse(music.Voice.isPlaying);
        yield return new WaitForSecondsRealtime(.25f);
        Assert.IsFalse(music.HasStarted,"Fafo must retain its own chimes before MoE.");
        float deadline=Time.realtimeSinceStartup+12;
        while(!music.HasStarted&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(music.HasStarted);yield return new WaitForSecondsRealtime(.12f);
        Assert.IsTrue(music.Voice.isPlaying);Assert.Greater(music.Voice.volume,0);
        yield return new WaitForSecondsRealtime(2.7f);
        Assert.IsNotNull(screen);Assert.IsTrue(LoadingArtworkScreen.IsBlocking);
        Assert.IsFalse(music.Voice.isPlaying,"The 2–3 second signature must finish even while loading waits.");
        yield return new WaitForSecondsRealtime(.3f);
        Assert.IsFalse(music.Voice.isPlaying,"Present must not retrigger the completed signature.");
        float fullVolume=music.Voice.volume;
        screen.CompleteLoading();
        deadline=Time.realtimeSinceStartup+10;
        while(screen!=null&&screen.Opacity>.7f&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsNotNull(screen);Assert.Less(screen.Opacity,.71f);
        Assert.Less(music.Voice.volume,fullVolume*.75f,"Theme follows the actual exit fade.");
        while(screen!=null&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(screen==null);Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        Assert.IsTrue(music==null,"Audio cannot survive its loading screen.");
    }
    [UnityTest] public IEnumerator ThemeHonorsSavedMusicMuteAndResumesWithoutRestartingTheClip()
    {
        PlayerPrefs.SetFloat(Key,0);
        var music=screen.GetComponent<StartupMusicPlayer>();
        float deadline=Time.realtimeSinceStartup+12;
        while(!music.HasStarted&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(music.HasStarted);yield return new WaitForSecondsRealtime(.12f);
        Assert.AreEqual(0,music.Voice.volume);
        PlayerPrefs.SetFloat(Key,1);yield return null;yield return null;
        Assert.Greater(music.Voice.volume,.5f);
        int position=music.Voice.timeSamples;
        music.SendMessage("OnApplicationPause",true);yield return new WaitForSecondsRealtime(.1f);
        Assert.IsFalse(music.Voice.isPlaying);
        music.SendMessage("OnApplicationPause",false);yield return new WaitForSecondsRealtime(.08f);
        Assert.IsTrue(music.Voice.isPlaying);Assert.GreaterOrEqual(music.Voice.timeSamples,position);
    }
}
