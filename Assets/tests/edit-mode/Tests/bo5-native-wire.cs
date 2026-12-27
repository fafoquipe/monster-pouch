using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.ServerParity;

// Shared test-only wire: native controller golden -> .NET offline comparison.
[Serializable] public sealed class Bo5NativeGolden
{
    public int NativeSchema=4,Seed;
    public string Epoch,Mechanics,AbilitySignature,ClockPolicy,CatalogueHash,BlueHero,RedHero,InitialBlueGraph,InitialRedGraph;
    public string[] BlueWhelps,RedWhelps;
    public ConfigData Config;
    public StatusData[] Statuses;
    public Bo5NativeRound[] Rounds;
    public Bo5PresentationSample[] Presentation;
}
[Serializable] public sealed class Bo5PresentationSample
{
    public RoundPresentationSettings Settings;
    public int Contributors;
    public string State;
}
[Serializable] public sealed class Bo5NativeRound
{
    public Bo5RoundInput Input;
    public Bo5AuthorityResult Result;
    public string BlueGraph,RedGraph,Actors,Deliveries,ReplayState;
}
public static class Bo5NativeState
{
    static string FloatBits(float value)=>BitConverter.ToInt32(BitConverter.GetBytes(value),0).ToString("X8",System.Globalization.CultureInfo.InvariantCulture);
    public static string PresentationState(RoundPresentationSettings settings,int count)
    {
        return string.Join("|",FloatBits(settings.HealthDurationFor(count)),FloatBits(settings.CardsStartTime(true,count)),
            FloatBits(settings.StampStartTimeFor(true,count)),FloatBits(settings.TransitionDurationFor(true,count)),
            Bo5MatchReplay.TransitionTicks(settings.TransitionDurationFor(true,count)).ToString(System.Globalization.CultureInfo.InvariantCulture),
            FloatBits(settings.TransitionDurationFor(false,count)),Bo5MatchReplay.TransitionTicks(settings.TransitionDurationFor(false,count)).ToString(System.Globalization.CultureInfo.InvariantCulture),
            FloatBits(new RoundHealthOrbSchedule.Departure(null,Math.Max(0,count-1)).Time));
    }
    public static Bo5PresentationSample[] PresentationSamples(RoundPresentationSettings actual)
    {
        var settings=new[]{actual,new RoundPresentationSettings(),new RoundPresentationSettings{healthComparisonDuration=0,timeoutBannerDuration=.01f,delayBeforeBetweenRoundsUI=.01f,betweenRoundsPanelAnimationDuration=.03f,flagStampAnimationDuration=.1f,delayAfterFlagStamp=.9f,nextRoundStartDelay=.35f}};
        return settings.SelectMany(s=>Enumerable.Range(0,129).Select(c=>new Bo5PresentationSample{Settings=s,Contributors=c,State=PresentationState(s,c)})).ToArray();
    }

    // Only the two documented process-global UI guards are normalized.
    // All values, field names, object associations, RNG seed/draw counts and offer order remain strict.
    public static string PouchGraph(PouchState pouch)=>ServerParityRunner.Hash(PouchCapture(pouch));
    public static string PouchCapture(PouchState pouch)
    {
        var offers=pouch.Offers.Where(x=>x!=null).ToArray();
        if(pouch.OfferVersion<=0||offers.Any(x=>x.Token<=0)||offers.Select(x=>x.Token).Distinct().Count()!=offers.Length)
            throw new InvalidOperationException("Invalid local offer guards.");
        string raw=CanonicalGraph.Capture(pouch);
        var tokens=new System.Collections.Generic.List<string>();
        for(int i=0;i<raw.Length;){int colon=raw.IndexOf(':',i);if(colon<0)throw new InvalidOperationException("Malformed graph.");int count=int.Parse(raw.Substring(i,colon-i),System.Globalization.CultureInfo.InvariantCulture);i=colon+1;tokens.Add(raw.Substring(i,count));i+=count;}
        var identities=new System.Collections.Generic.Dictionary<string,int>();
        for(int i=0;i<tokens.Count;i++)
        {
            if(tokens[i]=="MonsterPouch.Gameplay.Match.PouchState.<OfferVersion>k__BackingField")
            {if(tokens[i+1]!="System.Int32")throw new InvalidOperationException("Offer version shape changed.");tokens[i+2]="local-offer-revision";}
            if(tokens[i]=="MonsterPouch.Gameplay.Match.PouchOffer.<Token>k__BackingField")
            {if(tokens[i+1]!="System.Int64")throw new InvalidOperationException("Offer token shape changed.");string id=tokens[i+2];if(!identities.TryGetValue(id,out int ordinal)){ordinal=identities.Count;identities.Add(id,ordinal);}tokens[i+2]="local-offer-token-"+ordinal;}
        }
        var result=new System.Text.StringBuilder();foreach(var token in tokens)result.Append(token.Length).Append(':').Append(token);return result.ToString();
    }

