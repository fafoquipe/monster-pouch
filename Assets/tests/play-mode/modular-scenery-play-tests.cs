using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
public sealed class ModularSceneryPlayTests
{
    [UnityTest] public IEnumerator AllNineSelectionsKeepTheirPaintedSceneAndBoardWhenTheViewportChanges()
    {
        using(var account=new EronyaMapTestAccount(wins:50))
        {
        var saved=CardTableTheme.Current;
        try
        {
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            var ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
            float deadline=Time.realtimeSinceStartup+20;
            while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.IsFalse(LoadingArtworkScreen.IsBlocking,"Finish loading the isolated map fixture.");
            Assert.IsFalse(ui.MapTransitionActive,"Finish the initial fixture transition.");
            Assert.AreEqual(1500L,ui.AccountTrophies,"Load the disposable account that has reached all nine maps.");
            foreach(TableStyle available in System.Enum.GetValues(typeof(TableStyle)))
                Assert.IsTrue(ui.CanSelectTrophyBoard(available),CardTableTheme.MapId(available)+" fixture access");
            var arena=Object.FindFirstObjectByType<CardTableArena>();
            var relayout=typeof(LocalGameUI).GetMethod("ApplyViewportLayout",BindingFlags.NonPublic|BindingFlags.Instance);
            Assert.IsNotNull(relayout);
            var cellSize=ui.Match.Mapper.CellSize;
            var boardBounds=arena.BoardWorldBounds;
            foreach(TableStyle style in System.Enum.GetValues(typeof(TableStyle)))
            {
                var id=CardTableTheme.MapId(style);
                // Use the real selection path; direct renderer changes bypass the pending iris callback.
                ui.SelectTableSkin(style);
                deadline=Time.realtimeSinceStartup+MapIrisTransition.Duration+3;
                while(ui.MapTransitionActive&&Time.realtimeSinceStartup<deadline)yield return null;
                Assert.IsFalse(ui.MapTransitionActive,id+" selection transition must finish");
                ui.CloseModal();yield return null;
                Assert.AreEqual(style,CardTableTheme.Current,id+" selection");
                var scenery=arena.GetComponent<NationArenaScenery>();
                Assert.IsNotNull(scenery,id);Assert.IsTrue(scenery.IsVisible,id);
                Assert.AreSame(CardTableTheme.NationArtwork(style),scenery.Artwork,id);
                Assert.IsTrue(scenery.UsesPaintedGrid,id);Assert.AreEqual(60,scenery.TileCount,id);
                foreach(var safe in new[]{new Rect(0,0,Screen.width,Screen.height),new Rect(Screen.width*.2f,0,Screen.width*.6f,Screen.height)})
                {
                    relayout.Invoke(ui,new object[]{safe});yield return null;
                    Assert.AreSame(CardTableTheme.NationArtwork(style),scenery.Artwork,id);
                    Assert.AreEqual(cellSize,ui.Match.Mapper.CellSize,id+" cell geometry");
                    Assert.AreEqual(boardBounds,arena.BoardWorldBounds,id+" board bounds");
                    Assert.IsEmpty(scenery.GetComponentsInChildren<Collider>(),id);
                    Assert.IsEmpty(scenery.GetComponentsInChildren<Collider2D>(),id);
                }
            }
        }
        finally {CardTableTheme.Select(saved);}
        }
    }
    [UnityTest] public IEnumerator CurrentMapSelectionsDoNotReactivateRetiredProceduralScenery()
    {
        var saved=CardTableTheme.Current;
        try
        {
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            var ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
            var arena=Object.FindFirstObjectByType<CardTableArena>();
            var styles=(TableStyle[])System.Enum.GetValues(typeof(TableStyle));
            Assert.AreEqual(9,styles.Length);
            Assert.AreEqual(9,styles.Select(CardTableTheme.MapId).Distinct().Count());
            foreach(var style in styles.Concat(styles.Reverse()))
            {
                arena.SetTheme(style);yield return null;
                var id=CardTableTheme.MapId(style);
                Assert.IsTrue(CardTableTheme.KnownMap(id),id);
                Assert.IsNotNull(LobbyArtwork.Find(id)?.Background,id+" selectable lobby");
                Assert.IsNotNull(CardTableTheme.MiniWorld(style),id+" selectable miniature");
                var modular=arena.GetComponent<ModularArenaScenery>();
                var royal=arena.GetComponent<RoyalArenaScenery>();
                var inflatable=arena.GetComponent<InflatableArenaScenery>();
                Assert.IsTrue(modular==null||!modular.IsVisible,id);
                Assert.IsTrue(royal==null||!royal.IsVisible,id);
                Assert.IsTrue(inflatable==null||!inflatable.IsVisible,id);
                var original=GameObject.Find("grand-cas-hotel");
                Assert.IsNotNull(original);
                foreach(var sprite in original.GetComponentsInChildren<SpriteRenderer>(true))Assert.IsFalse(sprite.enabled,id+" old casino renderer "+sprite.name);
            }
        }
        finally {CardTableTheme.Select(saved);}
    }
    [Test] public void MovingALampChangesNearbyLightAndDisablingItRestoresAmbient()
    {
        var go=new GameObject("scenery lamp fixture");
        try
        {
            var lamp=go.AddComponent<SceneryLamp>();lamp.Radius=3;lamp.Strength=.5f;lamp.Color=new Color(1,.8f,.4f);
            var point=new Vector3(1000,1000);go.transform.position=point;
            var ambient=new Color(.6f,.6f,.6f);var before=SceneryLamp.Illuminate(point,ambient);
            Assert.Greater(before.r,ambient.r);go.transform.position=point+Vector3.right*20;
            Assert.AreEqual(ambient,SceneryLamp.Illuminate(point,ambient));
            go.transform.position=point;go.SetActive(false);Assert.AreEqual(ambient,SceneryLamp.Illuminate(point,ambient));
        }
        finally {Object.DestroyImmediate(go);}
    }
}
