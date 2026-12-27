using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        enum CollectionSection { Characters, Effects, Maps }
        float effectScrollOffset;
        RectTransform effectPopover;
        RuleEffectId? selectedEffect;

        void DrawShelfTabs(Transform parent, Rect bounds, bool shelf, CollectionSection? current)
        {
            float gap = 6;
            float width = (bounds.width - 2 * gap) / 3;
            var sections = new[]{CollectionSection.Characters, CollectionSection.Effects, CollectionSection.Maps};
            string[] titles = GameText.Spanish ? new[]{"PERSONAJES","EFECTOS","MAPAS"} : new[]{"CHARACTERS","EFFECTS","MAPS"};
            string[] ids = {"deck","effects","maps"};
            for (int i = 0; i < sections.Length; i++)
            {
                var section = sections[i];
                Rect frame = new Rect(bounds.x + i * (width+gap), bounds.y, width, bounds.height);
                var control = GameButton(parent, titles[i], frame, () => OpenCollectionSection(section), current==section, shelf ? 18 : 15);
                control.name = (shelf ? "shelf-" : "collection-") + ids[i] + "-tab";
            }
        }

        void OpenCollectionSection(CollectionSection section)
        {
            if (section == CollectionSection.Characters) OpenCollection();
            else if (section == CollectionSection.Maps) ShowLobbySkins();
            else OpenEffectCollection();
        }

        public void OpenEffectCollection()
        {
            if (Match == null || Match.Phase != MatchPhase.Menu) return;
            CloseModal();
            modal = Panel(CanvasRoot,"Effect collection",new Rect(0,0,540,960),new Color(.005f,.045f,.13f,.92f));
            modal.gameObject.AddComponent<Button>().onClick.AddListener(CloseEffectPopover);
            var box = BluePanel(modal,"Effects panel",MenuRect(new Rect(16,24,508,806+menuExtraHeight),0),paper);
            box.gameObject.AddComponent<Button>().onClick.AddListener(CloseEffectPopover);
            DrawShelfTabs(box,new Rect(12,12,404,68),false,CollectionSection.Effects);
            GameButton(box,"×",new Rect(428,12,68,68),CloseModal,false,30);
            var viewport = HitArea(box,"Effect viewport",new Rect(12,94,484,696+menuExtraHeight));
            viewport.GetComponent<Image>().color=new Color32(34,53,76,255);
            viewport.gameObject.AddComponent<RectMask2D>();
            var entries=EffectCatalog.All;
            const int columns=4;
            const float stride=108, row=96, diameter=78, inset=32;
            float height=Mathf.Max(viewport.rect.height,20+Mathf.CeilToInt(entries.Length/(float)columns)*row);
            var content=Panel(viewport,"Effect map",new Rect(0,0,484,height),Color.clear,false);
            var scroll = viewport.gameObject.AddComponent<MenuCollectionScroll>();
            scroll.Owner=this;
            scroll.viewport=viewport;
            scroll.content=content;
            scroll.horizontal=false;
            scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity=32;
            float offset=Mathf.Clamp(effectScrollOffset,0,height-viewport.rect.height);
            for(int i=0;i<entries.Length;i++)
            {
                int band=i/columns;
                float x=inset+(i%columns)*stride+(band%2==0?0:16);
                var entry=entries[i];
                var node=HitArea(content,"Effect "+entry.Id,new Rect(x,14+band*row,diameter,diameter));
                var art=node.GetComponent<Image>();
                art.color=Color.white;
                art.sprite=RuleEffectHudIcons.Get(entry.Id);
                art.preserveAspect=true;
                var button=node.gameObject.AddComponent<Button>();
                button.targetGraphic=art;
                button.onClick.AddListener(()=>{PlaySound("UI_panel_abrir");ShowEffectPopover(box,node,entry);});
            }
            selectedEffect=null;
            effectPopover=null;
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition=height<=viewport.rect.height?1:1-offset/(height-viewport.rect.height);
            scroll.onValueChanged.AddListener(position=>{
                float next=Mathf.Max(0,content.anchoredPosition.y);
                if(Mathf.Abs(next-effectScrollOffset)>.5f)CloseEffectPopover();
                effectScrollOffset=next;
            });
            viewport.gameObject.AddComponent<Button>().onClick.AddListener(CloseEffectPopover);
            RaiseMenuNavigation();
        }
        void CloseEffectPopover()
        {
            if(effectPopover!=null){effectPopover.gameObject.SetActive(false);Destroy(effectPopover.gameObject);}
            effectPopover=null;selectedEffect=null;
        }
        void ShowEffectPopover(RectTransform box,RectTransform node,EffectCatalogEntry entry)
        {
            bool same=selectedEffect==entry.Id;
            CloseEffectPopover();
            if(same)return;
            selectedEffect=entry.Id;
            const float width=302,height=116;
            Vector3 center=box.InverseTransformPoint(node.TransformPoint(node.rect.center));
            float x=Mathf.Clamp(center.x-width/2,12,box.rect.width-width-12);
            float y=-center.y+44;
            if(y+height>box.rect.height-10)y=-center.y-height-44;
            y=Mathf.Max(90,y);
            effectPopover=Panel(box,"Effect info",new Rect(x,y,width,height),new Color32(246,239,216,255));
            effectPopover.gameObject.AddComponent<Button>().transition=Selectable.Transition.None;
            DismissOnOutside(effectPopover,CloseEffectPopover);
            PixelBorder(effectPopover,new Color32(81,62,55,255),3);
            var title=Label(effectPopover,GameText.Spanish?entry.Spanish:entry.English,new Rect(14,9,width-66,30),
                22,new Color32(45,48,61,255),FontStyle.Bold,TextAnchor.MiddleLeft);
            title.resizeTextForBestFit=true;title.resizeTextMinSize=15;title.resizeTextMaxSize=22;
            var meaning=Label(effectPopover,EffectGlossary.Meaning(entry.Id,GameText.Spanish),new Rect(14,43,width-28,66),
                17,new Color32(55,61,70,255),FontStyle.Normal,TextAnchor.UpperLeft);
            meaning.name="Effect meaning";
            meaning.resizeTextForBestFit=true;meaning.resizeTextMinSize=14;meaning.resizeTextMaxSize=17;
            GameButton(effectPopover,"×",new Rect(width-49,2,47,44),CloseEffectPopover,false,25,"UI_panel_cerrar").name="Close effect info";
        }
    }
}
