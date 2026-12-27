using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Isolated native render of the same registered producer playback used by the editor.
// No scene changes, combat actors, profiles, balance edits or saved assets.
public sealed class OriginalProjectileNativeReview
{
    [Serializable] public sealed class Row
    {
        public string character, source, variant, renderer, sprite, asset;
        public string[] layerAssets;
        public int page;
        public bool keptNidra;
    }
    [Serializable] public sealed class Report { public Row[] rows; public int pages; public bool ownersUnchanged; }
    const int Width=1000, Height=1400, PerPage=11;
    static IEnumerable<(CharacterDefinition character,Object owner,string source,ProjectileVisualSlot slot)> Slots()
    {
        foreach(var c in Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").Characters)
        {
            foreach(var s in c.Attack?.ProjectileVisuals??Array.Empty<ProjectileVisualSlot>())yield return(c,c.Attack,"basic",s);
            foreach(var s in c.Ability?.ProjectileVisuals??Array.Empty<ProjectileVisualSlot>())yield return(c,c.Ability,"ability",s);
            for(int i=0;i<(c.Upgrades?.Length??0);i++)
                foreach(var s in c.Upgrades[i]?.ProjectileVisuals??Array.Empty<ProjectileVisualSlot>())yield return(c,c.Upgrades[i],"upgrade"+(i+1),s);
        }
    }
    static RectTransform Rect(Transform parent,string name,float x,float y,float width,float height)
    {
        var go=new GameObject(name,typeof(RectTransform)){layer=31};go.transform.SetParent(parent,false);
        var rt=go.GetComponent<RectTransform>();rt.anchorMin=rt.anchorMax=new Vector2(0,1);rt.pivot=new Vector2(0,1);
        rt.anchoredPosition=new Vector2(x,-y);rt.sizeDelta=new Vector2(width,height);return rt;
    }
    static void Label(Transform parent,string value,float x,float y,float width,int size,Color color)
    {
        var t=Rect(parent,value,x,y,width,36).gameObject.AddComponent<Text>();
        t.font=Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold")??Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.text=value;t.fontSize=size;t.color=color;t.alignment=TextAnchor.MiddleLeft;t.raycastTarget=false;
    }
    [Test] public void CaptureEveryRegisteredFlightWithNidraRetained()
    {
        var slots=Slots().ToArray();Assert.That(slots.Length,Is.GreaterThanOrEqualTo(23));
        var rows=new List<Row>();var old=RenderTexture.active;
        string folder="Logs/local-validation/projectiles-original-nidra";Directory.CreateDirectory(folder);
        int pages=(slots.Length+PerPage-1)/PerPage;
        for(int page=0;page<pages;page++)
        {
            var host=new GameObject("Original projectile QA"){hideFlags=HideFlags.HideAndDontSave};
            var target=new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32);
            var output=new Texture2D(Width,Height,TextureFormat.RGBA32,false,true);
            var playbacks=new List<ProjectileVisualPlayback>();
            try
            {
                var cameraObject=new GameObject("Isolated camera");cameraObject.transform.SetParent(host.transform);
                var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.transform.position=new Vector3(0,0,-10);
                camera.orthographic=true;camera.orthographicSize=Height*.5f;camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=new Color32(24,41,49,255);camera.cullingMask=1<<31;
                camera.nearClipPlane=.01f;camera.farClipPlane=100;camera.allowHDR=false;camera.allowMSAA=false;camera.targetTexture=target;
                var canvasObject=new GameObject("Isolated canvas",typeof(RectTransform),typeof(Canvas)){layer=31};canvasObject.transform.SetParent(host.transform);
                var canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
                Canvas.ForceUpdateCanvases();
                Label(canvas.transform,"PROYECTILES ANTERIORES · NIDRA CONSERVADA",24,18,950,28,Color.white);
                Label(canvas.transform,"Muestra nativa · 70 píxeles por casilla · página "+(page+1)+"/"+pages,24,57,950,21,Color.white);
                Label(canvas.transform,"Personaje / variante",30,100,475,20,Color.white);
                foreach(var pair in new[]{(x:535,label:"15 %"),(x:685,label:"50 %"),(x:835,label:"85 %")})
                    Label(canvas.transform,pair.label,pair.x,100,140,20,Color.white);
                for(int i=0;i<PerPage&&page*PerPage+i<slots.Length;i++)
                {
                    var item=slots[page*PerPage+i];string before=JsonUtility.ToJson(item.owner);
                    var row=Rect(canvas.transform,item.character.Id,20,148+i*110,960,104);
                    var bg=row.gameObject.AddComponent<Image>();bg.color=i%2==0?new Color32(44,65,72,255):new Color32(55,77,81,255);bg.raycastTarget=false;
                    Label(row,item.character.Id,12,8,475,23,item.character.Id=="antidota"?new Color32(255,222,114,255):Color.white);
                    Label(row,item.source+" / "+item.slot.VariantId,12,39,475,20,Color.white);
                    Label(row,item.slot.RendererId,12,67,475,16,new Color32(195,216,221,255));
                    var record=new Row{character=item.character.Id,source=item.source,variant=item.slot.VariantId,renderer=item.slot.RendererId,page=page+1,keptNidra=item.character.Id=="antidota"};
                    for(int phase=0;phase<3;phase++)
                    {
                        var playback=new ProjectileVisualPlayback(item.character,item.owner,item.slot);playbacks.Add(playback);
                        var mounted=playback.AttachTo(row);mounted.anchorMin=mounted.anchorMax=new Vector2(0,1);mounted.pivot=Vector2.one*.5f;
                        mounted.anchoredPosition=new Vector2(575+phase*150,-58);
                        float p=new[]{.15f,.5f,.85f}[phase];playback.Sample(item.slot,p*playback.Duration,p,70);
                        foreach(var child in mounted.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
                        var head=playback.Layers[playback.Head];Assert.That(head.sprite,Is.Not.Null,item.character.Id);
                        // Center only the QA mount, preserving every producer pose and relative trail offset.
                        mounted.anchoredPosition-=head.rectTransform.anchoredPosition;
                        string asset=AssetDatabase.GetAssetPath(head.sprite);
                        if(item.character.Id=="antidota")Assert.That(asset,Does.Contain("SmoothAttack"),"Nidra must keep its current flight.");
                        else foreach(var layer in playback.Layers)
                            Assert.That(AssetDatabase.GetAssetPath(layer.sprite),Does.Not.Contain("SmoothAttack"),item.character.Id+" must use original flight and trail artwork.");
                        record.sprite=head.sprite.name;record.asset=asset;
                        record.layerAssets=playback.Layers.Select(l=>AssetDatabase.GetAssetPath(l.sprite)).ToArray();
                    }
                    Assert.That(JsonUtility.ToJson(item.owner),Is.EqualTo(before),"Saved balance and visual overrides must not change.");rows.Add(record);
                }
                Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;
                output.ReadPixels(new Rect(0,0,Width,Height),0,0);output.Apply();
                File.WriteAllBytes(folder+"/page-"+(page+1)+".png",output.EncodeToPNG());
            }
            finally
            {
                foreach(var playback in playbacks)playback.Dispose();
                RenderTexture.active=old;Object.DestroyImmediate(host);target.Release();Object.DestroyImmediate(target);Object.DestroyImmediate(output);
            }
        }
        File.WriteAllText(folder+"/manifest.json",JsonUtility.ToJson(new Report{rows=rows.ToArray(),pages=pages,ownersUnchanged=true},true));
    }
}
