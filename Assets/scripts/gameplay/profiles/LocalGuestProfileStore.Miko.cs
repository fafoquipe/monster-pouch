#if !ERONYA_BOT_BETA
using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfile
    {
        // Legacy inventories forbid character receipts. A reference to the victory's
        // existing wallet event also covers accounts above the bot trophy ceiling.
        public string LegacyMikoVictoryMatchId;
        internal bool HasPreviousBotWin() =>
            TrophyLadder?.Matches?.Any(m=>m?.Receipt!=null&&m.Receipt.PlayerId==ProfileId&&
                GuestTrophyRules.ValidBotReceipt(m.Receipt))==true ||
            PouchVictories?.Any(r=>r!=null&&r.SourceModeId==GuestTrophyRules.BotMode&&
                GuestTrophyRules.ValidMatchId(r.MatchId))==true;
        public bool CanPlayMiko()
        {
            if(CollectionMode!=GuestCollectionMode.Legacy)return OwnsCharacter("miko");
            return AndroidDeveloperContent.IsUnlocked(this)||HasPreviousBotWin()||
                (Guid.TryParseExact(LegacyMikoVictoryMatchId,"N",out _)&&WalletEvents?.Any(e=>e!=null&&
                    e.Id==GuestMatchVictoryReward.ReceiptId(LegacyMikoVictoryMatchId)&&
                    e.SourceId==GuestMatchVictoryReward.ApprovalId)==true);
        }
    }

    public sealed partial class LocalGuestProfileStore
    {
        // Called on the existing private clone, under the profile lock. Never creates wallet entries or saves separately.
        internal static bool AwardMikoForBotWin(LocalGuestProfile profile, MatchConfig catalogue,
            GuestMatchVictoryRequest current=null)
        {
            const string id="miko",receipt="miko:bot-win:v1";
            if(profile?.CollectionMode==GuestCollectionMode.Legacy)
            {
                if(current==null||current.ProfileId!=profile.ProfileId||!GuestMatchVictoryReward.Eligible(current)||
                    current.SourceModeId!=GuestTrophyRules.BotMode||current.TrophyPolicyId!=GuestTrophyLadder.BotPolicyId||
                    profile.CanPlayMiko())return false;
                profile.LegacyMikoVictoryMatchId=Guid.ParseExact(current.MatchId,"N").ToString("N");
                return true;
            }
            if(profile==null||!profile.HasAuthoritativeWhelpRoster||profile.OwnsCharacter(id)||
                catalogue?.Get(id)==null||!CharacterHasThreeTricks(catalogue,id))return false;
            if(current!=null)
            {
                if(current.ProfileId!=profile.ProfileId||!GuestMatchVictoryReward.Eligible(current)||
                    current.SourceModeId!=GuestTrophyRules.BotMode||current.TrophyPolicyId!=GuestTrophyLadder.BotPolicyId)
                    return false;
            }
            else
            {
                // LoadExisting has validated both ledgers. A wallet victory alone could be a challenge practice.
                if(!profile.HasPreviousBotWin())return false;
            }
            if(profile.CharacterUnlocks.Any(r=>r.ReceiptId==receipt)||profile.AbilityUnlocks.Any(r=>r.ReceiptId==receipt)||
                profile.WalletEvents.Any(r=>r.Id==receipt))throw new InvalidDataException("Miko acquisition receipt conflict.");
            var timestamp=DateTime.UtcNow.ToString("O");
            profile.CharacterUnlocks.Add(new GuestCharacterUnlockReceipt{CharacterId=id,ReceiptId=receipt,
                Source=GuestUnlockSource.Mastery,TimestampUtc=timestamp});
            EnsureCharacterTricks(profile,catalogue,id,GuestUnlockSource.Mastery,timestamp);
            return true;
        }
    }
}
#endif
