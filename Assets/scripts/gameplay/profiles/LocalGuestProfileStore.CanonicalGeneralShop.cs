// Native adapter is also compiled for Editor verification. It is excluded from Android.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Gameplay.Profiles
{
    // Shop-only persistence seam. The ordinary Unity path still invokes precisely
    // Lock/LoadExisting/Save. Server evaluation never touches a guest file.
    public sealed partial class LocalGuestProfileStore
    {
#if ERONYA_CANONICAL_SHOP_SERVER || UNITY_EDITOR
        sealed class CanonicalGeneralShopMemory { internal LocalGuestProfile Profile; }
        CanonicalGeneralShopMemory canonicalGeneralShopMemory;
        sealed class CanonicalGeneralShopNoLock : IDisposable
        { internal static readonly IDisposable Instance=new CanonicalGeneralShopNoLock(); public void Dispose(){} }
#endif
        IDisposable CanonicalGeneralShopLock()
        {
#if ERONYA_CANONICAL_SHOP_SERVER || UNITY_EDITOR
            if(canonicalGeneralShopMemory!=null)return CanonicalGeneralShopNoLock.Instance;
#endif
            return Lock();
        }
        LocalGuestProfile CanonicalGeneralShopLoad()
        {
#if ERONYA_CANONICAL_SHOP_SERVER || UNITY_EDITOR
            if(canonicalGeneralShopMemory!=null)return canonicalGeneralShopMemory.Profile;
#endif
            return LoadExisting();
        }
        void CanonicalGeneralShopSave(LocalGuestProfile profile)
        {
#if ERONYA_CANONICAL_SHOP_SERVER || UNITY_EDITOR
            if(canonicalGeneralShopMemory!=null)
            {
                var previous=canonicalGeneralShopMemory.Profile;
                profile.CanonicalGeneralShopBalances=previous.CanonicalGeneralShopBalances;
                profile.CanonicalGeneralShopHighest=previous.CanonicalGeneralShopHighest;
                profile.ValidateCanonicalGeneralShopCommit(previous);
                canonicalGeneralShopMemory.Profile=profile;return;
            }
#endif
            Save(profile);
        }
#if ERONYA_CANONICAL_SHOP_SERVER || UNITY_EDITOR
        internal static GuestShopResult EvaluateCanonicalGeneralShop(LocalGuestProfile projection,MatchConfig characters,
            GuestShopCatalogue catalogue,GuestShopRequest request,GuestPouchRoomConfiguration cases,Func<int,int> samples=null)
        {
            var store=new LocalGuestProfileStore(System.IO.Path.GetTempPath());
            store.canonicalGeneralShopMemory=new CanonicalGeneralShopMemory{Profile=projection};
            // Same economic method, with server cryptographic RNG. A sampler is
            // passed only by the conditional native comparison tests.
            return store.PurchaseShopCore(characters,catalogue,request,samples??new Func<int,int>(ShopRandom),cases);
        }
        internal static GuestShopQuote QuoteCanonicalGeneralShop(LocalGuestProfile projection,MatchConfig characters,
            GuestShopCatalogue catalogue,string offerId,GuestPouchRoomConfiguration cases)
        {
            var store=new LocalGuestProfileStore(System.IO.Path.GetTempPath());
            store.canonicalGeneralShopMemory=new CanonicalGeneralShopMemory{Profile=projection};
            return store.PreviewShop(characters,catalogue,offerId,cases);
        }
#endif
    }

    public sealed partial class LocalGuestProfile
    {
#if ERONYA_CANONICAL_SHOP_SERVER || UNITY_EDITOR
        // Snapshot read-through only. Nonserialized: cannot enter a guest save,
        // receipt, archive or a response. No balancing credit is manufactured.
        [NonSerialized] internal long[] CanonicalGeneralShopBalances;
        [NonSerialized] internal long? CanonicalGeneralShopHighest;
        internal void ValidateCanonicalGeneralShopCommit(LocalGuestProfile previous)
        {
            if(previous?.CanonicalGeneralShopBalances==null||Revision!=checked(previous.Revision+1)||
                WalletEvents.Count!=previous.WalletEvents.Count+1)throw new InvalidDataException("Invalid native shop projection commit.");
            ValidateIdentityAndStarter();ValidateCollection();ValidateAbilities();
            var balances=Enumerable.Range(0,3).ToDictionary(i=>(PermanentCurrency)i,i=>previous.CanonicalGeneralShopBalances[i]);
            // Reuse the existing saved-receipt economic validator as well as the
            // core. Do not reconstruct paid/canonical money from a local ledger.
            ValidateShopReceipt(WalletEvents.Last(),balances);
            GuestShopGuarantee.ValidateLedger(WalletEvents);
        }
#endif
        long? CanonicalGeneralShopBalance(PermanentCurrency currency)
        {
#if ERONYA_CANONICAL_SHOP_SERVER || UNITY_EDITOR
            if(CanonicalGeneralShopBalances!=null)return CanonicalGeneralShopBalances[(int)currency];
#endif
            return null;
        }
        long? CanonicalGeneralShopHighestTrophies()
        {
#if ERONYA_CANONICAL_SHOP_SERVER || UNITY_EDITOR
            return CanonicalGeneralShopHighest;
#else
            return null;
#endif
        }
    }
}
