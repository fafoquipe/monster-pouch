using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class BattleAccentPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    LocalGameUI ui;
    MatchController m;
    BattleUnit source,ally,enemy;
    CombatSimulation Sim=>m.Simulation;
    BattleAccentGraphic[] Live(BattleAccentGraphic.Style kind)=>ui.CanvasRoot.GetComponentsInChildren<BattleAccentGraphic>()
        .Where(g=>g.isActiveAndEnabled && g.Motif==kind).ToArray();
    object Clock(BattleUnit unit)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(Sim))
        .Cast<object>().Single(c=>(BattleUnit)c.GetType().GetField("Unit").GetValue(c)==unit);
    object Call(string method,params object[] args)=>typeof(CombatSimulation).GetMethod(method,Hidden).Invoke(Sim,args);
    static void Capture(string name)
    {
        string folder=System.Environment.GetEnvironmentVariable("MOE_ACCENT_CAPTURES");
        if(string.IsNullOrEmpty(folder))return;
        Directory.CreateDirectory(folder);ScreenCapture.CaptureScreenshot(Path.Combine(folder,name+".png"));
    }
    [UnitySetUp] public IEnumerator Setup()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();m=ui.Match;m.enabled=false;
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(m!=null){m.Pause(false);m.Menu();m.enabled=true;}
        yield return null;
    }
    IEnumerator StartArena(string id,bool third=false,bool tree=false)
    {
        if(tree)ui.VerifiedCharacterSkinForActor=(unit,key)=>key=="flo"?CharacterSkinCatalog.Find("floru-christmas-tree"):null;
        Assert.IsTrue(m.StartMatch("anuik",new[]{id},12394,"naturalis","naturalis"),m.Notice);
        var owned=new OwnedUnit(m.Config.Get(id));
        owned.Tricks[2]=third;
        typeof(OwnedUnit).GetProperty("Location").SetValue(owned,UnitLocation.Field);
        typeof(OwnedUnit).GetProperty("Deployment").SetValue(owned,new Vector2Int(1,7));
        ((Dictionary<string,OwnedUnit>)typeof(PouchState).GetField("owned",Hidden).GetValue(m.Player))[id]=owned;
        m.Ready();Assert.AreEqual(MatchPhase.Combat,m.Phase);
        float deadline=Time.realtimeSinceStartup+20;
        while((ui.AreRoundArrivalsInProgress||ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking) &&
            Time.realtimeSinceStartup<deadline)yield return null;
        source=m.Actors[owned];ally=m.Actors[m.Player.Monster];enemy=m.Actors[m.Bot.Monster];
        foreach(var unit in m.Actors.Values)
        {
            var c=Clock(unit);
            c.GetType().GetField("NextAttack").SetValue(c,9999);
            c.GetType().GetField("NextMove").SetValue(c,9999);
        }
        Sim.Step(m.Config.OpeningAbilityWindowSeconds+.1f);
        yield return null;yield return null;
    }
    void Cast()
    {
        source.AddEnergy(source.BaseStats.EnergyMax);
        Assert.IsTrue((bool)Call("TryEnergyAbility",Clock(source),enemy,false));
    }

    [UnityTest] public IEnumerator MikoGuardShowsABananaThenRestoresOtherShields()
    {
        yield return StartArena("miko",true);
        Call("ApplyFishShield",Clock(source),source,20,30);
        yield return null;yield return null;
        Assert.AreEqual(20,source.FishShield);
        Assert.IsEmpty(Live(BattleAccentGraphic.Style.Fish));
        Sim.Step(.25f);yield return null;yield return null;
        var peel=Live(BattleAccentGraphic.Style.Banana).Single();
        Canvas.ForceUpdateCanvases();
        Assert.Greater(peel.canvasRenderer.GetMesh().vertexCount,150);
        Assert.IsFalse(peel.raycastTarget);
        Capture("miko-guard");
        yield return null;
        typeof(BattleUnit).GetMethod("AbsorbShield",Hidden).Invoke(source,new object[]{3,null});
        yield return null;yield return null;
        Assert.AreEqual(17,source.FishShield);
        Assert.Greater(peel.Impact,0);
        Sim.Step(3.2f);yield return null;yield return null;
        Assert.AreEqual(0,source.FishShield);
        Assert.IsEmpty(Live(BattleAccentGraphic.Style.Banana));
        Assert.IsEmpty(Live(BattleAccentGraphic.Style.Fish));
    }

    [UnityTest] public IEnumerator FishOverExistingShieldFormsOnceAndRefreshesInPlace()
    {
        yield return StartArena("suki");
        typeof(BattleUnit).GetMethod("AddShield",Hidden).Invoke(source,new object[]{6,int.MaxValue});
        yield return null;Sim.Step(.45f);yield return null;yield return null;
        Assert.IsEmpty(Live(BattleAccentGraphic.Style.Fish));
        Call("LaunchFishShields",Clock(source));yield return null;yield return null;
        var original=Live(BattleAccentGraphic.Style.Fish).Single();
        Assert.AreEqual(0f,original.Age,.001f);
        Assert.AreEqual(0f,original.Impact);
        Sim.Step(.43f);yield return null;yield return null;
        Assert.Greater(original.Age,.4f);
        int points=source.FishShield;
        Call("LaunchFishShields",Clock(source));yield return null;yield return null;
        Assert.IsTrue(Live(BattleAccentGraphic.Style.Fish).Contains(original));
        Assert.Greater(original.Age,.4f,"Refresh must not replay the formation.");
        Assert.AreEqual(points,source.FishShield);
        Sim.Step(1.1f);yield return null;yield return null;
        Assert.AreEqual(2,Live(BattleAccentGraphic.Style.Fish).Length);
        Sim.Step(4);yield return null;yield return null;
        Assert.IsEmpty(Live(BattleAccentGraphic.Style.Fish));
        Assert.AreEqual(6,source.Shield);
    }

    [UnityTest] public IEnumerator FishCageFollowsDeliveryThenFlexesOnDamageAndExpires()
    {
        string folder=System.Environment.GetEnvironmentVariable("MOE_RIB_REEL");
        bool render=!string.IsNullOrEmpty(folder);
        int previous=Time.captureFramerate;
        var view=new InteractionCaptureGameView();
        Texture2D crop=null;
        try
        {
            if(render)
            {
                Directory.CreateDirectory(folder);yield return view.Open(1080,1920);
            }
            yield return StartArena("suki");
            if(render)
            {
                Time.captureFramerate=30;
                crop=new Texture2D(440,448,TextureFormat.RGB24,false);
                yield return null;yield return null;
            }
            bool sawImpact=false;
            Rect frame=default;
            for(int i=0;i<133;i++)
            {
                if(i==7)Call("LaunchFishShields",Clock(source));
                if(i==51||i==76)
                {
                    var target=i==51?source:ally;
                    Assert.Greater(target.FishShield,2);
                    typeof(BattleUnit).GetMethod("AbsorbShield",Hidden).Invoke(target,new object[]{2,null});
                }
                Sim.Step(1f/30f);
                if(render)view.RepaintForCapture();
                yield return new WaitForEndOfFrame();
                if(i==13)Assert.AreEqual(1,Live(BattleAccentGraphic.Style.Fish).Length);
                if(i==45)
                {
                    var guards=Live(BattleAccentGraphic.Style.Fish);
                    Assert.AreEqual(2,guards.Length);
                    foreach(var guard in guards)
                    {
                        var count=guard.canvasRenderer.GetMesh().vertexCount;
                        Assert.That(count,Is.InRange(300,760));
                        Assert.IsFalse(guard.raycastTarget);
                    }
                }
                if(i==51||i==52)sawImpact|=Live(BattleAccentGraphic.Style.Fish).Count(g=>g.Impact>.5f)==1;
                if(!render)continue;
                if(i==0)
                {
                    Vector3 center=(source.transform.position+ally.transform.position)*.5f;
                    Vector3 screen=ui.GameCamera.WorldToScreenPoint(center+Vector3.up*Mathf.Abs(m.Mapper.CellSize.y)*.48f);
                    frame=new Rect(Mathf.Clamp(Mathf.Round(screen.x)-220,0,Screen.width-440),
                        Mathf.Clamp(Mathf.Round(screen.y)-188,0,Screen.height-448),440,448);
                }
                crop.ReadPixels(frame,0,0,false);
                File.WriteAllBytes(Path.Combine(folder,"suka-"+i.ToString("D3")+".png"),crop.EncodeToPNG());
                if(i==46)Capture("suka-costillas");
            }
            Assert.IsTrue(sawImpact);Assert.IsEmpty(Live(BattleAccentGraphic.Style.Fish));
        }
        finally
        {
            if(render){Time.captureFramerate=previous;view.RestoreSelection();}
            if(crop!=null)Object.Destroy(crop);
        }
        if(render)yield return view.WaitForRestoration();
    }

    [UnityTest] public IEnumerator FishTracksRecipientsPartialDamagePauseBreakExpiryAndOtherLayers()
    {
        yield return StartArena("suki");
        Call("LaunchFishShields",Clock(source));yield return null;yield return null;
        Assert.AreEqual(1,Live(BattleAccentGraphic.Style.Fish).Length);
        Sim.Step(.9f);yield return null;yield return null;
        var fish=Live(BattleAccentGraphic.Style.Fish);
        Assert.AreEqual(2,fish.Length);Assert.IsTrue(fish.All(g=>!g.raycastTarget && g.rectTransform.rect.width>0));
        Sim.Step(.4f);yield return null;yield return null;
        Capture("suka");yield return null;yield return null;
        m.Pause(true);float age=fish[0].Age;yield return null;yield return null;
        Assert.AreEqual(age,fish[0].Age);m.Pause(false);
        int points=ally.FishShield;Assert.Greater(points,1);
        typeof(BattleUnit).GetMethod("AddShield",Hidden).Invoke(ally,new object[]{6,int.MaxValue});
        typeof(BattleUnit).GetMethod("AbsorbShield",Hidden).Invoke(ally,new object[]{1,null});
        yield return null;yield return null;Assert.AreEqual(2,Live(BattleAccentGraphic.Style.Fish).Length);
        var hit=Live(BattleAccentGraphic.Style.Fish).Single(g=>g.Impact>.95f);
        Assert.IsTrue(fish.Contains(hit),"A simultaneous generic shield must not mask the fish impact or replace the view.");
        m.Pause(true);float frozen=hit.Impact;yield return null;yield return null;
        Assert.AreEqual(frozen,hit.Impact);m.Pause(false);
        Sim.Step(.21f);yield return null;yield return null;
        Assert.AreEqual(0f,hit.Impact);
        typeof(BattleUnit).GetMethod("AbsorbShield",Hidden).Invoke(ally,new object[]{points-1,null});
        yield return null;yield return null;
        Assert.AreEqual(6,ally.Shield);Assert.AreEqual(0,ally.FishShield);
        Assert.AreEqual(1,Live(BattleAccentGraphic.Style.Fish).Length);
        Sim.Step(4);yield return null;yield return null;Assert.IsEmpty(Live(BattleAccentGraphic.Style.Fish));
    }

    IEnumerator Flower(bool protectedFlower,bool tree)
    {
        yield return StartArena("flo",protectedFlower,tree);Cast();Sim.Step(.7f);
        yield return null;yield return null;
        var plant=m.Actors.Values.Single(u=>u.BaseStats.DefinitionId=="flower");
        Assert.IsTrue(plant.IsAlive);
        if(tree)Assert.AreSame(CharacterSkinCatalog.Find("floru-christmas-tree"),plant.GetComponent<CharacterSkinBinding>().Skin);
        var shields=Live(BattleAccentGraphic.Style.Daisy);
        Assert.AreEqual(protectedFlower?1:0,shields.Length);
        if(!protectedFlower)yield break;
        Assert.IsFalse(shields[0].raycastTarget);Sim.Step(.25f);yield return null;yield return null;
        Capture(tree?"floru-tree":"floru");yield return null;yield return null;
        Sim.Step(1.1f);yield return null;yield return null;Assert.AreEqual(1,Live(BattleAccentGraphic.Style.Daisy).Length);
        Sim.Step(.65f);yield return null;yield return null;
        Assert.IsTrue(plant.IsAlive);Assert.IsEmpty(Live(BattleAccentGraphic.Style.Daisy));
    }
    [UnityTest] public IEnumerator ProtectedDaisy()=>Flower(true,false);
    [UnityTest] public IEnumerator ProtectedTree()=>Flower(true,true);
    [UnityTest] public IEnumerator UnprotectedFlower()=>Flower(false,false);

    [UnityTest] public IEnumerator OnlyDamagedBarrelBurstsOnceAtActualCellAndPauses()
    {
        yield return StartArena("jazar");
        var hits=new List<BoardCell>();m.JazzyBarrelDetonated+=(cell,wide)=>hits.Add(cell);
        Cast();Sim.Step(1.1f);yield return null;yield return null;
        var barrel=m.Actors.Values.Single(u=>u.BaseStats.DefinitionId=="toxic-barrel");
        Assert.IsFalse(barrel.IsFlying);var origin=barrel.CurrentCell;
        Assert.IsEmpty(hits);Assert.IsEmpty(Live(BattleAccentGraphic.Style.Barrel));
        barrel.ApplyDamage(1);Sim.Step(.1f);m.Pause(true);yield return null;
        Assert.AreSame(origin,hits.Single());
        var burst=Live(BattleAccentGraphic.Style.Barrel).Single();
        Assert.IsFalse(burst.raycastTarget);float initial=burst.Age;
        yield return null;yield return null;Assert.AreEqual(initial,burst.Age);
        m.Pause(false);
        while(burst!=null && burst.Age<.075f)yield return null;
        Assert.IsTrue(burst!=null);Capture("jazzy");yield return null;
        yield return new WaitForSeconds(.58f);
        Assert.IsEmpty(Live(BattleAccentGraphic.Style.Barrel));Assert.AreEqual(1,hits.Count);
    }
}
