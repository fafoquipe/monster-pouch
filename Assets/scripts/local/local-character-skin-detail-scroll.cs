using System;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // The hanger button opens a gallery and returns to this same character/ability.
        void ComposeCharacterSkinDetails(RectTransform box,OwnedUnit owned,Func<int> selected,Action close,float height)
        {
            const float header=88;
            var viewport=HitArea(modal,"Character detail scroll",new Rect(0,header,540,height-header));
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll=viewport.gameObject.AddComponent<MenuCollectionScroll>();
            scroll.Owner=this;scroll.viewport=viewport;scroll.content=box;scroll.horizontal=false;scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=28;
            CharacterSkinGalleryButton(box,new Rect(19,304,187,54),()=>
            {
                int ability=selected();float offset=box!=null?box.anchoredPosition.y:0;
                ShowCharacterSkins(owned.Definition.Id,()=>
                {
                    if(this==null||Match?.Phase!=MatchPhase.Menu)return;
                    ShowLobbyCharacterDetails(owned,ability,close);
                    var replacement=modal?.Find("Character detail scroll")?.GetComponent<MenuCollectionScroll>();
                    if(replacement==null)return;
                    Canvas.ForceUpdateCanvases();replacement.StopMovement();
                    replacement.content.anchoredPosition=new Vector2(0,Mathf.Clamp(offset,0,
                        Mathf.Max(0,replacement.content.rect.height-replacement.viewport.rect.height)));
                });
            });
            var name=box.Find("Lobby character name");if(name!=null)name.SetParent(modal,false);
            var back=box.Find("character-details-back");if(back!=null)back.SetParent(modal,false);
            for(int i=0;i<box.childCount;i++)
                if(box.GetChild(i) is RectTransform child)child.anchoredPosition+=Vector2.up*header;
            box.SetParent(viewport,false);SetRect(box,new Rect(0,0,540,height-header));
            Canvas.ForceUpdateCanvases();scroll.verticalNormalizedPosition=1;
        }
    }
}
