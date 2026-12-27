using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // A collection-specific entry point. Match inspection and deck pickers keep their existing sheet.
    public static class LobbyCharacterSheet
    {
        public sealed class Skill
        {
            public int Index;public TrickDefinition Ability;public bool Round;
            public string Title(UnitDefinition owner)=>Index==-2?GameText.BasicAttackName(owner):GameText.AbilityName(Ability);
        }
        static bool Exists(TrickDefinition value)=>value!=null&&
            (!string.IsNullOrWhiteSpace(value.EffectId)||!string.IsNullOrWhiteSpace(value.Id))&&
            !AbilityBalance.IsRetiredArmorEffect(value.EffectId??value.Id);
        public static bool Applies(int pickerSlot,MatchPhase phase)=>pickerSlot>=-2&&phase==MatchPhase.Menu;
        public static Skill[] Skills(UnitDefinition owner)
        {
            var result=new List<Skill>{new Skill{Index=-2,Round=true}};
            bool main=Exists(owner.BaseAbility)&&owner.BaseAbility.EffectId!="martio-orbits";
            bool passive=Exists(owner.PassiveAbility);
            if(main)result.Add(new Skill{Index=-1,Ability=owner.BaseAbility,Round=true});
            if(passive&&(!main||owner.PassiveAbility.EffectId!=owner.BaseAbility.EffectId))
                result.Add(new Skill{Index=-3,Ability=owner.PassiveAbility,Round=true});
            foreach(int i in owner.TrickDisplayOrder())if(Exists(owner.Tricks[i]))
                result.Add(new Skill{Index=i,Ability=owner.Tricks[i]});
            return result.ToArray();
        }
        public static string CompactStats(OwnedUnit owned,bool es)
        {
            var values=new List<string>();
            ReadStats(owned,(glyph,value)=>{
                string label=glyph==LobbyGlyph.Health?(es?"VIDA":"HP"):glyph==LobbyGlyph.Damage?(es?"DAÑO":"DMG"):(es?"ATQ/S":"ATK/S");
                values.Add(label+" "+value);
            });
            return string.Join("   ·   ",values);
        }
        internal static void ReadStats(OwnedUnit owned,Action<LobbyGlyph,string> show)
        {
            var stats=UnitStats.FromDefinition(owned.Definition,owned,false);
            void Add(LobbyGlyph glyph,float value){if(value>0)show(glyph,value.ToString("0.##",CultureInfo.InvariantCulture));}
            Add(LobbyGlyph.Health,stats.MaxHealth);
            Add(LobbyGlyph.Damage,stats.Attack);
            Add(LobbyGlyph.AttackSpeed,stats.AttackInterval>0?1/stats.AttackInterval:0);
        }
        public static Color Accent(string id)
        {
            switch(BriefCollectionFilter.FactionOf(id))
            {
                case "volkanar":return new Color32(171,113,101,255);
                case "aquarion":return new Color32(97,157,170,255);
                case "naturalis":return new Color32(130,161,112,255);
                case "geothar":return new Color32(168,144,107,255);
                case "aireola":return new Color32(134,141,181,255);
                default:return new Color32(140,158,162,255);
            }
        }
    }

    public sealed partial class LocalGameUI
    {
        void DrawLobbyCharacterStats(RectTransform box, OwnedUnit owned)
        {
            var stack = Panel(box,"Lobby character stats",new Rect(19,88,187,204),Color.clear,false);
            int index = 0;
            LobbyCharacterSheet.ReadStats(owned,(glyph,value)=>
            {
                bool es = GameText.Spanish;
                string title = glyph==LobbyGlyph.Health ? (es?"Vida":"HP") :
                               glyph==LobbyGlyph.Damage ? (es?"Daño":"Damage") : (es?"Vel. de ataque":"Attack speed");
                var row = HudPlate(stack,"Stat "+glyph,new Rect(0,index*68,187,61),new Color32(25,45,57,213),13);
                LobbyIcon(row,glyph,new Rect(7,12,37,37));
                var number = Label(row,value+(glyph==LobbyGlyph.AttackSpeed?"/s":""),new Rect(52,0,129,40),29,
                    LobbyPaper,FontStyle.Bold,TextAnchor.MiddleLeft);
                number.name="Stat value";
                var label = LobbyNumber(row,title,new Rect(52,35,131,23),17,new Color32(204,225,226,255),TextAnchor.MiddleLeft);
                label.name="Stat label";label.horizontalOverflow=HorizontalWrapMode.Overflow;
                index++;
            });
        }
        public void OpenLobbyCharacterDetails(string id,int selection=-2,Action returnToCollection=null)
        {
            if(Match==null||Match.Phase!=MatchPhase.Menu)return;
            var definition=Match.Config.Get(id);if(!CanInspectCollectionCharacter(definition))return;
#if !ERONYA_BOT_BETA
            if (SelectedLobbyMode == "bot") definition = definition.ForSoloBalance();
#endif
            ShowLobbyCharacterDetails(new OwnedUnit(definition),selection,returnToCollection??(()=>ShowCollectionPage(definition.IsMonster)));
        }
        // A tall phone gives the stage extra height without extra width. Compute
        // one size for the base and costume from their calibrated feet and body.
        static float CharacterDetailFigureHeight(string id,float width,float available)
        {
            Sprite original=PlayableMenuIdle.Illustration(id);
            if(original==null)return Mathf.Min(width,available);
            Bounds baseBox=original.bounds;
            Vector2 pivot=MenuFigureRegistration.SourceFeet(id,baseBox);
            float half=Mathf.Max(pivot.x-baseBox.min.x,baseBox.max.x-pivot.x);
            float tall=baseBox.size.y;
            var skin=CharacterSkinCatalog.ForCharacter(id);
            if(skin!=null&&CharacterSkinBodyRegistration.TryMenu(skin,out _,out var body,out var costume,out var feet))
            {
                var art=CharacterSkinArtwork.Preview(skin).bounds;
                float ratio=body.size.y/Mathf.Max(.001f,costume.size.y);
                half=Mathf.Max(half,ratio*Mathf.Max(feet.x-art.min.x,art.max.x-feet.x));
                tall=Mathf.Max(tall,(art.max.y-feet.y)*ratio);
            }
            // Reserve room on both sides for breathing and the outer outline.
            float fit=Mathf.Min(available/Mathf.Max(.001f,tall),width*.48f/Mathf.Max(.001f,half));
            return Mathf.Min(available,baseBox.size.y*fit);
        }

        void ShowLobbyCharacterDetails(OwnedUnit owned,int selection,Action close)
        {
            if(Match?.Phase!=MatchPhase.Menu||owned==null||!CanInspectCollectionCharacter(owned.Definition))return;
            CloseModal();inspected=owned;inspectedEnemy=false;
            float top=LobbyTop,height=Mathf.Max(700,LobbyFooterTop-top);
            var accent=LobbyCharacterSheet.Accent(owned.Definition.Id);var cream=new Color32(255,248,230,255);var textInk=new Color32(35,53,65,255);
            modal=Panel(CanvasRoot,"Character details",new Rect(0,top,540,height),LobbyInk,false);
            LobbyModalFrost.Attach(modal);
            var box=Panel(modal,"Lobby character sheet",new Rect(0,0,540,height),Color.clear,false);
            DismissOnOutside(modal,close);
            var backdrop=box.gameObject.AddComponent<LobbyCharacterBackdrop>();backdrop.Accent=accent;backdrop.raycastTarget=true;
#if ERONYA_BOT_BETA
            var name=Label(box,owned.Definition.DisplayName.ToUpperInvariant(),new Rect(26,16,398,57),36,LobbyPaper,FontStyle.Bold,TextAnchor.MiddleLeft);
#else
            // ComposeCharacterSkinDetails moves the sheet behind a scrolling mask.
            // The fixed header, like the back button, must live outside that mask.
            var role=LeaderBadgeArtwork.Place(modal,owned.Definition,new Rect(18,20,49,49));
            var name=Label(box,owned.Definition.DisplayName.ToUpperInvariant(),role==null?new Rect(26,16,398,57):new Rect(75,16,349,57),36,LobbyPaper,FontStyle.Bold,TextAnchor.MiddleLeft);
#endif
            name.name="Lobby character name";name.resizeTextForBestFit=true;name.resizeTextMinSize=24;name.resizeTextMaxSize=36;
            GameButton(box,"‹",new Rect(444,11,76,76),close,false,34,"UI_volver").name="character-details-back";
            DrawLobbyCharacterStats(box,owned);
            const float figureWidth=312;
            float figureHeight=CharacterDetailFigureHeight(owned.Definition.Id,figureWidth,Mathf.Max(287,height*.60f-91));
            float stageHeight=Mathf.Max(287,figureHeight);
            var stage=Panel(box,"Lobby figure stage",new Rect(214,91,figureWidth,stageHeight),Color.clear,false);
            Figure(stage,owned.Definition.Id,new Rect(0,stageHeight-figureHeight,figureWidth,figureHeight),false,context:LobbyArtworkContext.CharacterSelection);
            var figure=stage.GetComponentInChildren<LobbyFrameGraphic>();
            LobbyCharacterFigurePlayback figurePlayback=null;
            if(figure!=null){figurePlayback=figure.gameObject.AddComponent<LobbyCharacterFigurePlayback>();figurePlayback.Configure(figure,owned.Definition.Id);}

            float selectorTop=stage.anchoredPosition.y*-1+stage.rect.height-8;
            var strip=Panel(box,"Lobby skill strip",new Rect(0,selectorTop,540,height-selectorTop),Color.clear,false);
            HudPlate(strip,"Skill panel shadow",new Rect(7,4,526,height-selectorTop-7),new Color32(22,39,53,180),22);
            HudPlate(strip,"Skill panel",new Rect(7,0,526,height-selectorTop-7),cream,22);
            var skills=LobbyCharacterSheet.Skills(owned.Definition);
            var selected=skills.FirstOrDefault(s=>s.Index==selection)??skills[0];
            var choices=new Dictionary<int,RectTransform>();
            float cell=68,gap=Mathf.Min(10,(502-skills.Length*cell)/(float)Mathf.Max(1,skills.Length-1));
            float left=(540-(skills.Length*cell+(skills.Length-1)*gap))*.5f;
            var indicator=HudPlate(strip,"Selected skill pointer",new Rect(0,83,22,4),textInk,2);
            HudPlate(strip,"Skill separator",new Rect(26,93,488,1),new Color32(211,207,186,255),1);
            var title=Label(strip,"",new Rect(26,103,488,46),28,Color.Lerp(textInk,accent,.27f),FontStyle.Bold,TextAnchor.MiddleLeft);
            title.name="Lobby selected skill name";title.resizeTextForBestFit=true;title.resizeTextMinSize=21;title.resizeTextMaxSize=28;
            const float descriptionTop=160;
            float textHeight=Mathf.Max(72,strip.rect.height-descriptionTop-10);
            var viewport=HitArea(strip,"Lobby description viewport",new Rect(26,descriptionTop,488,textHeight));viewport.gameObject.AddComponent<RectMask2D>();
            var description=Label(viewport,"",new Rect(0,0,488,textHeight),22,textInk,FontStyle.Normal,TextAnchor.UpperLeft);description.name="Lobby skill description";
            var scroll=viewport.gameObject.AddComponent<MenuCollectionScroll>();scroll.Owner=this;scroll.viewport=viewport;scroll.content=description.rectTransform;
            scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;viewport.GetComponent<Image>().raycastTarget=true;
            void Select(LobbyCharacterSheet.Skill skill,bool previewMotion=true)
            {
                if(skill.Index>=0&&OwnsCollectionCharacter(owned.Definition)&&!ObserveEconomyTutorialView("ability"))return;
                selected=skill;title.text=skill.Title(owned.Definition);
                if(previewMotion)figurePlayback?.Play(skill.Index,skill.Ability?.EffectId);
                PlayerDescriptionFormatter.Set(description,skill.Index==-2?BasicAttackDetailContent(owned):AbilityDetailContent(owned,skill.Ability),cream);
                description.rectTransform.sizeDelta=new Vector2(488,Mathf.Max(textHeight,description.preferredHeight+8));scroll.verticalNormalizedPosition=1;
                foreach(var pair in choices)
                {
                    var graphic=pair.Value.GetComponent<LobbyCharacterSkillGraphic>();graphic.Selected=pair.Key==skill.Index;graphic.SetVerticesDirty();
                    if(graphic.Selected)indicator.anchoredPosition=new Vector2(pair.Value.anchoredPosition.x+cell*.5f-11,-83);
                }
            }
            for(int i=0;i<skills.Length;i++)
            {
                var skill=skills[i];var tile=Panel(strip,"lobby-skill-"+skill.Index,new Rect(left+i*(cell+gap),8,cell,cell),Color.clear,false);
                var shape=tile.gameObject.AddComponent<LobbyCharacterSkillGraphic>();shape.Round=skill.Round;
                var button=tile.gameObject.AddComponent<Button>();shape.Motion=RetroButtonMotion.Bind(tile,button,shape);
                var artwork=Panel(tile,"Skill artwork mask",new Rect(5,5,58,58),Color.clear,false);
                var maskShape=artwork.gameObject.AddComponent<LobbyCharacterSkillGraphic>();maskShape.Round=skill.Round;maskShape.Border=false;
                artwork.gameObject.AddComponent<Mask>().showMaskGraphic=false;
                if(skill.Index==-2)AbilityIllustration(artwork,AbilityUiCatalog.Get(owned.Definition.Id+"/basic"),owned.Definition.Id+"/basic",owned.Definition.Id,new Rect(-2,-2,62,62));
                else AbilityIllustration(artwork,skill.Ability,owned.Definition.Id,new Rect(-2,-2,62,62));
                choices.Add(skill.Index,tile);button.onClick.AddListener(()=>ClickWithSound(()=>Select(skill),"UI_seleccionar"));
            }
            Select(selected,false);ComposeCharacterSkinDetails(box,owned,()=>selected.Index,close,height);RaiseMenuNavigation();
        }
    }

    // Local playback only: leaves the global Home/Brief animation preference unchanged.
    public sealed class LobbyCharacterFigurePlayback:MonoBehaviour
    {
        LobbyFrameGraphic figure;float age;Vector2 rest;CharacterMotionFigureGraphic illustrated;
        public bool UsesCombatIdleFallback=>figure!=null&&!figure.UsesIllustratedIdle&&!figure.HasAuthoredFrames;
        public void Configure(LobbyFrameGraphic value,string id)
        {
            figure=value;rest=figure.rectTransform.anchoredPosition;
            if(figure.UsesIllustratedIdle)return;
            figure.Configure(id,true,LobbyArtworkContext.CharacterSelection,false);
            var child=new GameObject("Illustrated character motion",typeof(RectTransform),typeof(CanvasRenderer));var rect=(RectTransform)child.transform;
            rect.SetParent(figure.transform,false);rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
            illustrated=child.AddComponent<CharacterMotionFigureGraphic>();
            if(illustrated.Configure(id))figure.enabled=false;
            else{Destroy(child);illustrated=null;}
        }
        public void Play(int index,string effectId)=>illustrated?.Play(index,effectId);
        void Update()
        {
            if(figure==null||figure.UsesIllustratedIdle)return;age+=Time.unscaledDeltaTime;float cycle=Mathf.Repeat(age,5.5f);
            figure.SampleFrame(Mathf.Clamp01(cycle/2.5f),cycle<2.5f);
            // A missing lobby clip retains the real UnitArt idle. A small float gives
            // one-frame art (including Martio) a resting motion without deforming it.
            figure.rectTransform.anchoredPosition=rest+(UsesCombatIdleFallback?Vector2.up*(Mathf.Sin(age*Mathf.PI*2/3.2f)*2.5f):Vector2.zero);
        }
        void OnDisable(){if(figure!=null)figure.rectTransform.anchoredPosition=rest;}
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LobbyCharacterSkillGraphic:MaskableGraphic
    {
        public bool Round,Selected,Border=true;
        internal RetroButtonMotion Motion;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect=rectTransform.rect;
            float radius=Round?rect.width*.5f:13;
            if(!Border) { LobbyControlFace.Round(mesh,rect,radius,Color.white,Color.white); return; }
            Color fill=Selected?new Color32(255,205,74,255):new Color32(80,111,123,255);
            LobbyControlFace.Draw(mesh,rect,fill,new Color32(37,54,66,255),Color.white,Motion,radius);
        }
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LobbyCharacterBackdrop : MaskableGraphic
    {
        internal Color Accent;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = rectTransform.rect;
            Color night = new Color32(32,49,67,255);
            Color high = Color.Lerp(night, Accent, .31f);
            Color low = Color.Lerp(night, Accent, .75f);
            high.a = .74f;
            low.a = .40f;
            mesh.AddVert(new Vector2(r.xMin,r.yMin),low,Vector2.zero);
            mesh.AddVert(new Vector2(r.xMin,r.yMax),high,Vector2.zero);
            mesh.AddVert(new Vector2(r.xMax,r.yMax),high,Vector2.zero);
            mesh.AddVert(new Vector2(r.xMax,r.yMin),low,Vector2.zero);
            mesh.AddTriangle(0,1,2);mesh.AddTriangle(0,2,3);
            var center = new Vector2(r.xMin+r.width*.68f,r.yMax - r.height*.35f);
            Color glow = Color.Lerp(Accent, Color.white,.58f);glow.a=.55f;
            SoftEllipse(mesh,center,new Vector2(r.width*.32f,r.height*.30f),glow);
        }

        static void SoftEllipse(VertexHelper mesh,Vector2 center,Vector2 radii,Color tint)
        {
            int first=mesh.currentVertCount;
            mesh.AddVert(center,tint,Vector2.zero);
            tint.a=0;
            const int steps=48;
            for(int i=0;i<steps;i++)
            {
                float angle=2*Mathf.PI*i/steps;
                mesh.AddVert(center+new Vector2(radii.x*Mathf.Cos(angle),radii.y*Mathf.Sin(angle)),tint,Vector2.zero);
            }
            for(int i=0;i<steps;i++)mesh.AddTriangle(first,first+1+(i+1)%steps,first+1+i);
        }
    }
}
