using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
namespace MonsterPouch.Gameplay.Profiles
{
    public enum GuestCaseOddsGroup { Resources,Eronya,Classic,Character }
    public sealed class GuestCaseOddsRow
    {
        public GuestCaseOddsGroup Group {get;internal set;}
        public string CharacterId {get;internal set;}
        public PermanentCurrency Currency {get;internal set;}
        public long Amount {get;internal set;}
        public decimal Percentage {get;internal set;}
        // Exact probability; Percentage is a display projection with the final rounding remainder reconciled.
        public long Numerator {get;internal set;}
        public long Denominator {get;internal set;}
    }
    // This DTO deliberately has no acquisition rolls, shuffled order or future prizes.
    public sealed class GuestCaseOddsSnapshot
    {
        public string PouchId {get;internal set;}
        public GuestPouchKind Kind {get;internal set;}
        public string WorldId {get;internal set;}
        public string CharacterId {get;internal set;}
        public bool IsTutorial {get;internal set;}
        public bool IsOpened {get;internal set;}
        public GuestPouchRewardKind ReceiptKind {get;internal set;}
        public IReadOnlyList<GuestCaseOddsRow> Rows {get;internal set;}
        public IReadOnlyList<GuestCaseOddsRow> NominalRows {get;internal set;}=Array.Empty<GuestCaseOddsRow>();
        public decimal NominalCharacterPercentage=>(NominalRows.Count>0?NominalRows:Rows).Where(r=>r.Group!=GuestCaseOddsGroup.Resources).Sum(r=>r.Percentage);
        // Quick onboarding grants a character AND an independent resource reward.
        public IReadOnlyList<GuestCaseOddsRow> AdditionalResourceOdds {get;internal set;}=Array.Empty<GuestCaseOddsRow>();
        public decimal CharacterPercentage=>Rows.Where(r=>r.Group!=GuestCaseOddsGroup.Resources).Sum(r=>r.Percentage);
    }
    public static class GuestCaseOdds
    {
        public static GuestCaseOddsSnapshot ForSelected(LocalGuestProfile profile,MatchConfig catalogue,string pouchId)
        {
            if(profile==null||catalogue==null||string.IsNullOrEmpty(pouchId))return null;
            var daily=profile.Pouches.FirstOrDefault(p=>p.Id==pouchId);
            var road=profile.ProgressionPouches.FirstOrDefault(p=>p.Id==pouchId);
            var tutorial=profile.TutorialPouches.FirstOrDefault(p=>p.Id==pouchId);
            if(daily==null&&road==null&&tutorial==null)return null;
            var result=new GuestCaseOddsSnapshot{PouchId=pouchId,Kind=daily?.Kind??(road?.Kind==GuestRoadRewardKind.FactionPouch?GuestPouchKind.Faction:GuestPouchKind.Blue),
                WorldId=daily?.WorldId??road?.WorldId,CharacterId=daily?.CharacterId,IsTutorial=tutorial!=null};
            var rows=new List<GuestCaseOddsRow>();result.Rows=new ReadOnlyCollection<GuestCaseOddsRow>(rows);
            var opened=profile.PouchOpenings.FirstOrDefault(o=>o.PouchId==pouchId);
            var roadOpened=profile.ProgressionOpenings.FirstOrDefault(o=>o.PouchId==pouchId);
            if(opened!=null||roadOpened!=null||tutorial!=null&&!string.IsNullOrEmpty(tutorial.OpenedUtc))
            {
                result.IsOpened=true;result.ReceiptKind=opened?.RewardKind??roadOpened?.RewardKind??
                    (!string.IsNullOrEmpty(tutorial?.CharacterId)?GuestPouchRewardKind.Character:GuestPouchRewardKind.Resources);
                result.CharacterId=opened?.CharacterId??roadOpened?.CharacterId??tutorial?.CharacterId;
                var amounts=opened?.Amounts??roadOpened?.Amounts??profile.WalletEvents.Single(e=>e.Id==pouchId).Amounts;
                if(result.ReceiptKind==GuestPouchRewardKind.Character)rows.Add(new GuestCaseOddsRow{Group=GuestCaseOddsGroup.Character,CharacterId=result.CharacterId});
                else foreach(var amount in amounts)rows.Add(new GuestCaseOddsRow{Group=GuestCaseOddsGroup.Resources,Currency=amount.Currency,Amount=amount.Amount});
                if(tutorial!=null&&!string.IsNullOrEmpty(tutorial.CharacterId))
                    result.AdditionalResourceOdds=new ReadOnlyCollection<GuestCaseOddsRow>(amounts.Select(a=>new GuestCaseOddsRow{
                        Group=GuestCaseOddsGroup.Resources,Currency=a.Currency,Amount=a.Amount,Percentage=100,Numerator=1,Denominator=1}).ToList());
                return result;
            }
            var configuration=daily?.Configuration??road?.Configuration??tutorial.Configuration;
            configuration.Validate();
            if(configuration.Version==4&&daily!=null)
            {
                var eligible=daily.CharacterOrder.Where(id=>!profile.OwnsCharacter(id)).ToArray();
                rows.AddRange(GuestEconomyResolver.Odds(configuration.EconomyTable,daily.EconomyPool,eligible).Select(r=>new GuestCaseOddsRow{
                    Group=string.IsNullOrEmpty(r.CharacterId)?GuestCaseOddsGroup.Resources:GuestCaseOddsGroup.Character,CharacterId=r.CharacterId,
                    Currency=r.Currency,Amount=r.Amount,Numerator=r.Numerator,Denominator=r.Denominator,Percentage=r.Percentage}));
                result.NominalRows=new ReadOnlyCollection<GuestCaseOddsRow>(GuestEconomyResolver.Odds(configuration.EconomyTable,daily.EconomyPool,eligible,false,true)
                    .Select(r=>new GuestCaseOddsRow{Group=string.IsNullOrEmpty(r.CharacterId)?GuestCaseOddsGroup.Resources:GuestCaseOddsGroup.Character,
                        CharacterId=r.CharacterId,Currency=r.Currency,Amount=r.Amount,Numerator=r.Numerator,Denominator=r.Denominator,Percentage=r.Percentage}).ToList());
                CompleteDistribution(rows);return result;
            }
            decimal characterChance=0;
            if(tutorial!=null&&profile.QuickOnboarding)
            {
                // Public membership, sorted independently of the persisted secret reward order.
                var eligible=profile.QuickTutorialRewardOrder.Where(id=>!profile.OwnsCharacter(id)).OrderBy(id=>id,StringComparer.Ordinal).ToArray();
                if(eligible.Any(id=>catalogue.Get(id)==null))return null;
                if(eligible.Length>0)
                {
                    foreach(var id in eligible)rows.Add(new GuestCaseOddsRow{Group=GuestCaseOddsGroup.Character,CharacterId=id,
                        Percentage=100m/eligible.Length,Numerator=1,Denominator=eligible.Length});
                    CompleteDistribution(rows);
                    var extras=ResourceOdds(configuration,0);CompleteDistribution(extras);
                    result.AdditionalResourceOdds=new ReadOnlyCollection<GuestCaseOddsRow>(extras);return result;
                }
            }
            if(result.Kind==GuestPouchKind.Blue&&tutorial==null&&GuestNormalPouchPolicy.Enabled(configuration))
            {
                var eligible=(daily?.CharacterOrder??road.CharacterOrder).Where(id=>!profile.OwnsCharacter(id))
                    .Distinct(StringComparer.Ordinal).OrderBy(id=>id,StringComparer.Ordinal).ToArray();
                if(eligible.Any(id=>catalogue.Get(id)==null))return null;
                int chance=eligible.Length==0?0:configuration.BasicCharacterChanceBasisPoints;
                foreach(var id in eligible)rows.Add(new GuestCaseOddsRow{Group=GuestCaseOddsGroup.Character,CharacterId=id,
                    Percentage=chance/100m/eligible.Length,Numerator=chance,Denominator=10000L*eligible.Length});
                rows.AddRange(ResourceOdds(configuration,chance));CompleteDistribution(rows);return result;
            }
            if(result.Kind==GuestPouchKind.Character&&!profile.OwnsCharacter(daily.CharacterId))
            {
                if(catalogue.Get(daily.CharacterId)==null)return null;
                characterChance=GuestPouchRules.CharacterChances/100m;
                rows.Add(new GuestCaseOddsRow{Group=GuestCaseOddsGroup.Character,CharacterId=daily.CharacterId,Percentage=characterChance});
            }
            if(result.Kind==GuestPouchKind.Faction)
            {
                // Membership is public; persisted permutation order is private.
                var pool=(daily?.CharacterOrder??road.CharacterOrder).Distinct(StringComparer.Ordinal).OrderBy(id=>id,StringComparer.Ordinal).ToArray();
                if(pool.Any(id=>catalogue.Get(id)==null))return null;
                var eligible=pool.Where(id=>!profile.OwnsCharacter(id)).ToArray();
                if(eligible.Length>0)
                {
                    characterChance=GuestProgressionCatalogue.FactionCharacterChance(configuration)/100m;
                    var modern=eligible.Where(GuestProgressionCatalogue.IsEronya).ToArray();
                    var classic=eligible.Where(id=>!GuestProgressionCatalogue.IsEronya(id)).ToArray();
                    long modernWeight=daily?.EronyaWeight??road.EronyaWeight,classicWeight=daily?.LegacyWeight??road.LegacyWeight;
                    if(modernWeight<=0||classicWeight<=0)throw new ArgumentException("Invalid saved case group weights.");
                    // Match the store's discrete 0..9999 comparison, including non-integral weight splits.
                    decimal modernShare=classic.Length==0?1:modern.Length==0?0:
                        ((10000L*modernWeight+modernWeight+classicWeight-1)/(modernWeight+classicWeight))/10000m;
                    foreach(var id in modern)rows.Add(new GuestCaseOddsRow{Group=GuestCaseOddsGroup.Eronya,CharacterId=id,Percentage=characterChance*modernShare/modern.Length});
                    foreach(var id in classic)rows.Add(new GuestCaseOddsRow{Group=GuestCaseOddsGroup.Classic,CharacterId=id,Percentage=characterChance*(1-modernShare)/classic.Length});
                }
            }
            foreach(var resource in configuration.Resources.GroupBy(r=>new{r.Currency,r.Amount}).OrderBy(g=>g.Key.Currency).ThenBy(g=>g.Key.Amount))
                rows.Add(new GuestCaseOddsRow{Group=GuestCaseOddsGroup.Resources,Currency=resource.Key.Currency,Amount=resource.Key.Amount,
                    Percentage=(100-characterChance)*resource.Sum(r=>(long)r.Chances)/10000m});
            CompleteDistribution(rows);return result;
        }
        static List<GuestCaseOddsRow> ResourceOdds(GuestPouchRoomConfiguration configuration,int characterBasisPoints)=>
            configuration.Resources.GroupBy(r=>new{r.Currency,r.Amount}).OrderBy(g=>g.Key.Currency).ThenBy(g=>g.Key.Amount)
                .Select(g=>new GuestCaseOddsRow{Group=GuestCaseOddsGroup.Resources,Currency=g.Key.Currency,Amount=g.Key.Amount,
                    Numerator=(10000L-characterBasisPoints)*g.Sum(r=>(long)r.Chances),Denominator=100000000,
                    Percentage=(10000m-characterBasisPoints)*g.Sum(r=>(long)r.Chances)/1000000m}).ToList();
        static void CompleteDistribution(List<GuestCaseOddsRow> rows)
        {
            if(rows.Count==0)return;
            decimal remainder=100m-rows.Sum(r=>r.Percentage);
            if(Math.Abs(remainder)<.000000000001m)rows[rows.Count-1].Percentage+=remainder;
        }
    }
}
