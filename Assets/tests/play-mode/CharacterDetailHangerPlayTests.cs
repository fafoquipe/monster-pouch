using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class CharacterDetailHangerPlayTests
{
    const string SpritePath="MonsterPouch/UI/Lobby/character-skin-hanger-gold-v1";
    const string LanguageKey="monster-pouch.language";
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    LocalGameUI ui;
    bool originalSpanish,hadLanguage;

    IEnumerator Begin(int width,int height)
    {
        originalSpanish=GameText.Spanish;
        hadLanguage=PlayerPrefs.HasKey(LanguageKey);
        account=new EronyaMapTestAccount(0,botWin:true);
        view=new InteractionCaptureGameView();
        yield return view.Open(width,height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;
        yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();
        Assert.NotNull(ui);
        ui.Match.enabled=false;
        float until=Time.realtimeSinceStartup+20;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive);
        ui.ConfigureCharacterSkinCommerce(_=>Task.FromResult<ICharacterSkinCommerceBinding>(null));
        ui.NavigateMenu(1);
        yield return new WaitForSecondsRealtime(.5f);
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.CloseModal();ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);}
        yield return null;
        CharacterSkinRuntime.Clear();
        account?.Dispose();
        GameText.SetLanguage(originalSpanish);
        if(!hadLanguage){PlayerPrefs.DeleteKey(LanguageKey);PlayerPrefs.Save();}
        if(view!=null){view.RestoreSelection();yield return view.WaitForRestoration();}
    }

    RectTransform Find(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name==name);

    static void Click(RectTransform target)
    {
        Canvas.ForceUpdateCanvases();
        var point=RectTransformUtility.WorldToScreenPoint(null,target.TransformPoint(target.rect.center));
        var data=new PointerEventData(EventSystem.current){position=point,button=PointerEventData.InputButton.Left};
        var hits=new List<RaycastResult>();
        EventSystem.current.RaycastAll(data,hits);
        Assert.IsNotEmpty(hits,target.name);
        Assert.AreSame(target.gameObject,ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject),target.name);
        ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,data,ExecuteEvents.pointerClickHandler);
    }

    [UnityTest] public IEnumerator AllCharactersRenderTheGoldSpriteOnOneDarkButton()
    {
        yield return Begin(540,960);
        var sprite=Resources.Load<Sprite>(SpritePath);
        Assert.NotNull(sprite);
        Assert.LessOrEqual(Mathf.Max(sprite.texture.width,sprite.texture.height),256);
        var ids=ui.Match.Config.Units.Select(u=>u.Id).Distinct().ToArray();
        Assert.AreEqual(45,ids.Length);
        foreach(string id in ids)
        {
            ui.OpenLobbyCharacterDetails(id);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.AreEqual(GameText.Resolve(ui.Match.Config.Get(id).DisplayName.ToUpperInvariant()),Find("Lobby character name").GetComponent<Text>().text,id);
            var button=Find("character-skins-open-gallery");
            Assert.AreEqual(new Vector2(187,54),button.rect.size,id);
            Assert.IsTrue(button.GetComponent<Button>().IsInteractable(),id);
            var face=button.GetComponentInChildren<RetroButtonFace>();
            Assert.Less(face.color.grayscale,.32f,id);
            Assert.AreEqual(1f,face.color.a,id);
            var hanger=button.GetComponentsInChildren<CharacterSkinHangerGraphic>().Single();
            Assert.IsTrue(hanger.isActiveAndEnabled&&hanger.preserveAspect,id);
            Assert.IsFalse(hanger.raycastTarget,id);
            Assert.AreEqual(Color.white,hanger.color,id);
            Assert.AreSame(sprite,hanger.sprite,id);
            Assert.AreSame(sprite.texture,hanger.mainTexture,id);
            var mesh=hanger.canvasRenderer.GetMesh();
            Assert.NotNull(mesh,id);
            Assert.GreaterOrEqual(mesh.vertexCount,4,id);
            var center=button.InverseTransformPoint(hanger.rectTransform.TransformPoint(hanger.rectTransform.rect.center));
            Assert.That(center.x,Is.EqualTo(button.rect.center.x).Within(.5f),id);
            Assert.That(center.y,Is.EqualTo(button.rect.center.y).Within(3f),id);
        }
    }

    [UnityTest] public IEnumerator StarterBasicAndTricksUseTheWholeDescriptionAreaInBothLanguages()
    {
        yield return Begin(360,800);
        // The standard QA account is Legacy. Only StarterInventory used to create the review button.
        var field=typeof(LocalGameUI).GetField("guestProfile",BindingFlags.Instance|BindingFlags.NonPublic);
        Assert.NotNull(field);
        var original=field.GetValue(ui);
        var starter=new LocalGuestProfile{CollectionMode=GuestCollectionMode.StarterInventory};
        starter.CharacterUnlocks.Add(new GuestCharacterUnlockReceipt{CharacterId="arboreo"});
        field.SetValue(ui,starter);
        try
        {
            foreach(bool es in new[]{true,false})
            {
                GameText.SetLanguage(es);
                ui.OpenLobbyCharacterDetails("arboreo");
                yield return null;
                var strip=Find("Lobby skill strip");
                var scroll=Find("Lobby description viewport").GetComponent<MenuCollectionScroll>();
                Assert.IsTrue(scroll.vertical&&!scroll.horizontal);
                Assert.AreEqual(ScrollRect.MovementType.Clamped,scroll.movementType);
                Assert.AreSame(Find("Lobby skill description"),scroll.content);
                var unit=ui.Match.Config.Get("arboreo");
                foreach(int index in new[]{-2,0,1,2})
                {
                    Click(Find("lobby-skill-"+index));
                    yield return null;
                    var title=index==-2?GameText.BasicAttackName(unit):GameText.AbilityName(unit.Tricks[index]);
                    Assert.AreEqual(title,Find("Lobby selected skill name").GetComponent<Text>().text);
                    Assert.IsNull(strip.Find("Lobby review existing unlock"));
                    Assert.IsFalse(strip.GetComponentsInChildren<Text>(true).Any(t=>t.text=="VIEW UNLOCK"||t.text=="VER DESBLOQUEO"));
                    float gap=strip.rect.height+scroll.viewport.anchoredPosition.y-scroll.viewport.rect.height;
                    Assert.That(gap,Is.InRange(0f,12f));
                    Assert.GreaterOrEqual(scroll.content.rect.height,scroll.viewport.rect.height);
                }
                yield return Capture("trick-"+(es?"es":"en"));
                Click(Find("character-skins-open-gallery"));
                yield return null;
                Assert.AreEqual(es?"EN USO":"EQUIPPED",Find("Skin thumbnail base").Find("Skin equipped state").GetComponent<Text>().text);
                Click(Find("character-skins-back"));
                yield return null;
                Assert.AreEqual(GameText.AbilityName(unit.Tricks[2]),Find("Lobby selected skill name").GetComponent<Text>().text);
            }
        }
        finally{field.SetValue(ui,original);}
    }

    [UnityTest] public IEnumerator NarrowGalleryPreservesBaseScrollAndSelectedTrickWithoutBuying()
    {
        yield return Begin(320,568);
        GameText.SetLanguage(false);
        int purchases=0;
        ui.CanPurchaseCharacterSkin=_=>true;
        ui.RequestCharacterSkinPurchase=(_,done)=>{purchases++;done();};
        ui.OpenLobbyCharacterDetails("kayon",0);
        yield return null;
        string title=Find("Lobby selected skill name").GetComponent<Text>().text;
        Assert.AreEqual(GameText.AbilityName(ui.Match.Config.Get("kayon").Tricks[0]),title);
        yield return new WaitForSecondsRealtime(.5f);
        yield return Capture("narrow-en");
        Click(Find("character-skins-open-gallery"));
        yield return null;
        var scroll=Find("Character skins viewport").GetComponent<MenuCollectionScroll>();
        Assert.IsTrue(scroll.vertical&&!scroll.horizontal);
        Assert.Greater(scroll.content.rect.height,scroll.viewport.rect.height);
        var tile=Find("Skin thumbnail base");
        Assert.AreEqual("BASE",tile.Find("Skin option name").GetComponent<Text>().text);
        Assert.AreEqual("EQUIPPED",tile.Find("Skin equipped state").GetComponent<Text>().text);
        Assert.AreSame(Resources.Load<Sprite>("MonsterPouch/UI/FrontIllustrations/kayon"),tile.Find("Thumbnail artwork").GetComponent<Image>().sprite);
        Assert.IsFalse(Find("character-skin-action").GetComponent<Button>().interactable);
        scroll.StopMovement();
        scroll.verticalNormalizedPosition=0;
        yield return null;
        Assert.Greater(scroll.content.anchoredPosition.y,0);
        Click(Find("Skin thumbnail wudo-nutcracker"));
        yield return null;
        Assert.IsTrue(Find("character-skin-action").GetComponent<Button>().interactable);
        Assert.AreEqual("EQUIPPED",Find("Skin thumbnail base").Find("Skin equipped state").GetComponent<Text>().text);
        Click(Find("character-skins-back"));
        yield return null;
        Assert.AreEqual(title,Find("Lobby selected skill name").GetComponent<Text>().text);
        Assert.NotNull(Find("character-skins-open-gallery"));
        Assert.AreEqual(0,purchases);
    }

    IEnumerator Capture(string label)
    {
        string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(string.IsNullOrWhiteSpace(folder))yield break;
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,"qa16-hanger-"+label+"-"+Guid.NewGuid().ToString("N")+".png");
        Canvas.ForceUpdateCanvases();
        view.RepaintForCapture();
        yield return null;
        ScreenCapture.CaptureScreenshot(path);
        for(int frame=0;frame<120;frame++)
        {
            view.RepaintForCapture();
            yield return null;
            if(File.Exists(path)&&new FileInfo(path).Length>64){TestContext.WriteLine(path);yield break;}
        }
        Assert.Fail("Missing capture "+path);
    }
}
