using System;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;
namespace MonsterPouch.Local.Boards
{
    public static class TrophyPlatformArtwork
    {
        public static string Resource(string boardId,bool reached)=>"MonsterPouch/UI/TrophyPlatforms/"+boardId+(reached?"-gold":"-future");
        public static Sprite Trophy(string boardId)=>Resources.Load<Sprite>("MonsterPouch/UI/Progression/Trophies/"+boardId)??
            (boardId=="aireola"?Get("aireola",true):null);
        public static Sprite Get(string boardId,bool reached)=>Resources.Load<Sprite>(Resource(boardId,reached));
        public static Image Draw(Transform parent,string boardId,bool reached,Rect bounds)
        {
            var go=new GameObject("Authored trophy platform "+boardId,typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));go.transform.SetParent(parent,false);
            var rect=(RectTransform)go.transform;rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);rect.anchoredPosition=new Vector2(bounds.x,-bounds.y);rect.sizeDelta=bounds.size;
            var image=go.GetComponent<Image>();image.sprite=Get(boardId,reached);image.preserveAspect=true;image.raycastTarget=false;
            image.color=image.sprite==null?Color.clear:Color.white;return image;
        }
    }
    public readonly struct FactionTrophyProgress
    {
        public readonly string Current,Next;
        public readonly long Minimum,NextAt,Remaining;
        public readonly float Fraction;
        public bool Complete=>Next==null;
        FactionTrophyProgress(string current,long minimum,string next,long nextAt,long trophies)
        {Current=current;Minimum=minimum;Next=next;NextAt=nextAt;Remaining=next==null?0:Math.Max(0,nextAt-trophies);Fraction=next==null?1:Mathf.Clamp01((float)((decimal)(trophies-minimum)/(nextAt-minimum)));}
        public static FactionTrophyProgress For(long trophies)
        {
            var stages=GuestTrophyLadder.CreatePolicy().Stages.OrderBy(s=>s.MinimumTrophies).ToArray();trophies=Math.Max(0,trophies);
            var current=stages.Last(s=>s.MinimumTrophies<=trophies);var next=stages.FirstOrDefault(s=>s.MinimumTrophies>trophies);
            return new FactionTrophyProgress(current.BoardId,current.MinimumTrophies,next?.BoardId,next?.MinimumTrophies??current.MinimumTrophies,trophies);
        }
    }
}
