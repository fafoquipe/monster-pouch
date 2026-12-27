using System;
using System.IO;
using System.Linq;

namespace MonsterPouch.Gameplay.Profiles
{
    // Frozen acquisition membership used only to validate historical receipt snapshots.
    internal static class GuestEconomyLegacy
    {
        internal static GuestProgressionWorld[] Worlds => new[]{
            World("naturalis",0,"anuik,bugaloo,tauris,flo,rosie,kayon,kazuru,cael,guarda-veterano,arboreo,antidota"),
            World("aquarion",300,"suki,pokrak,tokoro,tsu,hymay,drayven,titanica,jabalinero,maestro-de-las-mareas"),
            World("geothar",600,"trimol,blotan,atong,korran,golem-tectonico,la-minera,protectora-del-mausoleo"),
            World("volkanar",900,"gochan,jazar,atori,serya,legionario,dagata,canonero-del-orvek"),
            World("aireola",1200,"sepora,stein,aky,bugui,martio,popow,alveyr,zephalontropo,alboguera,palista")};
        static GuestProgressionWorld World(string id,int start,string members)=>new GuestProgressionWorld{
            Id=id,BoardId=id,StartTrophies=start,EndTrophies=start+300,CharacterIds=members.Split(',').OrderBy(x=>x,StringComparer.Ordinal).ToArray()};
    }
    public sealed partial class LocalGuestProfile
    {
        void ValidateEconomyShopReceipt(GuestShopReceipt receipt)
        {
            var offer=receipt.Offer;
            if(offer.EconomyTable==null||string.IsNullOrEmpty(offer.EconomyTable.Id)||
                !string.IsNullOrEmpty(receipt.Request.CaseRewardSignature)||GuestShopCases.HasPayload(receipt)||
                receipt.SelectionIndex<0||receipt.SelectionIndex>=10000||receipt.EconomyTypeRoll<0)
                throw new InvalidDataException("Missing economy shop decision snapshot.");
            GuestEconomyPrize expected;
            try{expected=GuestEconomyResolver.Resolve(offer.EconomyTable,GuestEconomyResolver.Pool(offer),receipt.EligibleCharacterIds,
                receipt.CharacterRoll,receipt.SelectionIndex,receipt.EconomyTypeRoll,receipt.SelectionIndex,receipt.GuaranteedCharacter);}
            catch(ArgumentException error){throw new InvalidDataException("Invalid economy shop decision.",error);}
            if((expected.CharacterId??string.Empty)!=(receipt.CharacterId??string.Empty)||!SameAmounts(expected.Amounts,receipt.RewardAmounts))
                throw new InvalidDataException("Economy shop reward differs from its immutable decision.");
        }
    }
}
