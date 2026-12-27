using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // Eronys and their leaders have public sheets while still locked. Secret
        // Monsters/Whelps require ownership; an unavailable profile stays closed.
        bool OwnsCollectionCharacter(UnitDefinition definition)=>definition!=null&&
            (ViewingDuelDeck?CurrentCanonicalLobbyProfile?.CharacterIds.Contains(definition.Id)==true:
             guestProfileError==null&&guestProfile!=null&&
             (
#if !ERONYA_BOT_BETA
              definition.Id=="miko"?guestProfile.CanPlayMiko():
#endif
              guestProfile.CollectionMode==MonsterPouch.Gameplay.Profiles.GuestCollectionMode.Legacy||guestProfile.OwnsCharacter(definition.Id)));
        bool CanInspectCollectionCharacter(UnitDefinition definition)=>definition!=null&&guestProfileError==null&&guestProfile!=null&&
            CollectionCharacterPresentation.CanInspect(definition,OwnsCollectionCharacter(definition));

        void ReturnToCharacterPicker(int pickerSlot,bool monsters)
        {
            if(pickerSlot==-2)ShowCollectionPage(monsters);
            else OpenCharacterPicker(pickerSlot,browsingShelf);
        }

        void ShowCharacterPreview(UnitDefinition definition,int pickerSlot,bool monsters,int? selectedSlot=null)
        {
            if(Match.Phase!=MatchPhase.Menu||definition==null)return;
            int? destination=selectedSlot??(pickerSlot>=0?(int?)pickerSlot:null);
            if(definition.IsMonster)destination=-1;
            if(modal==null||modal.name!="Character selection")ReturnToCharacterPicker(pickerSlot,monsters);
            var grid=modal.Find("Collection panel/Collection viewport/Collection grid") as RectTransform;
            if(grid!=null)grid.parent.GetComponent<CollectionGridWindow>()?.EnsureVisible(definition.Id);
            var card=grid!=null?grid.Find("loadout-"+definition.Id) as RectTransform:null;
            if(card==null)return;
            if(collectionActions!=null){collectionActions.gameObject.SetActive(false);Destroy(collectionActions.gameObject);}
            collectionActions=HudPlate(grid,"Character actions",new Rect(card.anchoredPosition.x,-card.anchoredPosition.y+card.rect.height,card.rect.width,148),LobbyInk,14);
            collectionActions.GetComponent<Image>().raycastTarget=true;
            Action dismissActions=()=>{RetireCollectionPart(collectionActions);collectionActions=null;};
            var viewport=(RectTransform)grid.parent;
            var backdrop=viewport.GetComponent<CollectionActionBackdrop>();
            if(backdrop==null)backdrop=viewport.gameObject.AddComponent<CollectionActionBackdrop>();
            backdrop.Configure(dismissActions);
            DismissOnOutside(collectionActions,dismissActions,viewport);
            bool canInspect=CanInspectCollectionCharacter(definition);
            var details=Button(collectionActions,GameText.Spanish?"DETALLE":"DETAIL",new Rect(4,4,104,68),()=>
            {
                if(!CanInspectCollectionCharacter(definition))return;
                Action back=()=>ShowCharacterPreview(definition,pickerSlot,monsters,destination);
                if(LobbyCharacterSheet.Applies(pickerSlot,Match.Phase))OpenLobbyCharacterDetails(definition.Id,-2,back);
                else ShowAbilityCard(new OwnedUnit(definition),false,true,-1,back);
            },canInspect?new Color(.20f,.73f,.94f):new Color(.37f,.39f,.40f),canInspect?Color.white:new Color(.69f,.70f,.70f),20,"UI_panel_abrir");
            details.name="character-preview-details";
            details.GetComponent<Button>().interactable=canInspect;
            if(!canInspect)
            {
                SetRect(details.GetComponentInChildren<Text>().rectTransform,new Rect(5,30,94,34));
                var padlock=Panel(details,"Collection detail locked",new Rect(44,4,30,40),Color.clear,false);
                padlock.localScale=Vector3.one*.55f;
                Panel(padlock,"Shackle border",new Rect(4,0,22,24),ink,false);
                Panel(padlock,"Closed shackle",new Rect(7,3,16,18),paper,false);
                Panel(padlock,"Shackle opening",new Rect(11,7,8,14),ink,false);
                var body=Panel(padlock,"Lock body",new Rect(0,16,30,24),paper,false);PixelBorder(body,ink,2);
                Panel(body,"Keyhole",new Rect(13,8,4,8),ink,false);
            }
            var shownDecks=decks;
            var use=Button(collectionActions,GameText.Spanish?"USAR":"USE",new Rect(4,76,104,68),()=>
            {
                if(shownDecks!=decks || (ViewingDuelDeck && (CurrentCanonicalLobbyProfile?.UserId!=duelRoster?.Owner||shownDecks!=decks)))return;
                var owned=definition.IsMonster?AvailableMonsterIdsForDeck:SelectableWhelps;
                if(owned!=null&&!owned.Contains(definition.Id))return;
                if(!destination.HasValue){PlaySound("UI_panel_abrir");ShowCharacterDestinationPicker(definition,pickerSlot,monsters);return;}
                if(Match.Phase!=MatchPhase.Menu||!decks.Assign(destination.Value,definition.Id,Match.Config,AvailableWhelpIdsForDeck,AvailableMonsterIdsForDeck))return;
                ApplyDeck();PersistDeck();
                PlaySound(definition.IsMonster?"UI_heroe_equipar":"UI_confirmar");
                if(RefreshOpenBriefAfterDeckChange())return;
                CloseModal();RenderPage();
                if(pickerSlot==-2)ReturnToCharacterPicker(pickerSlot,monsters);
            },new Color(.26f,.76f,.19f),Color.white,21,null);
            use.name="character-preview-use";
            var available=definition.IsMonster?AvailableMonsterIdsForDeck:SelectableWhelps;
            use.GetComponent<Button>().interactable=available==null||available.Contains(definition.Id);
            // Keep both touch targets visible even in the collection's last row.
            float bottom=-collectionActions.anchoredPosition.y+148;
            var scroll=grid.parent.GetComponent<ScrollRect>();scroll.StopMovement();
            float offset=Mathf.Max(grid.anchoredPosition.y,bottom-scroll.viewport.rect.height);
            grid.anchoredPosition=new Vector2(0,Mathf.Clamp(offset,0,grid.rect.height-scroll.viewport.rect.height));
        }

        void ShowCharacterDestinationPicker(UnitDefinition definition,int pickerSlot,bool monsters)
        {
            if(Match.Phase!=MatchPhase.Menu)return;
            CloseModal();
            modal=Panel(CanvasRoot,"Character destination",new Rect(0,0,540,960),new Color(.015f,.055f,.06f,.86f));
            var owner=decks;
            var picker=modal;
            bool CurrentPicker()=>modal==picker && owner==decks && (!ViewingDuelDeck||
                (CurrentCanonicalLobbyProfile?.UserId==duelRoster?.Owner && owner==decks));
            Action back=()=>{if(CurrentPicker())ShowCharacterPreview(definition,pickerSlot,monsters);};
            modal.gameObject.AddComponent<Button>().onClick.AddListener(()=>back());
            var box=BluePanel(modal,"Character destination panel",new Rect(16,150,508,660),paper);
            DismissOnOutside(box,back);
            box.gameObject.AddComponent<Button>().transition=Selectable.Transition.None;
            Label(box,GameText.Spanish?"ELIGE UNA CASILLA":"CHOOSE A SLOT",new Rect(16,22,396,36),28,blueFrame,FontStyle.Bold,TextAnchor.MiddleLeft);
            Label(box,"Brief "+(ActiveDeck+1)+" · "+definition.DisplayName,new Rect(16,66,396,28),21,blueFrame,FontStyle.Normal,TextAnchor.MiddleLeft);
            GameButton(box,"‹",new Rect(424,18,68,68),back,false,34,"UI_volver").name="character-slots-back";
            for(int slot=0;slot<Match.Config.SelectionLimit;slot++)
            {
                int target=slot;
                string current=decks.Current.Whelps[slot];
                var button=GameButton(box,"",new Rect(slot==6?136:16+(slot%2)*244,116+(slot/2)*120,236,104),
                    ()=>{if(CurrentPicker())ShowCharacterPreview(definition,pickerSlot,monsters,target);},soundId:"UI_seleccionar");
                button.name="character-slot-"+slot;
                if(!string.IsNullOrEmpty(current))SelectionFigure(button,current,new Rect(5,19,67,70));
                else Label(button,"+",new Rect(9,26,58,58),38,Color.white,FontStyle.Bold);
                Label(button,(GameText.Spanish?"CASILLA ":"SLOT ")+(slot+1),new Rect(78,13,138,25),17,Color.white,FontStyle.Bold,TextAnchor.MiddleLeft);
                Label(button,string.IsNullOrEmpty(current)?(GameText.Spanish?"Libre":"Empty"):
                    Match.Config.Get(current)?.DisplayName??current,new Rect(78,40,138,53),21,Color.white,FontStyle.Normal,TextAnchor.MiddleLeft);
            }
            Label(box,GameText.Spanish?"Después, pulsa Usar para confirmar.":"Then tap Use to confirm.",
                new Rect(16,606,476,31),19,blueFrame,FontStyle.Normal);
        }
    }
}
