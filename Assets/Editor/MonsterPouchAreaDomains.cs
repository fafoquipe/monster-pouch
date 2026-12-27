using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Board;
using UnityEditor;
using UnityEngine;

public static partial class MonsterPouchAbilityAreaEditor
{
    static void DrawOrigin(Rect rect,string marker)
    {
        // Draw after selection: opaque dark centre, gold frame, readable white letter.
        var inner=new Rect(rect.x+2,rect.y+2,rect.width-4,rect.height-4);
        EditorGUI.DrawRect(rect,new Color(1f,.72f,.12f));
        EditorGUI.DrawRect(inner,new Color(.12f,.10f,.05f));
        var style=new GUIStyle(EditorStyles.boldLabel){alignment=TextAnchor.MiddleCenter,fontSize=12};
        style.normal.textColor=Color.white;GUI.Label(rect,marker,style);
    }
    public static void DrawDomainGrid(string title,IEnumerable<AbilityAreaCell> coordinates,int originX,int originY,
        string marker="P",int casterX=-1,int casterY=-1)
    {
        EditorGUILayout.LabelField(title,EditorStyles.miniBoldLabel);
        var cells=new HashSet<AbilityAreaCell>(coordinates);const float tile=22;
        Rect bounds=GUILayoutUtility.GetRect(BoardManager.Width*tile,BoardManager.Height*tile,GUILayout.ExpandWidth(false));
        for(int y=0;y<BoardManager.Height;y++)for(int x=0;x<BoardManager.Width;x++) {
            var rect=new Rect(bounds.x+x*tile,bounds.y+(BoardManager.Height-1-y)*tile,tile-2,tile-2);
            EditorGUI.DrawRect(rect,cells.Contains(new AbilityAreaCell(x,y))?new Color(.16f,.68f,.86f):new Color(.18f,.19f,.22f));
            if(x==originX&&y==originY)DrawOrigin(rect,marker);
            if(x==casterX&&y==casterY)DrawOrigin(rect,"P");
        }
        EditorGUILayout.LabelField(L("Blue: domain · gold P: caster · gold O: effect origin",
            "Azul: área · P dorada: personaje · O dorada: origen del efecto"),EditorStyles.miniLabel);
    }
    static AbilityAreaCell[] DomainCells(AbilityAreaDefinition area,int x,int y,bool excludeOrigin=false) =>
        AbilityAreaResolver.Resolve(area,x,y,BoardManager.Width,BoardManager.Height).Where(c=>!excludeOrigin||c.X!=x||c.Y!=y).ToArray();
    static void DrawCaelDomains(SerializedProperty ability,TrickDefinition definition,UnitDefinition owner)
    {
        string effect=ability.FindPropertyRelative("EffectId").stringValue;
        string key=ability.serializedObject.targetObject.GetInstanceID()+":"+ability.propertyPath;
        if(!Previews.TryGetValue(key,out var p))Previews[key]=p=new Preview();
        p.X=EditorGUILayout.IntSlider(L("Caster column · P","Columna del personaje · P"),p.X,0,BoardManager.Width-1);
        p.Y=EditorGUILayout.IntSlider(L("Caster row · P","Fila del personaje · P"),p.Y,0,BoardManager.Height-1);
        // A different origin is essential: acquisition belongs to the caster; roots to each recipient.
        p.TargetX=EditorGUILayout.IntSlider(L("Impact / last rooted column · O","Columna de impacto / último enraizado · O"),p.TargetX,0,BoardManager.Width-1);
        p.TargetY=EditorGUILayout.IntSlider(L("Impact / last rooted row · O","Fila de impacto / último enraizado · O"),p.TargetY,0,BoardManager.Height-1);
        int targetX=p.TargetX,targetY=p.TargetY;
        var basic=owner?.BasicRangeArea;
        DrawDomainGrid(L("View: BASIC attack range (target selection)","Vista: alcance BÁSICO (selección de objetivo)"),
            DomainCells(CaelAreaGeometry.Range(basic,owner?.AttackRange??3),p.X,p.Y,true),p.X,p.Y);
        var main=owner?.BaseAbility;
        if(effect==CaelAreaGeometry.Main) {
            EditorGUILayout.LabelField(L("SUPER target range · independent of impact / spread",
                "Alcance del SÚPER · independiente de impacto / propagación"),EditorStyles.boldLabel);
            var range=ability.FindPropertyRelative("RangeArea");
            if(range!=null)DrawGeometryFields(range);
            var rangeArea=range!=null?Read(range):main?.RangeArea;
            DrawDomainGrid(L("View: SUPER attack range (one selected enemy)","Vista: alcance del SÚPER (un rival elegido)"),
                DomainCells(CaelAreaGeometry.Range(rangeArea,(int)Math.Round(Value(ability,definition,owner,CaelAreaGeometry.Main,"range",3),MidpointRounding.AwayFromZero)),p.X,p.Y,true),p.X,p.Y);
            DrawDomainGrid(L("View: initial impact · damage / push / root on one enemy",
                "Vista: impacto inicial · daño / empuje / raíces a un rival"),new[]{new AbilityAreaCell(targetX,targetY)},targetX,targetY,"O",p.X,p.Y);
        }
        EditorGUILayout.LabelField(effect==CaelAreaGeometry.Main?L("Root propagation area","Área de propagación de raíces"):
            L("Root propagation area WITH upgrade","Área de propagación CON mejora"),EditorStyles.boldLabel);
        var area=ability.FindPropertyRelative("Area");DrawGeometryFields(area);
        if(effect==CaelAreaGeometry.Main)p.Wide=EditorGUILayout.Toggle(L("Preview with Spreading Roots","Vista con Raíces Expansivas"),p.Wide);
        bool expanded=effect==CaelAreaGeometry.Expanded||p.Wide;
        var baseArea=effect==CaelAreaGeometry.Main?Read(area):main?.Area;
        var upgradeArea=effect==CaelAreaGeometry.Expanded?Read(area):owner?.Tricks?.FirstOrDefault(t=>t?.EffectId==CaelAreaGeometry.Expanded)?.Area;
        var propagation=CaelAreaGeometry.Propagation(baseArea,upgradeArea,
            (int)Math.Round(Value(ability,definition,owner,CaelAreaGeometry.Main,"propagationWidth",3),MidpointRounding.AwayFromZero),
            (int)Math.Round(Value(ability,definition,owner,CaelAreaGeometry.Expanded,"extraPropagationWidth",2),MidpointRounding.AwayFromZero),expanded);
        DrawDomainGrid(expanded?L("View: propagation per rooted enemy WITH upgrade","Vista: propagación desde cada enraizado CON mejora"):
            L("View: propagation per rooted enemy","Vista: propagación desde cada enraizado"),DomainCells(propagation,targetX,targetY),targetX,targetY,"O",p.X,p.Y);
        EditorGUILayout.HelpBox(L("Propagation starts at the last rooted enemy after displacement. Each interval chooses one unvisited enemy in this domain; it never damages every blue tile. P remains the caster. A purchased upgrade enlarges an edited square; an explicit upgraded shape replaces the propagation footprint.",
            "La propagación parte del último rival enraizado tras el desplazamiento. Cada intervalo elige un rival aún no visitado en esta área; no daña todas las casillas azules. P sigue siendo el personaje. La mejora amplía el cuadrado editado; una forma explícita de la mejora sustituye el área de propagación."),MessageType.None);
    }
    static void DrawAcquisitionDomain(SerializedProperty ability,TrickDefinition definition,UnitDefinition owner)
    {
        if(owner==null||definition==null)return;
        string effect=ability.FindPropertyRelative("EffectId")?.stringValue;
        string key=ability.serializedObject.targetObject.GetInstanceID()+":"+ability.propertyPath;
        if(!Previews.TryGetValue(key,out var p))Previews[key]=p=new Preview();
        if(effect=="tauris-mark")p.Red=EditorGUILayout.Toggle(L("Red team preview","Vista del equipo rojo"),p.Red);
        if(effect=="drayven-marea-del-norte")p.Wide=EditorGUILayout.Toggle(L("With range upgrade","Con mejora de alcance"),p.Wide);
        bool red=p.Red;
        if(!AbilityDomainCatalog.TryTarget(effect,owner,(id,k,f)=>Value(ability,definition,owner,id,k,f),out var area,out var caption,red,p.Wide))return;
        var captions=caption.Split(new[]{" / "},StringSplitOptions.None);
        DrawDomainGrid(L("View: ","Vista: ")+captions[BalanceText.Spanish&&captions.Length>1?1:0],
            DomainCells(area,2,4),2,4);
    }
    static void DrawSupplementaryDomains(SerializedProperty ability,TrickDefinition definition,UnitDefinition owner)
    {
        string effect=ability.FindPropertyRelative("EffectId")?.stringValue;
        if(effect=="serya-combustion"||effect=="korran-mandato-firme") {
            int size=(int)Math.Round(Value(ability,definition,owner,effect,effect=="serya-combustion"?"propagationWidth":"isolationRadius",effect=="serya-combustion"?3:1),MidpointRounding.AwayFromZero);
            var area=effect=="serya-combustion"?new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=size}:CaelAreaGeometry.Range(null,size);
            DrawDomainGrid(effect=="serya-combustion"?L("View: propagation from burning enemy","Vista: propagación desde el rival quemado"):
                L("View: isolation test around target","Vista: comprobación de aislamiento alrededor del objetivo"),DomainCells(area,3,5),3,5,"O",2,4);
        }
        if(effect=="tamar-pushing-tide"||effect=="tamar-widening-tide") {
            string key=ability.serializedObject.targetObject.GetInstanceID()+":"+ability.propertyPath;
            if(!Previews.TryGetValue(key,out var p))Previews[key]=p=new Preview();
            p.Red=EditorGUILayout.Toggle(L("Red team preview","Vista del equipo rojo"),p.Red);
            if(effect=="tamar-pushing-tide")p.Wide=EditorGUILayout.Toggle(L("With wider wave","Con ola ampliada"),p.Wide);
            bool wide=effect=="tamar-widening-tide"||p.Wide;
            var mask=effect=="tamar-widening-tide"?Read(ability.FindPropertyRelative("Area")):wide?owner?.Tricks?.FirstOrDefault(t=>t?.EffectId=="tamar-widening-tide")?.Area:null;
            if(mask?.IsEdited!=true)mask=effect=="tamar-pushing-tide"?Read(ability.FindPropertyRelative("Area")):owner?.BaseAbility?.Area;
            if(mask?.IsEdited!=true)mask=new AbilityAreaDefinition{Shape=AbilityAreaShape.Cross,IncludeCenter=true,UpWidth=1,UpDepth=1,DownWidth=1,DownDepth=1,LeftWidth=1,LeftDepth=1,RightWidth=1,
                RightDepth=1+(wide?Math.Max(0,(int)Math.Round(Value(ability,definition,owner,"tamar-widening-tide","extraRight",2))):0)};
            int length=(int)Math.Round(Value(ability,definition,owner,"tamar-pushing-tide","length",8)+(wide?Value(ability,definition,owner,"tamar-widening-tide","extraLength",2):0));
            var wave=new MaestroWaveFlight(2,4,p.Red?1:-1,3,length,5.5f,area:mask);
            var cells=Enumerable.Range(0,BoardManager.Width).SelectMany(x=>Enumerable.Range(0,BoardManager.Height).Where(y=>wave.ContainsPath(x,y)).Select(y=>new AbilityAreaCell(x,y)));
            DrawDomainGrid(L("View: whole wave path / target domain (clear board)","Vista: recorrido completo de ola / alcance (tablero sin obstáculos)"),cells,2,4);
        }
        if(effect=="zephalontropo-esfera-comprimida"||effect=="canonero-del-orvek-bomba-de-crater"||effect=="drayven-marea-del-norte"||effect=="tina-frost-charge"||effect=="hymal-stunning-pull")
            DrawDomainGrid(L("View: direct impact · one selected recipient","Vista: impacto directo · un receptor elegido"),new[]{new AbilityAreaCell(3,5)},3,5,"O",2,4);
    }
}
