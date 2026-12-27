using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    // Presentation time only. No scoring state or combat random stream is changed.
    public sealed class RoundHealthOrbSchedule
    {
        public const float BarFadeDuration=.22f,FirstOrbDelay=.4f,OrbInterval=.4f,FlightDuration=.65f,FinalHoldDuration=.45f;
        public readonly struct Departure
        {
            public readonly RoundHealthContribution Contribution;
            public readonly float Time;
            public Departure(RoundHealthContribution contribution,int index){Contribution=contribution;Time=(float)((double)FirstOrbDelay+(double)index*OrbInterval);}
        }
        public IReadOnlyList<Departure> Departures {get;}
        public RoundHealthOrbSchedule(RoundHealthSummary summary,int seed)
        {
            // Stable input order makes opposing clients agree even when their
            // actor dictionaries were populated in a different order.
            var list=(summary?.Contributions??Array.Empty<RoundHealthContribution>())
                .OrderBy(c=>c.Side).ThenBy(c=>c.UnitId,StringComparer.Ordinal).ThenBy(c=>c.Cell.x).ThenBy(c=>c.Cell.y).ToList();
            uint random=unchecked((uint)seed)^0x9e3779b9u;if(random==0)random=1;
            for(int i=list.Count-1;i>0;i--)
            {
                random^=random<<13;random^=random>>17;random^=random<<5;
                int other=(int)(random%(uint)(i+1));var value=list[i];list[i]=list[other];list[other]=value;
            }
            Departures=new ReadOnlyCollection<Departure>(list.Select((c,index)=>new Departure(c,index)).ToList());
        }
        public static float Duration(float configured,int count)=>Mathf.Max(configured,
            (float)((double)FirstOrbDelay+(double)Mathf.Max(0,count-1)*OrbInterval+FlightDuration+FinalHoldDuration));
        public static float BarAlpha(float age,float duration)=>age<0||age>=duration?0:Mathf.Clamp01(age/BarFadeDuration);
        public static float FillProgress(float age,float duration)
        {
            if(age<0)return 0;
            float span=Mathf.Max(.001f,duration-BarFadeDuration-FinalHoldDuration);
            return Mathf.SmoothStep(0,1,Mathf.Clamp01((age-BarFadeDuration)/span));
        }
        public static float FlightProgress(float age,float departure)=>Mathf.Clamp01((age-departure)/FlightDuration);
    }
}
