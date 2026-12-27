using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local.Accounts;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // Enable only after official SDK + public resource IDs/OAuth/SHA are configured and tested.
        [SerializeField] bool googlePlayConfigured;
        EronyaGoogleAccounts googleAccounts;
        bool googleAccountBusy, googleRestartRequired;
        bool InitializeGoogleRecoveryForStartup()
        {
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
            try { EronyaGoogleSelection.InitializeAtStartup(Application.persistentDataPath); }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is ArgumentException || error is UnauthorizedAccessException)
            {
                // The selection gate has failed before opening any dependent store.
                // Retry validates the selection again before ordinary profile startup.
                ShowProfileStartupFailure(RetryGoogleRecoveryStartup);
                return false;
            }
#endif
            return true;
        }
        void RetryGoogleRecoveryStartup()
        {
            if (!InitializeGoogleRecoveryForStartup()) return;
            SetupGuestProfile();
            if (!ProfileReadyForStartup) { ShowProfileStartupFailure(RetryProfileStartup); return; }
            ContinuePlayerStartup();
        }
        bool GoogleAccountSafeMenu => !googleRestartRequired && guestProfile != null && guestProfileError == null &&
            Match != null && Match.Phase == MatchPhase.Menu && !Match.IsTraining && !Match.IsOnline && !MapTransitionActive &&
            (online == null || !online.Active && !online.Busy && !online.DuelPending) &&
            !TrophySavePending && pendingProgressAwards.Count == 0 && pendingPouchVictories.Count == 0 &&
            pendingPouchOpenRequests.Count == 0 && pendingAbilityPurchases.Count == 0 && pendingVendingRequests.Count == 0 &&
            !pouchRoomBusy && !pouchResetInFlight && pendingPouchResetReward == null && !permanentAbilityBusy && !vendingBusy && pendingDeckJson == null &&
            progressError == null && deckStorageError == null && dailyGiftError == null && !guestProfileStore.NeedsRecovery &&
            (deckStore == null || !deckStore.NeedsRecovery) && (progressStore == null || !progressStore.NeedsRecovery);
        EronyaGoogleAccounts GoogleAccounts => googleAccounts ?? (googleAccounts = new EronyaGoogleAccounts(
            new EronyaGooglePlayGames(googlePlayConfigured), new EronyaGoogleUgsIdentity(),
            new EronyaGoogleRecoveryStore(Application.persistentDataPath), () => GoogleAccountSafeMenu));
        void ShowGoogleAccountMenu()
        {
            var box = LobbyModal("Google account", "GOOGLE PLAY GAMES", 170, 620, ShowSettings);
            PlayGamesBrand(box,new Rect(28,88,436,56));
            bool available = new EronyaGooglePlayGames(googlePlayConfigured).Available && GoogleAccountSafeMenu;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DevelopmentAccountActive) available = false;
