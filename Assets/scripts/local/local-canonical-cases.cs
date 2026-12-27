using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local.Accounts;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // Ephemeral account-bound presentation. No case IDs or rewards are saved on the device.
        sealed class CaseRoom
        {
            internal ICanonicalCasesBinding Binding;
            internal string User;
            internal long ProfileRevision, RequestedRevision = -1;
            internal CanonicalCasesState State;
            internal Task<CanonicalCasesState> Read;
            internal double ResetAt;
            internal bool Opening;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !ERONYA_BOT_BETA
            internal bool Resetting;
            internal string EarnedReset;
#endif
            internal RectTransform Surface;
        }
        CaseRoom caseRoom;

        // A profile timeout or a Google account awaiting authentication is never an empty guest inventory.
        bool UseCanonicalCases => canonicalLobby != null &&
            (canonicalLobby.State != CanonicalLobbyProfileState.Local &&
             canonicalLobby.State != CanonicalLobbyProfileState.SignInRequired ||
             canonicalLobbyMonitorUgs && (canonicalLobbyPlayer != null || EronyaGoogleSelection.ExpectedUgsPlayerId != null));

        CaseRoom CurrentCaseRoom()
        {
            var lobby = canonicalLobby;
            var binding = lobby?.CasesBinding;
            if (binding == null) return null;
            if (caseRoom?.Binding == binding) return caseRoom;
            var room = new CaseRoom { Binding = binding, User = lobby.Profile.UserId, ProfileRevision = lobby.Profile.Revision };
            caseRoom = room;
            void CheckIdentity()
            {
                if (lobby == canonicalLobby && lobby.CasesBinding == binding)
                {
                    room.ProfileRevision = lobby.Profile.Revision;
                    return;
                }
                lobby.Changed -= CheckIdentity;
                if (caseRoom == room) caseRoom = null;
                if (this != null && room.Surface != null && modal == room.Surface) CloseModal();
            }
            lobby.Changed += CheckIdentity;
            return room;
        }

        bool OwnsCaseRoom(CaseRoom room) => this != null && !canonicalLobbyDisposed && caseRoom == room &&
            room != null && canonicalLobby?.CasesBinding == room.Binding && CurrentCanonicalLobbyProfile?.UserId == room.User;
        bool ViewingCases(RectTransform owner) => this != null && isActiveAndEnabled && owner != null &&
            modal == owner && owner.gameObject.activeInHierarchy;

        // The header and the room share one outstanding read. An error waits for a tap or a newer
        // profile instead of polling the service on every frame.
        bool CanonicalCasesBadge()
        {
            var room = caseRoom ?? CurrentCaseRoom();
            if (room == null || room.Opening) return false;
            if (room.RequestedRevision != room.ProfileRevision ||
                room.State != null && !ViewingCases(room.Surface) && Time.realtimeSinceStartupAsDouble >= room.ResetAt)
                RequestCases(room);
            return room.State?.HasUnopened == true;
        }

        Task<CanonicalCasesState> RequestCases(CaseRoom room)
        {
            if (room.Read != null && !room.Read.IsCompleted) return room.Read;
            room.RequestedRevision = CurrentCanonicalLobbyProfile.Revision;
            room.Read = ReadCases(room);
            return room.Read;
        }

        async Task<CanonicalCasesState> ReadCases(CaseRoom room)
        {
            try
            {
                var state = await room.Binding.ReadCasesAsync(destroyCancellationToken);
                double received = Time.realtimeSinceStartupAsDouble;
                if (!OwnsCaseRoom(room) || state == null || state.UserId != room.User) return room.State = null;
                if (state.Revision > CurrentCanonicalLobbyProfile.Revision) await canonicalLobby.RefreshAsync();
                if (!OwnsCaseRoom(room)) return null;
                if (state.Revision == CurrentCanonicalLobbyProfile.Revision)
                {
                    room.RequestedRevision = state.Revision;
                    room.ResetAt = received + (state.ResetAt - state.ServerNow) / 1000d;
                    return room.State = state;
                }
            }
            catch (Exception) { /* Never use a local wallet, infer zero or display service errors. */ }
            room.State = null;
            return null;
        }

        async void ShowCanonicalCases()
        {
            var box = LobbyModal("Pouch room panel", GameText.Spanish ? "ESTUCHES" : "CASES", 58, 844, CloseModal);
            box.GetComponentInChildren<Button>().name = "Close pouch room";
            var owner = modal;
            var wait = LobbyNumber(box, GameText.Spanish ? "Buscando tus estuches…" : "Loading your cases…",
                new Rect(20, 300, 452, 72), 23, LobbyPaper);
            if (CurrentCanonicalLobbyProfile == null) await RefreshCanonicalLobbyProfileAsync();
            if (!ViewingCases(owner)) return;
            var room = CurrentCaseRoom();
            if (room != null) room.Surface = owner;
            var state = room == null || room.Opening ? null : await RequestCases(room);
            if (!ViewingCases(owner)) return;
            wait.gameObject.SetActive(false);
            if (state == null || !OwnsCaseRoom(room))
            {
                CasesRetry(box, ShowCanonicalCases, false);
                DrawDeviceCaseEntry(box);
                return;
            }
            DrawCanonicalCases(box, room, state);
        }

        void CasesRetry(RectTransform box, Action retry, bool opening)
        {
            string message = opening ?
                (GameText.Spanish ? "No pudimos confirmar la apertura.\nVuelve a consultar este estuche." :
                    "We couldn't confirm the opening.\nCheck this case again.") :
                (GameText.Spanish ? "No pudimos consultar tus estuches.\nComprueba la conexión y tu sesión." :
                    "We couldn't load your cases.\nCheck your connection and sign-in.");
            LobbyNumber(box, message, new Rect(22, 310, 448, 112), 21, LobbyPaper).name = "Cases unavailable";
            var button = LobbyButton(box, "Retry pouch room", new Rect(90, 468, 312, 78), retry);
            LobbyNumber(button, GameText.Spanish ? "REINTENTAR" : "RETRY", new Rect(4, 6, 304, 66), 24, LobbyPaper);
        }

        void DrawCanonicalCases(RectTransform box, CaseRoom room, CanonicalCasesState state)
        {
            var owner = modal;
            var countdown = DrawCaseRoomHeader(box, state.Slots.Count(s => !s.Opened));
            var art = CaseArtwork(GuestPouchKind.Blue, null, null);
            for (int i = 0; i < PouchRoomPageSize; i++)
            {
                var entry = state.Slots.FirstOrDefault(s => s.SlotIndex == i);
                var bounds = CaseSlotBounds(i);
                if (entry == null || entry.Opened)
                {
                    DrawVacantCase(box, i, bounds, entry != null);
                    continue;
                }
                DrawReadyCase(box, bounds, "Pouch room slot " + i, "Pouch room artwork " + i,
                    "Case probabilities " + i, art, Color.white,
                    () => RequestOpenCase(room, owner, entry.CaseId),
                    () => ShowCanonicalCaseOdds(room, owner, entry.CaseId));
            }
            StartCoroutine(CanonicalCasesCountdown(room, owner, countdown));
            bool video=false;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !ERONYA_BOT_BETA
            video=CanShowTrialReset(room,state);
#endif
            DrawDeviceCaseEntry(box,video);
            bool local=box.Find("Local pouch rewards")!=null;
            FitCaseTray(box,local||video);
#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !ERONYA_BOT_BETA
            if(video)DrawTrialReset(box,room,owner,local);
#endif
        }

