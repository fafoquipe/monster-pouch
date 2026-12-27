using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

public sealed class DevelopmentCharacterSkinOwnershipTests
{
    static LocalGuestProfile Profile(DevelopmentAccountMode mode, bool all = true)
    {
        var p = new LocalGuestProfile { ProfileId = Guid.NewGuid().ToString("N"), DevelopmentMode = mode,
            CollectionMode = GuestCollectionMode.StarterInventory, OnboardingStage = GuestOnboardingStage.Tutorial };
        foreach (var skin in CharacterSkinCatalog.All)
            if (all || skin.CharacterId == "arboreo") p.CharacterUnlocks.Add(new GuestCharacterUnlockReceipt {
                CharacterId = skin.CharacterId, ReceiptId = "devbuild:character:" + skin.CharacterId,
                Source = GuestUnlockSource.DeveloperBuild, TimestampUtc = "2026-12-10T00:00:00.0000000Z" });
        return p;
    }
    sealed class Preferences : ICharacterSkinPreferences
    {
        public readonly Dictionary<string,string> Values = new Dictionary<string,string>();
        public string Read(string key) => Values.TryGetValue(key, out var value) ? value : null;
        public void Write(string key, string value) => Values[key] = value;
    }
    [TestCase(DevelopmentAccountMode.None)]
    [TestCase(DevelopmentAccountMode.Fresh)]
    public void OrdinaryAndFreshProfilesCannotUsePaidSkins(DevelopmentAccountMode mode)
    {
        var p = Profile(mode); var owner = new DevelopmentCharacterSkinOwnership(p, () => p);
        Assert.IsNull(owner.ProfileId);
        foreach (var skin in CharacterSkinCatalog.All) Assert.IsFalse(owner.OwnsEntitlement(skin.Entitlement));
    }
    [Test] public void AllFiveTestSkinsCanBeSelectedWithoutChangingProfileOrWallet()
    {
        var p = Profile(DevelopmentAccountMode.AllContent); string before = JsonUtility.ToJson(p);
        var prefs = new Preferences(); var owner = new DevelopmentCharacterSkinOwnership(p, () => p);
        var selection = new CharacterSkinSelection(owner, prefs);
        Assert.AreEqual(5, CharacterSkinCatalog.All.Count);
        foreach (var skin in CharacterSkinCatalog.All)
        {
            Assert.IsTrue(selection.TrySelect(skin.CharacterId, skin.Id));
            Assert.AreSame(skin, selection.Selected(skin.CharacterId));
            Assert.IsTrue(selection.TrySelect(skin.CharacterId, ""));
            Assert.IsNull(selection.Selected(skin.CharacterId));
        }
        Assert.AreEqual(before, JsonUtility.ToJson(p));
        Assert.AreNotEqual(CharacterSkinSelection.PreferenceKey(p.ProfileId, "arboreo"),
            CharacterSkinSelection.PreferenceKey(owner.ProfileId, "arboreo"));
    }
    [Test] public void UnknownAndUnownedCharactersAreDenied()
    {
        var p = Profile(DevelopmentAccountMode.AllContent, false); var owner = new DevelopmentCharacterSkinOwnership(p, () => p);
        Assert.IsTrue(owner.OwnsEntitlement("skin:brol-decorated"));
        Assert.IsFalse(owner.OwnsEntitlement("skin:pombu-dragon"));
        Assert.IsFalse(owner.OwnsEntitlement("skin:unknown")); Assert.IsFalse(owner.OwnsCharacter("unknown"));
    }
    [Test] public void IdentityModeAndMissingAccountRevokeSelectionImmediately()
    {
        var p = Profile(DevelopmentAccountMode.AllContent); LocalGuestProfile current = p;
        var prefs = new Preferences(); var owner = new DevelopmentCharacterSkinOwnership(p, () => current);
        var selection = new CharacterSkinSelection(owner, prefs);
        Assert.IsTrue(selection.TrySelect("arboreo", "brol-decorated"));
        p.DevelopmentMode = DevelopmentAccountMode.Fresh;
        Assert.IsNull(selection.Selected("arboreo")); Assert.IsFalse(selection.TrySelect("arboreo", "brol-decorated"));
        p.DevelopmentMode = DevelopmentAccountMode.AllContent;
        current = Profile(DevelopmentAccountMode.AllContent);
        Assert.IsNull(owner.ProfileId); Assert.IsNull(selection.Selected("arboreo"));
        current = null; Assert.IsFalse(owner.OwnsEntitlement("skin:brol-decorated"));
        Assert.AreEqual(1, prefs.Values.Count, "Revocation never erases a saved selection.");
    }
}
