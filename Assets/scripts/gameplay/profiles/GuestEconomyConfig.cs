using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Gameplay.Profiles
{
    [Serializable] public sealed class GuestEconomyTable
    {
        public string Id;
        // Erony, Leader, Whelp, Monster, EK, SK, SatK.
        public int[] Weights;
        public int[] AmountWeights;
        public long[] SoftAmounts, SaturnAmounts;
        public long SaturnCost, EarthCost, SunCost;
        public bool Machine, ForSale;
        public int CharacterBasisPoints => Weights.Take(4).Sum();
        public void Validate()
        {
            if(!GuestShopRules.ValidId(Id)||Weights==null||Weights.Length!=7||Weights.Any(w=>w<0)||Weights.Sum()!=10000||
                AmountWeights==null||AmountWeights.Length!=4||AmountWeights.Any(w=>w<1)||AmountWeights.Sum()!=10000||
                SoftAmounts==null||SoftAmounts.Length!=4||SoftAmounts.Any(a=>a<1||a>1000000000)||
                SaturnAmounts==null||SaturnAmounts.Length!=4||SaturnAmounts.Any(a=>a<0||a>1000000000)||
                !Machine&&Weights[6]!=0||CharacterBasisPoints<1||SaturnCost<1||EarthCost<1||SunCost<1||
                (Machine?EarthCost+SunCost:Math.Min(EarthCost,SunCost))<=checked(SaturnCost*100)||
                Weights[6]>0&&SaturnAmounts.Any(a=>a<1))
                throw new ArgumentException("Invalid economy table or price alternatives.");
            decimal mean=SoftAmounts.Select((a,i)=>(decimal)a*AmountWeights[i]/10000).Sum();
            decimal saturn=SaturnAmounts.Select((a,i)=>(decimal)a*AmountWeights[i]/10000).Sum();
            decimal returned=Machine?(Weights[4]+Weights[5])*mean/10000+Weights[6]*saturn/100:
                mean; // worst case: every character category is exhausted
            if(returned>=(Machine?EarthCost+SunCost:Math.Min(EarthCost,SunCost)))
                throw new ArgumentException("Expected returned currency must remain below price.");
        }
        public GuestEconomyTable Snapshot()=>JsonUtility.FromJson<GuestEconomyTable>(JsonUtility.ToJson(this));
        public GuestShopResource[] ConditionalResources()
        {
            int resourceWeight=10000-CharacterBasisPoints;
            return Enumerable.Range(4,3).Where(c=>Weights[c]>0).SelectMany(c=>Enumerable.Range(0,4).Select(i=>
                new GuestShopResource{Currency=(PermanentCurrency)(c-4),Amount=c==6?SaturnAmounts[i]:SoftAmounts[i],
                    Weight=checked(Weights[c]*AmountWeights[i]/resourceWeight)})).ToArray();
        }
    }
    [Serializable] public sealed class GuestEconomyConfig
    {
        public string Id;
        public int Version;
        public bool AllowDropsFromLockedFactions;
        public int MachineGuaranteeInterval;
        public int FreePouchesPerUtcDay, AdResetsPerUtcDay;
        public string AdOpportunityMode;
        public long ResourcePackAmount, ResourcePackSaturnCost;
        public int[] SaturnPackAmounts;
        public GuestEconomyTable[] Tables;
        public static GuestEconomyConfig LoadDefault()
        {
            var asset=Resources.Load<TextAsset>("MonsterPouch/Economy/EconomyConfig");
            if(asset==null)throw new ArgumentException("Missing versioned economy configuration.");
            var result=JsonUtility.FromJson<GuestEconomyConfig>(asset.text);result.Validate();return result;
        }
        public GuestEconomyTable Table(string id)=>Tables.Single(t=>t.Id==id);
        public void Validate()
        {
            if(!GuestShopRules.ValidId(Id)||Version!=1||MachineGuaranteeInterval!=5||FreePouchesPerUtcDay<1||FreePouchesPerUtcDay>5||
                AdResetsPerUtcDay<0||AdResetsPerUtcDay>100||AdOpportunityMode!="slotReset"||ResourcePackAmount<1||
                ResourcePackSaturnCost<1||ResourcePackAmount>=checked(ResourcePackSaturnCost*100)||
                SaturnPackAmounts==null||SaturnPackAmounts.Length!=4||SaturnPackAmounts.Any(a=>a<=0)||
                Tables==null||Tables.Length!=4||Tables.Any(t=>t==null)||
                !Tables.Select(t=>t.Id).OrderBy(x=>x).SequenceEqual(new[]{"faction","general","machine","royal"}))
                throw new ArgumentException("Invalid versioned economy configuration.");
            foreach(var table in Tables) table.Validate();
            if(Tables.Any(t=>t.Machine!=(t.Id=="machine"))||Table("royal").ForSale)
                throw new ArgumentException("Royal remains an earned special reward in beta.");
        }
        public GuestEconomyConfig Snapshot(){Validate();return JsonUtility.FromJson<GuestEconomyConfig>(JsonUtility.ToJson(this));}
        public string Signature()=>GuestShopRules.Digest(JsonUtility.ToJson(this));
        public void ApplyPouchPolicy()
        {
            Validate();GuestPouchRoomPolicy.FreePouchesPerUtcDay=FreePouchesPerUtcDay;
            GuestPouchRoomPolicy.ResetsPerUtcDay=AdResetsPerUtcDay;GuestPouchRoomPolicy.AdOpportunityMode=AdOpportunityMode;
        }
        public GuestPouchRoomConfiguration CreatePouchConfiguration(string productId="general")
        {
            ApplyPouchPolicy();var table=Table(productId).Snapshot();if(table.Machine)throw new ArgumentException("Machine is not a pouch.");
            return new GuestPouchRoomConfiguration{Version=4,ApprovalId=Id,ResourceTableId=Id+":"+productId,
                BasicCharacterChanceBasisPoints=table.CharacterBasisPoints,EconomyTable=table,
                Resources=table.ConditionalResources().Select(r=>new GuestPouchResourceReward{Currency=r.Currency,Amount=r.Amount,Chances=r.Weight}).ToArray()};
        }
        public GuestShopCatalogue CreateShopCatalogue(MatchConfig characters)
        {
            Validate();EconomyCharacterCatalog.Validate(characters);
            var offers=EconomyCharacterCatalog.Worlds.SelectMany(w=>new[]{false,true}.Select(machine=>{
                var table=Table(machine?"machine":"faction").Snapshot();var ids=w.CharacterIds;
                return new GuestShopOffer{Id=(machine?"faction-":"case-")+w.Id,NameEs=machine?"Expendedora "+w.Id:"Estuche "+w.Id,
                    NameEn=machine?w.Id+" vending machine":w.Id+" case",WorldId=w.Id,Kind=machine?GuestShopOfferKind.FactionMachine:GuestShopOfferKind.FactionCase,
                    RequiredTrophies=w.StartTrophies,CharacterChanceBasisPoints=table.CharacterBasisPoints,MaximumCharacterPool=ids.Length,
                    ProposedPityAfterAttempts=5,PityEnabled=machine,EarthCost=table.EarthCost,SunCost=table.SunCost,SaturnCost=table.SaturnCost,
                    CharacterIds=ids,CharacterCategories=ids.Select(id=>(int)EconomyCharacterCatalog.CategoryOf(characters.Get(id))).ToArray(),
                    EconomyTable=table,Resources=table.ConditionalResources()};
            })).Concat(new[]{PermanentCurrency.Earthcoins,PermanentCurrency.Suncoins}.Select(currency=>new GuestShopOffer{
                Id=currency==PermanentCurrency.Earthcoins?"resources-earthkens":"resources-sunkens",NameEs=ResourcePackAmount+" "+currency,NameEn=ResourcePackAmount+" "+currency,
                Kind=GuestShopOfferKind.ResourcePack,SaturnCost=ResourcePackSaturnCost,Resources=new[]{new GuestShopResource{Currency=currency,Amount=ResourcePackAmount,Weight=10000}}})).ToArray();
            var result=new GuestShopCatalogue{Id="moe-shop-v1",Version=5,EnabledForLocalPlay=true,Offers=offers};result.Validate(characters);return result;
        }
    }
}
