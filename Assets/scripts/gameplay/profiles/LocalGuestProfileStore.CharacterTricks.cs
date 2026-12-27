using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfileStore
    {
        // Reconcile demonstrated ownership only. Do not infer a collection from a
        // saved deck or change historical purchases, draws or their snapshots.
        public LocalGuestProfile EnsureOwnedCharacterTricks(MatchConfig catalogue)
        {
            using(Lock())
            {
                var profile=LoadExisting();
                if(NeedsRecovery)throw new InvalidDataException("Recover the profile before updating character ownership.");
                if(profile==null)throw new InvalidOperationException("Open the guest profile first.");
                if(profile.CollectionMode!=GuestCollectionMode.StarterInventory||profile.Starter==null)return profile;
                if(!GuestAbilityCatalogue.KnownCollection(profile,catalogue))throw new InvalidDataException("Invalid owned-character catalogue.");
                var next=ClonePouchProfile(profile);
                bool changed=false;
#if !ERONYA_BOT_BETA
                changed=AwardMikoForBotWin(next,catalogue);
#endif
                foreach(string id in next.GetOwnedCharacterIds())
                {
                    var acquisition=next.CharacterUnlocks.FirstOrDefault(r=>r.CharacterId==id);
                    changed|=EnsureCharacterTricks(next,catalogue,id,acquisition?.Source??GuestUnlockSource.Tutorial,
                        acquisition?.TimestampUtc??next.Starter.TimestampUtc);
                }
                if(!changed)return profile;
                next.Revision=checked(next.Revision+1);Save(next);return next;
            }
        }

        // Invoke inside the character's acquisition transaction, before its one
        // Save. Existing ability receipts (including paid ones) always win.
        internal static bool EnsureCharacterTricks(LocalGuestProfile profile,MatchConfig catalogue,string characterId,
            GuestUnlockSource source,string timestamp)
        {
            var character=GuestAbilityCatalogue.Character(catalogue,characterId);
            if(profile==null||!profile.OwnsCharacter(characterId)||character?.Tricks==null||character.Tricks.Length!=3||
                character.Tricks.Any(t=>t==null||string.IsNullOrWhiteSpace(t.Id))||
                character.Tricks.Select(t=>t.Id).Distinct(StringComparer.Ordinal).Count()!=3)
                throw new InvalidDataException("An acquired character must have three unique known Tricks.");
            if(!Enum.IsDefined(typeof(GuestUnlockSource),source)||source==GuestUnlockSource.Purchase||
                !GuestPouchRules.Timestamp(timestamp,out _))throw new InvalidDataException("Invalid character acquisition provenance.");
            var pending=character.Tricks.Where(t=>!profile.OwnsAbility(characterId,t.Id)).Select(t=>new GuestAbilityUnlockReceipt{
                ReceiptId=CharacterTrickReceiptId(characterId,t.Id),CharacterId=characterId,AbilityId=t.Id,Source=source,TimestampUtc=timestamp
            }).ToArray();
            // Detect every conflict before adding even one receipt.
            if(pending.Any(t=>profile.CharacterUnlocks.Any(r=>r.ReceiptId==t.ReceiptId)||
                profile.AbilityUnlocks.Any(r=>r.ReceiptId==t.ReceiptId)||profile.WalletEvents.Any(r=>r.Id==t.ReceiptId)))
                throw new InvalidDataException("Character Trick receipt conflict.");
            profile.AbilityUnlocks.AddRange(pending);return pending.Length>0;
        }
        internal static bool CharacterHasThreeTricks(MatchConfig catalogue,string id)
        {
            var unit=GuestAbilityCatalogue.Character(catalogue,id);
            return unit?.Tricks?.Length==3&&unit.Tricks.All(t=>t!=null&&!string.IsNullOrWhiteSpace(t.Id))&&
                unit.Tricks.Select(t=>t.Id).Distinct(StringComparer.Ordinal).Count()==3;
        }
        static string CharacterTrickReceiptId(string characterId,string abilityId)
        {
            using(var sha=SHA256.Create())return "character-tricks:v1:"+BitConverter.ToString(sha.ComputeHash(
                Encoding.UTF8.GetBytes(characterId.Length+":"+characterId+abilityId))).Replace("-","");
        }
    }
}
