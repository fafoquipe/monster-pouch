using System;
using System.IO;
using System.Threading.Tasks;
using System.Globalization;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public sealed partial class ExistingCanonicalLobbyProfileBinding
    {
        internal Task<OnlineCanonicalProfile> CreditTestWalletAsync(OnlineCanonicalProfile baseline, string id, string currency, long amount)
            => reader.CreditTestWalletAsync(baseline, id, currency, amount);
    }

    public sealed partial class OnlineCanonicalProfileClient
    {
        // The server limits this route to the isolated QA pair. Never send an owner or a target balance.
        internal async Task<OnlineCanonicalProfile> CreditTestWalletAsync(OnlineCanonicalProfile baseline, string id, string currency, long amount)
        {
            Guard();
            if (baseline == null || baseline.UserId != userId || baseline.CatalogueSha256 != catalogue.Sha256 ||
                !OnlineCanonicalProfileWire.Hash(id, 32) || amount < 1 || amount > 1000000 ||
                (currency != "earthkens" && currency != "sunkens" && currency != "earnedSaturnkens"))
                throw new ArgumentException("invalid-test-wallet-credit");
            string json = "{\"requestId\":" + Q(id) + ",\"expectedRevision\":" + baseline.Revision.ToString(CultureInfo.InvariantCulture) +
                ",\"currency\":" + Q(currency) + ",\"amount\":" + amount.ToString(CultureInfo.InvariantCulture) + "}";
            await serial.WaitAsync();
            try
            {
                Guard();
                var profile = await SendAsync("test/credit", json, null, null, default);
                if (profile.Revision <= baseline.Revision || profile.UserId != baseline.UserId ||
                    (profile.Revision == baseline.Revision + 1 &&
                     (profile.Earthkens != baseline.Earthkens + (currency == "earthkens" ? amount : 0) ||
                      profile.Sunkens != baseline.Sunkens + (currency == "sunkens" ? amount : 0) ||
                      profile.EarnedSaturnkens != baseline.EarnedSaturnkens + (currency == "earnedSaturnkens" ? amount : 0))))
                    throw new OnlineCanonicalProfileFault("test-wallet-mismatch");
                return Adopt(profile);
            }
            finally { serial.Release(); }
        }
    }
#endif


    // Only account-specific team/map preferences are scoped. Language/audio remain device settings.
    public static class LocalAccountPreferences
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static string DevelopmentScope;
#endif
        public static string Key(string key)
        {
#if ERONYA_BOT_BETA
            return "eronya.botbeta.v1." + key;
#else
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DevelopmentScope != null) return "monster-pouch.development." + DevelopmentScope + "." + key;
#endif
            return Accounts.EronyaGoogleSelection.PreferenceKey(key);
