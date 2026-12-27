using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Machines;

namespace MonsterPouch.Gameplay.Profiles
{
    [Serializable] public sealed class GuestEconomyCharacter
    {
        public string Id;
        public int Category;
    }
    public sealed class GuestEconomyPrize
    {
        public string CharacterId;
        public int Category;
        public PlayerMachineAmount[] Amounts=Array.Empty<PlayerMachineAmount>();
    }
    public static class GuestEconomyResolver
    {
        public static int Pick(int[] weights,int roll)
        {
            if(weights==null||roll<0||roll>=weights.Sum())throw new ArgumentException("Random sample outside its bound.");
            for(int i=0;i<weights.Length;i++){if(roll<weights[i])return i;roll-=weights[i];}
            throw new ArgumentException("Incomplete random distribution.");
        }
        public static int[] AvailableWeights(GuestEconomyTable table,GuestEconomyCharacter[] pool,string[] eligible)=>
            Enumerable.Range(0,4).Select(c=>pool.Any(p=>p.Category==c&&eligible.Contains(p.Id))?table.Weights[c]:0).ToArray();
        public static GuestEconomyPrize Resolve(GuestEconomyTable table,GuestEconomyCharacter[] pool,string[] eligible,
            int categoryRoll,int amountRoll,int typeRoll,int selectionIndex,bool guaranteed=false)
        {
            if(categoryRoll<0||categoryRoll>=10000||amountRoll<0||amountRoll>=10000||typeRoll<0||!table.Machine&&typeRoll>=10000)
                throw new ArgumentException("Invalid persisted sample.");
            int category=Pick(table.Weights,categoryRoll);
            if(table.Machine&&(guaranteed||category<4))
            {
                var weights=AvailableWeights(table,pool,eligible);
                if(weights.Sum()==0)throw new ArgumentException("A complete machine cannot be purchased.");
                category=Pick(weights,typeRoll);
            }
            if(category<4)
            {
                var candidates=eligible.Where(id=>pool.Any(p=>p.Id==id&&p.Category==category)).ToArray();
                if(candidates.Length>0)
                {
                    if(selectionIndex<0||selectionIndex>=candidates.Length)throw new ArgumentException("Invalid uniform character selection.");
                    return new GuestEconomyPrize{Category=category,CharacterId=candidates[selectionIndex]};
                }
                // Pouches never transfer exhausted character weight into another character category.
                category=typeRoll<5000?4:5;
            }
            int tier=Pick(table.AmountWeights,amountRoll);
            return new GuestEconomyPrize{Category=category,Amounts=new[]{new PlayerMachineAmount{
                Currency=(PermanentCurrency)(category-4),Amount=category==6?table.SaturnAmounts[tier]:table.SoftAmounts[tier]}}};
        }
        public static GuestShopOddsRow[] Odds(GuestEconomyTable table,GuestEconomyCharacter[] pool,string[] eligible,bool guaranteed=false,bool nominal=false)
        {
            var rows=new List<GuestShopOddsRow>();var active=AvailableWeights(table,pool,eligible);int sum=active.Sum();
            long extra=0;
            for(int c=0;c<4;c++)
            {
                var candidates=pool.Where(p=>p.Category==c&&(nominal||eligible.Contains(p.Id))).ToArray();
                if(candidates.Length==0){if(!table.Machine)extra+=table.Weights[c];continue;}
                long numerator=table.Weights[c],denominator=10000L*candidates.Length;
                if(table.Machine){numerator=(guaranteed?10000:table.CharacterBasisPoints)*(long)table.Weights[c];
                    denominator=10000L*(nominal?table.CharacterBasisPoints:sum)*candidates.Length;}
                foreach(var candidate in candidates)rows.Add(new GuestShopOddsRow{CharacterId=candidate.Id,Numerator=numerator,Denominator=denominator});
            }
            if(!guaranteed)for(int c=4;c<7;c++)for(int i=0;i<4;i++)
            {
                long doubled=2L*table.Weights[c]+(c<6?extra:0);
                if(doubled>0)rows.Add(new GuestShopOddsRow{Currency=(PermanentCurrency)(c-4),Amount=c==6?table.SaturnAmounts[i]:table.SoftAmounts[i],
                    Numerator=doubled*table.AmountWeights[i],Denominator=200000000});
            }
            return rows.ToArray();
        }
        internal static GuestEconomyCharacter[] Pool(GuestShopOffer offer)=>offer.CharacterIds.Select((id,i)=>
            new GuestEconomyCharacter{Id=id,Category=offer.CharacterCategories[i]}).ToArray();
    }
}
