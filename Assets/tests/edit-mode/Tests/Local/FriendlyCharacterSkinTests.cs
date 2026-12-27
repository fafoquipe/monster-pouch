using System;
using System.Collections.Generic;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

public sealed class FriendlyCharacterSkinTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    sealed class Ownership : ICharacterSkinOwnership
    {
        public string ProfileId => "friendly-owner";
        public bool Allowed = true;
        public bool OwnsCharacter(string id) => Allowed;
        public bool OwnsEntitlement(string id) => Allowed;
    }
    sealed class Preferences : ICharacterSkinPreferences
    {
        readonly Dictionary<string, string> values = new Dictionary<string, string>();
        public int Writes;
        public string Read(string key) => values.TryGetValue(key, out var value) ? value : null;
        public void Write(string key, string value) { Writes++; values[key] = value; }
    }
    static FriendlyCharacterSkinChoice Choice(string character = "popow", string skin = "pombu-dragon") =>
        new FriendlyCharacterSkinChoice { characterId = character, skinId = skin };
    static FriendlyCharacterSkinSnapshot Freeze(params FriendlyCharacterSkinChoice[] choices) =>
        FriendlyCharacterSkinSnapshot.Freeze(1, choices, "popow", new[] { "arboreo", "kayon", "flo", "aky" });

    [TearDown] public void Clear() => CharacterSkinRuntime.Clear();

    [Test] public void WireRoundTripIsImmutableAndDoesNotEquipOrConferOwnership()
    {
        var owner = new Ownership(); var prefs = new Preferences();
        var selection = new CharacterSkinSelection(owner, prefs);
        Assert.IsTrue(selection.TrySelect("popow", "pombu-dragon"));
        var local = FriendlyCharacterSkinSnapshot.Capture(selection, "popow", new[] { "arboreo" });
        var wire = local.ToWire(); var remote = Freeze(wire); int writes = prefs.Writes;
        wire[0].skinId = "unknown"; wire[0].characterId = "unknown";
        Assert.AreEqual("pombu-dragon", remote.ForCharacter("popow")?.Id);
        Assert.IsTrue(local.SameAppearance(remote));
        Assert.IsTrue(selection.TrySelect("popow", ""));
        owner.Allowed = false;
        Assert.IsNull(selection.Selected("popow"));
        Assert.IsFalse(selection.TrySelect("popow", "pombu-dragon"));
        Assert.AreEqual(writes + 1, prefs.Writes, "Receiving cosmetics never writes selection or inventory.");
        Assert.AreEqual("pombu-dragon", remote.ForCharacter("popow")?.Id, "Frozen match presentation survives preference changes.");
        Assert.IsNull(FriendlyCharacterSkinSnapshot.Capture(selection, "popow", new[] { "arboreo" }).ForCharacter("popow"));
    }

    [Test] public void UnknownCrossCharacterOutsideTeamDuplicateAndOversizedChoicesAreRejected()
    {
        foreach (var bad in new[] {
            new[] { Choice(skin: "unknown") }, new[] { Choice("arboreo", "pombu-dragon") },
            new[] { Choice("bugaloo", "bugrum-santa-claus") }, new[] { Choice(), Choice() },
            new[] { Choice("POPOW") }, new[] { Choice(skin: "") }, new[] { Choice(skin: new string('x', 65)) },
            new FriendlyCharacterSkinChoice[] { null }, new[] { Choice(), Choice(), Choice(), Choice(), Choice(), Choice() }
        }) Assert.Throws<ArgumentException>(() => Freeze(bad));
        Assert.Throws<ArgumentException>(() => FriendlyCharacterSkinSnapshot.Freeze(2, null, "popow", null));
        Assert.Throws<ArgumentException>(() => FriendlyCharacterSkinSnapshot.Freeze(0, new[] { Choice() }, "popow", null));
    }

    [Test] public void AllFiveChoicesStayBoundToTheirOwnerCharactersAndLegacyMeansBase()
    {
        var value = FriendlyCharacterSkinSnapshot.Freeze(1, new[] { Choice(), Choice("bugaloo", "bugrum-santa-claus"),
            Choice("arboreo", "brol-decorated"), Choice("flo", "floru-christmas-tree"), Choice("kayon", "wudo-nutcracker") },
            "popow", new[] { "bugaloo", "arboreo", "flo", "kayon" });
        foreach (var skin in CharacterSkinCatalog.All) Assert.AreSame(skin, value.ForCharacter(skin.CharacterId));
        Assert.IsNull(value.ForCharacter("dummy")); Assert.IsNull(value.ForCharacter(null));
        Assert.IsNull(FriendlyCharacterSkinSnapshot.Freeze(0, null, "popow", null).ForCharacter("popow"));
        Assert.IsFalse(value.SameAppearance(Freeze()));
        Assert.IsTrue(Freeze(Choice("arboreo", "brol-decorated"), Choice()).SameAppearance(Freeze(Choice(), Choice("arboreo", "brol-decorated"))));
    }

    [TestCase(true)][TestCase(false)]
    public void SameMonsterHasIndependentAppearanceForHostAndGuest(bool host)
    {
        var blue = Freeze(Choice()); var red = Freeze();
        var local = host ? blue : red; var remote = host ? red : blue;
        Assert.AreEqual("pombu-dragon", FriendlyCharacterSkinSnapshot.ForBoardSide(local, remote, host, BoardSide.Blue, "popow")?.Id);
        Assert.IsNull(FriendlyCharacterSkinSnapshot.ForBoardSide(local, remote, host, BoardSide.Red, "popow"));
        Assert.IsNull(FriendlyCharacterSkinSnapshot.ForBoardSide(local, remote, host, (BoardSide)99, "popow"));
    }

    [Test] public void GuestResolvesOwnRedAndRemoteBlueIndependentlyAndCanonicalNeverUsesFriends()
    {
        var go = new GameObject("dormant friendly cosmetics"); go.SetActive(false);
        var room = go.AddComponent<OnlineRoom>();
        try
        {
            typeof(OnlineRoom).GetField("friendlyLocalSkins", Hidden).SetValue(room, Freeze());
            typeof(OnlineRoom).GetField("friendlyOpponentSkins", Hidden).SetValue(room, Freeze(Choice()));
            Assert.IsFalse(room.IsHost);
            Assert.AreEqual("pombu-dragon", room.PresentationCharacterSkin(BoardSide.Blue, "popow")?.Id);
            Assert.IsNull(room.PresentationCharacterSkin(BoardSide.Red, "popow"));
            Assert.IsNull(room.PresentationCharacterSkin((BoardSide)99, "popow"));
            Assert.IsNull(room.FriendlyLobbySkin(true, "popow"));
            Assert.AreEqual("pombu-dragon", room.FriendlyLobbySkin(false, "popow")?.Id);
            typeof(OnlineRoom).GetProperty("Mode").SetValue(room, OnlineRoomMode.Authoritative);
            Assert.IsNull(room.PresentationCharacterSkin(BoardSide.Blue, "popow"), "No server snapshot means base, even with a friends snapshot.");
            typeof(OnlineRoom).GetProperty("Mode").SetValue(room, OnlineRoomMode.CasualBeta);
            typeof(OnlineRoom).GetMethod("ClearFriendlySkins", Hidden).Invoke(room, null);
            Assert.IsNull(room.PresentationCharacterSkin(BoardSide.Blue, "popow"));
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    [Test] public void HelloAndOfferRejectChangedCosmeticsWithoutChangingTeamOrAbilities()
    {
        var go = new GameObject("dormant offer validation"); go.SetActive(false); var room = go.AddComponent<OnlineRoom>();
        try
        {
            var packetType = typeof(OnlineRoom).GetNestedType("Packet", BindingFlags.NonPublic);
            object Packet(FriendlyCharacterSkinChoice[] choices)
            {
                var packet = Activator.CreateInstance(packetType, true);
                packetType.GetField("monster").SetValue(packet, "popow");
                packetType.GetField("whelps").SetValue(packet, new[] { "arboreo" });
                packetType.GetField("skinSchema").SetValue(packet, 1);
                packetType.GetField("characterSkins").SetValue(packet, choices); return packet;
            }
            var same = typeof(OnlineRoom).GetMethod("SameFriendlySkins", Hidden);
            var hello = Packet(new[] { Choice() });
            Assert.IsTrue((bool)same.Invoke(room, new[] { hello, Packet(new[] { Choice() }) }));
            Assert.IsFalse((bool)same.Invoke(room, new[] { hello, Packet(Array.Empty<FriendlyCharacterSkinChoice>()) }));
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }
}
