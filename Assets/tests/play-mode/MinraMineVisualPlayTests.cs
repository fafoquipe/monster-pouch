using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class MinraMineVisualPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    [UnityTest] public IEnumerator RedMineUsesActualLedgerAndOnePausedMartioExplosionWithoutExtraDamage()
    {
        var root=new GameObject("Minra mine visual fixture");
        CombatSimulation sim=null;RenderTexture target=null;Texture2D read=null;Sprite fixtureSprite=null;
        var previous=RenderTexture.active;
        try
        {
            GameObject Make(string name,params Type[] types){var go=new GameObject(name,types);go.transform.SetParent(root.transform,false);go.layer=31;return go;}
            var board=Make("board").AddComponent<BoardManager>();board.BuildBoard();
            var mapper=Make("mapper").AddComponent<BoardWorldMapper>();mapper.Configure(board,null,Vector2.one,new Vector2(-2,-4));
            var asset=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/la-minera/Character");Assert.NotNull(asset);
            var def=asset.CreateRuntimeDefinition();def.PassiveAbility.Parameters=new[]{new AbilityParameter{Key="distance",Value=0}};
            BattleUnit Spawn(string id,BoardSide side,int x,int y,UnitStats stats)
            {var u=Make(id).AddComponent<WhelpUnit>();u.Initialize(id,side,stats);typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(u,true);Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
            var source=Spawn("minra",BoardSide.Blue,2,6,UnitStats.FromDefinition(def));
            Spawn("ally",BoardSide.Blue,4,6,new UnitStats(100,0));
            var enemy=Spawn("enemy",BoardSide.Red,2,4,new UnitStats(100,0));
            sim=new CombatSimulation(board,12,0);sim.Begin(root.GetComponentsInChildren<BattleUnit>());
            var match=Make("match").AddComponent<MatchController>();match.enabled=false;
            foreach(var pair in new[]{("Board",(object)board),("Mapper",mapper),("Simulation",sim),("Phase",MatchPhase.Combat),("Paused",true)})
                typeof(MatchController).GetProperty(pair.Item1).SetValue(match,pair.Item2);
            var camera=Make("native mine camera").AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;
            camera.orthographicSize=2.1f;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.12f,.18f,.21f,1);camera.cullingMask=1<<31;
            camera.transform.position=mapper.GetWorldPosition(enemy.CurrentCell)+new Vector3(0,0,-10);
            target=new RenderTexture(512,512,24);target.Create();camera.targetTexture=target;
            var unlit=Resources.Load<Material>("MonsterPouch/UnitSpriteMaterial");Assert.NotNull(unlit);
            fixtureSprite=Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,1,1),Vector2.one*.5f,1);
            SpriteRenderer GroundQuad(string name,int order,Color color,Vector2 size)
            {
                var quad=Make(name).AddComponent<SpriteRenderer>();quad.sprite=fixtureSprite;quad.sharedMaterial=unlit;
                quad.sortingOrder=order;quad.color=color;quad.transform.position=mapper.GetWorldPosition(enemy.CurrentCell);
                quad.transform.localScale=new Vector3(size.x,size.y,1);return quad;
            }
            // Prove ordering in the same native capture, including an opaque board floor.
            var floor=GroundQuad("board surface fixture",18,new Color(.15f,.35f,.18f),Vector2.one*2);
            var canvas=Make("mine canvas",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
            // Production effects are on the UI overlay, above the world board.
            canvas.sortingOrder=100;
            var effects=Make("production effects").AddComponent<DocumentedBattleEffects>();
            effects.Configure(match,(RectTransform)canvas.transform,camera,new ProjectileVisualRegistry(new[]{asset}));
            sim.AreaEffect+=(unit,id,cells)=>typeof(DocumentedBattleEffects).GetMethod("GeotharArea",Hidden).Invoke(effects,new object[]{unit,id,cells});
            var actor=((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>()
                .Single(x=>(BattleUnit)x.GetType().GetField("Unit").GetValue(x)==source);
            void Plant(BoardCell cell)=>typeof(CombatSimulation).GetMethod("PlantMineraMine",Hidden).Invoke(sim,new[]{actor,cell});
            Image Find(string name)=>canvas.GetComponentsInChildren<Image>().Single(i=>i.name==name);
            void Pause(bool value)=>typeof(MatchController).GetProperty("Paused").SetValue(match,value);
            string folder=Path.GetFullPath("Logs/local-validation/minra-mine-20261124");Directory.CreateDirectory(folder);
            read=new Texture2D(512,512,TextureFormat.RGBA32,false);
            Color[] Capture(string name)
            {
                foreach(var item in canvas.GetComponentsInChildren<Transform>())item.gameObject.layer=31;
                Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;
                read.ReadPixels(new Rect(0,0,512,512),0,0);read.Apply();
                File.WriteAllBytes(Path.Combine(folder,name+".png"),read.EncodeToPNG());return read.GetPixels();
            }
            var empty=Capture("empty");
            Plant(enemy.CurrentCell);Plant(enemy.CurrentCell);yield return null;
            var mine=root.GetComponentsInChildren<SpriteRenderer>().Single(r=>r.name=="minera-planted-mine");
            Assert.NotNull(mine.sprite);
            File.WriteAllText(Path.Combine(folder,"material.txt"),"shared="+unlit.shader.name+"; mine="+mine.sharedMaterial.shader.name);
            Assert.AreEqual("Sprites/Default",mine.sharedMaterial.shader.name,"A ground mine must retain its textured red artwork without scene lights.");
            Assert.AreEqual(source.gameObject.layer,mine.gameObject.layer);
            Assert.AreEqual(floor.sortingLayerID,mine.sortingLayerID);
            Assert.AreEqual(19,mine.sortingOrder);
            Assert.Less(mine.sortingOrder,UnitPresentation.BodySortingOrder(mapper.GetWorldPosition(enemy.CurrentCell).y));
            Assert.AreEqual(.70f*Mathf.Abs(mapper.CellSize.x),mine.bounds.size.x,.01f);
            Assert.AreEqual(.50f*Mathf.Abs(mapper.CellSize.y),mine.bounds.size.y,.01f);
            Assert.AreEqual(1,root.GetComponentsInChildren<SpriteRenderer>().Count(i=>i.name=="minera-planted-mine"));
            var pixels=Capture("red-mine");
            int Red(Color[] colors)=>colors.Count(c=>c.r>c.g*1.5f&&c.r>c.b*1.4f&&c.r>.3f);
            Assert.Greater(Red(pixels)-Red(empty),120,"The smaller ground mine remains legible in the native rendering.");
            var body=GroundQuad("opaque body fixture",20,Color.blue,Vector2.one);
            Assert.AreEqual(mine.sortingLayerID,body.sortingLayerID);
            var covered=Capture("mine-under-body");
            Assert.AreEqual(0,Red(covered)-Red(empty),"A body drawn above the floor must occlude the planted mine.");
            body.gameObject.SetActive(false);
            Assert.Greater(Red(Capture("mine-uncovered"))-Red(empty),120,"Removing the body must reveal the same smaller mine above the board.");
            var ground=(Vector2)camera.WorldToScreenPoint(mapper.GetWorldPosition(enemy.CurrentCell));
            Assert.Less(Vector2.Distance(ground,camera.WorldToScreenPoint(mine.bounds.center)),1.1f);
            int before=enemy.CurrentHealth;sim.Step(.4f);yield return null;
            Assert.IsFalse(sim.HasActiveMineraMine(source,enemy.CurrentCell));
            Assert.AreEqual(5,before-enemy.CurrentHealth);
            Assert.AreEqual(0,root.GetComponentsInChildren<SpriteRenderer>().Count(i=>i.name=="minera-planted-mine"));
            Assert.AreEqual(1,canvas.GetComponentsInChildren<RectTransform>().Count(r=>r.name=="minra-mine-explosion"));
            var wave=Find("martio-shockwave");var core=Find("martio-fiery-core");
            var martio=Resources.Load<MartioVisualAssets>("MonsterPouch/Martio/MartioVisualAssets");
            Assert.Contains(wave.sprite,martio.MarsShockwave);Assert.Contains(core.sprite,martio.Mars.Impact);
            Capture("explosion-start");
            var size=wave.rectTransform.sizeDelta;var frame=wave.sprite;
            yield return new WaitForSecondsRealtime(.12f);
            Assert.AreEqual(size,wave.rectTransform.sizeDelta);Assert.AreSame(frame,wave.sprite);
            Pause(false);yield return new WaitForSecondsRealtime(.12f);Pause(true);yield return null;
            Assert.Greater(wave.rectTransform.sizeDelta.x,size.x*1.5f);
            var blast=Capture("explosion-open");
            Assert.Greater(Red(blast),100,"Imported Martio explosion must render.");
            int hp=enemy.CurrentHealth;Pause(false);yield return new WaitForSecondsRealtime(.7f);
            Assert.AreEqual(hp,enemy.CurrentHealth,"Visual playback must never apply damage.");
            Assert.IsFalse(canvas.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="minra-mine-explosion"));
            Pause(true);Plant(board.GetCell(0,5));yield return null;
            var survivingMine=root.GetComponentsInChildren<SpriteRenderer>().Single(r=>r.name=="minera-planted-mine");
            source.ApplyDamage(10000);yield return null;
            Assert.IsTrue(survivingMine!=null&&survivingMine.gameObject.activeInHierarchy,"The mine survives caster death.");
            sim.Stop();yield return null;yield return null;
            Assert.IsFalse(root.GetComponentsInChildren<SpriteRenderer>().Any(i=>i.name=="minera-planted-mine"));
        }
        finally
        {
            sim?.Stop();Object.DestroyImmediate(root);RenderTexture.active=previous;
            if(read!=null)Object.DestroyImmediate(read);if(target!=null){target.Release();Object.DestroyImmediate(target);}
            if(fixtureSprite!=null)Object.DestroyImmediate(fixtureSprite);
        }
    }
}
