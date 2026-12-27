using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Gameplay.Presentation
{
    public static class SharedCombatSequence
    {
        public const float ReferenceBodyPixels=46f,LogicalCanvas=384f;
        public const float FootPivot=84f/384f;
        [Serializable] sealed class LayoutFile {public ClipLayout[] clips;}
        [Serializable] public sealed class ClipLayout {public string id;public float left,top,width=384,height=384;}
        static readonly Dictionary<string,Sprite[]> clips=new Dictionary<string,Sprite[]>();
        static readonly Dictionary<string,ClipLayout> layouts=new Dictionary<string,ClipLayout>();
        static bool loadedLayout;
        public static void ReleaseCache(){clips.Clear();layouts.Clear();loadedLayout=false;}
        public static Sprite[] Frames(string id)
        {
            if(clips.TryGetValue(id,out var result))return result;
            result=Resources.LoadAll<Sprite>("MonsterPouch/Effects/SharedSequences/"+id);
            Array.Sort(result,(a,b)=>string.CompareOrdinal(a.name,b.name));clips[id]=result;return result;
        }
        public static ClipLayout Layout(string id)
        {
            if(!loadedLayout)
            {
                loadedLayout=true;var json=Resources.Load<TextAsset>("MonsterPouch/Effects/SharedSequences/atlas");
                if(json!=null)
                {
                    var file=JsonUtility.FromJson<LayoutFile>(json.text);
                    if(file?.clips!=null)foreach(var box in file.clips)if(box!=null&&!string.IsNullOrEmpty(box.id))layouts[box.id]=box;
                }
            }
            return layouts.TryGetValue(id,out var layout)?layout:new ClipLayout{id=id};
        }
        public static Sprite Frame(string id,float age,float duration,bool loop)
        {
            var frames=Frames(id);if(frames.Length==0)return null;
            float t=loop?Mathf.Repeat(Mathf.Max(0,age),duration)/duration:Mathf.Clamp01(age/Mathf.Max(.01f,duration));
            return frames[Mathf.Min(frames.Length-1,Mathf.FloorToInt(t*frames.Length))];
        }
        public static float CanvasSize(float bodyPixels)=>Mathf.Max(8,bodyPixels)*96f/ReferenceBodyPixels;
        public static void PlaceImage(Image image,string id,float logicalCanvasPixels,bool coin=false)
        {
            var box=Layout(id);float scale=logicalCanvasPixels/LogicalCanvas;
            image.rectTransform.pivot=Vector2.one*.5f;
            image.rectTransform.sizeDelta=new Vector2(box.width,box.height)*scale;
            image.rectTransform.anchoredPosition=new Vector2(box.left+box.width*.5f-192,
                (coin?192:300)-box.top-box.height*.5f)*scale;
        }
    }
}
