using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // The label owns the glyphs. Follow its existing geometry rebuild instead of
    // polling the text, estimating string widths or generating a second text mesh.
    [RequireComponent(typeof(Text))]
    public sealed class CountdownClockLayout : BaseMeshEffect
    {
        RectTransform label, icon;
        float offset;
        bool trailing;

        internal void Bind(RectTransform line, RectTransform clock, float gap, bool afterText)
        {
            label=line;
            icon=clock;
            trailing=afterText;
            offset=clock.rect.width*.5f+gap;
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if(!IsActive() || icon==null || !icon.gameObject.activeSelf) return;
            // Unity UI Text emits four vertices per glyph. Ignore empty space quads.
            UIVertex a=default, b=default;
            float left=float.PositiveInfinity, right=float.NegativeInfinity;
            float bottom=float.PositiveInfinity, top=float.NegativeInfinity;
            for(int i=0;i+3<mesh.currentVertCount;i+=4)
            {
                mesh.PopulateUIVertex(ref a,i);
                mesh.PopulateUIVertex(ref b,i+2);
                if(a.position.x==b.position.x || a.position.y==b.position.y) continue;
                left=Mathf.Min(left,Mathf.Min(a.position.x,b.position.x));
                right=Mathf.Max(right,Mathf.Max(a.position.x,b.position.x));
                bottom=Mathf.Min(bottom,Mathf.Min(a.position.y,b.position.y));
                top=Mathf.Max(top,Mathf.Max(a.position.y,b.position.y));
            }
            if(right<=left) return;

            float half=icon.rect.height*.5f;
            float y=Mathf.Clamp((bottom+top)*.5f,label.rect.yMin+half,label.rect.yMax-half);
            var target=label.anchoredPosition+new Vector2(trailing ? right+offset : left-offset,y);
            if(icon.anchoredPosition!=target) icon.anchoredPosition=target;
        }
    }

    public sealed partial class LocalGameUI
    {
        Sprite countdownClockArtwork;

        RectTransform AttachCountdownClock(Text label,float size,float gap,bool afterText)
        {
            if(countdownClockArtwork==null)
                countdownClockArtwork=Resources.Load<Sprite>("MonsterPouch/UI/Lobby/eronya-alarm-clock");
            var icon=Panel(label.transform.parent,"Clock face",new Rect(0,0,size,size),Color.clear,false);
            icon.pivot=Vector2.one*.5f;
            var image=icon.gameObject.AddComponent<Image>();
            image.sprite=countdownClockArtwork;
            image.preserveAspect=true;
            image.raycastTarget=false;
            label.gameObject.AddComponent<CountdownClockLayout>().Bind(label.rectTransform,icon,gap,afterText);
            return icon;
        }
    }
}
