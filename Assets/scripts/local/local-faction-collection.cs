using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        void FactionImage(Transform parent,Sprite sprite,Rect bounds,string name)
        {
            var target=Panel(parent,name,bounds,Color.clear,false);var image=target.gameObject.AddComponent<Image>();
            image.sprite=sprite;image.preserveAspect=true;image.raycastTarget=false;
        }
        bool collectionAll=true;
        public bool CollectionShowsAll=>collectionPickerSlot==-2 && collectionAll;
        void ChooseCollectionCategory(RectTransform box,bool? heroes)
        {
            bool changed=collectionAll!=!heroes.HasValue||heroes.HasValue&&collectionMonsters!=heroes.Value;
            if(changed)PlaySound("UI_cambiar_pestana");
            collectionAll=!heroes.HasValue;if(heroes.HasValue)collectionMonsters=heroes.Value;if(changed)collectionScrollOffset=0;
            RefreshCollectionView(box,-2,collectionMonsters);
        }
        void RenderFactionCollectionFilters(RectTransform row,RectTransform box)
        {
            GameButton(row,GameText.Spanish?"TODOS":"ALL",new Rect(0,0,100,68),()=>ChooseCollectionCategory(box,null),collectionAll,18).name="ALL";
            GameButton(row,CharacterCatalogLabels.Group(true,GameText.Spanish).ToUpperInvariant(),new Rect(108,0,112,68),()=>ChooseCollectionCategory(box,true),!collectionAll&&collectionMonsters,16).name="MONSTERS";
            GameButton(row,CharacterCatalogLabels.Group(false,GameText.Spanish).ToUpperInvariant(),new Rect(228,0,112,68),()=>ChooseCollectionCategory(box,false),!collectionAll&&!collectionMonsters,16).name="WHELPS";
            var choice=GameButton(row,BriefCollectionFilter.Label(collectionFaction,GameText.Spanish),new Rect(348,0,136,68),()=>ToggleCollectionFactions(box,-2,collectionMonsters),false,17);
            choice.name="Collection faction filter";SetRect(choice.GetComponentInChildren<Text>().rectTransform,new Rect(5,6,106,56));
            Label(choice,"▾",new Rect(111,6,20,56),17,CardTableTheme.ButtonText,FontStyle.Bold);
        }
        void PopulateFactionCollection(RectTransform box,int slot,bool heroes)
        {
            var heroSource=AvailableMonsterIdsForDeck;var pieceSource=SelectableWhelps;
            var heroAvailable=heroSource==null?null:new HashSet<string>(heroSource,StringComparer.Ordinal);
            var pieceAvailable=pieceSource==null?null:new HashSet<string>(pieceSource,StringComparer.Ordinal);
            var model=FactionCollectionLayout.Build(Match.Config.Units,(slot==-2 && collectionAll)||browsingShelf?(bool?)null:heroes,collectionFaction,collectionOrder,
                unit=>{var owned=unit.IsMonster?heroAvailable:pieceAvailable;return owned==null||owned.Contains(unit.Id);});
            float top=compactCabinet!=null?147:slot==-2?226:172;
            var viewport=HitArea(box,"Collection viewport",new Rect(12,top,484,box.rect.height-top-12));viewport.GetComponent<Image>().color=new Color32(214,222,218,255);
            viewport.gameObject.AddComponent<RectMask2D>();
            // Filtering locked characters (Miko) does not impose a slot quota on legacy decks.
            bool removable = slot >= 0 && AvailableWhelpIdsForDeck == null && !string.IsNullOrEmpty(decks.Current.Whelps[slot]);
            float contentHeight = model.Height + (removable ? 234 : 154);
            var grid=Panel(viewport,"Collection grid",new Rect(0,0,484,Mathf.Max(viewport.rect.height,contentHeight)),Color.clear,false);
            foreach(var group in model.Groups)
            {
                var accent=group.LockedSection?(Color)new Color32(184,190,190,255):LobbyCharacterSheet.Accent(FactionCollectionLayout.Leader(group.Faction));
                var header=Panel(grid,"Faction heading "+group.Id,group.Header,accent,false);
                string leader=FactionCollectionLayout.Leader(group.Faction);
                var icon=leader==null?null:LeaderBadgeArtwork.Get(leader,false);
                if(icon!=null)FactionImage(header,icon,new Rect(8,5,40,38),"Faction emblem "+group.Id);
                string groupName=group.Title(GameText.Spanish);
                var title=Label(header,groupName.ToUpperInvariant(),new Rect(icon==null?12:58,3,360,42),24,new Color32(28,44,47,255),FontStyle.Bold,TextAnchor.MiddleLeft);
                title.name="Faction name "+group.Id;
                Label(header,group.Count.ToString(),new Rect(426,5,46,38),18,new Color32(28,44,47,255),FontStyle.Bold);
            }
            var scroll=viewport.gameObject.AddComponent<MenuCollectionScroll>();scroll.Owner=this;scroll.viewport=viewport;scroll.content=grid;
            scroll.horizontal=false;scroll.vertical=true;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=32;
            viewport.gameObject.AddComponent<CollectionGridWindow>().Configure(scroll,model.Units.Select(u=>u.Id).ToArray(),4,collectionScrollOffset,
                parent=>{var card=Panel(parent,"Collection card",new Rect(0,0,112,152),Color.clear,false);card.gameObject.AddComponent<Image>().raycastTarget=true;card.gameObject.AddComponent<Button>();card.SetAsFirstSibling();return card;},
                (card,index)=>BindFactionCard(card,model.Units[index],slot,model.Units[index].IsMonster?heroAvailable:pieceAvailable),ReleaseCollectionCard,offset=>collectionScrollOffset=offset,
                FactionCollectionLayout.ColumnStride,FactionCollectionLayout.RowStride,FactionCollectionLayout.CardWidth,FactionCollectionLayout.CardHeight,model.Cells);
            if (removable)
            {
                GameButton(grid,"REMOVE FROM BRIEF",new Rect(90,model.Height+158,304,68),() =>
                {
                    if (!decks.Remove(slot,Match.Config,AvailableWhelpIdsForDeck)) return;
                    PlaySound("UI_deseleccionar");
                    ApplyDeck();
                    PersistDeck();
                    if(RefreshOpenBriefAfterDeckChange())return;
                    CloseModal();
                    RenderPage();
                },false,15);
            }
            if(model.Units.Length==0)Label(grid,GameText.Spanish?"Sin personajes.":"No characters.",new Rect(12,28,460,68),22,blueFrame,FontStyle.Bold).name="Collection empty state";
        }
        void BindFactionCard(RectTransform card,UnitDefinition definition,int slot,HashSet<string> available)
        {
            bool heroes=definition.IsMonster;
            card.name="loadout-"+definition.Id;bool selected=heroes?definition.Id==chosen:chosenWhelps.Contains(definition.Id);
            bool unlocked=available==null||available.Contains(definition.Id);
            var drawing=RosterCharacterCard.Draw(card,definition.Id,definition.DisplayName,heroes,selected);
            // Narrative category controls secrecy, independently of the hero/piece
            // equipment slot. Only the figure is desaturated; labels remain legible.
            var presentation=CollectionCharacterPresentation.Artwork(definition,unlocked);
            if(presentation==CollectionCharacterArtwork.Silhouette){drawing.material=null;drawing.color=Color.black;}
            else if(presentation==CollectionCharacterArtwork.Grayscale)
                drawing.gameObject.AddComponent<AbilityAvailabilityVisual>().Configure(()=>false,artwork:new[]{drawing});
            if(selected)Label(card,"✓",new Rect(84,4,22,22),18,new Color(.36f,.27f,.06f),FontStyle.Bold);
            if(!unlocked)
            {
                Panel(card,"Locked character shade",new Rect(5,4,102,110),new Color(0,0,0,.16f),false);
                var padlock=Panel(card,"Closed character lock",new Rect(83,8,36,48),Color.clear,false);padlock.localScale=Vector3.one*.55f;
                Panel(padlock,"Shackle border",new Rect(4,0,28,28),ink,false);Panel(padlock,"Closed shackle",new Rect(7,3,22,22),paper,false);
                Panel(padlock,"Shackle opening",new Rect(12,8,12,17),ink,false);var body=Panel(padlock,"Lock body",new Rect(0,18,36,28),paper,false);PixelBorder(body,ink,2);
                Panel(body,"Keyhole",new Rect(15,7,6,6),ink,false);Panel(body,"Keyhole stem",new Rect(17,12,2,8),ink,false);
                var locked=Panel(card,heroes?"Unavailable Monster":"Unavailable Whelp",new Rect(5,94,102,18),new Color(.04f,.07f,.12f,.92f),false);
                string message=GameText.Spanish?"NO DESBLOQUEADO":"NOT UNLOCKED";
#if !ERONYA_BOT_BETA
                if(definition.Id=="miko"&&!ViewingDuelDeck)message=GameText.Spanish?"GANA VS. BOT":"WIN VS BOT";
#endif
                Label(locked,message,new Rect(0,0,102,18),10,Color.white,FontStyle.Bold);
            }
            card.GetComponent<Button>().onClick.AddListener(()=>ClickWithSound(()=>ShowCharacterPreview(definition,slot,heroes),
                !CanInspectCollectionCharacter(definition)?"UI_bloqueado":
                definition.IsMonster?"UI_heroe_seleccionar":"UI_mini_seleccionar"));
        }
    }
}
