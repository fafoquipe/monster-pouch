using System;
using System.IO;
using System.Linq;
namespace MonsterPouch.Gameplay.Profiles
{
    internal static class GuestNormalPouchPolicy
    {
        internal static bool Enabled(GuestPouchRoomConfiguration configuration)=>configuration!=null&&(configuration.Version==2||configuration.Version==3||configuration.Version==4);
        internal static string[] WorldsAtAcquisition(LocalGuestProfile profile)=>GuestProgressionCatalogue.ReachedWorldIds(profile)
            .OrderBy(id=>id,StringComparer.Ordinal).ToArray();
        internal static string[] Pool(string[] worldIds)=>worldIds.SelectMany(id=>GuestEconomyLegacy.Worlds.Single(w=>w.Id==id).CharacterIds)
            .Distinct(StringComparer.Ordinal).OrderBy(id=>id,StringComparer.Ordinal).ToArray();
        internal static bool CharacterPrize(GuestPouchRoomConfiguration configuration,int roll,int eligibleCount)=>
            Enabled(configuration)&&eligibleCount>0&&roll>=0&&roll<configuration.BasicCharacterChanceBasisPoints;
        internal static void ValidateAcquisition(LocalGuestProfile profile,GuestPouchRoomConfiguration configuration,
            string[] worldIds,string[] order,int roll)
        {
            if(!Enabled(configuration))
            {
                if(roll!=-1||order==null||order.Length!=0||worldIds!=null&&worldIds.Length!=0)
                    throw new InvalidDataException("Historical basic cases cannot contain V2 random decisions.");
                return;
            }
            var reached=GuestProgressionCatalogue.ReachedWorldIds(profile);
            if(worldIds==null||worldIds.Length==0||worldIds.Distinct(StringComparer.Ordinal).Count()!=worldIds.Length||
                worldIds.Any(id=>!reached.Contains(id)||!GuestProgressionCatalogue.Worlds.Any(w=>w.Id==id))||
                !worldIds.SequenceEqual(worldIds.OrderBy(id=>id,StringComparer.Ordinal))||order==null||
                roll<0||roll>=10000||!order.OrderBy(id=>id,StringComparer.Ordinal).SequenceEqual(configuration.Version==4?worldIds.SelectMany(id=>EconomyCharacterCatalog.Worlds.Single(w=>w.Id==id).CharacterIds).OrderBy(id=>id,StringComparer.Ordinal).ToArray():Pool(worldIds)))
                throw new InvalidDataException("Invalid basic V2 reached-faction snapshot or committed draw.");
        }
    }
}
