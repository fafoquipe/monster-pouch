using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfileStore
    {
        static List<string> CreateQuickTutorialRewardOrder(Func<int,int> roll)
        {
            var monsters=new[]{"anuik","bugaloo","tauris","kazuru"};
            var order=new List<string>{"antidota","flo","rosie","kayon",monsters[CheckedPouchRoll(roll,monsters.Length)]};
            for(int i=order.Count-1;i>0;i--){int j=CheckedPouchRoll(roll,i+1);string old=order[i];order[i]=order[j];order[j]=old;}
            return order;
        }
        static string GrantQuickTutorialCharacter(LocalGuestProfile profile,MatchConfig catalogue,string module,string timestamp)
        {
            if(!profile.QuickOnboarding||!GuestAbilityCatalogue.KnownCollection(profile,catalogue))throw new InvalidDataException("Invalid tutorial catalogue.");
            string receiptId=LocalGuestProfile.QuickTutorialReceipt(module);
            var previous=profile.CharacterUnlocks.FirstOrDefault(r=>r.ReceiptId==receiptId);
            if(previous!=null)return previous.CharacterId;
            string characterId=profile.QuickTutorialRewardOrder.FirstOrDefault(id=>!profile.OwnsCharacter(id));
            if(characterId==null)return null; // Explicit exhausted pool: never substitute another prize or duplicate.
            if(!CharacterHasThreeTricks(catalogue,characterId)||profile.AbilityUnlocks.Any(r=>r.ReceiptId==receiptId)||profile.WalletEvents.Any(r=>r.Id==receiptId))
                throw new InvalidDataException("Invalid tutorial character grant.");
            profile.CharacterUnlocks.Add(new GuestCharacterUnlockReceipt{ReceiptId=receiptId,CharacterId=characterId,Source=GuestUnlockSource.Tutorial,TimestampUtc=timestamp});
            EnsureCharacterTricks(profile,catalogue,characterId,GuestUnlockSource.Tutorial,timestamp);return characterId;
        }
    }
}