#endif
            LobbyNumber(box, GameText.Spanish ?
                "Al vincular, verás tu perfil online. Las copas y premios de invitado quedan en este teléfono. El respaldo local en Play Juegos es manual." :
                "Linking opens your online profile. Guest trophies and rewards stay on this phone. Back up your guest progress manually with Play Games.",
                new Rect(24, 150, 444, 120), 18, LobbyPaper);
            if (!available)
            {
                LobbyNumber(box, GameText.Spanish ? "Google Play no está disponible ahora. Tu progreso local se conserva." :
                    "Google Play is unavailable right now. Your local progress is preserved.", new Rect(24, 295, 444, 130), 22, LobbyPaper);
                return;
            }
            PlayGamesAction(box, "Link Google", GameText.Spanish ? "VINCULAR CUENTA" : "LINK ACCOUNT", new Rect(28, 285, 436, 76),
                () => GoogleOperation(async () => { await GoogleAccounts.LinkGuestAsync(); await RefreshCanonicalLobbyAfterGoogleLinkAsync(); ShowGoogleNotice("Cuenta vinculada. El respaldo se crea por separado.", "Account linked. Create a backup separately."); }));
            PlayGamesAction(box, "Backup Google", GameText.Spanish ? "CREAR RESPALDO" : "CREATE BACKUP", new Rect(28, 375, 436, 76),
                () => GoogleOperation(async () => {
                    await GoogleAccounts.BackupAsync(CaptureGoogleBackupForMigration);
                    await RefreshCanonicalLobbyAfterGoogleLinkAsync();
                    ShowGoogleNotice("Copia guardada en este dispositivo por Google Play. La sincronización entre dispositivos puede tardar; mantén la conexión antes de reinstalar.",
                        "Google Play saved the copy on this device. Cross-device sync can take time; stay connected before reinstalling.");
                }));
            PlayGamesAction(box, "Recover Google", GameText.Spanish ? "RECUPERAR RESPALDO" : "RECOVER BACKUP", new Rect(28, 465, 436, 76),
                () => GoogleOperation(async () => ShowGoogleBackupList(await GoogleAccounts.ListBackupsAsync(), 0)));
        }
        async Task RefreshCanonicalLobbyAfterGoogleLinkAsync()
        {
            var projection = canonicalLobby;
            if (this == null || projection == null || canonicalLobbyDisposed || googleRestartRequired) return;
            try
            {
                // Capture the already authorized UGS subject. Never create or
                // resume an identity here, and never follow an account switch.
                var identity = await EronyaOnlineUgsSession.OpenExistingAsync(destroyCancellationToken);
                if (identity == null) return;
                await projection.RefreshAfterPendingAsync(() => this != null && !canonicalLobbyDisposed &&
                    !googleRestartRequired && ReferenceEquals(canonicalLobby, projection) && identity.IsCurrent);
            }
            catch (Exception) { /* Linking/backing up succeeded; profile availability is shown independently. */ }
        }
        EronyaGoogleBackup CaptureGoogleBackupForMigration(string verifiedUgs, string verifiedPlayGames)
        {
            // Existing BackupAsync verifies both account identities before invoking this callback.
            return EronyaLegacyBackupPreparation.CaptureWithCatalogueFactory(
                EronyaGoogleSelection.AccountDirectory ?? Application.persistentDataPath,
                Path.Combine(Application.persistentDataPath,"CanonicalMigrationExports"),verifiedUgs,verifiedPlayGames,
                Match.Config,()=>OnlineAuthorityRelease.CreateCatalogue(Match.Config),
                key=>PlayerPrefs.HasKey(LocalAccountPreferences.Key(key))?PlayerPrefs.GetString(LocalAccountPreferences.Key(key)):null,
                error=>Debug.LogWarning("Local migration copy unavailable: "+error.GetType().Name));
        }

        static Sprite playGamesBadge;
        static Sprite PlayGamesBadge=>playGamesBadge!=null?playGamesBadge:
            (playGamesBadge=Resources.Load<Sprite>("MonsterPouch/UI/PlayGames/controller-white"));
        void PlayGamesBrand(Transform parent,Rect rect)
        {
            var header=Panel(parent,"Play Games brand",rect,new Color32(30,79,36,255),false);
            var icon=Panel(header,"Official Play Games controller",new Rect(14,8,40,40),Color.white,false).GetComponent<Image>();
            icon.sprite=PlayGamesBadge;icon.preserveAspect=true;icon.raycastTarget=false;
            Label(header,"Google Play Games",new Rect(68,8,rect.width-82,40),23,Color.white,FontStyle.Bold,TextAnchor.MiddleLeft);
        }
        void PlayGamesAction(Transform parent,string name,string caption,Rect rect,Action action,bool branded=false)
        {
            var button=LobbyButton(parent,name,rect,action,soundId:"UI_panel_abrir");
            var face=button.GetComponent<LobbyControlFace>();
            face.Fill=new Color32(38,106,46,255);face.Shine=new Color32(87,151,79,255);
            float left=branded?70:16;
            if(branded)
            {
                var icon=Panel(button,"Official Play Games controller",new Rect(18,(rect.height-36)/2,36,36),Color.white,false).GetComponent<Image>();
                icon.sprite=PlayGamesBadge;icon.preserveAspect=true;icon.raycastTarget=false;
            }
            var text=Label(button,caption,new Rect(left,10,rect.width-left-16,rect.height-20),22,Color.white,FontStyle.Bold);
            text.resizeTextForBestFit=true;text.resizeTextMinSize=16;text.resizeTextMaxSize=22;
        }
        void ShowGoogleBackupList(string[] names, int pageIndex)
        {
            if (this == null || CanvasRoot == null) return;
            var box = LobbyModal("Google backup list", GameText.Spanish ? "ELIGE UN RESPALDO" : "CHOOSE A BACKUP", 150, 660, ShowGoogleAccountMenu);
            if (names.Length == 0)
                LobbyNumber(box, GameText.Spanish ? "No se encontró ningún respaldo. Tu partida local se conserva." :
                    "No backups found. Your local game is preserved.", new Rect(24, 105, 444, 170), 22, LobbyPaper);
            for (int i = pageIndex * 4; i < Math.Min(names.Length, pageIndex * 4 + 4); i++)
            {
                string name = names[i];
                string caption = GoogleBackupCaption(name);
                SettingsAction(box, "Choose Google backup " + i, caption, new Rect(28, 105 + (i % 4) * 94, 436, 78), () => ConfirmGoogleRecovery(name));
            }
            if (pageIndex > 0) SettingsAction(box, "Previous backups", "‹", new Rect(28, 512, 110, 70), () => ShowGoogleBackupList(names, pageIndex - 1));
            if ((pageIndex + 1) * 4 < names.Length) SettingsAction(box, "Next backups", "›", new Rect(354, 512, 110, 70), () => ShowGoogleBackupList(names, pageIndex + 1));
        }
        static string GoogleBackupCaption(string name)
        {
            const string prefix = "eronya-v1-";
            if (name != null && name.StartsWith(prefix, StringComparison.Ordinal) && name.Length >= prefix.Length + 19 &&
                long.TryParse(name.Substring(prefix.Length, 19), NumberStyles.None, CultureInfo.InvariantCulture, out long ticks) &&
                ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks)
                return new DateTime(ticks, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            return GameText.Spanish ? "RESPALDO" : "BACKUP";
        }
        void ConfirmGoogleRecovery(string name)
        {
            var box = LobbyModal("Confirm Google recovery", GameText.Spanish ? "RECUPERAR PARTIDA" : "RECOVER GAME", 210, 540, ShowGoogleAccountMenu);
            LobbyNumber(box, (GameText.Spanish ? "Usarás el respaldo de " : "You will use the backup from ") + GoogleBackupCaption(name) +
                (GameText.Spanish ? ". La partida actual permanece en el teléfono. No se sumarán premios o monedas. Tendrás que cerrar y abrir el juego." :
                    ". The current game stays on this phone. Rewards and currency are not combined. You will need to close and reopen the game."),
                new Rect(24, 100, 444, 224), 22, LobbyPaper);
            SettingsAction(box, "Confirm recovery", GameText.Spanish ? "RECUPERAR Y REINICIAR" : "RECOVER AND RESTART", new Rect(28, 345, 436, 86),
                () => GoogleOperation(async () => {
                    await GoogleAccounts.PrepareConfirmedRecoveryAsync(name, true, (directory, backup) => EronyaGoogleLocalSaves.ValidateGameStores(directory, backup, Match.Config));
                    googleRestartRequired = true;
                    ShowGoogleNotice("Respaldo preparado. Cierra y vuelve a abrir el juego para continuar.", "Backup prepared. Close and reopen the game to continue.");
                }));
        }
        void ShowGoogleNotice(string spanish, string english)
        {
            if (this != null && CanvasRoot != null) ShowLobbyNotice("GOOGLE PLAY", GameText.Spanish ? spanish : english);
        }
        static (string es, string en) GoogleFailureMessage(string code)
        {
            switch (code)
            {
                case "google-already-linked-use-recovery":
                    return ("Ese perfil de Play Juegos ya está vinculado. Elige Recuperar respaldo. Tu partida local se conserva.",
                        "That Play Games profile is already linked. Choose Recover backup. Your local game is safe.");
                case "google-account-changed":
                case "unexpected-identity-change":
                case "ugs-already-linked-to-different-google":
                case "recovered-identity-mismatch":
                    return ("Los perfiles no coinciden. Vuelve a elegir el perfil de Play Juegos con el que empezaste.",
                        "The profiles do not match. Select the Play Games profile you started with.");
                case "play-sign-in":
                case "google-cancelled-or-unavailable":
                    return ("No se completó el inicio de sesión en Play Juegos. Vuelve a elegir tu perfil.",
                        "Play Games sign-in did not finish. Select your profile again.");
                case "player-sign-in":
                    return ("No se pudo iniciar la sesión de Eronya. Tu partida sigue en el teléfono.",
                        "Could not sign in to Eronya. Your game is still on this phone.");
                case "auth-code-missing":
                    return ("Play Juegos no pudo verificar tu perfil. Vuelve a iniciar sesión en Play Juegos.",
                        "Play Games could not verify your profile. Sign in to Play Games again.");
                case "profile-link-failed":
                    return ("No se pudo confirmar la vinculación con Eronya. Tu partida sigue en el teléfono.",
                        "Could not confirm the link to Eronya. Your game is still on this phone.");
                case "local-save-changed-retry":
                case "return-to-menu-and-finish-saves":
                    return ("Espera a que termine el guardado en el menú y vuelve a intentarlo.",
                        "Wait for saving to finish in the menu and try again.");
                case "local-backup-invalid":
                case "backup-size-invalid":
                    return ("No se pudo preparar la copia de tu partida. Conserva el juego instalado y contacta con soporte.",
                        "Could not prepare the backup. Keep the game installed and contact support.");
                case "cloud-read-failed":
                case "cloud-open-failed":
                    return ("No se pudo abrir el almacenamiento de Play Juegos. Comprueba tu conexión y vuelve a intentarlo.",
                        "Could not open Play Games storage. Check your connection and try again.");
                case "backup-limit-keep-existing-copies":
                    return ("Ya tienes 16 respaldos. Conservamos todas las copias anteriores.",
                        "You have 16 backups. All previous copies have been kept.");
                case "cloud-commit-failed":
                case "google-timeout-local-progress-preserved":
                    return ("Play Juegos no confirmó la operación. Revisa la lista de respaldos antes de repetirla.",
                        "Play Games did not confirm the operation. Check your backup list before trying again.");
                default:
                    return ("No se completó la operación. Tu partida local se conserva. Comprueba tu conexión y vuelve a intentarlo.",
                        "The operation did not finish. Your local game is safe. Check your connection and try again.");
            }
        }
        async void GoogleOperation(Func<Task> action)
        {
            if (googleAccountBusy || !GoogleAccountSafeMenu) return;
            googleAccountBusy = true;
            var gate = CanvasRoot.GetComponent<CanvasGroup>() ?? CanvasRoot.gameObject.AddComponent<CanvasGroup>();
            bool wasInteractive = gate.interactable;
            gate.interactable = false;
            try { await action(); }
            catch (Exception error)
            {
                // Do not surface raw OAuth/UGS exceptions or tokens in logs/UI.
                var message = GoogleFailureMessage((error as EronyaAccountException)?.Code);
                ShowGoogleNotice(message.es, message.en);
            }
            finally
            {
                googleAccountBusy = false;
                if (gate != null && !googleRestartRequired) gate.interactable = wasInteractive;
            }
        }
    }
}