#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !ERONYA_BOT_BETA
        bool CanShowTrialReset(CaseRoom room,CanonicalCasesState state)
        {
            if(!(room.Binding is ICaseResetTrial)||!state.Slots.Any(s=>s.Opened))return false;
#if !UNITY_EDITOR
            if(Application.identifier!="monsters_of_eronya.moe.devbuild"||
                MonetizationConfiguration.Load().RewardedUnit!=MonetizationConfiguration.TestRewardedUnit)return false;
#endif
            return room.EarnedReset!=null||room.Resetting||
                AdMobRewardedProvider.HasEligibleAgeChoice&&
                (PouchRewardedAdService.Provider.IsAvailable||PouchRewardedAdService.Provider is AdMobRewardedProvider);
        }

        async void DrawTrialReset(RectTransform box,CaseRoom room,RectTransform owner,bool alongside)
        {
            var action=DrawCaseVideoButton(box,alongside,()=>StartTrialReset(room,owner));
            var button=action.GetComponent<Button>();
            var quota=action.Find("Pouch room reset quota").GetComponent<Text>();
            button.interactable=false;
            if(room.Resetting)return;
            if(room.EarnedReset!=null)
            {
                quota.text=GameText.Spanish?"RECUPERAR":"RECOVER";
                action.Find("Case video caption").gameObject.SetActive(false);
                SetRect(quota.rectTransform,new Rect(64,10,action.rect.width-72,62));
                button.interactable=true;
                return;
            }
            try
            {
                var state=await ((ICaseResetTrial)room.Binding).TrialResetAsync("status",Guid.NewGuid().ToString("N"),destroyCancellationToken);
                if(!OwnsCaseRoom(room)||!ViewingCases(owner)||quota==null)return;
                quota.text=state.remaining+" / 10";
                if(state.status=="AVAILABLE")StartCoroutine(WatchTrialAd(room,owner,button));
            }
            catch(Exception)
            {
                if(OwnsCaseRoom(room)&&ViewingCases(owner)&&button!=null)
                {
                    // A retry must go through prepare before it can show any video.
                    quota.text="…";
                    StartCoroutine(WatchTrialAd(room,owner,button));
                }
            }
        }
        IEnumerator WatchTrialAd(CaseRoom room,RectTransform owner,Button button)
        {
            var pause=new WaitForSecondsRealtime(.5f);
            while(button!=null&&ViewingCases(owner)&&OwnsCaseRoom(room))
            {
                button.interactable=!room.Opening&&!room.Resetting&&AdMobRewardedProvider.HasEligibleAgeChoice&&
                    PouchRewardedAdService.Provider.IsAvailable;
                yield return pause;
            }
        }
        async void StartTrialReset(CaseRoom room,RectTransform owner)
        {
            if(!OwnsCaseRoom(room)||!ViewingCases(owner)||room.Resetting||room.Opening||
                !(room.Binding is ICaseResetTrial service))return;
            room.Resetting=true;
            var action=owner.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.name=="Pouch room rewarded reset");
            if(action!=null)action.interactable=false;
            try
            {
                if(room.EarnedReset==null)
                {
                    var provider=PouchRewardedAdService.Provider;
                    if(!AdMobRewardedProvider.HasEligibleAgeChoice||!provider.IsAvailable)return;
                    string id=Guid.NewGuid().ToString("N");
                    var prep=await service.TrialResetAsync("prepare",id,destroyCancellationToken);
                    if(prep.status!="READY"||!OwnsCaseRoom(room)||!ViewingCases(owner)||room.Opening||
                        !AdMobRewardedProvider.HasEligibleAgeChoice||!provider.IsAvailable||provider!=PouchRewardedAdService.Provider)return;
                    var sdk=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using(var registration=destroyCancellationToken.Register(()=>sdk.TrySetCanceled()))
                    {
                        provider.Show(id,outcome=>sdk.TrySetResult(outcome!=null&&outcome.RequestId==id&&
                            outcome.ProviderId=="admob-rewarded"&&outcome.RewardReceiptId=="admob:"+id&&
                            outcome.Outcome==GuestPouchResetAdOutcome.RewardEarned));
                        if(!await sdk.Task||!OwnsCaseRoom(room))return;
                    }
                    room.EarnedReset=id;
                }
                var result=await service.TrialResetAsync("complete",room.EarnedReset,destroyCancellationToken);
                if(!OwnsCaseRoom(room))return;
                if(result.status=="COMMITTED"||result.status=="ALREADY_APPLIED"||result.status=="STALE")
                    room.EarnedReset=null;
            }
            catch(Exception) { /* A lost completion response reuses the same earned request, without another ad. */ }
            finally
            {
                room.Resetting=false;
                if(OwnsCaseRoom(room))
                {
                    room.State=null;room.RequestedRevision=-1;
                    if(ViewingCases(room.Surface))ShowCanonicalCases();
                }
            }
        }
