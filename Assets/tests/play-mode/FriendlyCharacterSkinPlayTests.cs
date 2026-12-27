using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

// Focused native hooks; no scene, transport, account or disk access.
public sealed class FriendlyCharacterSkinPlayTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<GameObject> objects = new List<GameObject>();
    LocalGameUI ui;
    MatchController match;
    MatchConfig config;
    OnlineRoom room;
    OnlineAuthorityReplay echoReplay;
    GameObject Make(string name, bool active = false)
    { var go = new GameObject(name); go.SetActive(active); objects.Add(go); return go; }
    RectTransform MakeRect(string name)
    {
        var go = new GameObject(name, typeof(RectTransform)); go.SetActive(false); objects.Add(go);
        return go.GetComponent<RectTransform>();
    }
    static void Set(object target, string field, object value) => target.GetType().GetField(field, Hidden).SetValue(target, value);
    [SetUp] public void Setup()
    {
        CharacterSkinArtwork.Clear(); CharacterSkinRuntime.Clear();
        match = Make("dormant friend match").AddComponent<MatchController>();
        config = MatchConfig.CreateDocumented();
        typeof(MatchController).GetProperty("Config").SetValue(match, config);
        typeof(MatchController).GetProperty("Player").SetValue(match, new PouchState(config, 417, "popow", BoardSide.Red));
        typeof(MatchController).GetProperty("Bot").SetValue(match, new PouchState(config, 418, "bugaloo", BoardSide.Blue));
        Assert.AreEqual(BoardSide.Red, match.LocalSide);
        typeof(MatchController).GetProperty("IsOnline").SetValue(match, true);
        ui = Make("dormant friend UI").AddComponent<LocalGameUI>(); typeof(LocalGameUI).GetProperty("Match").SetValue(ui, match);
        room = Make("dormant friend room").AddComponent<OnlineRoom>(); Set(ui, "online", room);
    }
    [TearDown] public void Cleanup()
    {
        // No configured root subscriptions or network were started by this fixture.
        if (echoReplay != null) { Set(room, "authorityReplay", null); echoReplay.Dispose(); echoReplay = null; }
        typeof(MatchController).GetProperty("IsOnline").SetValue(match, false);
        foreach (var go in objects) if (go != null) Object.DestroyImmediate(go);
        objects.Clear(); CharacterSkinRuntime.Clear(); CharacterSkinArtwork.Clear();
        if (config != null) Object.DestroyImmediate(config);
    }
    void Snapshots(CharacterSkin skin, bool localWears)
    {
        var decorated = FriendlyCharacterSkinSnapshot.Freeze(1, new[] {
            new FriendlyCharacterSkinChoice { characterId = skin.CharacterId, skinId = skin.Id } }, skin.CharacterId, Array.Empty<string>());
        var empty = FriendlyCharacterSkinSnapshot.Freeze(1, null, skin.CharacterId, Array.Empty<string>());
        Set(room, "friendlyLocalSkins", localWears ? decorated : empty);
        Set(room, "friendlyOpponentSkins", localWears ? empty : decorated);
    }
    BattleUnit Actor(UnitDefinition definition, BoardSide side, bool summon = false)
    {
        var go = Make("friendly-" + side + "-" + definition.Id, true);
        BattleUnit actor = definition.IsMonster ? (BattleUnit)go.AddComponent<MonsterUnit>() : go.AddComponent<WhelpUnit>();
        actor.Initialize(go.name, side, UnitStats.FromDefinition(definition), summon); return actor;
    }
    [TestCase("pombu-dragon")][TestCase("bugrum-santa-claus")][TestCase("floru-christmas-tree")]
    [TestCase("brol-decorated")][TestCase("wudo-nutcracker")]
    public void BothPlayersActorsAndBankUseTheirOwnExchangedAppearanceAndPreserveStats(string skinId)
    {
        var skin = CharacterSkinCatalog.Find(skinId);
        var character = Resources.Load<CharacterDefinition>("MonsterPouch/Characters/" + skin.CharacterId + "/Character");
        Assert.NotNull(character); Assert.IsTrue(CharacterSkinArtwork.Complete(skin));
        var definition = character.CreateRuntimeDefinition(); var owned = new OwnedUnit(definition);
        string source = JsonUtility.ToJson(character.Visuals), rules = JsonUtility.ToJson(definition);
        foreach (bool localWears in new[] { true, false })
        {
            Snapshots(skin, localWears);
            foreach (BoardSide side in new[] { BoardSide.Blue, BoardSide.Red })
            {
                var actor = Actor(definition, side); string stats = JsonUtility.ToJson(actor.BaseStats);
                var artwork = ui.CharacterSkinArtForActor(actor, owned, character.Visuals);
                bool decorated = side == BoardSide.Red ? localWears : !localWears;
                Assert.AreEqual(decorated ? skin.Id : null, actor.GetComponent<CharacterSkinBinding>()?.Skin?.Id);
                Assert.AreEqual(decorated ? skin.Id : null, CharacterSkinArtwork.Variant(artwork)?.Id);
                var view = actor.gameObject.AddComponent<UnitPresentation>(); view.enabled = false;
                view.Configure(actor, null, artwork, character.Animations); ui.ConfigureCharacterSkinActor(view, actor);
                Assert.AreEqual(stats, JsonUtility.ToJson(actor.BaseStats));
            }
            Assert.AreEqual(localWears ? skin.Id : null,
                ((CharacterSkin)typeof(LocalGameUI).GetMethod("PlacementSkin", Hidden).Invoke(ui, new object[] { skin.CharacterId }))?.Id);
        }
        Assert.AreEqual(source, JsonUtility.ToJson(character.Visuals)); Assert.AreEqual(rules, JsonUtility.ToJson(definition));
    }
    [Test] public void WaitingRoomAndResultPortraitsUseExplicitRemoteSnapshotEvenForSamePombu()
    {
        var skin = CharacterSkinCatalog.Find("pombu-dragon"); Snapshots(skin, false);
        var local = MakeRect("Local figure");
        var rival = MakeRect("Rival figure");
        var draw = typeof(LocalGameUI).GetMethod("RoomPlayerFigure", Hidden);
        draw.Invoke(ui, new object[] { local, "popow", new Rect(0, 0, 140, 146), true });
        draw.Invoke(ui, new object[] { rival, "popow", new Rect(0, 0, 140, 146), false });
        Assert.AreNotEqual(CharacterSkinArtwork.Preview(skin), local.GetComponentInChildren<LobbyFrameGraphic>(true).CurrentSprite);
        Assert.AreEqual(CharacterSkinArtwork.Preview(skin), rival.GetComponentInChildren<LobbyFrameGraphic>(true).CurrentSprite);
        Assert.AreEqual("pombu-dragon", room.PresentationCharacterSkin(BoardSide.Blue, "popow")?.Id);
        Assert.IsNull(room.PresentationCharacterSkin(BoardSide.Red, "popow"));
    }
    [Test] public void BattleIdentityIconUsesRemoteSkinAndReturnsToBaseWithoutChangingTheProfileAvatar()
    {
        var skin = CharacterSkinCatalog.Find("pombu-dragon"); Snapshots(skin, false);
        var graphic = MakeRect("Remote hero icon").gameObject.AddComponent<PlayerAvatarGraphic>();
        Assert.IsTrue(graphic.ConfigureCharacterAppearance("popow", room.PresentationCharacterSkin(BoardSide.Blue, "popow")));
        Assert.AreEqual("pombu-dragon", graphic.AppearanceSkinId);
        Assert.AreSame(CharacterSkinArtwork.Icon(skin).texture, graphic.mainTexture);
        Assert.IsTrue(graphic.ConfigureCharacterAppearance("popow", room.PresentationCharacterSkin(BoardSide.Red, "popow")));
        Assert.IsNull(graphic.AppearanceSkinId); Assert.AreEqual("popow", graphic.CharacterId);
        Assert.IsTrue(graphic.ConfigureCharacterAppearance(LobbyAvatarSelection.DefaultId, skin));
        Assert.IsNull(graphic.AppearanceSkinId); Assert.AreEqual(LobbyAvatarSelection.DefaultId, graphic.CharacterId);
    }
    [TestCase(true)][TestCase(false)]
    public void BrolSummonRetainsItsOwnersDecoratedPropWithoutChangingHealth(bool localWears)
    {
        var skin = CharacterSkinCatalog.Find("brol-decorated"); Snapshots(skin, localWears);
        var character = Resources.Load<CharacterDefinition>("MonsterPouch/Characters/arboreo/Character");
        var owner = new OwnedUnit(character.CreateRuntimeDefinition());
        var definition = BrolReworkDefinition.TreeDefinition(40); var owned = new OwnedUnit(definition);
        var decoys = (Dictionary<OwnedUnit, OwnedUnit>)typeof(MatchController).GetField("brolPreparationDecoys", Hidden).GetValue(match);
        decoys.Add(owner, owned);
        foreach (BoardSide side in new[] { BoardSide.Blue, BoardSide.Red })
        {
            var actor = Actor(definition, side, true);
            var result = ui.CharacterSkinArtForActor(actor, owned, BrolTreeArtwork.Art);
            bool decorated = side == BoardSide.Red ? localWears : !localWears;
            Assert.AreEqual(decorated ? skin.Id : null, actor.GetComponent<CharacterSkinBinding>()?.Skin?.Id);
            var view = actor.gameObject.AddComponent<UnitPresentation>(); view.enabled = false; view.Configure(actor, null, result);
            if (decorated) Assert.AreEqual(CharacterSkinEffects.Prop(skin, 0), view.Renderer.sprite);
            Assert.AreEqual(40, actor.BaseStats.MaxHealth);
        }
    }
    [Test] public void ExchangedOwnerSkinsProvideNativeDragonAndSummonAndReflectionArtwork()
    {
        var dragon = CharacterSkinCatalog.Find("pombu-dragon"); Snapshots(dragon, false);
        Assert.NotNull(CharacterSkinEffects.DragonDash(UnitFacing.South, .5f));
        foreach (string id in new[] { "floru-christmas-tree", "brol-decorated", "wudo-nutcracker" })
        {
            var skin = CharacterSkinCatalog.Find(id); Snapshots(skin, false);
            var remote = room.PresentationCharacterSkin(BoardSide.Blue, skin.CharacterId);
            Assert.AreSame(skin, remote); Assert.NotNull(CharacterSkinEffects.Prop(remote, 0));
        }
        var santa = CharacterSkinCatalog.Find("bugrum-santa-claus"); Snapshots(santa, false);
        Assert.NotNull(CharacterSkinEffects.ReflectedProjectile(room.PresentationCharacterSkin(BoardSide.Blue, santa.CharacterId)));
        Assert.IsNull(CharacterSkinEffects.ReflectedProjectile(room.PresentationCharacterSkin(BoardSide.Red, santa.CharacterId)));
    }

    void EchoCanonicalSnapshot(CharacterSkin skin, bool localWears)
    {
        // Construct the already validated snapshot type used by the authority path;
        // no account, network, preference or entitlement lookup is involved.
        const string id = "echo-native-fixture", epoch = "echo-native-epoch", hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        var chosen = new[] { new OnlineCharacterSkinChoice(skin.CharacterId, skin.Id) };
        var empty = Array.Empty<OnlineCharacterSkinChoice>();
        var snapshot = (OnlineVerifiedCharacterSkins)Activator.CreateInstance(typeof(OnlineVerifiedCharacterSkins),
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            new object[] { id, epoch, localWears ? empty : chosen, localWears ? chosen : empty }, null);
        var reservation = new OnlineMatchReservation { MatchId = id, Epoch = epoch, Content = hash, Protocol = "echo-native", Rules = "echo-native" };
        var bootstrap = new OnlineAuthorityBootstrap();
        typeof(OnlineAuthorityBootstrap).GetProperty("CharacterSkins").SetValue(bootstrap, snapshot);
        typeof(OnlineAuthorityBootstrap).GetProperty("ReservationJson").SetValue(bootstrap,
            "{\"matchId\":\"" + id + "\",\"epoch\":\"" + epoch + "\",\"users\":[\"ugs:EchoBlue\",\"ugs:EchoRed\"],\"protocol\":\"echo-native\",\"content\":\"" + hash + "\",\"rules\":\"echo-native\",\"seed\":417}");
        typeof(OnlineAuthorityBootstrap).GetProperty("PreparationJson").SetValue(bootstrap,
            "{\"schema\":1,\"mechanicsVersion\":\"" + EronyaMechanics.Version + "\",\"catalogueSha256\":\"" + hash +
            "\",\"abilitySignature\":\"" + EronyaAbilityParameters.Signature + "\",\"clockPolicy\":\"" + Bo5MatchReplay.ClockVersion +
            "\",\"loadouts\":[{\"userId\":\"ugs:EchoBlue\",\"monsterId\":\"popow\",\"whelpIds\":[\"tsu\"],\"abilityAccess\":{\"unrestricted\":false,\"entries\":[]}}," +
            "{\"userId\":\"ugs:EchoRed\",\"monsterId\":\"popow\",\"whelpIds\":[\"tsu\"],\"abilityAccess\":{\"unrestricted\":false,\"entries\":[]}}]}");
        echoReplay = new OnlineAuthorityReplay(config, reservation, bootstrap, hash);
        Set(room, "authorityReplay", echoReplay);
        typeof(OnlineRoom).GetProperty("Mode").SetValue(room, OnlineRoomMode.Authoritative);
    }

    [TestCase(false, false)][TestCase(false, true)][TestCase(true, false)][TestCase(true, true)]
    public void InitialAndPreviousRoundEchoesUseTheirOwnFriendlyOrCanonicalSkinWithoutPrivateMovementOrRecreation(bool authoritative, bool localWears)
    {
        var skin = CharacterSkinCatalog.Find("pombu-dragon");
        var character = Resources.Load<CharacterDefinition>("MonsterPouch/Characters/popow/Character");
        Assert.NotNull(character); Assert.IsTrue(CharacterSkinArtwork.Complete(skin));
        string baseArt = JsonUtility.ToJson(character.Visuals), rules = JsonUtility.ToJson(character.CreateRuntimeDefinition());
        if (authoritative) EchoCanonicalSnapshot(skin, localWears); else Snapshots(skin, localWears);
        var board = match.gameObject.AddComponent<BoardManager>(); board.BuildBoard();
        var mapper = match.gameObject.AddComponent<BoardWorldMapper>();
        mapper.Configure(board, match.transform, new Vector2(.6f, .4f), Vector2.zero);
        typeof(MatchController).GetProperty("Board").SetValue(match, board);
        typeof(MatchController).GetProperty("Mapper").SetValue(match, mapper);
        typeof(MatchController).GetProperty("Bot").SetValue(match, new PouchState(config, 418, "popow", BoardSide.Blue));
        typeof(MatchController).GetProperty("Phase").SetValue(match, MatchPhase.Preparation);
        typeof(MatchController).GetProperty("Round").SetValue(match, 1);
        var initialCell = new Vector2Int(2, 5); var historyCell = new Vector2Int(4, 6);
        typeof(MatchController).GetProperty("InitialOpponent").SetValue(match, new MatchController.OpponentEcho("popow", initialCell, 0));
        var canvas = MakeRect("Echo canvas"); var page = MakeRect("Disposable selection page"); page.SetParent(canvas, false);
        typeof(LocalGameUI).GetProperty("CanvasRoot").SetValue(ui, canvas); Set(ui, "page", page);
        var render = typeof(LocalGameUI).GetMethod("RenderOpponentEchoes", Hidden);
        render.Invoke(ui, null);
        var owner = canvas.GetComponentInChildren<OpponentEchoOwner>(true); Assert.NotNull(owner);
        var expectedArt = CharacterSkinArtwork.Resolve(character.Visuals, localWears ? null : skin);
        foreach (int round in new[] { 1, 2 })
        {
            if (round == 2)
            {
                ((List<MatchController.OpponentEcho>)typeof(MatchController).GetField("previousOpponent", Hidden).GetValue(match))
                    .Add(new MatchController.OpponentEcho("popow", historyCell, 1));
                typeof(MatchController).GetProperty("Round").SetValue(match, 2); owner.Refresh();
            }
            var view = owner.GetComponentsInChildren<OpponentEchoView>(true).Single(item => item.gameObject.activeSelf); var body = view.Figure;
            Assert.AreEqual(round == 1 ? initialCell : historyCell, view.SnapshotPosition);
            Assert.AreEqual(expectedArt.Idle(UnitFacing.South), body.Renderer.sprite, authoritative ? "Duelo" : "Amistosa");
            Assert.IsNull(body.GetComponent<BattleUnit>(), "Echoes must remain detached from current rival actors.");
            Assert.IsFalse(body.IsFullyHidden); Assert.IsFalse(body.Renderer.forceRenderingOff);
            Assert.AreEqual(UnitFacing.South, body.Facing);
            for (int tap = 0; tap < 5; tap++)
            {
                typeof(OwnedUnit).GetProperty("Deployment").SetValue(match.Bot.Monster, new Vector2Int(tap, 3));
                Assert.IsFalse(match.ApplyOpponentPreparationShadows(round, tap + 1, new[] {
                    new PreparationShadowPosition { Token = 99, X = tap, Y = 3, FigureId = "popow" } }));
                render.Invoke(ui, null); owner.Refresh();
                Assert.AreSame(view, owner.GetComponentsInChildren<OpponentEchoView>(true).Single(item => item.gameObject.activeSelf));
                Assert.AreSame(body, view.Figure, "Refresh must not recreate the body or replay its entrance.");
                Assert.AreEqual(round == 1 ? initialCell : historyCell, view.SnapshotPosition);
                Assert.AreEqual(expectedArt.Idle(UnitFacing.South), body.Renderer.sprite);
                Assert.IsFalse(body.Renderer.forceRenderingOff);
            }
        }
        Assert.AreEqual(baseArt, JsonUtility.ToJson(character.Visuals));
        Assert.AreEqual(rules, JsonUtility.ToJson(character.CreateRuntimeDefinition()));
    }
}
