using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class CombatStatusEffects
    {
        readonly List<BoardCell> supportCells=new List<BoardCell>(60);
        readonly List<Image> supportBubbles=new List<Image>(60);
        public int ActiveSupportCellCount { get; private set; }
        public int CreatedSupportCellCount=>supportBubbles.Count;

        void DrawSupportFlame(Effect fx)
        {
            fx.Floor.enabled=fx.Dome.enabled=false;fx.Caption.text="";
            foreach(var spark in fx.Sparks)spark.enabled=false;
            var view=fx.Actor!=null?fx.Actor.GetComponent<UnitPresentation>():null;
            if(view==null||view.IsFullyHidden||!fx.Actor.IsAlive||fx.Actor.IsReviving||fx.Actor.IsUnderground||
                !view.TryGetPresentationAnchors(out var a)||a.UnitResetVersion!=fx.ResetVersion)return;
            Vector2 foot=ContactPoint(a.FootPivotWorldPosition);
            // VisibleHead follows the body's roll; do not replace it with the upright HUD anchor.
            Vector2 axis=ContactPoint(a.HeadWorldPosition)-foot;
            float pixels=axis.magnitude;
            if(pixels<.01f)return; // Collapsed/invalid presentation has no meaningful body frame.
            Vector2 up=axis/pixels,right=new Vector2(up.y,-up.x);
            float width=a.HasCalibratedBodyReference
                ? (ContactPoint(a.FootPivotWorldPosition+Vector3.right*a.ReferenceBodyWorldSize.x)-foot).magnitude
                : pixels*.65f;
            fx.Root.anchoredPosition=foot;
            var flame=SmoothAttackFxRuntime.Sprite("popow","dashFlame");
            var core=SmoothAttackFxRuntime.Sprite("popow","dashCore");
            float heading=Mathf.Atan2(up.y,up.x)*Mathf.Rad2Deg-90;
            // Three paired wisps frame the body. The clear centre and warm cores distinguish
            // allied imbuement from the damaging full-body burn clip. No floor fire or audio loop.
            for(int i=0;i<fx.Sparks.Length;i++)
            {
                var image=fx.Sparks[i];int tier=i/2;float side=i%2==0?-1:1;
                float wave=Mathf.Sin(fx.Age*5+tier*1.4f+side*.6f);
                image.sprite=tier==1&&core!=null?core:flame;
                image.enabled=image.sprite!=null;image.preserveAspect=true;
                image.rectTransform.anchoredPosition=up*(pixels*(.22f+tier*.23f+.018f*wave))+
                    right*(side*width*(.42f+.025f*wave));
                image.rectTransform.sizeDelta=Vector2.one*(pixels*(.43f-tier*.04f)*(1+.045f*wave));
                image.rectTransform.localScale=Vector3.one;
                image.rectTransform.localRotation=Quaternion.Euler(0,0,heading+side*(6+3*wave));
                image.color=tier==1?new Color(1,.96f,.70f,.94f):new Color(1,.90f,.60f,.88f);
            }
        }

        void ReconcileSupportAreas()
        {
            if(simulation==null){ClearSupportAreas();return;}
            simulation.CollectPokrakSupportCells(supportCells);
            ActiveSupportCellCount=supportCells.Count;
            for(int i=0;i<supportCells.Count;i++)
            {
                if(i==supportBubbles.Count)
                {
                    var go=new GameObject("pokrak-support-cell",typeof(RectTransform),typeof(Image));
                    go.transform.SetParent(layer,false);go.transform.SetAsFirstSibling();
                    var image=go.GetComponent<Image>();image.raycastTarget=false;image.preserveAspect=true;
                    supportBubbles.Add(image);
                }
                var cell=supportCells[i];var bubble=supportBubbles[i];
                var world=match.Mapper.GetWorldPosition(cell);
                float width=Mathf.Abs(ContactPoint(world+Vector3.right*Mathf.Abs(match.Mapper.CellSize.x)).x-ContactPoint(world).x);
                float phase=simulation.PresentationElapsed+(cell.X*7+cell.Y*11)*.071f;
                bubble.sprite=SharedCombatSequence.Frame("bubble",phase,1.6f,true);
                bubble.rectTransform.anchoredPosition=ContactPoint(world+Vector3.up*(Mathf.Abs(match.Mapper.CellSize.y)*.12f));
                bubble.rectTransform.sizeDelta=Vector2.one*(width*.68f);
                bubble.color=new Color(.75f,.94f,1,.38f);
                bubble.gameObject.SetActive(bubble.sprite!=null);
            }
            for(int i=supportCells.Count;i<supportBubbles.Count;i++)supportBubbles[i].gameObject.SetActive(false);
        }
        void ClearSupportAreas()
        {
            ActiveSupportCellCount=0;supportCells.Clear();
            foreach(var bubble in supportBubbles)if(bubble!=null)bubble.gameObject.SetActive(false);
        }
    }
}
