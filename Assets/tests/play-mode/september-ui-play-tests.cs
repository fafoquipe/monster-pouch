using System;
using System.Collections;
using System.Text;
using MonsterPouch.Gameplay.Units;
using Object=UnityEngine.Object;
using System.Linq;
using MonsterPouch.Local;
using MonsterPouch.Gameplay.Match;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public class SeptemberUIPlayTests
{
    LocalGameUI ui;
    string[] keys={"monster-pouch.decks.v1","monster-pouch.monster","monster-pouch.whelps"};
    string[] saved;bool[] existed;
    [UnitySetUp] public IEnumerator Setup()
    {
        saved=keys.Select(PlayerPrefs.GetString).ToArray();existed=keys.Select(PlayerPrefs.HasKey).ToArray();
        foreach(string key in keys)PlayerPrefs.DeleteKey(key);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        ui.CloseModal();ui.Match.Menu();ui.Match.enabled=true;
        for(int i=0;i<keys.Length;i++){if(existed[i])PlayerPrefs.SetString(keys[i],saved[i]);else PlayerPrefs.DeleteKey(keys[i]);}
        yield return null;
    }
    static Button ButtonNamed(string name)=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None).First(b=>b.name==name);
    IEnumerator StartBotFromHome()
    {
        ui.OpenHome();yield return null;
        ButtonNamed("BATALLA").onClick.Invoke();yield return null;
        ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>
            b.GetComponentsInChildren<Text>().Any(t=>t.text=="BOT")).onClick.Invoke();yield return null;
    }
    [UnityTest] public IEnumerator UpgradeRequiresDoubleTapAndCombatShowsRockAndInstantRay()
    {
        Assert.IsTrue(ui.Match.StartMatch("sepora",new[]{"trimol"}));ui.Match.Player.AddCombatCoins(30);
        var offer=ui.Match.Player.Offers[0];
        Assert.IsTrue(ui.Match.BuyAndPlace(0,offer.Token,ui.Match.Board.GetCell(2,6)));
        yield return new WaitForSeconds(.8f);
        var owned=ui.Match.Player.Owned["trimol"];int before=ui.Match.Player.Coins;
        ui.InspectOffer(1,ui.Match.Player.Offers[1].Token);yield return null;
        var sheet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().First(t=>t.name=="Unit sheet");
        var buy=sheet.GetComponentsInChildren<Button>().First(b=>b.name=="ability-0");
        buy.onClick.Invoke();Assert.IsFalse(owned.Tricks[0]);Assert.AreEqual(before,ui.Match.Player.Coins);
        buy.onClick.Invoke();Assert.IsTrue(owned.Tricks[0]);Assert.AreEqual(before-owned.Definition.Tricks[0].Cost,ui.Match.Player.Coins);
        Assert.IsNull(ui.Match.Player.Offers[1]);ui.CloseModal();yield return null;
        ui.Match.Ready();yield return null;
        var rock=ui.CanvasRoot.GetComponentsInChildren<Image>().First(i=>i.name=="rolling-rock");
        Assert.IsNotNull(rock.sprite);Assert.AreEqual(FilterMode.Point,rock.sprite.texture.filterMode);
        Quaternion rotation=rock.transform.localRotation;yield return null;Assert.AreNotEqual(rotation,rock.transform.localRotation);
        var sepora=ui.Match.Actors[ui.Match.Player.Monster];var target=ui.Match.Actors[ui.Match.Bot.Monster];
        Assert.IsTrue(ui.Match.Board.TryRepositionUnit(sepora,ui.Match.Board.GetCell(5,5)));
        Assert.IsTrue(ui.Match.Board.TryRepositionUnit(target,ui.Match.Board.GetCell(5,4)));
        ui.Match.Simulation.Step(ui.Match.Config.OpeningAbilityWindowSeconds);
        sepora.AddEnergy(sepora.BaseStats.EnergyMax);
        ui.Match.Simulation.Step(AbilityTiming.Cast(sepora.BaseStats,"sepora-super")+CombatSimulation.TickDuration);
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="instant-ray-sepora"));
        var rayContact=ui.CanvasRoot.GetComponentsInChildren<Image>().First(i=>i.name=="ray-contact");
        Assert.IsNotNull(rayContact.sprite);
        Assert.AreEqual("fx-pixel-ray-contact",rayContact.sprite.texture.name);
        Assert.Less(rayContact.color.g,.85f);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Image>().Any(i=>i.name=="documented-projectile-sepora"));
    }
    [UnityTest] public IEnumerator SeloraBasicHitsShowATransparentSparkOnTheEnemy()
    {
        Assert.IsTrue(ui.Match.StartMatch("sepora",new[]{"trimol"},145));
        // Isolate Selora's ordinary basic from the seeded bot's purchased Tricks and attacks.
        foreach(var owned in ui.Match.Bot.Owned.Values)Array.Clear(owned.Tricks,0,owned.Tricks.Length);
        ui.Match.Ready();
        var selora=ui.Match.Actors[ui.Match.Player.Monster];
        var rival=ui.Match.Actors[ui.Match.Bot.Monster];
        foreach(var actor in ui.Match.Actors.Values)if(actor!=selora)
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").GetSetMethod(true).Invoke(actor,new object[]{true});
        Assert.IsFalse(selora.IsPassiveTrainingTarget);
        Assert.IsTrue(ui.Match.Board.TryRepositionUnit(selora,ui.Match.Board.GetCell(5,5)));
        Assert.IsTrue(ui.Match.Board.TryRepositionUnit(rival,ui.Match.Board.GetCell(5,4)));
        selora.transform.position=ui.Match.Mapper.GetWorldPosition(selora.CurrentCell);
        rival.transform.position=ui.Match.Mapper.GetWorldPosition(rival.CurrentCell);
        // The menu had disabled the FX layer. Normal play runs LateUpdate before a basic lands.
        // Advancing ten simulated seconds synchronously in the menu's frame skipped that lifecycle.
        yield return null;
        var effects=ui.GetComponent<DocumentedBattleEffects>();
        Assert.IsNotNull(effects);Assert.IsTrue(effects.isActiveAndEnabled);
        Assert.IsTrue(ui.CanvasRoot.gameObject.activeInHierarchy);
        var layer=ui.CanvasRoot.GetComponentsInChildren<RectTransform>(true).Single(t=>t.name=="Documented battle effects");
        Assert.IsTrue(layer.gameObject.activeInHierarchy,"The normal combat FX parent must be active before querying visible children.");
        var trace=new StringBuilder("Selora fixture: bot="+rival.BaseStats.DefinitionId+", layer="+layer.gameObject.activeInHierarchy);
        int launches=0,impacts=0;Image spark=null;CombatImpactPresentationSnapshot landed=null;
        Action<BattleUnit,BattleUnit,bool> launched=(source,target,projectile)=>{
            if(source!=selora)return;var shot=ui.Match.CurrentAttackPresentation;
            trace.Append("\nlaunch t=").Append(ui.Match.Simulation.Elapsed).Append(" target=").Append(target?.UnitId).Append(" ability=").Append(shot?.IsAbility);
            if(shot!=null&&!shot.IsAbility)launches++;
        };
        Action<BattleUnit,BattleUnit,int> hit=(source,target,amount)=>{
            if(source!=selora)return;impacts++;var contact=ui.Match.Simulation.CurrentImpactPresentation;
            var all=ui.CanvasRoot.GetComponentsInChildren<Image>(true);
            trace.Append("\nimpact t=").Append(ui.Match.Simulation.Elapsed).Append(" amount=").Append(amount)
                .Append(" basic=").Append(contact?.IsBasic).Append(" ability=").Append(contact?.IsAbility).Append(" applied=").Append(contact?.Applied)
                .Append(" target=").Append(target.UnitId).Append(" allSparks=").Append(all.Count(i=>i.name=="ray-contact"))
                .Append(" activeSparks=").Append(all.Count(i=>i.name=="ray-contact"&&i.gameObject.activeInHierarchy));
            if(contact==null||!contact.IsBasic||contact.IsAbility||!contact.Applied)return;
            landed=contact;spark=all.FirstOrDefault(i=>i.name=="ray-contact"&&i.gameObject.activeInHierarchy);
        };
        ui.Match.Attacked+=launched;ui.Match.Impacted+=hit;
        try
        {
            for(int i=0;i<240&&landed==null&&ui.Match.Phase==MatchPhase.Combat;i++)
            {ui.Match.Advance(.025f);if(landed==null)yield return null;}
            trace.Append("\nfinal phase=").Append(ui.Match.Phase).Append(" launches=").Append(launches).Append(" impacts=").Append(impacts)
                .Append(" sourceHP=").Append(selora.CurrentHealth).Append(" sourceState=").Append(selora.State)
                .Append(" sourceCell=").Append(selora.CurrentCell?.Coordinates).Append(" targetHP=").Append(rival.CurrentHealth)
                .Append(" targetCell=").Append(rival.CurrentCell?.Coordinates).Append(" layerActive=").Append(layer.gameObject.activeInHierarchy);
            Debug.Log(trace.ToString());
            Assert.Greater(launches,0,trace.ToString());Assert.IsNotNull(landed,"A real settled basic is required.\n"+trace);
            Assert.AreSame(rival,landed.Target);Assert.AreEqual(rival.CurrentCell,landed.Cell);
            Assert.IsNotNull(spark,"The applied basic must draw an active impact.\n"+trace);
            Assert.IsTrue(spark.enabled&&spark.gameObject.activeInHierarchy);Assert.IsNotNull(spark.sprite);
            Vector2 expected;RectTransformUtility.ScreenPointToLocalPointInRectangle(layer,
                ui.GameCamera.WorldToScreenPoint(landed.Position+Vector3.up*.5f),null,out expected);
            Assert.That(Vector2.Distance(spark.rectTransform.anchoredPosition,new Vector2(Mathf.Round(expected.x),Mathf.Round(expected.y))),Is.LessThan(1.1f));
            var src=spark.sprite.texture;var previous=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(src.width,src.height,0,RenderTextureFormat.ARGB32);
            var pixels=new Texture2D(src.width,src.height,TextureFormat.RGBA32,false);
            try
            {
                Graphics.Blit(src,rt);RenderTexture.active=rt;
                pixels.ReadPixels(new Rect(0,0,src.width,src.height),0,0);pixels.Apply();
                foreach(var corner in new[]{new Vector2Int(0,0),new Vector2Int(src.width-1,0),new Vector2Int(0,src.height-1),new Vector2Int(src.width-1,src.height-1)})
                    Assert.Less(pixels.GetPixel(corner.x,corner.y).a,.01f,"Open corner "+corner);
                Assert.Less(pixels.GetPixel(src.width/2,src.height/2).a,.01f,"The enemy must show through the centre.");
                Assert.That(pixels.GetPixels32().Count(pixel=>pixel.a>128),Is.InRange(1,src.width*src.height/3));
                Assert.That(spark.color.g,Is.LessThan(spark.color.b));
            }
            finally{RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);Object.Destroy(pixels);}
        }
        finally{ui.Match.Attacked-=launched;ui.Match.Impacted-=hit;}
        yield return null;
    }
    [UnityTest] public IEnumerator HomeDeckAndCollectionUseCompleteDocumentedRoster()
    {
        var characters=Resources.LoadAll<MonsterPouch.Gameplay.Characters.CharacterDefinition>("MonsterPouch/Characters");
        Assert.AreEqual(characters.Length,ui.Match.Config.Units.Length);Assert.AreEqual("home",ui.MenuPage);
        Assert.IsNotNull(ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Square scenery").sprite);
        ui.OpenDecks();yield return null;Assert.AreEqual("decks",ui.MenuPage);
        for(int i=0;i<7;i++)Assert.IsNotNull(ButtonNamed("deck-slot-"+i));
        ui.OpenCharacterPicker(-1);yield return null;
        ButtonNamed("loadout-sepora").onClick.Invoke();yield return null;
        ButtonNamed("character-preview-use").onClick.Invoke();yield return null;
        yield return StartBotFromHome();
        Assert.AreEqual("sepora",ui.Match.Player.Monster.Definition.Id);
        Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);
    }
    [UnityTest] public IEnumerator HeroCardPreviewsThenBuysOnlyOneAndIconsAreImported()
    {
        foreach(string id in new[]{"brief","batalla"})
            Assert.IsNotNull(Resources.Load<Sprite>("MonsterPouch/UI/MenuItems/"+id));
        foreach(string id in new[]{"figuras","guia","sonido"})
            Assert.IsNull(Resources.Load<Sprite>("MonsterPouch/UI/MenuItems/"+id),"Retired menu art must stay outside Resources: "+id);
        Assert.IsTrue(ui.Match.StartMatch("anuik",new[]{"trimol"}));ui.Match.Player.AddCombatCoins(30);
        var hero=ui.Match.Player.Monster;ui.ShowInspection(hero,false);yield return null;
        int coins=ui.Match.Player.Coins;
        ButtonNamed("ability-1").onClick.Invoke();Assert.AreEqual(coins,ui.Match.Player.Coins);
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(t=>t.text==GameText.AbilityName(hero.Definition.Tricks[1])));
        ButtonNamed("ability-1").onClick.Invoke();yield return null;
        Assert.AreEqual(1,hero.TrickCount);Assert.AreEqual(coins-hero.Definition.Tricks[1].Cost,ui.Match.Player.Coins);
        coins=ui.Match.Player.Coins;
        ButtonNamed("ability-2").onClick.Invoke();ButtonNamed("ability-2").onClick.Invoke();
        Assert.AreEqual(1,hero.TrickCount);Assert.AreEqual(coins,ui.Match.Player.Coins);
    }
    [UnityTest] public IEnumerator IndependentBriefSelectionAndRealRerollRemainFunctional()
    {
        ui.OpenDecks();ui.OpenCharacterPicker(0);yield return null;
        ButtonNamed("loadout-hymay").onClick.Invoke();yield return null;
        ButtonNamed("character-preview-use").onClick.Invoke();yield return null;
        Assert.Contains("hymay",ui.SelectedWhelps.ToArray());
        ui.SelectDeck(1);yield return null;Assert.IsFalse(ui.SelectedWhelps.Contains("hymay"));
        ui.SelectDeck(0);yield return null;Assert.IsTrue(ui.SelectedWhelps.Contains("hymay"));
        yield return StartBotFromHome();yield return new WaitForSeconds(.5f);
        int before=ui.Match.Player.Rerolls;ButtonNamed("Reroll").onClick.Invoke();yield return new WaitForSeconds(.8f);
        Assert.AreEqual(before-1,ui.Match.Player.Rerolls);Assert.IsTrue(ui.BriefReady);
        Assert.IsFalse(Object.FindObjectsByType<Text>(FindObjectsSortMode.None).Any(t=>t.text.Contains("Mantén para")||t.text.Contains("Arrastra al tablero")));
    }
}