#endif
        }
    }

    public sealed partial class LocalGameUI
    {
#if ERONYA_BOT_BETA
        const string AccountPlayerNamePreference="eronya.botbeta.v1.monster-pouch.player-name";
        static string BetaSaveDirectory(string child) => Path.Combine(Application.persistentDataPath,"EronyaBotBeta1",child);
        string AccountDeckDirectory => DeckDirectoryOverride ?? BetaSaveDirectory("PlayerDecks");
        string AccountProgressDirectory => ProgressionDirectoryOverride ?? BetaSaveDirectory("PlayerProgress");
        string AccountDailyGiftDirectory => GuestProfileDirectoryOverride!=null
            ? Path.Combine(GuestProfileDirectoryOverride,"DailyGifts") : BetaSaveDirectory("PlayerDailyGifts");
        string LegacyAccountValue(string key) => "";
#else
        const string AccountPlayerNamePreference="monster-pouch.player-name";
        string AccountDeckDirectory => DevelopmentAccountDirectory("PlayerDecks") ?? DeckDirectoryOverride ?? Accounts.EronyaGoogleSelection.ChildDirectory("PlayerDecks") ?? Path.Combine(Application.persistentDataPath, "PlayerDecks");
        string AccountProgressDirectory => DevelopmentAccountDirectory("PlayerProgress") ?? ProgressionDirectoryOverride ?? Accounts.EronyaGoogleSelection.ChildDirectory("PlayerProgress") ?? Path.Combine(Application.persistentDataPath, "PlayerProgress");
        string AccountDailyGiftDirectory => DevelopmentAccountDirectory("DailyGifts") ?? Accounts.EronyaGoogleSelection.ChildDirectory("PlayerDailyGifts") ?? (GuestProfileDirectoryOverride != null ? Path.Combine(GuestProfileDirectoryOverride, "DailyGifts") : Path.Combine(Application.persistentDataPath, "PlayerDailyGifts"));
        string LegacyAccountValue(string key) => (DevelopmentAccountDirectory("GuestProfile") != null || Accounts.EronyaGoogleSelection.AccountDirectory != null) ? "" : PlayerPrefs.GetString(key, "");
#endif
        string DevelopmentAccountDirectory(string child)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (developmentAccountRequested)
                return Path.Combine(developmentAccountStore?.GenerationId != null ? developmentAccountStore.AccountDirectory :
                    Path.Combine(DevelopmentPersistentDirectoryOverride ?? Application.persistentDataPath, DevelopmentAccountStore.FolderName, "Unavailable"), child);
#endif
            return null;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static string DevelopmentPersistentDirectoryOverride { get; set; }
        DevelopmentAccountStore developmentAccountStore;
        bool developmentAccountRequested, developmentAccountChanging;
        bool DevelopmentAccountActive => developmentAccountRequested && developmentAccountStore?.GenerationId != null && guestProfile != null && guestProfileError == null;

        bool SetupDevelopmentAccount()
        {
            LocalAccountPreferences.DevelopmentScope = null;
            if (DevelopmentPersistentDirectoryOverride == null &&
                (GuestProfileDirectoryOverride != null || DeckDirectoryOverride != null || ProgressionDirectoryOverride != null)) return false;
            developmentAccountRequested = true;
            LocalAccountPreferences.DevelopmentScope = "unavailable";
            developmentAccountStore = new DevelopmentAccountStore(DevelopmentPersistentDirectoryOverride ?? Application.persistentDataPath);
            var asset = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");
            var catalogue = asset != null ? asset.CreateRuntimeConfig() : MatchConfig.CreateDefault();
            try { guestProfile = developmentAccountStore.Open(catalogue); }
            finally { Destroy(catalogue); }
            LocalAccountPreferences.DevelopmentScope = guestProfile.ProfileId;
            guestProfileStore = new LocalGuestProfileStore(Path.Combine(developmentAccountStore.AccountDirectory, "GuestProfile"));
            guestProfileError = null;
            return true;
        }

        bool CanChangeDevelopmentAccount => DevelopmentAccountActive && !developmentAccountChanging &&
            Match != null && Match.Phase == MatchPhase.Menu && !Match.IsTraining && !Match.IsOnline && !MapTransitionActive &&
            !TrophySavePending && pendingProgressAwards.Count == 0 && pendingPouchVictories.Count == 0 &&
            pendingPouchOpenRequests.Count == 0 && pendingAbilityPurchases.Count == 0 && pendingVendingRequests.Count == 0 &&
            !pouchRoomBusy && !pouchResetInFlight && pendingPouchResetReward == null && !permanentAbilityBusy && !vendingBusy && pendingDeckJson == null &&
            progressError == null && deckStorageError == null && dailyGiftError == null && !guestProfileStore.NeedsRecovery &&
            (deckStore == null || !deckStore.NeedsRecovery) && (progressStore == null || !progressStore.NeedsRecovery);

        static string DevelopmentCurrencyName(PermanentCurrency currency) => currency == PermanentCurrency.Earthcoins ? "EARTHKENS" :
            currency == PermanentCurrency.Suncoins ? "SUNKENS" : "SATURNKENS";

        bool developmentCreditBusy;
        bool CanCreditDevelopmentResources => CanChangeDevelopmentAccount && !UsesCanonicalLobbyProfile &&
            CurrentCanonicalLobbyProfile == null && Accounts.EronyaGoogleSelection.AccountDirectory == null;

        void ShowDevelopmentResources(PermanentCurrency selected = PermanentCurrency.Earthcoins)
        {
            if (!DevelopmentAccountActive) return;
            var box = LobbyModal("Development resources", GameText.Spanish ? "RECURSOS DE DESARROLLO" : "DEVELOPMENT RESOURCES", 144, 680, () => { RenderPage(); ShowSettings(); });
            LobbyNumber(box, GameText.Spanish ? "SOLO ESTA CUENTA DE DESARROLLO" : "THIS DEVELOPMENT ACCOUNT ONLY",
                new Rect(24, 88, 444, 32), 16, LobbyPaper);
            var paper = HudPlate(box, "Development resource paper", new Rect(20, 132, 452, 422), new Color32(248,241,221,255), 16);
            var currencies = new[] { PermanentCurrency.Earthcoins, PermanentCurrency.Suncoins, PermanentCurrency.Saturncoins };
            for (int i = 0; i < currencies.Length; i++)
            {
                var currency = currencies[i];
                var choice = LobbyButton(paper, "Development resource " + currency, new Rect(12 + 144*i, 16, 140, 66), () => ShowDevelopmentResources(currency));
                var face = choice.GetComponent<LobbyControlFace>();
                face.Fill = currency == PermanentCurrency.Earthcoins ? new Color32(61,125,112,255) :
                    currency == PermanentCurrency.Suncoins ? new Color32(169,111,36,255) : new Color32(115,82,158,255);
                var label = Label(choice, (currency == selected ? "● " : "") + DevelopmentCurrencyName(currency), new Rect(6,8,128,50), 18, LobbyPaper, FontStyle.Bold);
                label.resizeTextForBestFit=true; label.resizeTextMinSize=12; label.resizeTextMaxSize=18;
            }
            var baseline = CurrentCanonicalLobbyProfile;
            var authority = canonicalLobby?.RoadBinding as ExistingCanonicalLobbyProfileBinding;
            long Balance(OnlineCanonicalProfile snapshot) => snapshot == null ? guestProfile.FreeBalance(selected) :
                selected == PermanentCurrency.Earthcoins ? snapshot.Earthkens :
                selected == PermanentCurrency.Suncoins ? snapshot.Sunkens : snapshot.EarnedSaturnkens;
            bool CanSubmit() => !developmentCreditBusy && (baseline == null ? CanCreditDevelopmentResources :
                CanChangeDevelopmentAccount && authority != null && authority.IsCurrent &&
                ReferenceEquals(authority, canonicalLobby?.RoadBinding) && CurrentCanonicalLobbyProfile?.UserId == baseline.UserId &&
                CurrentCanonicalLobbyProfile?.Revision == baseline.Revision && generalShopCommerce?.Busy != true && generalShopCommerce?.NeedsRecovery != true);
            bool PanelCurrent() => box != null && modal != null && box.IsChildOf(modal) && box.gameObject.activeInHierarchy;
            var balance = LobbyNumber(paper, (GameText.Spanish ? "SALDO ACTUAL: " : "CURRENT BALANCE: ") + Balance(baseline).ToString(CultureInfo.InvariantCulture),
                new Rect(18,98,416,44), 23, LobbyInk);
            LobbyNumber(paper, GameText.Spanish ? "CANTIDAD A AÑADIR" : "AMOUNT TO ADD", new Rect(18,156,416,30), 18, LobbyInk, TextAnchor.MiddleLeft);
            var field = Panel(paper, "Development resource amount", new Rect(18,196,416,74), Color.white, true);
            var input = field.gameObject.AddComponent<InputField>();
            input.textComponent = LobbyNumber(field, "", new Rect(16,8,384,58), 30, LobbyInk, TextAnchor.MiddleLeft);
            input.lineType=InputField.LineType.SingleLine; input.contentType=InputField.ContentType.IntegerNumber;
            input.keyboardType=TouchScreenKeyboardType.NumberPad; input.characterValidation=InputField.CharacterValidation.Integer;
            input.characterLimit=7; input.text="20";
            LobbyNumber(paper, GameText.Spanish ? "De 1 a 1.000.000 por confirmación" : "1 to 1,000,000 per confirmation", new Rect(18,282,416,30), 17, LobbyInk);
            var feedback = LobbyNumber(paper, "", new Rect(18,326,416,74), 20, LobbyInk);
            string generation=developmentAccountStore.GenerationId, profileId=guestProfile.ProfileId, requestId=Guid.NewGuid().ToString("N");
            bool submitted=false;
            Button confirmButton=null;
            var confirm=LobbyButton(box,"Confirm development resources",new Rect(32,574,428,76),async ()=>
            {
                if(submitted || !CanSubmit() || generation!=developmentAccountStore.GenerationId || profileId!=guestProfile.ProfileId)return;
                if(!long.TryParse(input.text,NumberStyles.None,CultureInfo.InvariantCulture,out long amount) || amount<=0 || amount>DevelopmentAccountStore.MaximumResourceGrant)
                {feedback.text=GameText.Spanish?"Escribe un entero entre 1 y 1.000.000.":"Enter a whole number from 1 to 1,000,000.";return;}
                submitted=true; confirmButton.interactable=false;
                if (baseline != null)
                {
                    developmentCreditBusy = true;
                    input.interactable = false;
                    string currency = selected == PermanentCurrency.Earthcoins ? "earthkens" :
                        selected == PermanentCurrency.Suncoins ? "sunkens" : "earnedSaturnkens";
                    try
                    {
                        var saved = await authority.CreditTestWalletAsync(baseline,requestId,currency,amount);
                        if (this == null || !authority.IsCurrent || !ReferenceEquals(authority, canonicalLobby?.RoadBinding) ||
                            generation != developmentAccountStore?.GenerationId || profileId != guestProfile?.ProfileId) return;
                        if (!canonicalLobby.ObserveProfile(saved)) throw new InvalidOperationException("profile-changed");
                        RefreshCanonicalLobbyLabels();
                        if (feedback == null || !PanelCurrent()) return;
                        balance.text=(GameText.Spanish?"NUEVO SALDO: ":"NEW BALANCE: ")+Balance(saved).ToString(CultureInfo.InvariantCulture);
                        feedback.text="+"+amount.ToString(CultureInfo.InvariantCulture)+" "+DevelopmentCurrencyName(selected)+(GameText.Spanish?" · GUARDADO":" · SAVED");
                        PlaySound("UI_recompensa_reclamar");
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning("[QA20] credit " + (e is OnlineCanonicalProfileFault f ? f.Status.ToString() : e.GetType().Name));
                        if (this != null && feedback != null && PanelCurrent())
                        {
                            feedback.text=GameText.Spanish?"Sin confirmar. Reintenta con el mismo importe.":"Unconfirmed. Retry the same amount.";
                            submitted=false;
                            confirmButton.interactable=true;
                        }
                    }
                    finally { developmentCreditBusy=false; }
                    return;
                }
                try
                {
                    var result=developmentAccountStore.CreditResources(generation,profileId,requestId,selected,amount);
                    if(result.Status!=GuestVendingStatus.Committed && result.Status!=GuestVendingStatus.AlreadyApplied)
                    {feedback.text=GameText.Spanish?"No se añadió el recurso. Reabre este panel para revisar la cuenta.":"Resource was not added. Reopen this panel to review the account.";return;}
                    guestProfile=result.Profile;
                    balance.text=(GameText.Spanish?"NUEVO SALDO: ":"NEW BALANCE: ")+guestProfile.FreeBalance(selected).ToString(CultureInfo.InvariantCulture);
                    feedback.text="+"+amount.ToString(CultureInfo.InvariantCulture)+" "+DevelopmentCurrencyName(selected)+(GameText.Spanish?" · GUARDADO":" · SAVED");
                    input.interactable=false;
                    PlaySound("UI_recompensa_reclamar");
                }
                catch(Exception error) when(IsDeckStorageError(error) || error is InvalidOperationException || error is OverflowException)
                {feedback.text=GameText.Spanish?"No se pudo confirmar el guardado. Reabre para comprobar el saldo.":"Saving could not be confirmed. Reopen to check the balance.";}
            },true,"UI_confirmar");
            confirmButton=confirm.GetComponent<Button>(); confirmButton.interactable=CanSubmit();
            Label(confirm,GameText.Spanish?"AÑADIR Y GUARDAR":"ADD AND SAVE",new Rect(12,8,404,60),25,LobbyInk,FontStyle.Bold);
            if(!CanSubmit())feedback.text=GameText.Spanish?"Vuelve a Home y resuelve los guardados pendientes.":"Return Home and resolve pending saves.";
        }

        void ShowDevelopmentAccountConfirmation(bool fresh)
        {
            if (!DevelopmentAccountActive) return;
            string title = fresh ? (GameText.Spanish ? "COMENZAR DESDE CERO" : "START FROM ZERO") :
                (GameText.Spanish ? "DESBLOQUEAR TODO" : "UNLOCK ALL");
            var box = LobbyModal("Development account confirmation", title, 175, 620, ShowSettings);
            bool ready = CanChangeDevelopmentAccount;
            string body = !ready ? (GameText.Spanish ?
                "Vuelve a Home y resuelve los guardados pendientes antes de cambiar la cuenta de desarrollo." :
                "Return Home and resolve pending saves before changing the development account.") : fresh ? (GameText.Spanish ?
                "Solo DESARROLLO. Se guardará un respaldo y el juego reiniciará con una cuenta nueva: Cael, tutorial y progreso cero. Tu cuenta normal se conserva. Este modo seguirá activo al reiniciar." :
                "DEVELOPMENT only. A backup will be saved and the game will restart with a new account: Cael, tutorial and zero progress. Your normal account is preserved. This mode persists after restarting.") : (GameText.Spanish ?
                "Solo DESARROLLO. Habilita los personajes, habilidades permanentes y tableros para pruebas. Conserva el progreso y las monedas actuales. Las mejoras de combate mantienen sus costes." :
                "DEVELOPMENT only. Enables characters, permanent abilities and boards for testing. Keeps current progress and currencies. Combat upgrades retain their costs.");
            LobbyNumber(box, body, new Rect(28, 100, 436, 276), 21, LobbyPaper);
            string requestId = Guid.NewGuid().ToString("N");
            string generation = developmentAccountStore.GenerationId;
            bool submitted = false;
            var confirm = LobbyButton(box, "Confirm development account change", new Rect(32, 412, 428, 80), () =>
            {
                if (submitted || !CanChangeDevelopmentAccount) return;
                submitted = true;
                ChangeDevelopmentAccount(fresh, generation, requestId);
            }, true);
            confirm.GetComponent<Button>().interactable = ready;
            Label(confirm, fresh ? (GameText.Spanish ? "RESPALDAR Y REINICIAR" : "BACK UP AND RESTART") :
                (GameText.Spanish ? "DESBLOQUEAR Y REINICIAR" : "UNLOCK AND RESTART"), new Rect(12, 10, 404, 60), 22, LobbyInk, FontStyle.Bold);
            var cancel = LobbyButton(box, "Cancel development account change", new Rect(90, 510, 312, 68), ShowSettings);
            Label(cancel, GameText.Spanish ? "CANCELAR" : "CANCEL", new Rect(8, 8, 296, 52), 22, LobbyPaper, FontStyle.Bold);
        }

        void ChangeDevelopmentAccount(bool fresh, string generation, string requestId)
        {
            if (!CanChangeDevelopmentAccount) return;
            developmentAccountChanging = true;
            bool committed = false;
            try
            {
                if (fresh) developmentAccountStore.StartFresh(generation, requestId, Match.Config);
                else developmentAccountStore.UnlockAll(generation, Match.Config);
                committed = true;
                // Recreate every view/store and stop old callbacks against the retained generation.
                var scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
                UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
                SceneManager.LoadScene(scene.buildIndex, LoadSceneMode.Single);
#endif
            }
            catch (Exception error) when (committed || IsDeckStorageError(error))
            {
                if (committed)
                {
                    // The new active pointer is durable. Do not resume writes through old stores.
                    ShowLobbyNotice("DEVELOPMENT", GameText.Spanish ? "El modo se guardó. Cierra y abre el juego para continuar." : "The mode was saved. Close and reopen the game to continue.");
                    var gate = CanvasRoot.gameObject.GetComponent<CanvasGroup>() ?? CanvasRoot.gameObject.AddComponent<CanvasGroup>();
                    gate.interactable = false;
                }
                else
                {
                    developmentAccountChanging = false;
                    ShowLobbyNotice("DEVELOPMENT", GameText.Spanish ?
                        "No se pudo guardar el cambio. Tu cuenta anterior y los respaldos se conservan. Reintenta desde Ajustes." :
                        "The change could not be saved. Your previous account and backups are preserved. Retry from Settings.");
                }
            }
        }
#endif
    }
}
