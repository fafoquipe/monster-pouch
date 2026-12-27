#if UNITY_EDITOR || (DEVELOPMENT_BUILD && MONSTER_POUCH_ANDROID_DEVBUILD)
using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Profiles;

namespace MonsterPouch.Local
{
    // Visual access in the isolated all-content test account only. No receipt, wallet or purchase.
    // This type and its binding are absent from release players.
    public sealed class DevelopmentCharacterSkinOwnership : ICharacterSkinOwnership
    {
        readonly string accountId;
        readonly Func<LocalGuestProfile> current;
        readonly HashSet<string> characters;
        public DevelopmentCharacterSkinOwnership(LocalGuestProfile profile, Func<LocalGuestProfile> current)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            this.current = current ?? throw new ArgumentNullException(nameof(current));
            accountId = profile.ProfileId;
            characters = new HashSet<string>(profile.GetOwnedCharacterIds(), StringComparer.Ordinal);
        }
        public bool IsCurrent
        {
            get
            {
                var profile = current();
                return !string.IsNullOrWhiteSpace(accountId) && accountId.Length <= 100 &&
                    profile?.ProfileId == accountId && AndroidDeveloperContent.IsUnlocked(profile);
            }
        }
        public string ProfileId => IsCurrent ? "development-skins:" + accountId : null;
        public bool OwnsCharacter(string id) => IsCurrent && CharacterSkinSelection.KnownCharacter(id) && characters.Contains(id);
        public bool OwnsEntitlement(string entitlement)
        {
            if (!IsCurrent) return false;
            foreach (var skin in CharacterSkinCatalog.All)
                if (skin.Entitlement == entitlement) return OwnsCharacter(skin.CharacterId);
            return false;
        }
    }

    public sealed partial class LocalGameUI
    {
        DevelopmentCharacterSkinOwnership developmentSkinOwnership;
        CharacterSkinSelection developmentSkinSelection;
        bool TrySetupDevelopmentCharacterSkins()
        {
            if (!DevelopmentAccountActive || developmentAccountChanging || !AndroidDeveloperContent.IsUnlocked(guestProfile)) return false;
            if (developmentSkinOwnership?.IsCurrent == true) return true;
            developmentSkinOwnership = new DevelopmentCharacterSkinOwnership(guestProfile,
                () => this != null && DevelopmentAccountActive && !developmentAccountChanging ? guestProfile : null);
            CharacterSkinRuntime.Bind(developmentSkinOwnership);
            developmentSkinSelection = CharacterSkinRuntime.Selection;
            return true;
        }
        void ClearDevelopmentCharacterSkins()
        {
            if (ReferenceEquals(CharacterSkinRuntime.Selection, developmentSkinSelection)) CharacterSkinRuntime.Clear();
            developmentSkinOwnership = null; developmentSkinSelection = null;
        }
    }
}
#endif
