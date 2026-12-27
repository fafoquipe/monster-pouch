#if !ERONYA_BOT_BETA && !ERONYA_CANONICAL_SHOP_SERVER
using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfileStore
    {
        // Page-local batch only. Never cache a profile/catalogue across views or
        // use this read as purchase authority; PurchaseShop still revalidates.
        public GuestShopQuote[] PreviewShopBatch(MatchConfig characters,GuestShopCatalogue input,string[] offerIds,
            GuestPouchRoomConfiguration caseResources=null)
        {
            if(offerIds==null)throw new ArgumentNullException(nameof(offerIds));
            var ids=(string[])offerIds.Clone();
            if(!TryShopCatalogue(characters,input,out var catalogue,out var reason))
                return ids.Select(_=>new GuestShopQuote{Status=GuestShopStatus.NeedsConfiguration,Reason=reason}).ToArray();
            using(CanonicalGeneralShopLock())
            {
                var profile=CanonicalGeneralShopLoad();var blocked=ShopProfileStatus(profile,characters);
                return blocked!=GuestShopStatus.Ready?
                    ids.Select(_=>new GuestShopQuote{Status=blocked}).ToArray():
                    ids.Select(id=>ShopQuote(profile,catalogue,id,caseResources)).ToArray();
            }
        }

        // Read-only fast path for the already validated LocalDailyGiftStore
        // adapter. A miss delegates to the original transactional migration and
        // CreditFreeCurrency methods. No balance is stored, inferred or granted.
        internal bool TryReloadAppliedDailyWallet(string profileId,GuestLegacyDailySaturn[] historical,
            GuestWalletEvent[] expected,out LocalGuestProfile profile)
        {
            profile=null;
            if(historical==null||expected==null||historical.Any(r=>!LocalGuestProfile.ValidLegacyDailySaturn(r))||
                historical.Select(r=>r.Day).Distinct(StringComparer.Ordinal).Count()!=historical.Length||
                expected.Any(r=>r==null||r.Kind!=GuestWalletEventKind.FreeCredit||
                    !VendingId(r.Id,120)||!r.Id.StartsWith("daily-gift:",StringComparison.Ordinal)||
                    !VendingId(r.SourceId,160)||!r.SourceId.StartsWith("daily-gift:",StringComparison.Ordinal)||
                    r.Amounts==null||r.Amounts.Length!=1||r.Amounts[0]==null||r.Amounts[0].Amount<=0||
                    !Enum.IsDefined(typeof(PermanentCurrency),r.Amounts[0].Currency))||
                expected.Select(r=>r.Id).Distinct(StringComparer.Ordinal).Count()!=expected.Length)return false;
            using(Lock())
            {
                var fresh=LoadExisting();
                if(NeedsRecovery||fresh==null||fresh.ProfileId!=profileId)return false;
                var migration=fresh.LegacySaturnMigration;
                if(migration==null||!migration.Initialized)return false;
                var migrated=migration.Snapshot.ToDictionary(s=>s.Day,StringComparer.Ordinal);
                if(historical.Any(row=>!migrated.TryGetValue(row.Day,out var saved)||
                    saved.TableId!=row.TableId||saved.Amount!=row.Amount))return false;
                var wallet=fresh.WalletEvents.ToDictionary(w=>w.Id,StringComparer.Ordinal);
                foreach(var row in expected)
                {
                    if(!wallet.TryGetValue(row.Id,out var saved)||saved.Kind!=GuestWalletEventKind.FreeCredit||saved.SourceId!=row.SourceId||
                        saved.Amounts.Length!=1||saved.Amounts[0].Currency!=row.Amounts[0].Currency||
                        saved.Amounts[0].Amount!=row.Amounts[0].Amount)return false;
                }
                profile=fresh;return true;
            }
        }
    }
}
#endif
