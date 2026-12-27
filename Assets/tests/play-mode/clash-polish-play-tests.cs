using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class ClashPolishPlayTests
{
    LocalGameUI ui;
    [UnitySetUp]public IEnumerator Setup()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
    }
    [UnityTearDown]public IEnumerator Cleanup(){if(ui!=null){ui.CloseModal();ui.Match.Menu();}yield return null;}
    [UnityTest]public IEnumerator CharacterPickerHasStaticPortraits()
    {
        ui.OpenDecks();
        ui.OpenCharacterPicker(0);
        yield return new WaitForSecondsRealtime(.3f);
        var grid=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Collection grid");
        Assert.IsEmpty(grid.GetComponentsInChildren<LobbyPersonality>());
        var images=grid.GetComponentsInChildren<Image>().Where(i=>i.sprite!=null).ToArray();
        var frames=images.Select(i=>i.sprite).ToArray();var positions=images.Select(i=>i.transform.localPosition).ToArray();
        yield return new WaitForSecondsRealtime(1.1f);
        CollectionAssert.AreEqual(frames,images.Select(i=>i.sprite).ToArray());
        CollectionAssert.AreEqual(positions,images.Select(i=>i.transform.localPosition).ToArray());
    }
    [UnityTest]public IEnumerator FirstRoundBotContactStaysPrivateUntilCombat()
    {
        ui.Match.StartMatch("anuik",new[]{"stein"},905);yield return null;yield return null;
        var initial=ui.Match.InitialOpponent;Assert.NotNull(initial);
        Assert.AreEqual(initial.Position,Object.FindObjectsByType<OpponentEchoView>(FindObjectsSortMode.None).Single().SnapshotPosition);
        var rival=ui.Match.Bot.Monster;
        var free=ui.Match.Config.RedDeployment.First(p=>!ui.Match.Bot.Owned.Values.Any(o=>o.Location==MonsterPouch.Gameplay.Match.UnitLocation.Field&&o.Deployment==p));
        Assert.IsTrue(ui.Match.Bot.TrySetLocation(rival.Definition.Id,MonsterPouch.Gameplay.Match.UnitLocation.Field,free,out _));
        ui.RenderPage();yield return null;
        Assert.AreEqual(initial.Position,Object.FindObjectsByType<OpponentEchoView>(FindObjectsSortMode.None).Single().SnapshotPosition);
        ui.Match.Ready();yield return new WaitForSecondsRealtime(1.2f);
        var live=ui.Match.Actors[rival];
        var view=Object.FindObjectsByType<OpponentEchoView>(FindObjectsSortMode.None).Single(v=>v.Figure.GetComponent<MonsterPouch.Gameplay.Units.BattleUnit>()==live);
        Assert.AreEqual(free,view.SnapshotPosition);Assert.IsFalse(view.Figure.Renderer.forceRenderingOff);
        Assert.AreEqual("731248",ColorUtility.ToHtmlStringRGB(view.Renderer.color));
    }
    [UnityTest]public IEnumerator HealthAndEnergyAreLegibleSeparateGauges()
    {
        ui.Match.StartMatch("anuik",new[]{"stein"},906);ui.Match.Player.AddCombatCoins(30);
        var offer=ui.Match.Player.Offers[0];Assert.IsTrue(ui.Match.BuyAndPlace(0,offer.Token,ui.Match.Board.GetCell(2,8)));
        ui.Match.Ready();yield return null;
        var actor=ui.Match.Actors.First(p=>p.Key.Definition.Id=="stein"&&p.Value.Side==BoardSide.Blue).Value;
        actor.ApplyDamage(13);actor.AddEnergy(actor.BaseStats.EnergyMax*.5f);yield return null;yield return null;
        float health=(float)actor.CurrentHealth/actor.BaseStats.MaxHealth;
        var bars=ui.CanvasRoot.GetComponentsInChildren<UnitVitalsUI>();
        Assert.IsTrue(bars.Any(b=>b.ShowsEnergy&&Mathf.Abs(b.EnergyFraction-.5f)<.001f&&Mathf.Abs(b.HealthFraction-health)<.001f));
        Assert.IsTrue(bars.All(b=>!b.raycastTarget&&b.rectTransform.rect.height>=26));
        Canvas.ForceUpdateCanvases();
        foreach(var bar in bars)
        {
            Assert.IsNotNull(bar.GetComponent<CanvasRenderer>(),"Each gauge must actually render.");
            var mesh=bar.canvasRenderer.GetMesh();
            Assert.Greater(mesh.vertexCount,12,"Health and energy require visible geometry.");Object.Destroy(mesh);
        }
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<Text>().All(t=>t.font!=null));
        Assert.IsNotNull(Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold"));
        Assert.IsNotNull(Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular"));
    }
}
