#if ERONYA_BOT_BETA
using System;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // The UI replaces its guest snapshot after rewards and purchases. Read the latest
        // snapshot for the bound guest only. PlayerPrefs stores appearance, never ownership.
        sealed class BetaSkinOwnership : ICharacterSkinOwnership
        {
            readonly LocalGameUI ui;
            readonly string id;
            public BetaSkinOwnership(LocalGameUI ui) { this.ui = ui; id = ui.guestProfile.ProfileId; }
            public LocalGuestProfile Current => ui != null && !ui.skinCommerceDisposed && ui.guestProfileError == null &&
                ui.guestProfileStore?.NeedsRecovery == false && ui.guestProfile?.ProfileId == id ? ui.guestProfile : null;
            public string ProfileId => Current == null ? null : id;
            public bool OwnsCharacter(string characterId) => Current?.OwnsCharacter(characterId) == true;
            public bool OwnsEntitlement(string entitlement) => Current?.OwnsCharacterSkin(entitlement) == true;
        }

        BetaSkinOwnership betaSkinOwner;
        string betaSkinRetry;
        long? BetaCharacterSkinBalance => betaSkinOwner?.Current?.FreeBalance(PermanentCurrency.Saturncoins);

        void SetupBetaCharacterSkins()
        {
            if (guestProfile == null || guestProfileError != null || guestProfileStore?.NeedsRecovery != false) return;
            if (betaSkinOwner?.Current != null) return;
            betaSkinOwner = new BetaSkinOwnership(this);
            betaSkinRetry = null;
            CharacterSkinRuntime.Bind(betaSkinOwner);
            CanPurchaseCharacterSkin = skin => skin != null && !betaSkinOwner.OwnsEntitlement(skin.Entitlement) &&
                BetaSkinBlockReason(skin) == null;
            CharacterSkinPurchaseReason = skin => BetaSkinBlockReason(skin) ?? (skin.Id == betaSkinRetry
                ? (GameText.Spanish ? "No se pudo confirmar. Reintenta la compra." : "Could not confirm. Retry the purchase.") : null);
            RequestCharacterSkinPurchase = PurchaseBetaCharacterSkin;
        }

        string BetaSkinBlockReason(CharacterSkin skin)
        {
            bool es = GameText.Spanish;
            var profile = betaSkinOwner.Current;
            if (profile == null || skin == null) return es ? "Perfil no disponible." : "Profile unavailable.";
            switch (GuestCharacterSkins.Evaluate(skin.Entitlement, profile.OwnsCharacter(skin.CharacterId), profile.HighestTrophies))
            {
                case GuestCharacterSkinEligibility.CharacterRequired:
                    return es ? "Necesitas este personaje." : "This character is required.";
                case GuestCharacterSkinEligibility.TrophyMilestoneRequired:
                    return (es ? "Alcanza un máximo histórico de " : "Reach a best of ") +
                        GuestProgressionCatalogue.FinalTrophies + (es ? " copas." : " trophies.");
                case GuestCharacterSkinEligibility.Eligible:
                    return profile.FreeBalance(PermanentCurrency.Saturncoins) >= skin.DisplaySaturnkensPrice ? null :
                        (es ? "Necesitas " : "You need ") + skin.DisplaySaturnkensPrice + " Saturnkens.";
                default: return es ? "Aspecto no disponible." : "Skin unavailable.";
            }
        }

        void PurchaseBetaCharacterSkin(CharacterSkin skin, Action finish)
        {
            try
            {
                if (this == null || skinCommerceDisposed || Match?.Phase != MatchPhase.Menu || applicationPaused ||
                    PlayUpdateBlocksActions || skinCommerceDetail == null || modal != skinCommerceDetail ||
                    !skinCommerceDetail.gameObject.activeInHierarchy || CanPurchaseCharacterSkin?.Invoke(skin) != true) return;
                // A skin is permanent. The same guest and skin always retry the same transaction.
                string id = betaSkinOwner.ProfileId;
                betaSkinRetry = skin.Id;
                var result = guestProfileStore.PurchaseCharacterSkin(id, "beta_" + id + "_" + skin.Id,
                    skin.Entitlement, PermanentCurrency.Saturncoins);
                if (result.Profile?.ProfileId != id) return;
                guestProfile = result.Profile;
                betaSkinRetry = null;
            }
            catch (Exception error) when (VendingStorageError(error)) { /* Preserve the retry hint. */ }
            finally { finish?.Invoke(); }
        }
    }
}
#endif
