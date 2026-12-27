using System;
using System.IO;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        internal static string GuestProfileDirectoryOverride { get; set; }
        LocalGuestProfileStore guestProfileStore;
        LocalGuestProfile guestProfile;
        string guestProfileError;
        bool guestProfileBootstrapAttempted;
        bool? guestProfileHadExistingPlayerData;

        // Catalogue secrecy only; rival presentation during combat is unchanged.
        bool CanRevealCollectionCharacter(MonsterPouch.Gameplay.Match.UnitDefinition definition)=>
            definition!=null&&(CollectionCharacterPresentation.IsEronyOrLeader(definition)||!definition.IsMonster||OwnsCollectionCharacter(definition));

        void ReconcileAcquiredCharacterTricks()
        {
            if(guestProfileStore==null||guestProfile?.CollectionMode!=GuestCollectionMode.StarterInventory||guestProfile.Starter==null)return;
            var asset=Resources.Load<MonsterPouch.Gameplay.Match.MatchConfig>("MonsterPouch/MatchConfig");
            if(asset==null)throw new InvalidDataException("Character catalogue unavailable.");
            var catalogue=asset.CreateRuntimeConfig();
            try { guestProfile=guestProfileStore.EnsureOwnedCharacterTricks(catalogue); }
            finally { Destroy(catalogue); }
        }
        void SetupGuestProfile()
        {
            try
            {
#if ERONYA_BOT_BETA
                guestProfileStore=new LocalGuestProfileStore(GuestProfileDirectoryOverride ?? BetaSaveDirectory("GuestProfile"));
                // Never infer legacy unlocks from the installed Play game.
                guestProfile=guestProfileStore.OpenOrCreate(false);
#else
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                // Explicit legacy test-store overrides keep their original fixtures. Live development
                // always uses a separate generation, without importing real PlayerPrefs or saves.
                if (SetupDevelopmentAccount()) { ReconcileAcquiredCharacterTricks(); return; }
#endif
                string recoveredDirectory=GuestProfileDirectoryOverride==null?Accounts.EronyaGoogleSelection.ChildDirectory("GuestProfile"):null;
                string directory=GuestProfileDirectoryOverride??recoveredDirectory??Path.Combine(Application.persistentDataPath,"GuestProfile");
                guestProfileStore=new LocalGuestProfileStore(directory);
                if(recoveredDirectory!=null)
                {
                    // R2: selected Google generations can only reload their expected identity.
                    guestProfile=guestProfileStore.Reload();
                    if(guestProfile.ProfileId!=Accounts.EronyaGoogleSelection.ExpectedLocalProfileId)
                        throw new InvalidDataException("Recovered profile identity mismatch.");
                }
                else if(GuestProfileDirectoryOverride!=null)
                {
                    // Explicit QA overrides retain their isolated, injected bootstrap.
                    if(!guestProfileBootstrapAttempted)
                    {
                        guestProfileBootstrapAttempted=true;
                        guestProfileHadExistingPlayerData=GuestProfileBootstrap.CaptureExistingPlayerDataAt(
                            ProgressionDirectoryOverride??Path.Combine(Application.persistentDataPath,"PlayerProgress"),
                            DeckDirectoryOverride??Path.Combine(Application.persistentDataPath,"PlayerDecks"),PlayerPrefs.HasKey,File.Exists);
                    }
                    if(!guestProfileHadExistingPlayerData.HasValue)throw new InvalidOperationException("Bootstrap probe failed.");
                    guestProfile=guestProfileStore.OpenOrCreate(guestProfileHadExistingPlayerData.Value);
                }
                else
                {
                    guestProfile=new GuestProfileInitialization(directory).Open(
                        ()=>GuestProfileBootstrap.CaptureExistingPlayerDataAt(
                            ProgressionDirectoryOverride??Path.Combine(Application.persistentDataPath,"PlayerProgress"),
                            DeckDirectoryOverride??Path.Combine(Application.persistentDataPath,"PlayerDecks"),PlayerPrefs.HasKey,GuestProfileInitialization.ExistingDataFile),
                        guestProfileStore.Reload,guestProfileStore.OpenOrCreate,profile=>profile.ProfileId,profile=>profile.HasLegacyAccess);
                }
#endif
                guestProfileError=guestProfileStore.NeedsRecovery?"recovery":null;
                if(guestProfileError==null)ReconcileAcquiredCharacterTricks();
            }
            catch(Exception error) when(error is IOException||error is InvalidDataException||error is UnauthorizedAccessException||error is ArgumentException||error is NotSupportedException||error is InvalidOperationException)
            {
                // Leave identity unavailable, never manufacture a replacement.
                // Startup gate prevents dependent stores from opening until retry succeeds.
                guestProfileError=error is NotSupportedException?"version":"load";
            }
        }

        // Retry reads through the same identity store. Creation is allowed only by
        // OpenOrCreate's existing missing-data contract, never by catching corruption.
        bool TryReloadGuestProfile()
        {
            if(!playerStartupContinued||guestProfileStore==null||guestProfile==null)
            {
                SetupGuestProfile();
                return guestProfileStore!=null&&guestProfile!=null&&guestProfileError==null;
            }
            try
            {
                bool retryReconciliation=guestProfileError!=null;
                guestProfile=guestProfileStore.Reload();
#if !ERONYA_BOT_BETA
                if(GuestProfileDirectoryOverride==null&&Accounts.EronyaGoogleSelection.AccountDirectory!=null&&
                    guestProfile.ProfileId!=Accounts.EronyaGoogleSelection.ExpectedLocalProfileId)
                    throw new InvalidDataException("Recovered profile identity mismatch.");
#endif
                guestProfileError=guestProfileStore.NeedsRecovery?"recovery":null;
                if(guestProfileError!=null)return false;
                if(retryReconciliation)ReconcileAcquiredCharacterTricks();
                return true;
            }
            catch(Exception error) when(error is IOException||error is InvalidDataException||error is UnauthorizedAccessException||error is ArgumentException||error is NotSupportedException||error is InvalidOperationException)
            {
                guestProfileError=error is NotSupportedException?"version":"load";
                return false;
            }
        }
    }
}
