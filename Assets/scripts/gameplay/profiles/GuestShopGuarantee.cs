using System;
using System.Collections.Generic;
using System.IO;

namespace MonsterPouch.Gameplay.Profiles
{
    /// <summary>Committed attempts, including random successes, advance one per-machine five-draw cycle.</summary>
    public static class GuestShopGuarantee
    {
        public const int Interval = 5;
        internal const int ReceiptRulesVersion = 1;
        internal const int EconomyReceiptRulesVersion = 2;

        public static int AttemptsInCycle(LocalGuestProfile profile, string machineId)
        {
            if(profile==null)throw new ArgumentNullException(nameof(profile));
            int attempts=0;
            foreach(var wallet in profile.WalletEvents)
                if(wallet.Kind==GuestWalletEventKind.ShopPurchase && wallet.ShopReceipt?.Offer?.Kind==GuestShopOfferKind.FactionMachine &&
                    wallet.ShopReceipt.Offer.Id==machineId) attempts=(attempts+1)%Interval;
            return attempts;
        }

        internal static void ValidateLedger(IEnumerable<GuestWalletEvent> events)
        {
            var cycles=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var wallet in events)
            {
                if(wallet.Kind!=GuestWalletEventKind.ShopPurchase)continue;
                var receipt=wallet.ShopReceipt;
                if(receipt.RulesVersion<0 || receipt.RulesVersion>EconomyReceiptRulesVersion)
                    throw new InvalidDataException("Unknown shop draw rules.");
                if(receipt.Offer.Kind==GuestShopOfferKind.FactionMachine)
                {
                    cycles.TryGetValue(receipt.Offer.Id,out int attempt);
                    if(receipt.RulesVersion>=ReceiptRulesVersion)
                    {
                        if(receipt.MachineAttemptInCycle!=attempt || receipt.GuaranteedCharacter!=(attempt==Interval-1))
                            throw new InvalidDataException("Machine guarantee differs from its committed five-draw cycle.");
                    }
                    else if(receipt.MachineAttemptInCycle!=0 || receipt.GuaranteedCharacter)
                        throw new InvalidDataException("Historical machine receipts cannot acquire a retroactive guarantee.");
                    cycles[receipt.Offer.Id]=(attempt+1)%Interval;
                }
                else if(receipt.MachineAttemptInCycle!=0 || receipt.GuaranteedCharacter)
                    throw new InvalidDataException("Only a faction machine advances the guaranteed-draw cycle.");
            }
        }
    }
}
