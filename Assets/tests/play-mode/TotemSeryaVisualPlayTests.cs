using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Isolated combat fixture: no LocalGameUI, player profile, network, or saved scene.
public sealed class TotemSeryaVisualPlayTests
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    GameObject root;MatchController match;CombatStatusEffects fx;Camera camera;
    object Call(string method,params object[] args)=>typeof(CombatStatusEffects).GetMethod(method,Private).Invoke(fx,args);
    object[] Active(string kind)=>((IEnumerable)typeof(CombatStatusEffects).GetField("active",Private).GetValue(fx)).Cast<object>()
        .Where(e=>(string)e.GetType().GetField("Kind").GetValue(e)==kind).ToArray();
    static T Field<T>(object o,string name)=>(T)o.GetType().GetField(name).GetValue(o);
    void Begin(string hero)
    {
        root=new GameObject("totem-serya-isolated-qa");
        var board=root.AddComponent<BoardManager>();board.BuildBoard();
        var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,new Vector2(1,-1),Vector2.zero);
        match=root.AddComponent<MatchController>();match.enabled=false;
        var catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");
        match.Configure(catalogue,board,mapper);
        Assert.IsTrue(match.StartMatch(hero,new[]{"flo","atori"},412));
        var offer=match.Player.Offers[0];
        Assert.IsTrue(match.BuyAndPlace(0,offer.Token,board.GetCell(1,7)),match.Notice);
        match.Ready();
        Assert.AreEqual(MatchPhase.Combat,match.Phase);
        foreach(var pair in match.Actors)
        {
            var view=pair.Value.gameObject.AddComponent<UnitPresentation>();
            var art=catalogue.Characters.First(c=>c.Id==pair.Key.Definition.Id).Visuals;
            view.Configure(pair.Value,mapper,art);view.SnapToCell();
        }
        var cameraGo=new GameObject("qa camera");cameraGo.transform.SetParent(root.transform);
        camera=cameraGo.AddComponent<Camera>();camera.orthographic=true;camera.orthographicSize=6;
        camera.transform.position=new Vector3(2.5f,-4.5f,-10);camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.07f,.12f,.14f);
        var canvasGo=new GameObject("qa canvas",typeof(RectTransform),typeof(Canvas));canvasGo.transform.SetParent(root.transform);
        canvasGo.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        fx=root.AddComponent<CombatStatusEffects>();fx.Configure(match,(RectTransform)canvasGo.transform,camera);
        match.Pause(true);
    }
    [UnityTearDown]public IEnumerator Cleanup()
    {if(match!=null)match.Menu();if(root!=null)Object.Destroy(root);yield return null;}
    IEnumerator Capture(string name)
    {
        Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
        var image=ScreenCapture.CaptureScreenshotAsTexture();
        string dir=Path.GetFullPath("Logs/local-validation/totem-serya-20261202");Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir,name+".png"),image.EncodeToPNG());Object.Destroy(image);
    }
    [UnityTest]public IEnumerator TotemRisesBurstsFadesAndReleasesWithoutChangingHealth()
    {
        Begin("anuik");yield return null;yield return null;
        var unit=match.Actors[match.Player.Monster];int health=unit.CurrentHealth;
        Call("SharedRevived",unit);Call("SharedRevived",unit);
        Assert.AreEqual(1,Active("totem-arrival").Length,"Repeated presentation callback must share one effect.");
        var effect=Active("totem-arrival").Single();
        float previousRise=-1;
        foreach(float progress in new[]{.08f,.18f,.34f,.60f,.85f,.99f})
        {
            float age=progress*TotemRevivalGraphic.Duration;
            effect.GetType().GetField("Age").SetValue(effect,age);Call("Draw",effect);
            var idol=Field<Image>(effect,"Dome");Assert.IsTrue(idol.enabled);Assert.IsNotNull(idol.sprite);
            Assert.AreEqual("totem-revival",idol.sprite.name);
            Assert.GreaterOrEqual(idol.rectTransform.anchoredPosition.y,previousRise);previousRise=idol.rectTransform.anchoredPosition.y;
            Assert.NotNull(Field<TotemRevivalGraphic>(effect,"TotemBurst"));
            Assert.That(Vector2.Distance(Field<TotemRevivalGraphic>(effect,"TotemBurst").rectTransform.anchoredPosition,idol.rectTransform.anchoredPosition),Is.LessThan(.001f),"Particles and flash originate at the visible totem.");
            if(age>=TotemRevivalGraphic.EmissionStart&&age<=TotemRevivalGraphic.EmissionEnd)
            {
                var pose=TotemRevivalGraphic.Idol(age);
                Assert.That(pose.Rise,Is.EqualTo(.92f).Within(.0001f));Assert.AreEqual(1,pose.Alpha);
            }
            if(progress>.98f)Assert.Less(idol.color.a,.01f);
            yield return Capture("totem-"+Mathf.RoundToInt(age*1000).ToString("0000"));
        }
        Assert.AreEqual(health,unit.CurrentHealth);
        Call("LateUpdate");Assert.AreEqual(.99f*TotemRevivalGraphic.Duration,Field<float>(effect,"Age"),"Pause holds presentation age.");
        unit.ResetForCombat();Call("LateUpdate");
        Assert.IsEmpty(Active("totem-arrival"),"Reset retires the effect even during pause.");
        match.Pause(false);Call("LateUpdate");
        Call("SharedRevived",unit);match.Menu();Call("LateUpdate");Assert.AreEqual(0,fx.ActiveEffectCount);
    }
    [UnityTest]public IEnumerator SeryaSignalTracksRealBuffAndDisappearsAtExpiry()
    {
        Begin("serya");yield return null;yield return null;
        var caster=match.Actors[match.Player.Monster];var sim=match.Simulation;
        var actors=((IEnumerable)typeof(CombatSimulation).GetField("actors",Private).GetValue(sim)).Cast<object>().ToArray();
        foreach(var a in actors){a.GetType().GetField("NextMove").SetValue(a,99999);a.GetType().GetField("NextAttack").SetValue(a,99999);}
        var clock=actors.Single(a=>Field<BattleUnit>(a,"Unit")==caster);
        Assert.IsEmpty(Active("fire-imbue"));
        typeof(CombatSimulation).GetMethod("SeryaShareFlame",Private).Invoke(sim,new[]{clock});Call("LateUpdate");
        var recipients=match.Actors.Values.Where(sim.HasSeryaSharedFlame).ToArray();Assert.IsNotEmpty(recipients);
        Assert.IsTrue(recipients.Any(u=>u!=caster),"At least one ally must visibly retain Serya's benefit.");
        Assert.AreEqual(recipients.Length,Active("fire-imbue").Length);
        foreach(var effect in Active("fire-imbue"))
        {
            var images=Field<Image[]>(effect,"Sparks");Assert.AreEqual(6,images.Count(i=>i.enabled&&i.sprite!=null&&i.color.a>.8f));
            Assert.Greater(images[0].rectTransform.sizeDelta.y,10,"Signal must be readable at battle scale.");
        }
        yield return Capture("serya-active");
        int created=fx.CreatedEffectCount;Call("LateUpdate");Call("LateUpdate");Assert.AreEqual(created,fx.CreatedEffectCount);
        sim.Step(2);Call("LateUpdate");Assert.IsNotEmpty(Active("fire-imbue"));yield return Capture("serya-held");
        sim.Step(5);Call("LateUpdate");Assert.IsEmpty(Active("fire-imbue"));yield return Capture("serya-expired");
        match.Menu();Call("LateUpdate");Assert.AreEqual(0,fx.ActiveEffectCount);
    }
}
