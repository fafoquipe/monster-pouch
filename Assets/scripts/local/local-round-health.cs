using System.Collections.Generic;
using System.Globalization;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        sealed class HealthFlight
        {
            public RoundHealthContribution Contribution;
            public RoundHealthOrb Orb;
            public Vector2 Origin;
            public float Departure;
            public bool Departed;
        }
        RectTransform healthSummaryRoot;
        RoundHealthBarArtwork blueHealthBar,redHealthBar;
        CanvasGroup healthSummaryGroup;
        Text blueHealthTotal,redHealthTotal;
        readonly List<HealthFlight> healthFlights=new List<HealthFlight>();
        RoundHealthOrbSchedule healthOrbSchedule;
        RoundHealthSummary healthOrbSnapshot;
        int healthOrbSeed;
        public float PresentedBlueHealth {get;private set;}
        public float PresentedRedHealth {get;private set;}
        static readonly Color HealthNumberGreen=new Color32(89,255,130,255);
        static readonly Color HealthNumberRed=new Color32(255,80,88,255);
        Color HealthColor(BoardSide side)=>side==Match.LocalSide?HealthNumberGreen:HealthNumberRed;

        void ResetRoundHealth()
        {
            healthSummaryRoot=null;blueHealthBar=redHealthBar=null;
            healthSummaryGroup=null;blueHealthTotal=redHealthTotal=null;
            healthFlights.Clear();PresentedBlueHealth=PresentedRedHealth=0;
            if(Match==null||Match.Simulation?.HealthSummary!=healthOrbSnapshot)
            {healthOrbSnapshot=null;healthOrbSchedule=null;}
        }
        void RenderRoundHealth()
        {
            var summary=Match.Simulation?.HealthSummary;
            if(!Match.UsesHealthTiebreaker||summary==null)return;
            bool eronya=Match.Simulation.EronyaRoundCompared;
            healthSummaryRoot=Panel(roundTransitionRoot,eronya?"Eronya normalized comparison":"Round health comparison",new Rect(0,0,540,960),Color.clear,false);
            healthSummaryGroup=healthSummaryRoot.gameObject.AddComponent<CanvasGroup>();
            healthSummaryGroup.interactable=healthSummaryGroup.blocksRaycasts=false;
            foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})
            {
                var track=Panel(healthSummaryRoot,side+" health track",new Rect(48,HealthBarY(side),444,52),Color.clear,false);
                var artwork=track.gameObject.AddComponent<RoundHealthBarArtwork>();
                artwork.Configure(Match.MapForSide(side),side==Match.LocalSide,side+" health fill");
                var total=Label(track,"0",artwork.TotalRect,eronya?16:19,HealthColor(side),FontStyle.Bold);
                total.resizeTextForBestFit=true;total.resizeTextMinSize=10;total.resizeTextMaxSize=eronya?16:19;
                AddHealthOutline(total);total.name=side+" health total";
                if(side==BoardSide.Blue){blueHealthBar=artwork;blueHealthTotal=total;}
                else{redHealthBar=artwork;redHealthTotal=total;}
            }
            // The same immutable draw survives page rebuilds (including pause).
            if(healthOrbSchedule==null||healthOrbSnapshot!=summary||healthOrbSeed!=Match.RoundPresentationSeed)
            {
                healthOrbSnapshot=summary;healthOrbSeed=Match.RoundPresentationSeed;
                healthOrbSchedule=new RoundHealthOrbSchedule(summary,healthOrbSeed);
            }
            foreach(var departure in healthOrbSchedule.Departures)
            {
                var item=departure.Contribution;
                var go=new GameObject("Health orb "+item.UnitId,typeof(RectTransform),typeof(CanvasRenderer));
                go.transform.SetParent(healthSummaryRoot,false);var orb=go.AddComponent<RoundHealthOrb>();
                orb.Configure(item.Unit,departure.Time,Vector2.zero);orb.raycastTarget=false;orb.color=Color.clear;
                orb.rectTransform.sizeDelta=new Vector2(24,24);
                healthFlights.Add(new HealthFlight{Contribution=item,Departure=departure.Time,Orb=orb});
            }
        }
        static void AddHealthOutline(Text label)
        {
            var outline=label.gameObject.AddComponent<Outline>();
            outline.effectColor=Color.black;outline.effectDistance=new Vector2(2.5f,-2.5f);
        }
        Vector2 HealthOrbOrigin(RoundHealthContribution contribution)
        {
            Vector3 center=Match.Mapper.GetWorldPosition(Match.Board.GetCell(contribution.Cell.x,contribution.Cell.y))+Vector3.up*.75f;
            var view=contribution.Unit!=null?contribution.Unit.GetComponent<UnitPresentation>():null;
            if(view==null&&contribution.Unit!=null)visuals.TryGetValue(contribution.Unit,out view);
            if(view!=null)
            {
                // Use baked alpha geometry when available, excluding transparent
                // canvas margins and including articulated parts of the body.
                if(view.TryVisibleWorldBounds(out var bounds))center=bounds.center;
                else if(view.Renderer!=null)center=view.Renderer.bounds.center;
            }
            var canvas=healthSummaryRoot.GetComponentInParent<Canvas>()?.rootCanvas;
            var eventCamera=canvas!=null&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(healthSummaryRoot,GameCamera.WorldToScreenPoint(center),eventCamera,out var local);
            return local;
        }
        float HealthBarY(BoardSide side)=>side==Match.LocalSide?722:120;
        void UpdateRoundHealth()
        {
            if(healthSummaryGroup==null)return;
            var summary=Match.Simulation?.HealthSummary;if(summary==null)return;
            float age=Match.RoundResultElapsed-Match.RoundHealthStartTime,duration=Match.RoundHealthDuration;
            // Finish the comparison before final score cards enter. Its own layer
            // yields to the score and rewards; intermediate rounds keep their bars.
            bool finalScore=Match.Phase==MatchPhase.MatchResult&&Match.RoundResultElapsed>=Match.RoundCardsStartTime;
            healthSummaryGroup.alpha=finalScore||age<0?0:Mathf.Clamp01(age/RoundHealthOrbSchedule.BarFadeDuration);
            float progress=RoundHealthOrbSchedule.FillProgress(age,duration);
            if(Match.Simulation.EronyaRoundCompared)UpdateEronyaRoundComparison(progress);
            else
            {
                // Both bars grow together; the random orb order never decides score.
                PresentedBlueHealth=summary.BlueTotal*progress;PresentedRedHealth=summary.RedTotal*progress;
                SetHealthBar(blueHealthBar,blueHealthTotal,PresentedBlueHealth,summary.Maximum);
                SetHealthBar(redHealthBar,redHealthTotal,PresentedRedHealth,summary.Maximum);
            }
        }
        // Run after character Update settles the visible pose and the result layout.
        void UpdateRoundHealthFlights()
        {
            if(healthSummaryRoot==null||Match.Simulation?.HealthSummary==null)return;
            float age=Match.RoundResultElapsed-Match.RoundHealthStartTime;
            float bluePulse=0,redPulse=0;
            foreach(var item in healthFlights)
            {
                if(!item.Departed)
                {
                    item.Origin=HealthOrbOrigin(item.Contribution);
                    item.Orb.Configure(item.Contribution.Unit,item.Departure,item.Origin);
                    if(age>=item.Departure)item.Departed=true;
                }
                float flight=RoundHealthOrbSchedule.FlightProgress(age,item.Departure);
                float transfer=Mathf.SmoothStep(0,1,flight);
                var bar=item.Contribution.Side==BoardSide.Blue?blueHealthBar:redHealthBar;
                Vector2 end=healthSummaryRoot.InverseTransformPoint(bar.Fill.rectTransform.TransformPoint(bar.Fill.rectTransform.rect.center));
                Vector2 point=Vector2.Lerp(item.Origin,end,transfer);
                var rect=item.Orb.rectTransform;rect.pivot=new Vector2(.5f,.5f);
                rect.localPosition=new Vector3(point.x,point.y,0);
                float scale=flight<.8f?Mathf.Lerp(.75f,1.2f,flight/.8f):Mathf.Lerp(1.2f,.1f,(flight-.8f)/.2f);
                rect.localScale=Vector3.one*scale;
                var tint=HealthColor(item.Contribution.Side);
                tint.a=age>=item.Departure&&flight<1?1-Mathf.InverseLerp(.85f,1,flight):0;item.Orb.color=tint;
                float pulse=Mathf.Sin(Mathf.InverseLerp(.65f,1,flight)*Mathf.PI);
                if(item.Contribution.Side==BoardSide.Blue)bluePulse=Mathf.Max(bluePulse,pulse);else redPulse=Mathf.Max(redPulse,pulse);
            }
            blueHealthBar.SetPulse(bluePulse);redHealthBar.SetPulse(redPulse);
        }
        static string FormatHealth(float amount)=>Mathf.CeilToInt(amount).ToString(CultureInfo.InvariantCulture);
        void SetHealthBar(RoundHealthBarArtwork artwork,Text text,float value,float maximum)
        {artwork.SetValue(value,maximum);text.text=FormatHealth(value);}
    }
}