#endif

        void ShowCanonicalCaseOdds(CaseRoom room, RectTransform owner, string caseId)
        {
            if (!ViewingCases(owner) || !OwnsCaseRoom(room) || room.Opening) return;
            var profile = CurrentCanonicalLobbyProfile;
            if (room.State?.Revision != profile.Revision ||
                !room.State.Slots.Any(s => s.CaseId == caseId && !s.Opened))
            {
                ShowCanonicalCases();
                return;
            }
            // Victory cases use the general table and the account's highest trophy
            // thresholds. Never substitute the guest's unlocks or a reward receipt.
            var table = GuestEconomyConfig.LoadDefault().Table("general");
            var pool = EconomyCharacterCatalog.Worlds.Where(w => w.StartTrophies <= profile.HighestTrophies)
                .SelectMany(w => w.CharacterIds).Select(id => new GuestEconomyCharacter
                {
                    Id = id, Category = (int)EconomyCharacterCatalog.CategoryOf(Match.Config.Get(id))
                }).ToArray();
            var eligible = pool.Where(c => !profile.CharacterIds.Contains(c.Id)).Select(c => c.Id).ToArray();
            var nominal = GuestEconomyResolver.Odds(table, pool, eligible, nominal: true);
            var effective = GuestEconomyResolver.Odds(table, pool, eligible);
            var box = LobbyModal("Selected case probabilities", GameText.Spanish ? "PROBABILIDADES" : "PROBABILITIES",
                58, 844, ShowCanonicalCases);
            room.Surface = modal;
            box.GetComponentInChildren<Button>().name = "Close case probabilities";
            VendingScroll(box, "Selected case odds", new Rect(18, 94, 456, 704), out var content,
                EconomyOddsHeight(nominal, effective));
            DrawEconomyOdds(content, nominal, effective, GameText.Spanish ?
                "Las categorías agotadas se convierten en EK o SK." : "Exhausted categories convert into EK or SK.");
        }

        void DrawDeviceCaseEntry(RectTransform box,bool alongside=false)
        {
            if (guestProfileError != null || guestProfileStore?.NeedsRecovery != false || guestProfile == null ||
                !HasUnopenedLobbyCases(guestProfile)) return;
            int pending = guestProfile.Pouches.Count - guestProfile.PouchOpenings.Count +
                guestProfile.ProgressionPouches.Count - guestProfile.ProgressionOpenings.Count +
                guestProfile.EconomyPouches.Count - guestProfile.EconomyOpenings.Count;
            var local = LobbyButton(box, "Local pouch rewards", new Rect(alongside?274:149, 717, 194, 76), ShowGuestPouchRoom);
            var device = HudPlate(local, "Device", new Rect(21, 9, 37, 53), LobbyInk, 8);
            HudPlate(device, "Screen", new Rect(4, 4, 29, 38), new Color32(109, 205, 220, 255), 5);
            HudPlate(device, "Home", new Rect(16, 45, 5, 5), LobbyPaper, 2.5f);
            Image(local, CaseArtwork(GuestPouchKind.Blue, null, null), new Rect(42, 14, 54, 54));
            var count = LobbyNumber(local, "+" + pending, new Rect(97, 10, 83, 50), 24, LobbyGold);
            FitLobbyAmount(count, 24, 14);
        }

        IEnumerator CanonicalCasesCountdown(CaseRoom room, RectTransform owner, Text label)
        {
            double boundary = room.ResetAt;
            while (ViewingCases(owner) && label != null)
            {
                double seconds = boundary - Time.realtimeSinceStartupAsDouble;
                if (seconds <= 0)
                {
                    // The timer requests a new list. Only the service can retire opened positions.
                    if (OwnsCaseRoom(room) && !room.Opening) ShowCanonicalCases();
                    yield break;
                }
                label.text = EconomyCountdownFormat.HoursMinutesSeconds(TimeSpan.FromSeconds(Math.Ceiling(seconds)));
                yield return new WaitForSecondsRealtime(1);
            }
        }

        async void RequestOpenCase(CaseRoom room, RectTransform previous, string caseId)
        {
            if (!ViewingCases(previous) || !OwnsCaseRoom(room) || room.Opening) return;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !ERONYA_BOT_BETA
            if(room.Resetting)return;
#endif
            room.Opening = true;
            var box = LobbyModal("Opening online case", GameText.Spanish ? "ESTUCHE" : "CASE", 58, 844, CloseModal);
            var owner = room.Surface = modal;
            Image(box, CaseArtwork(GuestPouchKind.Blue, null, null), new Rect(157, 94, 178, 178));
            var wait = LobbyNumber(box, GameText.Spanish ? "Consultando el estuche…" : "Checking the case…",
                new Rect(20, 300, 452, 72), 23, LobbyPaper);
            CanonicalCaseClaim receipt = null;
            try
            {
                var result = await room.Binding.OpenCaseAsync(caseId, destroyCancellationToken);
                if (!OwnsCaseRoom(room)) return;
                // Publish the complete authenticated balance even if the player dismissed the sheet.
                if (result?.CaseId == caseId && result.Profile?.UserId == room.User && canonicalLobby.ObserveProfile(result.Profile))
                    receipt = result;
            }
            catch (Exception) { /* Retry uses the same case ID, including when only the response was lost. */ }
            finally
            {
                room.State = null;
                room.RequestedRevision = -1;
                room.Opening = false;
            }
            if (!ViewingCases(owner) || !OwnsCaseRoom(room)) return;
            if (receipt == null)
            {
                wait.gameObject.SetActive(false);
                CasesRetry(box, () => RequestOpenCase(room, owner, caseId), true);
                return;
            }
            if (!receipt.Committed)
            {
                // A lost acknowledgement or a second device can return a valid
                // current profile and an old receipt. Refresh without replaying it.
                ShowCanonicalCases();
                return;
            }
            ShowClaimedCaseOpening(CaseArtwork(GuestPouchKind.Blue, null, null), () =>
            {
                if (OwnsCaseRoom(room) && ViewingCases(owner) && room.Surface == owner)
                    PresentOnlineCase(room, receipt);
            });
            owner = room.Surface = modal;
        }

        void PresentOnlineCase(CaseRoom room, CanonicalCaseClaim receipt)
        {
            if (!OwnsCaseRoom(room) || !ViewingCases(room.Surface) || receipt?.Committed != true ||
                receipt.Profile?.UserId != room.User) return;
            bool es = GameText.Spanish;
            bool character = receipt.CharacterId != null;
            var amounts = new List<PlayerMachineAmount>(2);
            if (receipt.Earthkens > 0) amounts.Add(new PlayerMachineAmount { Currency = PermanentCurrency.Earthcoins, Amount = receipt.Earthkens });
            if (receipt.Sunkens > 0) amounts.Add(new PlayerMachineAmount { Currency = PermanentCurrency.Suncoins, Amount = receipt.Sunkens });
            string title = character ? (es ? "PERSONAJE DESBLOQUEADO" : "CHARACTER UNLOCKED") :
                (es ? "RECURSOS OBTENIDOS" : "RESOURCES RECEIVED");
#if !ERONYA_BOT_BETA
            if (!character || !CharacterUnlockFlourish.Supports(Match.Config.Get(receipt.CharacterId)))
#endif
                PlaySound(character ? "UI_desbloquear" : "UI_monedas_recibir");
            ShowCaseRewardPresentation(character ? new[] { receipt.CharacterId } : Array.Empty<string>(), amounts.ToArray(),
                ShowCanonicalCases, title, upgraded: character);
            room.Surface = modal;
            if (!character) AnimateWalletRewards(receipt.Profile, amounts);
#if !ERONYA_BOT_BETA
            if (character) CelebrateNewCharacter(receipt.CharacterId);
#endif
        }

        void AnimateWalletRewards(OnlineCanonicalProfile profile, IReadOnlyList<PlayerMachineAmount> amounts)
        {
            if (profile == null || amounts == null || !ViewingCases(modal) ||
                CurrentCanonicalLobbyProfile?.UserId != profile.UserId || CurrentCanonicalLobbyProfile?.Revision != profile.Revision) return;

            // The opaque reward screen covers the header. Mirror the confirmed counter in its exact
            // place, then fly a small copy of the prize towards it. No animation writes a balance.
            var artwork = modal.GetComponentInChildren<CaseRewardArrival>();
            if (artwork == null) return;
            var icons = artwork.GetComponentsInChildren<Image>();
            for (int i = 0; i < amounts.Count && i < icons.Length; i++)
            {
                if (amounts[i] == null || amounts[i].Amount <= 0) continue;
                bool earth = amounts[i].Currency == PermanentCurrency.Earthcoins;
                if (!earth && amounts[i].Currency != PermanentCurrency.Suncoins) continue;
                long after = earth ? profile.Earthkens : profile.Sunkens;
                if (after < amounts[i].Amount) continue;
                var display = earth ? canonicalLobbyEarth : canonicalLobbySun;
                string key = earth ? "earthken" : "sunken";
                var panel = Panel(modal, "Case balance " + key, new Rect(earth ? 12 : 188, LobbyTop + 10, 168, 76), Color.clear, false);
                if (menuPage != "shop" && display?.Root != null) panel.position = display.Root.position;
                var face = BluePanel(panel, "Balance", new Rect(0, 15, 168, 46));
                face.GetComponent<Image>().raycastTarget = false;
                HeaderImage(panel, key, new Rect(5, 20, 36, 36));
                var destination = panel.Find("Art") as RectTransform;
                long increment = amounts[i].Amount;
                string balance = LobbyAccountSummary.Number(destination == null ? after : after - increment);
                var text = LobbyNumber(panel, balance, new Rect(45, 18, 116, 40), 24, LobbyPaper, TextAnchor.MiddleLeft);
                text.name = "Case counter " + key;
                FitLobbyAmount(text, 24);
                if (destination != null) StartCoroutine(CaseResourceFlight(modal, icons[i].rectTransform, destination, key, text, after, increment));
            }
        }

        const float CaseFlightDelay = .23f, CaseFlightDuration = .34f;
        IEnumerator CaseResourceFlight(RectTransform owner, RectTransform source, RectTransform destination, string key, Text total, long after, long increment)
        {
            yield return new WaitForSecondsRealtime(CaseFlightDelay);
            if (!ViewingCases(owner) || source == null || destination == null) yield break;
            var token = Panel(owner, "Case flight " + key, new Rect(0, 0, 58, 58), Color.clear, false);
            token.pivot = new Vector2(.5f, .5f);
            HeaderImage(token, key, new Rect(0, 0, 58, 58));
            Vector3 start = source.TransformPoint(source.rect.center);
            for (float age = 0; age < CaseFlightDuration; age += Time.unscaledDeltaTime)
            {
                if (!ViewingCases(owner) || token == null || destination == null) yield break;
                float t = Mathf.SmoothStep(0, 1, age / CaseFlightDuration);
                Vector3 end = destination.TransformPoint(destination.rect.center);
                token.position = Vector3.Lerp(start, end, t) + owner.TransformVector(Vector3.right * (24f * Mathf.Sin(t * Mathf.PI)));
                token.localScale = Vector3.one * Mathf.Lerp(1f, .62f, t);
                yield return null;
            }
            if (token != null) Destroy(token.gameObject);
            long previous = after - increment;
            for (float age = 0; age < .28f; age += Time.unscaledDeltaTime)
            {
                if (!ViewingCases(owner) || total == null) yield break;
                float t = age / .28f;
                long current = after - increment + (long)Math.Round(increment * (double)Mathf.SmoothStep(0, 1, t));
                if (current != previous) total.text = LobbyAccountSummary.Number(current);
                previous = current;
                total.rectTransform.localScale = Vector3.one * (1f + .055f * Mathf.Sin(t * Mathf.PI));
                yield return null;
            }
            if (total != null)
            {
                total.text = LobbyAccountSummary.Number(after);
                total.rectTransform.localScale = Vector3.one;
            }
        }
    }
}
