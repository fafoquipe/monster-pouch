using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Temporary verification companion to the existing fixture: reuses its isolated
// account, real scene load, vertical GameView and complete restoration.
public sealed partial class AbilitySummaryCardsPlayTests
{
    [UnityTest] public IEnumerator LobbyFloStackedStatsCaptureAtTwoPortraitSizes()
    {
        GameText.SetLanguage(true);
        string dir=Path.Combine("Logs","local-validation","lobby-estadisticas-20261117");Directory.CreateDirectory(dir);
        var definition=ui.Match.Config.Get("flo");
        var owned=new MonsterPouch.Gameplay.Match.OwnedUnit(definition);
        var stats=MonsterPouch.Gameplay.Units.UnitStats.FromDefinition(definition,owned,false);
        string Number(float value)=>value.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
        var values=new[]{Number(stats.MaxHealth),Number(stats.Attack),Number(1f/stats.AttackInterval)+"/s"};
        var preview=System.AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        Rect Bounds(RectTransform item){var corners=new Vector3[4];item.GetWorldCorners(corners);return Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);}
        foreach(var size in new[]{"393x852","1080x1920"})
        {
            ui.CloseModal();preview.GetMethod("Resize").Invoke(null,new object[]{size});
            var pixels=size.Split('x');
            for(int f=0;f<180&&(Screen.width!=int.Parse(pixels[0])||Screen.height!=int.Parse(pixels[1]));f++)yield return null;
            Assert.AreEqual(size,Screen.width+"x"+Screen.height);
            ui.OpenLobbyCharacterDetails("flo");yield return null;
            var sheet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Lobby character sheet");
            var group=sheet.parent.GetComponent<CanvasGroup>();
            float deadline=Time.realtimeSinceStartup+15f;int stable=0;
            for(int frame=0;frame<180&&Time.realtimeSinceStartup<deadline;frame++)
            {if(group!=null&&group.alpha>=.999f)stable++;else stable=0;if(stable>=2)break;yield return null;}
            Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
            var texture=ScreenCapture.CaptureScreenshotAsTexture();
            try{File.WriteAllBytes(Path.Combine(dir,"flo-estadisticas-es-"+size+".png"),texture.EncodeToPNG());}finally{Object.Destroy(texture);}
            Assert.IsNotNull(group);Assert.That(group.alpha,Is.EqualTo(1).Within(.001f));
            var names=new[]{"Stat Health","Stat Damage","Stat AttackSpeed"};
            var stage=sheet.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Lobby figure stage");
            var figureBounds=Bounds(stage);
            Rect previous=default;
            for(int index=0;index<names.Length;index++)
            {
                var row=sheet.GetComponentsInChildren<RectTransform>().Single(r=>r.name==names[index]);
                Assert.IsNotNull(row.GetComponentInChildren<LobbyPictogram>(),names[index]);
                var value=row.GetComponentsInChildren<Text>().Single(t=>t.name=="Stat value");
                Assert.AreEqual(values[index],value.text.Replace(" ",""),names[index]+" must read the current balance");
                var bounds=Bounds(row);if(index>0)Assert.GreaterOrEqual(previous.yMin,bounds.yMax-.5f,"Stat rows must remain stacked without overlap");previous=bounds;
                Assert.IsFalse(bounds.Overlaps(figureBounds),names[index]+" must not overlap the figure area");
            }
        }
    }
    [UnityTest] public IEnumerator LobbyTactileRealPointerSequenceAndCharacterSheet()
    {
        string dir=Path.Combine("Logs","local-validation","lobby-tactil-20261117");
        Directory.CreateDirectory(dir);
        var log=new StringBuilder("stage,seconds,object,scaleX,scaleY,positionX,positionY\n");
        var motionLog=new StringBuilder("stage,seconds,press,scale,offset\n");
        var blurFailures=new System.Collections.Generic.List<string>();
        float start=Time.realtimeSinceStartup;
        IEnumerator Shot(string name,Transform scope)
        {
            Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
            var texture=ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(Path.Combine(dir,name+".png"),texture.EncodeToPNG()); }
            finally { Object.Destroy(texture); }
            foreach(var item in scope.GetComponentsInChildren<RectTransform>())
                log.AppendLine(System.FormattableString.Invariant($"{name},{Time.realtimeSinceStartup-start:F4},{item.name},{item.localScale.x:F5},{item.localScale.y:F5},{item.anchoredPosition.x:F3},{item.anchoredPosition.y:F3}"));
            var motion=scope.GetComponent<RetroButtonMotion>();
            if(motion!=null)
            {
                float Value(string property)=>(float)typeof(RetroButtonMotion).GetProperty(property,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(motion);
                motionLog.AppendLine(System.FormattableString.Invariant($"{name},{Time.realtimeSinceStartup-start:F4},{Value("Press"):F5},{Value("Scale"):F5},{Value("Offset"):F5}"));
            }
        }
        void CheckBlur(Transform panel)
        {
            try
            {
            var blur=panel.GetComponentsInChildren<RawImage>().Single(r=>r.name=="Fondo difuminado");
            Assert.IsTrue(blur.isActiveAndEnabled);Assert.IsFalse(blur.raycastTarget);
            var target=blur.texture as RenderTexture;
            Assert.IsNotNull(target);Assert.IsTrue(target.IsCreated());
            Assert.Less(target.width,Screen.width);Assert.Less(target.height,Screen.height);
            var group=panel.GetComponent<CanvasGroup>();Assert.IsNotNull(group);
            Assert.That(group.alpha,Is.EqualTo(1).Within(.001f));
            }
            catch(AssertionException failure){blurFailures.Add(Screen.width+"x"+Screen.height+": "+failure.Message);}
        }
        void CheckWoodIcon(Button button,string name)
        {
            var expected=Resources.Load<Sprite>("MonsterPouch/UI/BoardMenu/"+name);
            Assert.IsNotNull(expected,"Missing resource "+name);
            Assert.IsTrue(button.GetComponentsInChildren<Image>().Any(image=>image.sprite==expected),button.name+" must show "+name);
        }
        IEnumerator WaitForFrost(Transform panel)
        {
            // Capture starts at EndOfFrame; a slow editor can spend the fixed
            // realtime delay inside that very frame. Wait for rendered readiness.
            float deadline=Time.realtimeSinceStartup+15f;
            int stable=0;
            for(int frame=0;frame<180&&Time.realtimeSinceStartup<deadline;frame++)
            {
                var group=panel.GetComponent<CanvasGroup>();
                var image=panel.GetComponentsInChildren<RawImage>().FirstOrDefault(r=>r.name=="Fondo difuminado");
                if(group!=null&&group.alpha>=.999f&&image!=null&&image.texture is RenderTexture target&&target.IsCreated())stable++;else stable=0;
                if(stable>=2)yield break;
                yield return null;
            }
        }
        ui.CloseModal();ui.Match.Menu();ui.OpenHome();yield return new WaitForSecondsRealtime(.6f);
        var play=ui.CanvasRoot.GetComponentsInChildren<Button>().SingleOrDefault(b=>b.name=="BATALLA");
        Assert.IsNotNull(play,"An established account must show the real Jugar button");
        CheckWoodIcon(play,"bot-madera");
        var rect=(RectTransform)play.transform;
        var at=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
        var pointer=new PointerEventData(EventSystem.current){position=at,button=PointerEventData.InputButton.Left,pointerId=-1};
        Assert.IsTrue(play.interactable);
        yield return Shot("01-lobby-reposo-393x852",rect);
        ExecuteEvents.Execute(play.gameObject,pointer,ExecuteEvents.pointerDownHandler);
        yield return new WaitForSecondsRealtime(.06f);yield return Shot("02-jugar-presion-060ms",rect);
        yield return new WaitForSecondsRealtime(.10f);yield return Shot("03-jugar-presion-160ms",rect);
        ExecuteEvents.Execute(play.gameObject,pointer,ExecuteEvents.pointerUpHandler);
        yield return new WaitForSecondsRealtime(.06f);yield return Shot("04-jugar-retorno-060ms",rect);
        yield return new WaitForSecondsRealtime(.25f);yield return Shot("05-jugar-retorno-310ms",rect);
        Assert.That(rect.localScale.x,Is.EqualTo(1).Within(.01f));
        Assert.That(rect.localScale.y,Is.EqualTo(1).Within(.01f));
        File.WriteAllText(Path.Combine(dir,"jugar-transformaciones.csv"),log.ToString());
        ui.OpenLobbyCharacterDetails("flo");yield return new WaitForSecondsRealtime(.4f);
        var sheet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Lobby character sheet");
        yield return WaitForFrost(sheet.parent);
        CheckBlur(sheet.parent);
        yield return Shot("06-ficha-basico-393x852",sheet);
        sheet.GetComponentsInChildren<Button>().Single(b=>b.name=="lobby-skill-0").onClick.Invoke();
        yield return new WaitForSecondsRealtime(.2f);yield return Shot("07-ficha-trick-393x852",sheet);
        var preview=System.AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        ui.CloseModal();preview.GetMethod("Resize").Invoke(null,new object[]{"1080x1920"});
        for(int i=0;i<120&&(Screen.width!=1080||Screen.height!=1920);i++)yield return null;
        Assert.AreEqual(new Vector2Int(1080,1920),new Vector2Int(Screen.width,Screen.height));
        ui.OpenHome();yield return new WaitForSecondsRealtime(.5f);yield return Shot("08-lobby-1080x1920",ui.CanvasRoot);
        ui.ShowBattleModes();yield return new WaitForSecondsRealtime(.4f);
        var modes=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Battle modes");
        yield return WaitForFrost(modes);
        CheckBlur(modes);
        foreach(var mode in new[]{new[]{"duel","duelo-madera"},new[]{"bot","bot-madera"},new[]{"friend","amistosa-madera"}})
        {
            var button=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="mode-"+mode[0]);
            CheckWoodIcon(button,mode[1]);
        }
        yield return Shot("10-modos-1080x1920",ui.CanvasRoot);
        ui.CloseModal();yield return null;
        ui.OpenLobbyCharacterDetails("flo");yield return new WaitForSecondsRealtime(.4f);
        sheet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Lobby character sheet");
        yield return WaitForFrost(sheet.parent);
        CheckBlur(sheet.parent);
        yield return Shot("09-ficha-1080x1920",sheet);
        File.WriteAllText(Path.Combine(dir,"pointer-sequence.csv"),log.ToString());
        File.WriteAllText(Path.Combine(dir,"jugar-motion.csv"),motionLog.ToString());
        File.WriteAllText(Path.Combine(dir,"blur-diagnostico.txt"),blurFailures.Count==0?"Ready: reduced RenderTexture created, raycast disabled, modal alpha 1.":string.Join("\n",blurFailures));
        File.WriteAllText(Path.Combine(dir,"METODO.txt"),"Real Unity scene, isolated existing test account, native GameView PNGs. Jugar receives Unity EventSystem pointerDown and pointerUp; no pointerClick is dispatched, so this sequence records visual pressure and return without entering matchmaking. Frames are full native renders at fixed framing. This is simulated pointer input in Unity, not an Android hardware test.\n");
        Assert.IsEmpty(blurFailures,string.Join("\n",blurFailures));
    }
}
