using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class MenuPresencePlayTests
{
    InteractionCaptureGameView captureView;
    [UnitySetUp] public IEnumerator SetPortraitView()
    {captureView=new InteractionCaptureGameView();yield return captureView.Open();}
    [UnityTearDown] public IEnumerator RestoreView()
    {captureView.RestoreSelection();yield return captureView.WaitForRestoration();}
    [UnityTest] public IEnumerator HomeAndShelfKeepFeetCentredAndCardsClipTheirCharacters()
    {
        using(var account=new EronyaMapTestAccount(0))
        {
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            var ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
            float until=Time.realtimeSinceStartup+20;
            while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
            Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
            const BindingFlags fields=BindingFlags.Instance|BindingFlags.NonPublic;
            foreach(string id in new[]{"tsu","stein","arboreo","tokoro","antidota","korran"})
            {
                typeof(LocalGameUI).GetField("chosen",fields).SetValue(ui,id);ui.OpenHome();ui.RenderPage();yield return null;yield return null;
                var pick=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Choose featured Monster");
                var figure=pick.GetComponentInChildren<LobbyFrameGraphic>();Assert.AreEqual(id,figure.UnitId);
                var actual=figure.transform.TransformPoint(figure.FootAnchor);
                var expected=pick.TransformPoint(new Vector2(pick.rect.center.x,pick.rect.yMin));
                Assert.Less(Vector3.Distance(actual,expected),.05f,id+" home feet");
                var shadow=pick.GetComponentInChildren<LobbyContactShadow>();Assert.IsNotNull(shadow);
                Assert.Less(Vector3.Distance(actual,shadow.transform.TransformPoint(shadow.FootAnchor)),.05f,id+" shadow");
                yield return Capture("home-"+id);
            }
            var decks=(DeckLibrary)typeof(LocalGameUI).GetField("decks",fields).GetValue(ui);
            string[] members={"tsu","stein","antidota","arboreo","tokoro","palista","guarda-veterano"};
            for(int i=0;i<7;i++)decks.Current.Whelps[i]=members[i];
            ui.OpenDecks();ui.RenderPage();yield return null;yield return null;
            foreach(var slot in ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Where(t=>t.name.StartsWith("deck-slot-")||t.name=="deck-monster"))
            {
                var figure=slot.GetComponentInChildren<LobbyFrameGraphic>();Assert.IsNotNull(figure,slot.name);
                var feet=slot.InverseTransformPoint(figure.transform.TransformPoint(figure.FootAnchor));
                Assert.That(feet.x,Is.EqualTo(slot.rect.center.x).Within(.05f),slot.name);
            }
            yield return Capture("shelf");
            // Render all44 current card figures with the same real widget in four pages.
            var root=RosterCharacterCard.Box(ui.CanvasRoot,"Registration gallery",new Rect(0,0,540,960),new Color32(40,51,58,255));
            var ids=Resources.LoadAll<MonsterPouch.Gameplay.Characters.CharacterDefinition>("MonsterPouch/Characters").OrderBy(c=>c.Id).ToArray();
            for(int page=0;page<4;page++)
            {
                foreach(Transform child in root)Object.Destroy(child.gameObject);yield return null;
                for(int i=page*12;i<Mathf.Min(ids.Length,page*12+12);i++)
                {
                    var c=ids[i];int cell=i%12;
                    var card=RosterCharacterCard.Box(root,c.Id,new Rect(54+cell%3*160,64+cell/3*214,112,152),Color.white);
                    var figure=RosterCharacterCard.Draw(card,c.Id,c.CreateRuntimeDefinition().DisplayName,c.General.IsMonster);
                    Assert.IsInstanceOf<LobbyFrameGraphic>(figure);Assert.IsNotNull(card.GetComponent<Mask>());
                    Assert.IsTrue(((MaskableGraphic)figure).maskable);
                }
                yield return null;yield return Capture("cards-"+page);
            }
            Object.Destroy(root.gameObject);
            var sound=Resources.Load<AudioClip>("MonsterPouch/Sfx/Reborn/UI_roce_papel");
            Assert.IsNotNull(sound);Assert.That(sound.length,Is.InRange(.28f,.30f));
        }
        yield return null;
    }
    static IEnumerator Capture(string name)
    {
        Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
        string dir="Logs/local-validation/menu-presence-20261118";Directory.CreateDirectory(dir);
        var texture=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(dir,name+".png"),texture.EncodeToPNG());}
        finally{Object.Destroy(texture);}
    }
}
