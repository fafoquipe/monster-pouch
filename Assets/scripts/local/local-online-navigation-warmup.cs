#if !ERONYA_BOT_BETA
using System.Collections;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // This snapshot is read-only, scoped to one composition root, with no
        // account, prices, balance, purchase intent or credentials attached.
        internal sealed class LobbyCatalogue
        {
            readonly MatchConfig source;
            internal OnlineCanonicalCatalogue Snapshot { get; }
            internal LobbyCatalogue(MatchConfig config)
            {
                Snapshot = OnlineAuthorityRelease.CreateCatalogue(config);
                source = config;
            }
            internal OnlineCanonicalCatalogue ForShop(MatchConfig current) =>
                source != null && ReferenceEquals(source, current) ? Snapshot : OnlineAuthorityRelease.CreateCatalogue(current);
        }

        // Warm only the first two destinations. Let Unity own and release the
        // resources as usual. Never build hidden pages, bind accounts or get prices.
        internal static IEnumerable<(string Path, bool Definition)> LobbyArtRequests(
            OnlineCanonicalCatalogue catalogue, string[] slots)
        {
            if (catalogue == null) yield break;
            yield return ("MonsterPouch/UI/Lobby/brief-slot-count-plaque-v1", false);
            if (slots != null)
            {
                for (int i = 0; i < slots.Length && i < MatchConfig.MaxWhelpTypes; i++)
                {
                    var id = slots[i];
                    if (catalogue.Find(id)?.IsMonster != false || System.Array.IndexOf(slots, id, 0, i) >= 0)
                        continue;
                    yield return ("MonsterPouch/Characters/" + id + "/Character", true);
                    yield return ("MonsterPouch/UI/FrontIllustrations/" + id, false);
                }
            }
            yield return ("MonsterPouch/UI/Lobby/shop-toy-awning", false);
            foreach (var world in BriefCollectionFilter.FactionIds)
                yield return ("MonsterPouch/Vending/Factions/" + world, false);
        }

        bool CanWarmLobbyArt() =>
            !canonicalLobbyDisposed && isActiveAndEnabled && !applicationPaused && Application.isFocused &&
            contentViewReady && Match != null && Match.Phase == MatchPhase.Menu && menuPage == "home" &&
            !PlayUpdateBlocksActions && !Match.OnlineAdmissionPrepared && !MatchEntryLoadingScreen.IsBlocking &&
            !MapTransitionActive && !EconomyTutorialActive && !StarterSelectionOpen && !tutorialLaunchQueued &&
            modal == null && !menuSwipeHeld && !navigatingMenu && menuSlide == null &&
            (online == null || !online.DuelPending && !online.AdmissionPending);

        internal IEnumerator WarmOnlineLobbyArt(OnlineCanonicalCatalogue catalogue)
        {
            // This starts before the first render. Never add work to the loading barrier.
            yield return null;
            // Pausing Android, the tutorial and startup modals defer this single
            // pass. A disposed owner must never start the queued work.
            var wait = new WaitForSecondsRealtime(.25f);
            while (isActiveAndEnabled && !canonicalLobbyDisposed)
            {
                if (!LoadingArtworkScreen.IsBlocking && CanWarmLobbyArt()) break;
                yield return wait;
            }
            if (!isActiveAndEnabled || canonicalLobbyDisposed) yield break;
            var deck = decks?.Current;
            foreach (var item in LobbyArtRequests(catalogue, deck?.Whelps))
            {
                // The native operation already in flight can finish after navigation.
                // No more operations will be issued if the player leaves home.
                yield return null;
                if (!CanWarmLobbyArt() || LoadingArtworkScreen.IsBlocking || decks?.Current != deck) yield break;
                var request = item.Definition ? Resources.LoadAsync<CharacterDefinition>(item.Path)
                                              : Resources.LoadAsync<Sprite>(item.Path);
                request.priority = -1;
                yield return request;
            }
        }
    }
}
#endif
