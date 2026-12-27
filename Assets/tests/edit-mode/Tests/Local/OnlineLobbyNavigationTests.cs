#if !ERONYA_BOT_BETA
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Tests
{
    public sealed class OnlineLobbyNavigationTests
    {
        MatchConfig config;
        LocalGameUI.LobbyCatalogue release;
        [SetUp] public void SetUp()
        {
            config = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
            release = new LocalGameUI.LobbyCatalogue(config);
        }
        [TearDown] public void TearDown() => Object.DestroyImmediate(config);

        [Test] public void ShopSharesOnlyTheVerifiedSnapshotOfThisLobby()
        {
            Assert.AreSame(release.Snapshot, release.ForShop(config));
            Assert.AreEqual(OnlineAuthorityRelease.CatalogueSha256, release.Snapshot.Sha256);
            var other = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
            try
            {
                Assert.AreNotSame(release.Snapshot, release.ForShop(other));
                other.Units[0].Damage++;
                Assert.Throws<System.InvalidOperationException>(() => release.ForShop(other));
                Assert.Throws<System.InvalidOperationException>(() => new LocalGameUI.LobbyCatalogue(other));
            }
            finally { Object.DestroyImmediate(other); }
        }

        [Test] public void InitialDestinationsResolveRealSpritesAndDefinitionsWithinBudget()
        {
            var ids = release.Snapshot.Units.Where(unit => !unit.IsMonster).Take(9).Select(unit => unit.Id).ToArray();
            var items = LocalGameUI.LobbyArtRequests(release.Snapshot, ids).ToArray();
            Assert.AreEqual(21, items.Length);
            Assert.AreEqual(7, items.Count(x => x.Definition));
            Assert.AreEqual(5, items.Count(x => x.Path.Contains("Vending/Factions/")));
            Assert.AreEqual(items.Length, items.Distinct().Count());
            foreach (var item in items)
            {
                if (item.Definition)
                    Assert.IsTrue(ids.Take(7).Contains(Resources.Load<CharacterDefinition>(item.Path).Id), item.Path);
                else Assert.IsNotNull(Resources.Load<Sprite>(item.Path), item.Path);
            }
        }

        [Test] public void UnknownRepeatedAndHeroIdsNeverQueueExtraArtwork()
        {
            var hero = release.Snapshot.Units.First(x => x.IsMonster).Id;
            var unit = release.Snapshot.Units.First(x => !x.IsMonster).Id;
            var slots = new[] { null, "", hero, unit, unit, "../invalid", " " };
            var requests = LocalGameUI.LobbyArtRequests(release.Snapshot, slots).ToArray();
            Assert.AreEqual(9, requests.Length);
            Assert.AreEqual(1, requests.Count(x => x.Definition));
            Assert.AreEqual(7, LocalGameUI.LobbyArtRequests(release.Snapshot, null).Count());
            Assert.IsEmpty(LocalGameUI.LobbyArtRequests(null, slots));
        }

        [Test] public void StartupPauseAndUnavailableViewDeferWorkUntilOwnerIsDisabled()
        {
            // EditMode only. The runtime Awake path and account services never run.
            var host = new GameObject();
            try
            {
                var ui = host.AddComponent<LocalGameUI>();
                var paused = typeof(LocalGameUI).GetField("applicationPaused",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                paused.SetValue(ui, true);
                var warm = ui.WarmOnlineLobbyArt(release.Snapshot);
                Assert.IsTrue(warm.MoveNext());
                Assert.IsTrue(warm.MoveNext());
                var delay = warm.Current;
                Assert.IsInstanceOf<WaitForSecondsRealtime>(delay);
                paused.SetValue(ui, false);
                Assert.IsTrue(warm.MoveNext());
                Assert.AreSame(delay, warm.Current);
                ui.enabled = false;
                Assert.IsFalse(warm.MoveNext());
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test] public void UninitializedViewDoesNotBeginLoading()
        {
            var host = new GameObject();
            host.SetActive(false);
            try
            {
                var ui = host.AddComponent<LocalGameUI>();
                var warm = ui.WarmOnlineLobbyArt(release.Snapshot);
                Assert.IsTrue(warm.MoveNext());
                Assert.IsNull(warm.Current);
                Assert.IsFalse(warm.MoveNext());
            }
            finally { Object.DestroyImmediate(host); }
        }
    }
}
#endif