    public static string Actors(System.Collections.Generic.IEnumerable<BattleUnit> units)=>string.Join("|",units.OrderBy(a=>a.UnitId,StringComparer.Ordinal).Select(a=>a.UnitId+":"+a.CombatTeamSlot+":"+a.PreciseHealth.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+a.CurrentCell?.X+","+a.CurrentCell?.Y+":"+a.IsCombatSummon));
    public static void Equal(string expected,string actual,string label){if(expected!=actual)throw new InvalidOperationException("BO5 native/headless mismatch: "+label);}
    public static int Compare(Bo5NativeGolden golden)
    {
        if(golden.NativeSchema!=4||golden.Mechanics!=EronyaMechanics.Version||golden.AbilitySignature!=EronyaAbilityParameters.Signature||golden.ClockPolicy!=Bo5MatchReplay.ClockVersion)throw new InvalidOperationException("BO5 golden version mismatch.");
        Equal(golden.CatalogueHash,CanonicalGraph.Digest(golden.Config),"catalogue integrity");
        if(golden.Presentation==null||golden.Presentation.Length!=387)throw new InvalidOperationException("Presentation matrix missing.");
        foreach(var sample in golden.Presentation)Equal(sample.State,PresentationState(sample.Settings,sample.Contributors),"presentation matrix contributors "+sample.Contributors);
        var config=golden.Config.Load();
        try
        {
            using(var replay=new Bo5MatchReplay(config,golden.Seed,new Bo5Loadout{Monster=golden.BlueHero,Whelps=golden.BlueWhelps,Access=AbilityAccessSnapshot.Unrestricted},new Bo5Loadout{Monster=golden.RedHero,Whelps=golden.RedWhelps,Access=AbilityAccessSnapshot.Unrestricted},"native-fixture",golden.Mechanics,golden.AbilitySignature,golden.CatalogueHash,"fixture-protocol",golden.Epoch))
            {
                Equal(golden.InitialBlueGraph,PouchGraph(replay.Blue),"initial blue pouch");Equal(golden.InitialRedGraph,PouchGraph(replay.Red),"initial red pouch");
                foreach(var expected in golden.Rounds)
                {
                    var r=replay.RunRound(expected.Input);var actual=Bo5AuthorityResult.FromReceipt(r);string label="round "+r.Round;
                    Equal(ParityWire.Write(expected.Result),ParityWire.Write(actual),label+" receipt/result");
                    Equal(expected.BlueGraph,PouchGraph(replay.Blue),label+" blue pouch graph");Equal(expected.RedGraph,PouchGraph(replay.Red),label+" red pouch graph");
                    Equal(expected.Actors,Actors(replay.Actors),label+" actors");Equal(expected.Deliveries,replay.CaptureDeliveryState(),label+" delivery bits");Equal(expected.ReplayState,r.State,label+" state");
                }
                if(!replay.Complete)throw new InvalidOperationException("Native BO5 golden is not terminal.");
                return golden.Rounds.Length;
            }
        }
        finally{UnityEngine.Object.DestroyImmediate(config);}
    }
}
