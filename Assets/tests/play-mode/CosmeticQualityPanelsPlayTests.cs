#if !ERONYA_BOT_BETA
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Real panels at a narrow native GameView size; disposable account, no purchases.
public sealed class CosmeticQualityPanelsPlayTests
{
    sealed class Owner:ICharacterSkinOwnership
    {
        public string ProfileId=>"cosmetic-quality-qa";
        public bool OwnsCharacter(string id)=>CharacterSkinSelection.KnownCharacter(id);
        public bool OwnsEntitlement(string id)=>false;
    }
    sealed class Preferences:ICharacterSkinPreferences
    {
        readonly Dictionary<string,string> values=new Dictionary<string,string>();
        public string Read(string key)=>values.TryGetValue(key,out var value)?value:"";
        public void Write(string key,string value)=>values[key]=value;
    }
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    LocalGameUI ui;
    bool originalSpanish;

    [UnitySetUp] public IEnumerator Load()
    {
        originalSpanish=GameText.Spanish;account=new EronyaMapTestAccount(0);
        view=new InteractionCaptureGameView();yield return view.Open(320,720);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);ui.Match.enabled=false;
        float until=Time.realtimeSinceStartup+20;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        ui.ConfigureCharacterSkinCommerce(cancel=>Task.FromResult<ICharacterSkinCommerceBinding>(null),new Preferences());
        CharacterSkinRuntime.Bind(new Owner(),new Preferences());
    }

    [UnityTearDown] public IEnumerator Restore()
    {
        if(ui!=null)ui.CloseModal();
        CharacterSkinRuntime.Clear();account?.Dispose();GameText.SetLanguage(originalSpanish);
        if(view!=null){view.RestoreSelection();yield return view.WaitForRestoration();}
    }

    static Rect World(RectTransform rect)
    {
        var corners=new Vector3[4];rect.GetWorldCorners(corners);
        return Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);
    }
    static void Separate(RectTransform badge,RectTransform other)
        =>Assert.IsFalse(World(badge).Overlaps(World(other)),badge.name+" overlaps "+other.name);
    static void Reveal(RectTransform target)
    {
        var scroll=target.GetComponentInParent<MenuCollectionScroll>();if(scroll==null)return;
        Canvas.ForceUpdateCanvases();
        var bounds=RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.content,target);
        float offset=scroll.content.anchoredPosition.y,top=-bounds.max.y,bottom=-bounds.min.y;
        if(top<offset)offset=top;
        else if(bottom>offset+scroll.viewport.rect.height)offset=bottom-scroll.viewport.rect.height;
        scroll.StopMovement();
        scroll.content.anchoredPosition=new Vector2(0,Mathf.Clamp(offset,0,Mathf.Max(0,scroll.content.rect.height-scroll.viewport.rect.height)));
        Canvas.ForceUpdateCanvases();
    }
    static RectTransform Badge(Transform parent,string expected)
    {
        var badge=parent.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Cosmetic quality badge");
        var text=badge.GetComponentInChildren<Text>();Assert.AreEqual(expected,text.text);
        Assert.IsFalse(text.raycastTarget);Assert.IsFalse(badge.GetComponent<Image>().raycastTarget);
        Canvas.ForceUpdateCanvases();
        Assert.Greater(text.cachedTextGenerator.vertexCount,0,"Quality must render");
        // All letters must remain in the dedicated line, including Coleccionista.
        var limits=text.GetGenerationSettings(text.rectTransform.rect.size);limits.resizeTextForBestFit=false;
        limits.fontSize=text.cachedTextGenerator.fontSizeUsedForBestFit;
        if(limits.fontSize<=0)limits.fontSize=text.fontSize;
        float preferred=text.cachedTextGeneratorForLayout.GetPreferredWidth(text.text,limits)/text.pixelsPerUnit;
        Assert.LessOrEqual(preferred,text.rectTransform.rect.width+1,expected+" must fit the narrow card");
        return badge;
    }

    [UnityTest] public IEnumerator Qa25RoleFollowsTheFixedHeaderThroughTheHangerAndBack()
    {
        ui.NavigateMenu(1);yield return new WaitForSecondsRealtime(.42f);
        foreach(string id in new[]{"cael","anuik","arboreo","flo"})
        {
            ui.OpenLobbyCharacterDetails(id);
            for(int visit=0;visit<2;visit++)
            {
                yield return new WaitForSecondsRealtime(.32f);yield return new WaitForEndOfFrame();
                var name=ui.CanvasRoot.GetComponentsInChildren<Text>().Single(t=>t.name=="Lobby character name");
                var header=name.transform.parent;
                Assert.AreEqual("Character details",header.name,id);
                var image=header.Find("Character role emblem").GetComponent<Image>();
                var unit=ui.Match.Config.Get(id);
                Assert.AreSame(LeaderBadgeArtwork.RosterEmblem(id,unit.IsMonster),image.sprite,id);
                Assert.IsFalse(image.raycastTarget||image.canvasRenderer.cull,id);
                Assert.IsTrue(image.isActiveAndEnabled,id);
                Assert.IsNull(image.GetComponentInParent<RectMask2D>(),id);
                Assert.GreaterOrEqual(image.canvasRenderer.GetMesh().vertexCount,4,id);
                Separate(image.rectTransform,name.rectTransform);
                Separate(image.rectTransform,(RectTransform)header.Find("Character detail scroll"));
                var pos=World(image.rectTransform).center;
                Assert.That(pos.x,Is.InRange(1f,(float)Screen.width-1),id);
                Assert.That(pos.y,Is.InRange(1f,(float)Screen.height-1),id);
                if(visit==0)
                {
                    header.GetComponentsInChildren<Button>().Single(b=>b.name=="character-skins-open-gallery").onClick.Invoke();
                    yield return null;yield return null;
                    ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="character-skins-back").onClick.Invoke();
                }
            }
            ui.CloseModal();yield return null;
        }
    }
    [UnityTest] public IEnumerator NarrowSpanishPanelsKeepNamesArtStateAndActionsSeparate()
        =>VerifyPanels(true);
    [UnityTest] public IEnumerator NarrowEnglishPanelsKeepNamesArtStateAndActionsSeparate()
        =>VerifyPanels(false);

    IEnumerator VerifyPanels(bool spanish)
    {
        GameText.SetLanguage(spanish);
        var initialMap=CardTableTheme.Current;
        ui.ShowMapSkins();yield return null;Canvas.ForceUpdateCanvases();
        var content=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Map gallery content");
        foreach(var id in MapMiniatureArtwork.MapIds)
        {
            var cell=content.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Skin "+id);
            Reveal(cell);yield return null;
            var badge=Badge(cell,spanish?"Coleccionista":"Collector");
            Separate(badge,cell.Find("map-miniature-"+id).GetComponent<RectTransform>());
            var name=cell.GetComponentsInChildren<Text>().Single(t=>t.name!="Cosmetic quality label");
            Separate(badge,name.rectTransform);
            MapGalleryTestAccess.Choice(ui,CardTableTheme.FromMapId(id)).onClick.Invoke();yield return null;
            var detail=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Map detail "+id);
            badge=Badge(detail,spanish?"Coleccionista":"Collector");
            Separate(badge,detail.Find("Map detail miniature").GetComponent<RectTransform>());
            foreach(var text in detail.GetComponentsInChildren<Text>().Where(t=>t.name!="Cosmetic quality label"))Separate(badge,text.rectTransform);
            var buy=detail.GetComponentsInChildren<Button>().SingleOrDefault(b=>b.name=="buy-premium-map-"+id);
            if(buy!=null)Assert.AreEqual(GuestPremiumMaps.Price.ToString(),buy.GetComponentInChildren<Text>().text);
            foreach(var button in detail.GetComponentsInChildren<Button>().Where(b=>b.transform!=detail))Separate(badge,button.GetComponent<RectTransform>());
            Assert.AreEqual(initialMap,CardTableTheme.Current,"Browsing must never equip a map");
            ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Map detail shade").onClick.Invoke();yield return null;
        }
        foreach(var skin in CharacterSkinCatalog.All)
        {
            ui.ShowCharacterSkins(skin.CharacterId,()=>{});yield return null;Canvas.ForceUpdateCanvases();
            var rack=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Character skin rack "+skin.CharacterId);
            var original=rack.Find("Skin thumbnail base");
            Assert.IsFalse(original.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Cosmetic quality badge"));
            var action=rack.Find("character-skin-action").GetComponent<Button>();
            Assert.AreEqual(spanish?"EN USO":"EQUIPPED",action.GetComponentInChildren<Text>().text,"Base has no price");
            var tile=rack.Find("Skin thumbnail "+skin.Id);
            Reveal(tile.GetComponent<RectTransform>());yield return null;
            string expected=CosmeticQualityPresentation.Name(CosmeticQualityPresentation.ForSkin(skin.Id).Value,spanish);
            var badge=Badge(tile,expected);
            foreach(var name in new[]{"Thumbnail artwork","Skin option name","Skin equipped state"})Separate(badge,tile.Find(name).GetComponent<RectTransform>());
            Separate(badge,action.GetComponent<RectTransform>());
            Assert.IsNull(CharacterSkinRuntime.Selection.Selected(skin.CharacterId),"Browsing must never equip a skin");
            Assert.AreEqual(skin.Name(spanish),tile.Find("Skin option name").GetComponent<Text>().text);
            ui.CloseModal();yield return null;
        }
    }
}
#endif
