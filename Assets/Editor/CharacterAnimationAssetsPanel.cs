using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using UnityEditor;
using UnityEngine;

public sealed partial class CharacterAnimationPanel
{
    readonly CharacterAssetPreview assetPreview=new CharacterAssetPreview();
    int assetCategory,assetSelected; bool showTravel;
    string reportedPreviewError;
    public sealed class ProjectileEntry
    {
        public Slot Action;public ProjectileVisualSlot Visual;public int VariantIndex;public string Title;
    }
    public static ProjectileEntry[] ProjectileEntries(CharacterDefinition c,bool spanish)
    {
        var result=new List<ProjectileEntry>();
        foreach(var action in Slots(c,spanish))
        {
            var variants=ProjectileSlots(action);
            for(int i=0;i<variants.Length;i++)if(variants[i]!=null)
                result.Add(new ProjectileEntry{Action=action,Visual=variants[i],VariantIndex=i,
                    Title=action.Title+" · "+(spanish?variants[i].NameSpanish:variants[i].NameEnglish)});
            string vfx=VfxProperty(c.Id,action.Kind);
            if(vfx=="BasicWhipWidth"||vfx=="BasicRayWidth"||vfx=="AbilityRayWidth")
                result.Add(new ProjectileEntry{Action=action,Title=action.Title});
        }
        return result.ToArray();
    }
    bool DrawAssetCategory(SerializedObject owner,CharacterDefinition c)
    {
        var entries=ProjectileEntries(c,BalanceText.Spanish);
        var categories=new List<int>{0};var titles=new List<string>{L("Character","Personaje")};
        if(entries.Length>0){categories.Add(1);titles.Add(L("Projectiles","Proyectiles"));}
        if(HasSummons(c)){categories.Add(2);titles.Add(L("Summons","Invocaciones"));}
        if(!categories.Contains(assetCategory))assetCategory=0;
        int next=categories[GUILayout.Toolbar(categories.IndexOf(assetCategory),titles.ToArray())];
        if(next!=assetCategory){assetCategory=next;assetSelected=0;restart=true;assetPreview.Dispose();motion.Dispose();ResetFlight();}
        if(assetCategory==0)return false;
        if(assetCategory==1)
        {
            assetSelected=Mathf.Clamp(assetSelected,0,entries.Length-1);
            int selectedEntry=GUILayout.SelectionGrid(assetSelected,entries.Select(e=>e.Title).ToArray(),1);
            if(selectedEntry!=assetSelected){assetSelected=selectedEntry;restart=true;assetPreview.Dispose();}
        }
        else EditorGUILayout.LabelField(CharacterAssetPreview.SummonName(c,BalanceText.Spanish),EditorStyles.boldLabel);
        var entry=assetCategory==1?entries[assetSelected]:null;
        Rect screen=GUILayoutUtility.GetRect(200,260,GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(screen,new Color(.075f,.10f,.14f));
        if(Event.current.type==EventType.Repaint)
        {
            double now=EditorApplication.timeSinceStartup;
            float delta=play&&!restart?(float)Math.Min(.1,Math.Max(0,now-last)):0;last=now;
            var texture=assetCategory==2?assetPreview.RenderSummon(c,facing,delta,restart):
                assetPreview.RenderProjectile(c,entry.Action,entry.Visual,facing,delta,restart,showTravel);
            restart=false;if(texture!=null)GUI.DrawTexture(screen,texture,ScaleMode.ScaleToFit,false);
        }
        if(assetPreview.Error!=null)
        {
            EditorGUILayout.HelpBox(BalanceEditorLabels.PreviewError(assetPreview.Error),MessageType.Error);
            if(reportedPreviewError!=assetPreview.Error)Debug.LogWarning("Character asset preview: "+assetPreview.Error);
        }
        reportedPreviewError=assetPreview.Error;
        using(new EditorGUILayout.HorizontalScope())
        {
            if(GUILayout.Button(play?L("Pause","Pausar"):L("Play","Reproducir"))){play=!play;last=EditorApplication.timeSinceStartup;}
            if(GUILayout.Button(L("Restart","Reiniciar")))restart=true;
            facing=(UnitFacing)EditorGUILayout.Popup((int)facing,BalanceEditorLabels.FacingNames());
        }
        EditorGUILayout.LabelField(L("Grid: one square = one board tile","Cuadrícula: un cuadro = una casilla del tablero"),EditorStyles.miniLabel);
        ranges=EditorGUILayout.Foldout(ranges,L("Slider limits","Intervalos de los selectores"),true);
        EditorGUI.BeginChangeCheck();
        if(assetCategory==2)
        {
            var limits=CharacterAnimationSet.SummonSizeLimits(c.Id);
            Slider(owner.FindProperty("Animations.SummonSizePercent"),L("Summon size (%)","Tamaño de la invocación (%)"),limits.x,c.Id=="arboreo"?limits.y:200,limits.y,
                c.Animations?.SummonScaleFor(c.Id)*100??100,c.Id=="arboreo"?"BrolSummonSize":null);
            EditorGUILayout.HelpBox(c.Id=="arboreo"?L("The current tree size (220%) is the minimum. It can grow up to 600%.","El tamaño actual del árbol (220 %) es el mínimo. Puedes aumentarlo hasta 600 %."):
                L("100% is the original size. This changes the summon only.","100 % es su tamaño original. Este ajuste cambia solo la invocación."),MessageType.None);
        }
        else if(entry.Visual==null)DrawVfx(owner.FindProperty("Visuals"),c,entry.Action);
        else DrawProjectileControls(owner,c,entry);
        if(EditorGUI.EndChangeCheck()){owner.ApplyModifiedProperties();assetPreview.Dispose();restart=true;}
        return true;
    }
    static SerializedProperty AnimationProperty(SerializedObject owner,int source)
    {
        if(source==0)return owner.FindProperty("Animations.Basic");
        if(source==1)return owner.FindProperty("Animations.Main");
        if(source==2)return owner.FindProperty("Animations.Passive");
        var tricks=owner.FindProperty("Animations.Tricks");int i=source-3;
        return i>=0&&i<tricks.arraySize?tricks.GetArrayElementAtIndex(i):null;
    }
    void DrawProjectileControls(SerializedObject owner,CharacterDefinition c,ProjectileEntry entry)
    {
        var source=new SerializedObject(entry.Action.Source);
        var visual=source.FindProperty("ProjectileVisuals").GetArrayElementAtIndex(entry.VariantIndex);
        var use=visual.FindPropertyRelative("OverrideSize");
        EditorGUILayout.PropertyField(use,new GUIContent(L("Custom projectile size","Tamaño propio del proyectil")));
        using(new EditorGUI.DisabledScope(!use.boolValue))
            Slider(visual.FindPropertyRelative("SizePercent"),L("Projectile size (%)","Tamaño del proyectil (%)"),0,100,100);
        if(!use.boolValue)EditorGUILayout.HelpBox(L("Enable custom size to adjust it.","Activa Tamaño propio del proyectil para ajustarlo."),MessageType.None);
        int profileSource=CharacterAnimationSet.ResolveSource(c,entry.Action.Kind,entry.Action.Property=="Basic");
        var profile=AnimationProperty(owner,profileSource);
        if(profile!=null)Slider(profile.FindPropertyRelative("ProjectilePlaybackSpeed"),L("Flight animation speed (×)","Velocidad de animación del proyectil (×)"),.05f,4,100);
        var ownSpeed=visual.FindPropertyRelative("OverridePlaybackSpeed");
        if(ownSpeed!=null&&ownSpeed.boolValue)
        {
            EditorGUILayout.PropertyField(ownSpeed,new GUIContent(L("Override variant animation speed","Velocidad de animación propia de la variante")));
            if(ownSpeed.boolValue)Slider(visual.FindPropertyRelative("PlaybackSpeed"),L("Variant speed (×)","Velocidad de variante (×)"),.05f,4,100);
        }
        if(entry.Action.Source is CharacterAttack)BalanceText.Property(source.FindProperty("ProjectileSpeed"),"ProjectileSpeed");
        else if(entry.Action.Source is CharacterAbility ability)
        {
            if(c.Id=="drayven"&&ability.Definition?.EffectId=="drayven-marea-del-norte"&&c.Attack!=null)
            {
                // North Tide and its preview both use this existing travel speed.
                using(var attack=new SerializedObject(c.Attack))
                {
                    attack.Update();
                    BalanceText.Property(attack.FindProperty("ProjectileSpeed"),"ProjectileSpeed");
                    attack.ApplyModifiedProperties();
                }
                EditorGUILayout.HelpBox(L("Water-orb travel speed in tiles per second. Animation playback is adjusted separately.",
                    "Velocidad de desplazamiento de la bola de agua en casillas por segundo. La animación se ajusta por separado."),MessageType.None);
            }
            var stored=source.FindProperty("Definition.Parameters");
            foreach(var parameter in AbilityBalance.Resolve(ability.Definition))
            {
                if(parameter.Key!="projectileSpeed"&&parameter.Key!="travelDuration")continue;
                SerializedProperty value=null;
                for(int i=0;i<stored.arraySize;i++)if(stored.GetArrayElementAtIndex(i).FindPropertyRelative("Key").stringValue==parameter.Key)
                    value=stored.GetArrayElementAtIndex(i).FindPropertyRelative("Value");
                EditorGUI.BeginChangeCheck();float number=EditorGUILayout.FloatField(BalanceText.Parameter(ability.Definition.EffectId,parameter.Key),value?.floatValue??parameter.Value);
                if(EditorGUI.EndChangeCheck()&&Finite(number))
                {
                    if(value==null){int i=stored.arraySize;stored.InsertArrayElementAtIndex(i);var item=stored.GetArrayElementAtIndex(i);item.FindPropertyRelative("Key").stringValue=parameter.Key;value=item.FindPropertyRelative("Value");}
                    value.floatValue=Mathf.Max(.01f,number);
                }
            }
        }
        showTravel=EditorGUILayout.Toggle(L("Show travel across the grid","Mostrar recorrido por la cuadrícula"),showTravel);
        source.ApplyModifiedProperties();
    }
}
