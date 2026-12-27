using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed partial class CharacterAnimationPanel : IDisposable
{
    public sealed class Slot
    {
        public string Title,Kind,Property;
        public int Index=-1;
        public Object Source;
        public CharacterActionAnimation Profile(CharacterDefinition c)
        {
            var set=c.Animations;
            if(set==null)return null;
            if(Index>=0)return set.Tricks!=null&&Index<set.Tricks.Length?set.Tricks[Index]:null;
            if(Property=="Basic")return set.Basic;
            if(Property=="Main")return set.Main;
            if(Property=="Passive")return set.Passive;
            return null;
        }
    }
    readonly CharacterMotionPreview motion=new CharacterMotionPreview();
    readonly MonsterPouchMenuIdlePreview menu=new MonsterPouchMenuIdlePreview();
    Slot[] slots;
    CharacterDefinition current;
    int selected,context,variant,dirtyVersion;
    bool play=true,ranges,clips,cameraOptions,restart;
    UnitFacing facing=UnitFacing.SouthEast;
    double last;
    ProjectileVisualPlayback flight;
    Object flightOwner;
    ProjectileVisualSlot flightSlot;
    string flightError;
    static string L(string en,string es)=>BalanceText.L(en,es);
    public bool Playing=>play&&current!=null;

    public static Slot[] Slots(CharacterDefinition c,bool spanish)
    {
        var d=c.CreateRuntimeDefinition();var principalEffects=new HashSet<string>(StringComparer.Ordinal);
        var items=new List<Slot> {
            new Slot {Kind=CharacterMotionPreview.Idle,Title=spanish?"Reposo":"Idle"},
            new Slot {Kind=CharacterMotionPreview.Move,Title=spanish?"Desplazamiento":"Movement"},
            new Slot {Kind=CharacterMotionPreview.Defeat,Title=spanish?"Derrota":"Defeat"},
            new Slot {Kind=CharacterMotionPreview.Basic,Property="Basic",Source=c.Attack,
                Title=(spanish?"Básico · ":"Basic · ")+GameText.BasicAttackName(d,spanish)}
        };
        int trickNumber=0;
        void Add(TrickDefinition skill,string property,Object source,int index=-1)
        {
            if(string.IsNullOrEmpty(skill?.EffectId)||AbilityBalance.IsRetiredArmorEffect(skill.EffectId))return;
            if(index<0&&!principalEffects.Add(skill.EffectId))return;
            string type=index>=0?(spanish?"Truco ":"Trick ")+(++trickNumber):property=="Passive"?(spanish?"Pasiva":"Passive"):(spanish?"Habilidad":"Ability");
            items.Add(new Slot{Kind=skill.EffectId,Property=property,Index=index,Source=source,Title=type+" · "+GameText.AbilityName(skill,spanish)});
        }
        if(d.BaseAbility?.EffectId!="martio-orbits")Add(d.BaseAbility,"Main",c.Ability);
        Add(d.PassiveAbility,d.BaseAbility==null?"Main":"Passive",null);
        foreach(int i in d.TrickDisplayOrder())
            Add(d.Tricks[i],"Tricks",c.Upgrades!=null&&i<c.Upgrades.Length?c.Upgrades[i]:null,i);
        return items.ToArray();
    }
    static int Version(CharacterDefinition c)
    {
        int v=EditorUtility.GetDirtyCount(c)*31+(BalanceText.Spanish?1:0);
        if(c.Attack!=null)v=v*31+EditorUtility.GetDirtyCount(c.Attack);
        if(c.Ability!=null)v=v*31+EditorUtility.GetDirtyCount(c.Ability);
        foreach(var s in c.Upgrades??Array.Empty<CharacterAbility>())if(s!=null)v=v*31+EditorUtility.GetDirtyCount(s);
        return v;
    }
    void ResetFlight(){flight?.Dispose();flight=null;flightOwner=null;flightSlot=null;flightError=null;}
    public void Dispose(){ResetFlight();motion.Dispose();menu.Dispose();assetPreview.Dispose();current=null;}
    public void Draw(SerializedObject owner,CharacterDefinition c)
    {
        if(c.Visuals==null)return;
        int version=Version(c);
        if(current!=c||version!=dirtyVersion||slots==null)
        {
            if(current!=c) {selected=0;variant=0;context=0;}
            slots=Slots(c,BalanceText.Spanish).Where(s=>s.Index<0||CharacterAnimationSet.TrickHasOwnBody(c,s.Index)).ToArray();selected=Mathf.Clamp(selected,0,slots.Length-1);
            current=c;dirtyVersion=version;restart=true;motion.Dispose();ResetFlight();
        }
        if(DrawAssetCategory(owner,c))return;
        int nextContext=GUILayout.Toolbar(context,new[]{L("Field","Campo"),L("Lobby","Sala principal"),L("Pouch","Maletín"),L("Selection","Selección"),L("Shelf","Estante")});
        if(nextContext!=context){context=nextContext;restart=true;}
        if(context==0)
        {
            int next=EditorGUILayout.Popup(L("Animation","Animación"),selected,slots.Select(s=>s.Title).ToArray());
            if(next!=selected){selected=next;variant=0;ResetFlight();restart=true;}
        }
        var slot=slots[selected];
        var visuals=owner.FindProperty("Visuals");
        Rect screen=GUILayoutUtility.GetRect(200,215,GUILayout.ExpandWidth(true));
        if(context==0)
        {
            if(Event.current.type==EventType.Repaint)
            {
                double now=EditorApplication.timeSinceStartup;
                float delta=play&&!restart?(float)Math.Min(.1,Math.Max(0,now-last)):0;
                last=now;
                var texture=motion.Render(c,facing,slot.Kind,slot.Profile(c),delta,restart);
                restart=false;
                if(texture!=null)GUI.DrawTexture(screen,texture,ScaleMode.ScaleToFit,false);
            }
            using(new EditorGUILayout.HorizontalScope())
            {
                if(GUILayout.Button(play?L("Pause","Pausar"):L("Play","Reproducir"),GUILayout.Width(95))){play=!play;last=EditorApplication.timeSinceStartup;}
                if(GUILayout.Button(L("Restart","Reiniciar"),GUILayout.Width(95)))restart=true;
                int direction=EditorGUILayout.Popup((int)facing,BalanceText.Spanish?
                    new[]{"Norte","Noreste","Este","Sureste","Sur","Suroeste","Oeste","Noroeste"}:
                    new[]{"North","Northeast","East","Southeast","South","Southwest","West","Northwest"});
                if(direction!=(int)facing){facing=(UnitFacing)direction;restart=true;}
            }
        }
        else
        {
            EditorGUI.DrawRect(screen,new Color(.065f,.085f,.11f));
            var menuContext=context==1?LobbyArtworkContext.BattleHome:context==2?LobbyArtworkContext.Standard:
                context==3?LobbyArtworkContext.CharacterSelection:LobbyArtworkContext.DeckShelf;
            menu.Draw(c,screen,menuContext);
        }
        EditorGUILayout.Space(3);
        ranges=EditorGUILayout.Foldout(ranges,L("Slider limits","Intervalos de los selectores"),true);
        string[] sizes={"InGameSizePercent","LobbySizePercent","BriefSizePercent","SelectionSizePercent","ShelfSizePercent"};
        float[] effective={c.Visuals.GetInGameSizePercent(MonsterPouchBalanceIdlePreview.BoardTileSize.x),100*c.Visuals.GetLobbyScale(),
            100*c.Visuals.GetBriefScale(),100*c.Visuals.GetSelectionScale(),100*c.Visuals.GetShelfScale()};
        EditorGUI.BeginChangeCheck();
        Slider(visuals.FindPropertyRelative(sizes[context]),L("Character size (%)","Tamaño del personaje (%)"),
            context==0?0:1,context==0?100:200,context==0?100:500,effective[context]);
        if(GUILayout.Button(L("Original size","Tamaño original"),EditorStyles.miniButton))
            visuals.FindPropertyRelative(sizes[context]).floatValue=context==0?-1:context==4?0:100;
        if(context==0)
        {
            if(slot.Kind==CharacterMotionPreview.Idle)
            {
                Slider(visuals.FindPropertyRelative(nameof(UnitArt.IdlePlaybackSpeed)),L("Gesture speed (×)","Velocidad del gesto (×)"),.05f,4,4,c.Visuals.EffectiveIdleSpeed);
                Slider(visuals.FindPropertyRelative(nameof(UnitArt.IdlePauseMin)),L("Minimum neutral pause (s)","Pausa neutra mínima (s)"),0,10,30);
                Slider(visuals.FindPropertyRelative(nameof(UnitArt.IdlePauseMax)),L("Maximum neutral pause (s)","Pausa neutra máxima (s)"),0,10,30);
                Slider(visuals.FindPropertyRelative(nameof(UnitArt.IdleGestureDuration)),L("Gesture duration (s)","Duración del gesto (s)"),.2f,4,8);
                Slider(visuals.FindPropertyRelative(nameof(UnitArt.IdleVariation)),L("Actor variation","Variación por actor"),0,1,1);
                Slider(visuals.FindPropertyRelative(nameof(UnitArt.IdleMotionAmount)),L("Weight transfer","Balanceo del cuerpo"),0,1,1);
            }
            EditorGUILayout.PropertyField(visuals.FindPropertyRelative(nameof(UnitArt.PreferDirectionalClips)),new GUIContent(L("Prefer directional sheets","Priorizar hojas direccionales")));
            if(slot.Kind==CharacterMotionPreview.Move) {
                Slider(visuals.FindPropertyRelative("MoveArcHeight"),L("Hop height","Altura del salto"),0,.15f,.15f);
                Slider(visuals.FindPropertyRelative("MoveEase"),L("Movement easing","Suavidad del movimiento"),0,1,1);
            }
            var property=slot.Property==null?null:owner.FindProperty("Animations")?.FindPropertyRelative(slot.Property);
            if(slot.Index>=0&&property!=null)property=property.arraySize>slot.Index?property.GetArrayElementAtIndex(slot.Index):null;
            if(property!=null)
            {
                DrawAction(property,slot,c);
                DrawSourceSettings(owner,c,slot);
            }
            if(VfxProperty(c.Id,slot.Kind)=="EarthTrailWidth")DrawVfx(visuals,c,slot);
        }
        if(EditorGUI.EndChangeCheck())
        {
            owner.ApplyModifiedProperties();motion.Dispose();ResetFlight();restart=true;
        }
    }
    static void DrawSourceSettings(SerializedObject owner,CharacterDefinition character,Slot slot)
    {
        var runtime=character.CreateRuntimeDefinition();
        if(slot.Source==null)
        {
            if(runtime.PassiveAbility!=null && runtime.PassiveAbility.EffectId==slot.Kind)
                MonsterPouchAbilityEditor.DrawParametersFor(runtime.PassiveAbility,runtime,owner.FindProperty("General.PassiveAbility"),true);
            return;
        }
        var source=new SerializedObject(slot.Source);
        if(slot.Source is CharacterAttack attack)
        {
            foreach(string key in new[]{"Hold","Recovery"})
            {
                var duration=source.FindProperty(key);
                bool inherited=duration.floatValue<0;
                bool useDefault=EditorGUILayout.Toggle(BalanceText.Field(key)+" · "+L("character default","valor del personaje"),inherited);
                if(useDefault!=inherited)duration.floatValue=useDefault?-1:0;
                if(!useDefault)BalanceText.Property(duration,key);
            }
        }
        else if(slot.Source is CharacterAbility skill)
            MonsterPouchAbilityEditor.DrawParametersFor(skill.Definition,runtime,source.FindProperty("Definition"),true);
        source.ApplyModifiedProperties();
    }
    void DrawVfx(SerializedProperty visuals,CharacterDefinition c,Slot slot)
    {
        var key=VfxProperty(c.Id,slot.Kind);
        if(key==null)return;
        EditorGUILayout.Space(5);
        EditorGUILayout.LabelField(L("Action effect","Efecto de esta acción"),EditorStyles.boldLabel);
        if(key=="BasicWhipWidth")
        {
            Slider(visuals.FindPropertyRelative(key),WhipWidthLabel,.01f,.3f,1);
            EditorGUILayout.HelpBox(WhipWidthHelp,MessageType.None);return;
        }
        Slider(visuals.FindPropertyRelative(key),key=="EarthTrailWidth"?L("Earth trail width (×)","Anchura del rastro de tierra (×)"):
            L("Ray width (×)","Grosor del rayo (×)"),.1f,2,5);
    }
    public static string WhipWidthLabel=>L("Basic whip visual width (tiles)","Anchura visual del látigo básico (casillas)");
    public static string WhipWidthHelp=>L("Visual thickness only. Target selection and the basic impact area are edited separately below; a wider whip does not add targets.",
        "Solo grosor visual. La selección de objetivo y el área de impacto básico se editan por separado; ensanchar el látigo no añade objetivos.");
    public static string VfxProperty(string characterId,string action)
    {
        var kind=CharacterVfxGeometry.Kind(characterId,action);
        return kind==CharacterVfxKind.Whip?"BasicWhipWidth":kind==CharacterVfxKind.EarthTrail?"EarthTrailWidth":kind==CharacterVfxKind.Ray?
            action==CharacterMotionPreview.Basic?"BasicRayWidth":"AbilityRayWidth":null;
    }
    void DrawAction(SerializedProperty p,Slot slot,CharacterDefinition character)
    {
        EditorGUILayout.LabelField(L("Character animation","Animación del personaje"),EditorStyles.boldLabel);
        Slider(p.FindPropertyRelative("PlaybackSpeed"),L("Playback speed (×)","Velocidad de animación (×)"),.05f,4,100);
        Slider(p.FindPropertyRelative("PreparationSpeed"),L("Preparation (×)","Preparación (×)"),.05f,4,100);
        Slider(p.FindPropertyRelative("ReleaseSpeed"),L("Release (×)","Lanzamiento (×)"),.05f,4,100);
        Slider(p.FindPropertyRelative("RecoverySpeed"),L("Recovery (×)","Recuperación (×)"),.05f,4,100);
        Slider(p.FindPropertyRelative("VisualDuration"),L("Visual duration (0 = inherited)","Duración visual (0 = heredada)"),0,4,60);
        cameraOptions=EditorGUILayout.Foldout(cameraOptions,L("Camera","Cámara"),true);
        if(cameraOptions)
        {
            var custom=p.FindPropertyRelative("OverrideImpactDefaults");
            var shake=p.FindPropertyRelative("ShakeOnImpact");var crack=p.FindPropertyRelative("CrackOnImpact");
            bool critical=character.Id=="atong"&&slot.Property=="Main";
            bool suggestedShake=StrongImpactDefaults.SuggestedShake(character.Id,slot.Kind,critical);
            bool suggestedCrack=StrongImpactDefaults.Suggested(character.Id,slot.Kind,critical);
            EditorGUILayout.PropertyField(p.FindPropertyRelative("ShakeOnAction"),new GUIContent(L("Shake on action","Sacudida al actuar")));
            EditorGUI.BeginChangeCheck();
            bool nextShake=EditorGUILayout.Toggle(L("Shake on impact","Sacudida al impactar"),shake.boolValue||(!custom.boolValue&&suggestedShake));
            bool nextCrack=EditorGUILayout.Toggle(L("Cracks on impact","Grietas al impactar"),crack.boolValue||(!custom.boolValue&&suggestedCrack));
            if(EditorGUI.EndChangeCheck()){custom.boolValue=true;shake.boolValue=nextShake;crack.boolValue=nextCrack;}
            EditorGUILayout.LabelField(custom.boolValue?L("Custom contact feedback","Impacto personalizado"):L("Suggested contact feedback","Impacto sugerido"),EditorStyles.miniLabel);
            if(GUILayout.Button(L("Restore suggested impacts","Restaurar impactos sugeridos"),EditorStyles.miniButton))
            {custom.boolValue=false;shake.boolValue=false;crack.boolValue=false;}
            Slider(p.FindPropertyRelative("ShakeAmplitude"),L("Amplitude","Amplitud"),0,.06f,.06f);
            Slider(p.FindPropertyRelative("ShakeDuration"),L("Duration (s)","Duración (s)"),.01f,.4f,.4f);
            Slider(p.FindPropertyRelative("ShakeFrequency"),L("Frequency (Hz)","Frecuencia (Hz)"),1,60,60);
        }
        clips=EditorGUILayout.Foldout(clips,L("Frames for this direction","Fotogramas de esta dirección"),true);
        if(clips)
        {
            var dirs=p.FindPropertyRelative("DirectionalClips");
            if(dirs.arraySize<8)dirs.arraySize=8;
            BalanceEditorLabels.Draw(dirs.GetArrayElementAtIndex((int)facing).FindPropertyRelative("Frames"),L("Frames","Fotogramas"));
        }
    }
    void Slider(SerializedProperty property,string title,float floor,float defaultMax,float ceiling,float? shown=null,string rangeKey=null)
    {
        if(property==null)return;
        string key="MonsterPouch.AnimationRange."+(rangeKey??property.name);
        var bounds=SliderBounds(key,floor,defaultMax,ceiling);float low=bounds.x,high=bounds.y;
        if(ranges)
        {
            using(new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(title,EditorStyles.miniLabel);
                float a=EditorGUILayout.DelayedFloatField(low,GUILayout.Width(57));
                GUILayout.Label("–",GUILayout.Width(10));
                float b=EditorGUILayout.DelayedFloatField(high,GUILayout.Width(57));
                if(Finite(a)&&Finite(b)&&a>=floor&&b<=ceiling&&a<b) {
                    if(a!=low)EditorPrefs.SetFloat(key+".low",low=a);
                    if(b!=high)EditorPrefs.SetFloat(key+".high",high=b);
                }
            }
        }
        EditorGUI.BeginChangeCheck();
        float current=shown??property.floatValue;
        if(!Finite(current))current=low;
        // Existing values outside a newly chosen window remain visible and unchanged until edited.
        float displayLow=Mathf.Min(low,current),displayHigh=Mathf.Max(high,current);
        float next=EditorGUILayout.Slider(title,current,displayLow,displayHigh);
        if(EditorGUI.EndChangeCheck())property.floatValue=next;
    }
    static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
    public static Vector2 SliderBounds(string key,float floor,float defaultMax,float ceiling)
    {
        float low=EditorPrefs.GetFloat(key+".low",floor),high=EditorPrefs.GetFloat(key+".high",defaultMax);
        if(!Finite(low))low=floor;if(!Finite(high))high=defaultMax;
        low=Mathf.Clamp(low,floor,ceiling);high=Mathf.Clamp(high,floor,ceiling);
        if(high<=low){low=floor;high=Mathf.Clamp(defaultMax,floor,ceiling);if(high<=low)high=ceiling;}
        return new Vector2(low,high);
    }
    public static ProjectileVisualSlot[] ProjectileSlots(Slot slot)
    {
        if(slot.Source is CharacterAttack a)return a.ProjectileVisuals??Array.Empty<ProjectileVisualSlot>();
        if(slot.Source is CharacterAbility s)return s.ProjectileVisuals??Array.Empty<ProjectileVisualSlot>();
        return Array.Empty<ProjectileVisualSlot>();
    }
    public static bool HasProjectileTravel(Slot slot)=>ProjectileSlots(slot).Any(p=>p!=null);
    public static bool HasSummons(CharacterDefinition character)
    {
        if(character==null)return false;
        var definition=character.CreateRuntimeDefinition();
        var effects=new[]{definition.BaseAbility,definition.PassiveAbility}.Concat(definition.Tricks??Array.Empty<TrickDefinition>());
        return effects.Any(e=>e!=null&&(e.EffectId=="anuik-clone"||e.EffectId==BrolReworkDefinition.Main||
            e.EffectId==BrolReworkDefinition.Passive||e.EffectId==BrolReworkDefinition.Grove||
            e.EffectId==FloruReworkDefinition.Main||e.EffectId==WudoReworkDefinition.Main||e.EffectId==JazzyReworkDefinition.Main));
    }
    void PrepareFlight(Slot slot,CharacterDefinition c)
    {
        var all=ProjectileSlots(slot).Where(v=>v!=null).ToArray();
        if(all.Length==0){if(flightOwner!=null)ResetFlight();return;}
        var chosen=all[Mathf.Clamp(variant,0,all.Length-1)];
        if(flightOwner==slot.Source&&flightSlot==chosen)return;
        ResetFlight();flightOwner=slot.Source;flightSlot=chosen;
        try {flight=new ProjectileVisualPlayback(c,slot.Source,chosen);}
        catch(InvalidOperationException ex){flightError=ex.Message;}
    }
}
