using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        bool collectionMonsters = true;
        string collectionFaction = BriefCollectionFilter.All;
        float collectionScrollOffset;
        CollectionOrder collectionOrder=CollectionOrder.Faction;
        RectTransform collectionFactionPopup;

        void SetCollectionCategory(bool monsters)
        {
            if (!collectionAll && collectionMonsters != monsters) collectionScrollOffset = 0;
            collectionMonsters = monsters;
        }
        void RetireCollectionPart(Transform part)
        {
            if (part == null) return;
            part.name = "Retired " + part.name; part.gameObject.SetActive(false); Destroy(part.gameObject);
        }
        void CloseCollectionFactions()
        {
            RetireCollectionPart(collectionFactionPopup); collectionFactionPopup = null;
        }
        void RefreshCollectionView(RectTransform box, int slot, bool monsters)
        {
            // Browsing must never call RefreshDeckAvailability/Assign/ApplyDeck/Save.
            CloseCollectionFactions();
            RetireCollectionPart(collectionActions); collectionActions = null;
            RetireCollectionPart(box.Find("Collection filters"));
            RetireCollectionPart(box.Find("Collection order row"));
            RetireCollectionPart(box.Find("Collection viewport"));
            RenderCollectionFilters(box, slot, monsters); PopulateCollection(box, slot, monsters);
        }
        void RenderCollectionFilters(RectTransform box, int slot, bool monsters)
        {
            if(compactCabinet!=null)
            {
                var strip=Panel(box,"Collection filters",new Rect(10,75,486,66),Color.clear,false);
                RenderCollectionOrderButton(strip,box,new Rect(0,0,177,66),slot,monsters,17);
                var filter=GameButton(strip,BriefCollectionFilter.Label(collectionFaction,GameText.Spanish)+" ▾",
                    new Rect(185,0,301,66),()=>ToggleCollectionFactions(box,slot,monsters),false,19);
                filter.name="Collection faction filter";
                return;
            }
            var row = Panel(box, "Collection filters", new Rect(12,92,484,68), Color.clear, false);
            if(slot==-2)
            {
                RenderFactionCollectionFilters(row,box);
                var orderRow=Panel(box,"Collection order row",new Rect(12,166,484,48),Color.clear,false);
                RenderCollectionOrderButton(orderRow,box,new Rect(0,0,484,48),slot,monsters,20);
                return;
            }
            RenderCollectionOrderButton(row,box,new Rect(0,0,296,68),slot,monsters,19);
            var choice = GameButton(row, BriefCollectionFilter.Label(collectionFaction,GameText.Spanish),
                new Rect(308,0,176,68), () => ToggleCollectionFactions(box,slot,monsters), false,19);
            choice.name = "Collection faction filter";
            // Reserve space for the caret even for the longest faction name.
            var caption=choice.GetComponentInChildren<Text>(); SetRect(caption.rectTransform,new Rect(6,6,142,56));
            Label(choice,"▾",new Rect(150,6,20,56),17,CardTableTheme.ButtonText,FontStyle.Bold);
        }
        void RenderCollectionOrderButton(RectTransform parent,RectTransform box,Rect bounds,int slot,bool monsters,int size)
        {
            string caption=(GameText.Spanish?"ORDEN: ":"ORDER: ")+FactionCollectionLayout.OrderLabel(collectionOrder,GameText.Spanish).ToUpperInvariant();
            GameButton(parent,caption,bounds,()=>
            {
                collectionOrder=FactionCollectionLayout.Next(collectionOrder);
                collectionScrollOffset=0;
                RefreshCollectionView(box,slot,monsters);
            },false,size,"UI_cambiar_pestana").name="Collection order cycle";
        }
        void ToggleCollectionFactions(RectTransform box, int slot, bool monsters)
        {
            if (collectionFactionPopup != null) { PlaySound("UI_panel_cerrar");CloseCollectionFactions(); return; }
            PlaySound("UI_panel_abrir");
            bool compact=compactCabinet!=null;
            // The drawer is shorter than the faction list, so let that popover open upwards over the display.
            RectTransform host=compact?modal:box;
            collectionFactionPopup=HitArea(host,"Collection faction popup",compact?new Rect(0,0,540,960):new Rect(0,84,508,box.rect.height-84));
            collectionFactionPopup.gameObject.AddComponent<Button>().onClick.AddListener(()=>ClickWithSound(CloseCollectionFactions,"UI_panel_cerrar"));
            var choices = new[]{BriefCollectionFilter.All}.Concat(BriefCollectionFilter.FactionIds).ToArray();
            var list = BluePanel(collectionFactionPopup,"Faction choices",new Rect(compact?206:276,compact?Mathf.Max(8,-box.anchoredPosition.y-choices.Length*68-12):82,220,choices.Length*68+12),paper);
            DismissOnOutside(list,CloseCollectionFactions);
            for (int i=0;i<choices.Length;i++)
            {
                string faction=choices[i];
                var choice=GameButton(list,BriefCollectionFilter.Label(faction,GameText.Spanish),new Rect(6,6+i*68,208,68),()=> {
                    if(collectionFaction!=faction)collectionScrollOffset=0;
                    collectionFaction=faction; RefreshCollectionView(box,slot,monsters);
                },collectionFaction==faction,20,"UI_seleccionar");
                choice.name="Collection faction "+(faction==BriefCollectionFilter.All?"all":faction);
                var miniature=MapMiniatureArtwork.Get(faction);
                if(miniature!=null)
                {
                    FactionImage(choice,miniature,new Rect(7,8,52,52),"Faction map miniature "+faction);
                    SetRect(choice.GetComponentInChildren<Text>().rectTransform,new Rect(64,6,138,56));
                }
            }
        }
        void ReleaseCollectionCard(RectTransform card)
        {
            card.GetComponent<Button>().onClick.RemoveAllListeners();
            foreach(Transform child in card){child.gameObject.SetActive(false);Destroy(child.gameObject);}
        }
    }
}
