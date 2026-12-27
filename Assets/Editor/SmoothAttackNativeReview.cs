#if UNITY_EDITOR
using System;
using System.Globalization;
using System.Text;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using UnityEngine;
using UnityEngine.UI;

// Native material/motion sampling in the recoverable QA scene, never combat events.
public static class SmoothAttackNativeReview
{
    static GameObject overlay;
    static void RequireQa()
    {
        if(!MonsterPouchNationNativePreview.Status().StartsWith("Ready; QA only;",StringComparison.Ordinal))
            throw new InvalidOperationException("Use the isolated native preview.");
    }
    public static string Clear()
    {
        RequireQa();
        if(overlay!=null)UnityEngine.Object.DestroyImmediate(overlay);
        return "Native attack gallery cleared.";
    }
    static RectTransform Rect(Transform parent,string name,float x,float y,float width,float height)
    {
        var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);
        var rect=go.GetComponent<RectTransform>();rect.anchorMin=rect.anchorMax=new Vector2(0,1);
        rect.pivot=new Vector2(0,1);rect.anchoredPosition=new Vector2(x,-y);rect.sizeDelta=new Vector2(width,height);
        return rect;
    }
    static void Text(Transform parent,string value,float x,float y,float width,int size)
    {
        var text=Rect(parent,value,x,y,width,28).gameObject.AddComponent<Text>();
        text.font=Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold")??Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text=value;text.fontSize=size;text.color=Color.white;text.raycastTarget=false;text.alignment=TextAnchor.MiddleLeft;
    }
    // Each row names the production action and layer explicitly. This gallery never emits a hit.
    public static string Variants(string normalizedPhase)
    {
        RequireQa();
        if(!float.TryParse(normalizedPhase,NumberStyles.Float,CultureInfo.InvariantCulture,out float phase)||
            float.IsNaN(phase)||float.IsInfinity(phase)||phase<0||phase>1)
            throw new ArgumentException("Use a finite normalized phase from 0 to 1.");
        Clear();
        var ui=UnityEngine.Object.FindFirstObjectByType<LocalGameUI>();
        var panel=Rect(ui.CanvasRoot,"Native action variants gallery",0,0,540,ui.CanvasRoot.rect.height);overlay=panel.gameObject;
        var shade=overlay.AddComponent<Image>();shade.color=new Color32(17,35,42,255);shade.raycastTarget=false;
        Text(panel,"QA · VARIANTES POR ACCIÓN",16,20,510,22);
        Text(panel,"Fase "+phase.ToString("0.00",CultureInfo.InvariantCulture)+" · muestra nativa",16,48,510,16);
        Text(panel,"Acción / motivo",22,80,242,17);Text(panel,"Viaje",294,80,94,17);Text(panel,"Impacto",406,80,114,17);
        string[] ids={"suki","zephalontropo","zephalontropo","martio","martio","maestro-de-las-mareas","maestro-de-las-mareas","tokoro","canonero-del-orvek"};
        string[] actions={"special","special","attack","attack","attack","special","attack","special","special"};
        string[] flights={"flight","flight","flight","mars","moon","flight","flight","flight","flight"};
        string[] impacts={"impact","impact","impact","impact","moonImpact","impact","impact","impact","impact"};
        string[] labels={"Suka · esqueletos","Zeph · viento","Zeph · flecha","Martio · Mars","Martio · Luna","Tamar · ola","Tamar · agua","Toronko · cono","Branko · bomba"};
        var evidence=new StringBuilder("Native action variants; phase="+normalizedPhase+"; no simulation events.\n");
        for(int index=0;index<ids.Length;index++)
        {
            string id=ids[index],action=actions[index];var art=SmoothAttackFxRuntime.Catalog(id);
            if(art==null)throw new InvalidOperationException("Missing catalog "+id);
            // Resolve() permits a basic fallback by design; QA must reject it for these dedicated specials.
            if(action=="special"&&id!="martio"&&(art.SpecialFlight==null||art.SpecialImpact==null||
                art.SpecialFlight==art.Flight||art.SpecialImpact==art.Impact))
                throw new InvalidOperationException("Dedicated special art is not imported: "+id);
            if(id=="martio"&&(art.Moon==null||art.MoonImpact==null||art.Moon==art.Flight||art.MoonImpact==art.Impact))
                throw new InvalidOperationException("Martio moon/moonImpact are not independent.");
            var row=Rect(panel,id+"/"+action+"/"+flights[index],14,114+index*82,512,78);
            var background=row.gameObject.AddComponent<Image>();background.color=index%2==0?new Color32(43,65,61,255):new Color32(69,89,78,255);background.raycastTarget=false;
            Text(row,labels[index],10,7,248,18);Text(row,action+" · "+flights[index]+" / "+impacts[index],10,35,250,13);
            string[] layers={flights[index],impacts[index]};
            for(int column=0;column<2;column++)
            {
                string layer=layers[column];var sprite=art.Resolve(action,layer,out var visible);
                if(sprite==null)throw new InvalidOperationException("Missing variant "+id+"/"+action+"/"+layer);
                var image=Rect(row,id+"/"+action+"/"+layer,column==0?276:390,7,64,64).gameObject.AddComponent<Image>();
                image.sprite=sprite;image.preserveAspect=true;image.raycastTarget=false;
                image.rectTransform.pivot=Vector2.one*.5f;image.rectTransform.anchoredPosition+=new Vector2(32,-32);
                if(!OwnAttackFxRuntime.ApplyBound(image,id,action,layer,Vector3.right,phase,auraTint:UnitPresentation.NeutralContactTint))
                    throw new InvalidOperationException("Native variant failed "+id+"/"+action+"/"+layer);
                evidence.AppendLine(id+" | "+action+" | "+layer+" | sprite="+sprite.name+" | texture="+sprite.texture.name+" | rect="+sprite.rect+" | visible="+visible);
            }
        }
        Canvas.ForceUpdateCanvases();return evidence.ToString();
    }
    public static string Show(string request)
    {
        RequireQa();
        var args=request.Split(',');
        if(args.Length<2||args.Length>3||!int.TryParse(args[0],out int page)||page<0||page>3||
            !float.TryParse(args[1],NumberStyles.Float,CultureInfo.InvariantCulture,out float phase)||phase<0||phase>1)
            throw new ArgumentException("Use page,phase: page 0..3 and normalized phase 0..1.");
        Clear();
        var ui=UnityEngine.Object.FindFirstObjectByType<LocalGameUI>();
        BattleUnit source=null;
        string side=args.Length==3?args[2]:"neutral";
        if(side!="neutral"&&side!="ally"&&side!="rival")throw new ArgumentException("Side must be neutral, ally or rival.");
        if(side!="neutral"&&!ui.Match.Actors.TryGetValue(side=="ally"?ui.Match.Player.Monster:ui.Match.Bot.Monster,out source))
            throw new InvalidOperationException("Present the QA battle before requesting an actor tint.");
        var panel=Rect(ui.CanvasRoot,"Native attack presentation gallery",0,0,540,ui.CanvasRoot.rect.height);overlay=panel.gameObject;
        var shade=overlay.AddComponent<Image>();shade.color=new Color32(17,35,42,255);shade.raycastTarget=false;
        Text(panel,"QA · ATAQUES DE JUGUETE · "+(page+1)+"/4",16,20,510,22);
        Text(panel,"Fase "+phase.ToString("0.00",CultureInfo.InvariantCulture)+" · aura "+side+" · muestra nativa",16,48,510,15);
        Text(panel,"Personaje",22,80,210,17);Text(panel,"Motivo",274,80,95,17);Text(panel,"Impacto",410,80,110,17);
        for(int index=0;index<11;index++)
        {
            string id=SmoothAttackFxCatalog.UnitIds[page*11+index];var art=SmoothAttackFxRuntime.Catalog(id);
            if(art==null)throw new InvalidOperationException("Missing catalog "+id);
            var row=Rect(panel,id,14,114+index*70,512,66);
            var background=row.gameObject.AddComponent<Image>();background.color=index%2==0?new Color32(43,65,61,255):new Color32(69,89,78,255);background.raycastTarget=false;
            Text(row,art.DisplayName,10,16,220,18);
            foreach(string layer in new[]{"flight","impact"})
            {
                var image=Rect(row,id+"/"+layer,layer=="flight"?254:390,1,64,64).gameObject.AddComponent<Image>();
                image.sprite=art.Resolve("attack",layer,out _);image.preserveAspect=true;image.raycastTarget=false;
                image.rectTransform.pivot=Vector2.one*.5f;
                image.rectTransform.anchoredPosition+=new Vector2(32,-32);
                if(!OwnAttackFxRuntime.ApplyBound(image,id,"attack",layer,Vector3.right,phase,source:source,
                    auraTint:side=="neutral"?(Color?)UnitPresentation.NeutralContactTint:null))
                    throw new InvalidOperationException("Native effect failed "+id+"/"+layer);
            }
        }
        Canvas.ForceUpdateCanvases();
        return "Native attack gallery page="+page+" phase="+phase+"; 11 actors, 22 existing Images; no simulation events.";
    }
}
#endif
