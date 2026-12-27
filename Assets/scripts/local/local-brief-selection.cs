using System.Collections;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        const float CompactShelfScale=.60f;
        const float BriefDrawerDuration=.38f;
        RectTransform compactCabinet, cabinetHome, briefPortraitTray, briefCollectionBox, briefCountPlate;
        Vector2 briefTrayRest, briefDrawerRest;
        int cabinetIndex, briefRenderedDeck;
        readonly string[] briefRenderedIds=new string[8];
        float briefDrawerProgress;
        bool briefDrawerClosing;
        Coroutine cabinetMotion;

        void OpenBriefDrawer(RectTransform cabinet,int slot,bool animate,float initialProgress=1)
        {
            compactCabinet=cabinet;
            briefRenderedDeck=ActiveDeck;briefRenderedIds[0]=chosen;
            for(int i=0;i<7;i++)briefRenderedIds[i+1]=decks.Current.Whelps[i];
            cabinetHome=cabinet.parent as RectTransform;
            cabinetIndex=cabinet.GetSiblingIndex();
            cabinet.SetParent(modal,false);
            var bays=(RectTransform)cabinet.Find("Display bays");
            bays.anchoredPosition=Vector2.zero;
            UpdateBriefSelectionFocus(slot);
            modal.gameObject.AddComponent<Button>().onClick.AddListener(()=>ClickWithSound(CloseBriefDrawer,"UI_panel_cerrar"));
            briefPortraitTray=Panel(modal,"Brief deck portraits",new Rect(0,459,540,67),Color.clear,false);
            // Reuse the plate in the free margin beside the five portraits.
            briefCountPlate=(RectTransform)cabinet.Find(BriefCountName);
            briefCountPlate.SetParent(briefPortraitTray,false);
            briefCountPlate.localScale=Vector3.one*CompactShelfScale;
            briefCountPlate.anchoredPosition=new Vector2(6,-17);
            DrawBriefPortraits(slot);
            briefCollectionBox=BluePanel(modal,"Collection panel",new Rect(16,530,508,430),new Color32(235,238,231,255));
            briefCollectionBox.gameObject.AddComponent<Button>().transition=Selectable.Transition.None;
            var close=GameButton(briefCollectionBox,"×",new Rect(428,4,68,66),CloseBriefDrawer,false,30,"UI_panel_cerrar");
            close.name="Close brief selection";
            DrawShelfTabs(briefCollectionBox,new Rect(10,4,408,66),false,CollectionSection.Characters);
            briefTrayRest=briefPortraitTray.anchoredPosition;
            briefDrawerRest=briefCollectionBox.anchoredPosition;
            briefDrawerClosing=false;
            briefDrawerProgress=animate?0:Mathf.Clamp01(initialProgress);
            // Set the pose synchronously, before Unity can render this root.
            ApplyBriefDrawerPose();
            RenderCollectionFilters(briefCollectionBox,slot,slot<0);
            PopulateCollection(briefCollectionBox,slot,slot<0);
            if(briefDrawerProgress<1)cabinetMotion=StartCoroutine(MoveBriefCabinet(false));
        }

        void UpdateBriefSelectionFocus(int slot)
        {
            foreach(var focus in compactCabinet.GetComponentsInChildren<BriefFigureFocus>())focus.Select(false);
            var bays=compactCabinet.Find("Display bays");
            var target=bays.Find(slot<0?"deck-monster":"deck-slot-"+slot);
            Graphic drawing=target.GetComponentInChildren<LobbyFrameGraphic>();
            if(drawing==null||!drawing.isActiveAndEnabled)
            {
                var art=target.Find("Art");drawing=art!=null?art.GetComponent<Image>():null;
            }
            if(drawing==null||!drawing.isActiveAndEnabled)return;
            var selected=drawing.GetComponent<BriefFigureFocus>()??drawing.gameObject.AddComponent<BriefFigureFocus>();
            selected.Select(true);
        }

        void ClearBriefSelectionFocus(bool immediately)
        {
            if(compactCabinet==null)return;
            foreach(var focus in compactCabinet.GetComponentsInChildren<BriefFigureFocus>())
            {
                if(immediately){focus.ResetPose();Destroy(focus);}else focus.Select(false);
            }
        }

        void RefreshBriefDrawer(int slot)
        {
            UpdateBriefSelectionFocus(slot);
            // Keep the modal, cabinet and motion alive when choosing another slot.
            foreach(Transform child in briefPortraitTray)if(child!=briefCountPlate)RetireCollectionPart(child);
            DrawBriefPortraits(slot);
            RefreshCollectionView(briefCollectionBox,slot,slot<0);
        }

        void DrawBriefPortraits(int slot)
        {
            briefCountPlate.GetComponentInChildren<Text>().text=BriefSlotCount;
            for(int i=0;i<DeckLibrary.DeckCount;i++)DrawDeckPortrait(briefPortraitTray,i,slot);
        }

        partial void OnBriefOccupantChanged(RectTransform slot,string id);

        bool RefreshOpenBriefAfterDeckChange()
        {
            if(compactCabinet==null||briefDrawerClosing)return false;
            RefreshDeckAvailability();
            var bays=(RectTransform)compactCabinet.Find("Display bays");
            bool deckChanged=briefRenderedDeck!=ActiveDeck;
            RefreshBriefOccupant((RectTransform)bays.Find("deck-monster"),chosen,-1,deckChanged);
            for(int i=0;i<7;i++)RefreshBriefOccupant((RectTransform)bays.Find("deck-slot-"+i),decks.Current.Whelps[i],i,deckChanged);
            briefRenderedDeck=ActiveDeck;
            RefreshBriefPodiums(bays);
            RefreshBriefDrawer(collectionPickerSlot);
            return true;
        }

        void RefreshBriefOccupant(RectTransform slot,string id,int index,bool deckChanged)
        {
            if(briefRenderedIds[index+1]==id)
            {
                if(deckChanged&&!string.IsNullOrEmpty(id))OnBriefOccupantChanged(slot,id);
                return;
            }
            briefRenderedIds[index+1]=id;
            // Slot buttons remain alive, so changing a deck cannot lose input.
            foreach(Transform child in slot)RetireCollectionPart(child);
            float width=index<4?116:145;
            Rect bounds=CharacterMenuFigureLayout.ShelfFrame(index<0?216:width,index<0,index<4);
            if(!string.IsNullOrEmpty(id))
            {
                Figure(slot,id,bounds,true,context:LobbyArtworkContext.DeckShelf);
                OnBriefOccupantChanged(slot,id);
            }
            else Label(slot,"+",index<0?new Rect(41,-3,134,105):new Rect(0,12,width,77),48,Color.white,FontStyle.Bold);
        }

        void RefreshBriefPodiums(RectTransform bays)
        {
            RetireCollectionPart(bays.Find("Monster wooden pedestal"));
            for(int i=0;i<7;i++)RetireCollectionPart(bays.Find("Whelp wooden pedestal "+i));
            var skin=CabinetFurniture;
            if(skin==null||skin.Pedestal==null||skin.Shelf==null)return;
            if(HasLobbyCharacter(chosen))Podium(bays,"Monster wooden pedestal",270,291,skin.FeaturedPedestalWidth,skin);
            for(int i=0;i<7;i++)
            {
                if(!HasLobbyCharacter(decks.Current.Whelps[i]))continue;
                float center=i<4?84+i*124:new[]{100f,270f,440f}[i-4];
                Podium(bays,"Whelp wooden pedestal "+i,center,i<4?514:710,i<4?110:130,skin);
            }
            // Furniture is drawn before figures, as on the initial cabinet.
            bays.Find("deck-monster").SetAsLastSibling();
            for(int i=0;i<7;i++)bays.Find("deck-slot-"+i).SetAsLastSibling();
        }

        void ApplyBriefDrawerPose()
        {
            float t=Mathf.SmoothStep(0,1,briefDrawerProgress);
            var destination=new Vector2(270*(1-CompactShelfScale),-4);
            compactCabinet.localScale=Vector3.one*Mathf.Lerp(1,CompactShelfScale,t);
            compactCabinet.anchoredPosition=Vector2.Lerp(Vector2.zero,destination,t);
            float distance=960+briefTrayRest.y;
            briefCollectionBox.anchoredPosition=briefDrawerRest+Vector2.down*((1-t)*distance);
            briefPortraitTray.anchoredPosition=briefTrayRest+Vector2.down*((1-t)*distance);
        }

        IEnumerator MoveBriefCabinet(bool closing)
        {
            float target=closing?0:1;
            do
            {
                yield return null;
                briefDrawerProgress=Mathf.MoveTowards(briefDrawerProgress,target,Time.unscaledDeltaTime/BriefDrawerDuration);
                ApplyBriefDrawerPose();
            }while(!Mathf.Approximately(briefDrawerProgress,target));
            cabinetMotion=null;
            if(closing)CloseModal();
        }

        void CloseBriefDrawer()
        {
            if(compactCabinet==null||briefDrawerClosing)return;
            briefDrawerClosing=true;
            ClearBriefSelectionFocus(false);
            CloseCollectionFactions();
            // Keep the shield active until closing finishes; repeated presses
            // cannot restart the motion or reach controls on the page below.
            var group=modal.GetComponent<CanvasGroup>();
            if(group==null)group=modal.gameObject.AddComponent<CanvasGroup>();
            group.interactable=false;group.blocksRaycasts=true;
            if(cabinetMotion!=null)StopCoroutine(cabinetMotion);
            cabinetMotion=StartCoroutine(MoveBriefCabinet(true));
        }

        void RestoreBriefCabinet()
        {
            if(cabinetMotion!=null){StopCoroutine(cabinetMotion);cabinetMotion=null;}
            ClearBriefSelectionFocus(true);
            if(compactCabinet!=null&&cabinetHome!=null)
            {
                compactCabinet.SetParent(cabinetHome,false);
                compactCabinet.SetSiblingIndex(cabinetIndex);
                compactCabinet.anchoredPosition=Vector2.zero;
                compactCabinet.localScale=Vector3.one;
                briefCountPlate.SetParent(compactCabinet,false);
                briefCountPlate.localScale=Vector3.one;
                SetRect(briefCountPlate,BriefCountBounds);
            }
            compactCabinet=cabinetHome=briefPortraitTray=briefCollectionBox=briefCountPlate=null;
            briefDrawerClosing=false;
        }

        void DrawDeckPortrait(RectTransform tray,int index,int slot)
        {
            string id=decks.Decks[index]?.Monster;
            bool active=index==ActiveDeck, vacant=string.IsNullOrEmpty(id);
            var card=HitArea(tray,"Brief deck portrait "+(index+1),new Rect(83+76*index,0,69,66));
            card.GetComponent<Image>().color=active?new Color32(243,181,62,255):new Color32(65,69,77,255);
            var face=Panel(card,"Portrait inset",new Rect(3,3,63,60),
                active?new Color32(255,225,160,255):new Color32(211,215,210,255),false);
            face.gameObject.AddComponent<RectMask2D>();
            string portraitId=vacant?chosen:id;
            if(string.IsNullOrEmpty(portraitId))
            {
                foreach(var entry in decks.Decks)if(!string.IsNullOrEmpty(entry?.Monster)){portraitId=entry.Monster;break;}
            }
            if(!string.IsNullOrEmpty(portraitId))
            {
                var hero=CharacterUiArtwork.GetCharacter(portraitId);
                var briefPortrait=hero?.General!=null&&hero.General.IsMonster?CharacterCombatPortraits.Get(portraitId):null;
                var sprite=briefPortrait??CharacterUiArtwork.Portrait(portraitId)??CharacterUiArtwork.Icon(portraitId)??
                    CharacterUiArtwork.GetCharacter(portraitId)?.Visuals?.Idle(UnitFacing.South);
                var frame=Panel(face,"Hero portrait",new Rect(0,0,63,60),Color.clear,false);
                var image=frame.gameObject.AddComponent<Image>();
                image.sprite=sprite;image.enabled=sprite!=null;image.preserveAspect=true;image.raycastTarget=false;
                image.color=vacant?new Color(.21f,.24f,.27f,.65f):Color.white;
            }
            if(vacant)Label(face,"+",new Rect(38,34,24,24),21,Color.white,FontStyle.Bold);
            var button=card.gameObject.AddComponent<Button>();
            button.targetGraphic=card.GetComponent<Image>();
            button.onClick.AddListener(()=>
            {
                if(index==ActiveDeck||briefDrawerClosing)return;
                PlaySound("UI_seleccionar");
                SelectDeck(index);
            });
        }
    }

    // Only the visible drawing approaches the viewer. The slot, contact shadow
    // and cabinet furniture retain their own transforms and hit areas.
    public sealed class BriefFigureFocus : MonoBehaviour
    {
        const float Enlargement=.12f,Duration=.22f;
        RectTransform rect;
        Vector3 restPosition,restScale;
        Quaternion restRotation;
        Vector2 foot;
        float progress;
        bool captured;
        public bool IsSelected {get;private set;}

        public void Select(bool selected)
        {
            if(!captured)
            {
                rect=(RectTransform)transform;
                restPosition=rect.localPosition;restScale=rect.localScale;restRotation=rect.localRotation;
                var drawing=GetComponent<LobbyFrameGraphic>();
                foot=drawing!=null?drawing.FootAnchor:new Vector2(rect.rect.center.x,rect.rect.yMin);
                captured=true;
            }
            IsSelected=selected;
        }
        void Update()
        {
            if(!captured)return;
            float target=IsSelected?1:0;
            if(Mathf.Approximately(progress,target))return;
            progress=Mathf.MoveTowards(progress,target,Time.unscaledDeltaTime/Duration);
            ApplyPose();
        }
        void ApplyPose()
        {
            var scale=restScale*(1+Enlargement*Mathf.SmoothStep(0,1,progress));
            rect.localScale=scale;
            rect.localPosition=restPosition+restRotation*Vector3.Scale(new Vector3(foot.x,foot.y,0),restScale-scale);
        }
        public void ResetPose()
        {
            IsSelected=false;progress=0;
            if(captured&&rect!=null){rect.localPosition=restPosition;rect.localScale=restScale;}
        }
        void OnDisable()=>ResetPose();
    }
}
