using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        static readonly Color MoonkenOutline=new Color(.065f,.045f,.18f,1);

        Text BattleCounterNumber(RectTransform parent,long value,float diameter,Color border)
        {
            // Leave space for the rim and outline even with a three-digit balance.
            var rect=new Rect(diameter*.06f,diameter*.16f,diameter*.88f,diameter*.68f);
            var number=Label(parent,value.ToString(),rect,Mathf.RoundToInt(diameter*.48f),Color.white,FontStyle.Bold);
            number.alignByGeometry=true;number.lineSpacing=1;
            number.resizeTextForBestFit=true;number.resizeTextMinSize=10;number.resizeTextMaxSize=number.fontSize;
            float stroke=diameter>=60?2:1.5f;
            var outline=number.gameObject.AddComponent<Outline>();
            outline.effectColor=border;outline.effectDistance=new Vector2(stroke,-stroke);
            return number;
        }

        RectTransform MoonkenCost(Transform parent,long amount,Rect rect)
        {
            var badge=Panel(parent,"Moonken cost",rect,Color.clear,false);
            Image(badge,MoonIcon,new Rect(0,0,rect.width,rect.height));
            BattleCounterNumber(badge,amount,rect.width,MoonkenOutline).name="Cost value";
            return badge;
        }

        // Keep the caption and currency together as one centered group.
        void SetMoonkenButtonCost(RectTransform button,string caption,long? cost)
        {
            var label=button.Find("Text").GetComponent<Text>();label.text=GameText.Resolve(caption);
            var badge=button.Find("Moonken cost") as RectTransform;
            if(cost.HasValue)
            {
                float diameter=Mathf.Min(48,button.rect.height-8);
                if(badge==null)badge=MoonkenCost(button,cost.Value,new Rect(0,0,diameter,diameter));
                badge.gameObject.SetActive(true);badge.GetComponentInChildren<Text>().text=cost.Value.ToString();
                float gap=string.IsNullOrEmpty(label.text)?0:12;
                float width=gap==0?0:Mathf.Clamp(label.preferredWidth+8,0,button.rect.width-diameter-gap-20);
                float left=(button.rect.width-width-gap-diameter)*.5f;
                SetRect(label.rectTransform,new Rect(left,4,width,button.rect.height-8));
                SetRect(badge,new Rect(left+width+gap,(button.rect.height-diameter)*.5f,diameter,diameter));
            }
            else
            {
                if(badge!=null)badge.gameObject.SetActive(false);
                SetRect(label.rectTransform,new Rect(12,4,button.rect.width-24,button.rect.height-8));
            }
        }
    }
}
