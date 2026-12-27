using System;
using System.IO;
using System.Linq;

namespace MonsterPouch.Gameplay.Profiles
{
    internal static class GuestEconomyPouchRules
    {
        internal static GuestEconomyPrize Resolve(GuestPouchInstance pouch,string[] eligible)=>GuestEconomyResolver.Resolve(
            pouch.Configuration.EconomyTable,pouch.EconomyPool,eligible,pouch.CharacterRoll,pouch.ResourceRoll,pouch.GroupRoll,0);
        internal static int EffectiveChance(LocalGuestProfile profile,GuestPouchInstance pouch)=>pouch.EconomyPool
            .Where(p=>!profile.OwnsCharacter(p.Id)).Select(p=>p.Category).Distinct().Sum(c=>pouch.Configuration.EconomyTable.Weights[c]);
        internal static void Validate(GuestPouchInstance pouch)
        {
            if(pouch.Configuration.EconomyTable.Id!="general"||pouch.Kind!=GuestPouchKind.Blue||pouch.EconomyPool==null||
                pouch.EconomyPool.Any(p=>p==null||p.Category<0||p.Category>3)||
                !pouch.EconomyPool.Select(p=>p.Id).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(pouch.CharacterOrder.OrderBy(x=>x,StringComparer.Ordinal))||
                pouch.GroupRoll<0||pouch.GroupRoll>=10000)
                throw new InvalidDataException("Invalid typed normal pouch snapshot.");
        }
    }
}
