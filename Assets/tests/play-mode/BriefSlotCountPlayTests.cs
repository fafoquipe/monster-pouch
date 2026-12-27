using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class BriefSlotCountPlayTests
{
    const string LanguageKey="monster-pouch.language";
    LocalGameUI ui;
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    bool oldSpanish,hadLanguage;
    string oldLanguage;
    DeckLibrary Decks=>(DeckLibrary)typeof(LocalGameUI).GetField("decks",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
    RectTransform Part(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name==name);
    void Press(string name)=>Part(name).GetComponent<Button>().onClick.Invoke();

    IEnumerator Open(bool spanish,int height)
    {
        oldSpanish=GameText.Spanish;hadLanguage=PlayerPrefs.HasKey(LanguageKey);oldLanguage=PlayerPrefs.GetString(LanguageKey);
        view=new InteractionCaptureGameView();
        account=new EronyaMapTestAccount(0);
        GameText.SetLanguage(spanish);
        yield return view.Open(540,height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);ui.Match.enabled=false;
        float until=Time.realtimeSinceStartup+20;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive);
        Assert.AreEqual(spanish,GameText.Spanish);
        ui.OpenDecks();yield return new WaitForSecondsRealtime(.5f);
        Assert.AreEqual("decks",ui.MenuPage);
    }

    [UnityTearDown] public IEnumerator Restore()
    {
        try { if(ui!=null)ui.CloseModal(); }
        finally
        {
            account?.Dispose();
            GameText.SetLanguage(oldSpanish);
            if(hadLanguage)PlayerPrefs.SetString(LanguageKey,oldLanguage);else PlayerPrefs.DeleteKey(LanguageKey);
            PlayerPrefs.Save();
            view?.RestoreSelection();
        }
        if(view!=null)yield return view.WaitForRestoration();
    }

    static Rect Bounds(RectTransform target)
    {
        var points=new Vector3[4];target.GetWorldCorners(points);
        return Rect.MinMaxRect(points[0].x,points[0].y,points[2].x,points[2].y);
    }

    RectTransform Check(int filled,bool compact)
    {
        Canvas.ForceUpdateCanvases();
        var plate=Part("Brief required count");
        var holder=Part(compact?"Brief deck portraits":"Brief cabinet");
        Assert.AreSame(holder,plate.parent);
        var image=plate.GetComponent<Image>();
        Assert.IsTrue(image.isActiveAndEnabled&&image.preserveAspect&&!image.raycastTarget);
        Assert.NotNull(image.sprite);
        Assert.AreSame(Resources.Load<Sprite>("MonsterPouch/UI/Lobby/brief-slot-count-plaque-v1"),image.sprite);
        var label=plate.GetComponentsInChildren<Text>().Single();
        Assert.AreEqual(filled+"/7",label.text);
        Assert.AreEqual(filled,Decks.Current.Whelps.Count(id=>!string.IsNullOrEmpty(id)));
        Assert.IsFalse(label.raycastTarget);
        Assert.NotNull(label.font);
        Assert.AreSame(Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular"),label.font);
        Assert.AreEqual(1,label.cachedTextGenerator.lineCount);
        Assert.GreaterOrEqual(label.cachedTextGenerator.characterCountVisible,label.text.Length);
        var box=Bounds(plate);
        var textBounds=Bounds(label.rectTransform);
        Assert.IsTrue(box.Contains(textBounds.min)&&box.Contains(textBounds.max));
        foreach(var outer in new[]{Bounds(holder),Bounds(ui.CanvasRoot)})
            Assert.IsTrue(outer.Contains(box.min)&&outer.Contains(box.max),"Plate outside its visible area");
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(t=>t.text.Contains("REQUERIDOS")||t.text.Contains("REQUIRED")));
        var controls=ui.CanvasRoot.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("deck-")||
            b.name.StartsWith("Brief deck portrait ")||b.name.StartsWith("nav-")||b.name=="Close brief selection").ToArray();
        Assert.AreEqual(8,controls.Count(b=>b.name.StartsWith("deck-")));
        if(compact)Assert.AreEqual(5,controls.Count(b=>b.name.StartsWith("Brief deck portrait ")));
        foreach(var control in controls)Assert.IsFalse(box.Overlaps(Bounds((RectTransform)control.transform)),control.name);
        return plate;
    }

    IEnumerator Capture(string name)
    {
        string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(string.IsNullOrWhiteSpace(folder))yield break;
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,"qa16-brief-count-"+name+"-"+Screen.width+"x"+Screen.height+".png");
        Canvas.ForceUpdateCanvases();view.RepaintForCapture();yield return null;
        var before=File.GetLastWriteTimeUtc(path);
        ScreenCapture.CaptureScreenshot(path);
        for(int frame=0;frame<120;frame++)
        {
            view.RepaintForCapture();yield return null;
            if(File.Exists(path)&&File.GetLastWriteTimeUtc(path)!=before&&new FileInfo(path).Length>64)
            {TestContext.WriteLine(path);yield break;}
        }
        Assert.Fail("Missing new capture "+path);
    }

    [UnityTest] public IEnumerator SpanishRemovalAndEmptyDeckShowEveryCountAndRestoreTheSamePlate()
    {
        yield return Open(true,960);
        Decks.Decks[0]=new SavedDeck {Monster=Decks.Current.Monster,
            Whelps=ui.Match.Config.Units.Where(u=>u!=null&&!u.IsMonster).Select(u=>u.Id).Distinct().Take(7).ToArray()};
        Decks.Decks[4]=new SavedDeck();
        ui.SelectDeck(0);yield return null;
        var plate=Check(7,false);yield return Capture("es-full-7");
        Press("deck-slot-6");yield return new WaitForSecondsRealtime(.5f);
        Assert.AreSame(plate,Check(7,true));
        for(int slot=6;slot>=1;slot--)
        {
            if(slot<6){Press("deck-slot-"+slot);yield return null;}
            Press("REMOVE FROM BRIEF");yield return null;
            Assert.IsTrue(string.IsNullOrEmpty(Decks.Current.Whelps[slot]));
            Assert.AreSame(plate,Check(slot,true));
            if(slot==3)yield return Capture("es-drawer-3");
        }
        Press("Brief deck portrait 5");yield return null;
        Assert.IsTrue(Decks.Current.IsEmpty);
        Assert.AreSame(plate,Check(0,true));yield return Capture("es-drawer-0");
        Press("Close brief selection");yield return new WaitForSecondsRealtime(.5f);
        Assert.AreSame(plate,Check(0,false));yield return Capture("es-empty-0");
    }

    [UnityTest] public IEnumerator EnglishSparseStarterUsesShelfCapacityAndEquippingUpdatesTheOpenDrawer()
    {
        yield return Open(false,1200);
        var deck=new SavedDeck {Monster=StarterRoster.Monsters[0]};
        for(int i=0;i<3;i++)deck.Whelps[3*i]=StarterRoster.Whelps[i];
        Decks.Decks[1]=deck;
        ui.SelectDeck(1);yield return null;
        Assert.IsTrue(Decks.CanPlayCurrent(ui.Match.Config,StarterRoster.Whelps,out _,StarterRoster.Monsters));
        var plate=Check(3,false);yield return Capture("en-starter-3");
        Press("deck-slot-1");yield return new WaitForSecondsRealtime(.5f);
        Assert.AreSame(plate,Check(3,true));
        string id=ui.Match.Config.Units.First(u=>u!=null&&!u.IsMonster&&!Decks.Current.Whelps.Contains(u.Id)).Id;
        Assert.IsTrue(Part("Collection viewport").GetComponent<CollectionGridWindow>().EnsureVisible(id));
        yield return null;
        Press("loadout-"+id);yield return null;
        Press("character-preview-use");yield return null;
        Assert.AreEqual(id,Decks.Current.Whelps[1]);
        Assert.AreSame(plate,Check(4,true));yield return Capture("en-drawer-4");
        ui.CloseModal();yield return null;
        Assert.AreSame(plate,Check(4,false));yield return Capture("en-restored-4");
    }
}
