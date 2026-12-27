using System;
using MonsterPouch.Local.Accounts;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        [SerializeField, Tooltip("HTTPS authenticated self endpoint backed by the existing server ID allocator. Empty disables lookup.")]
        string publicIdentitySelfEndpoint;
        EronyaPublicIdentity publicIdentity;
        string PublicIdentitySubject()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized) return null;
            var auth = AuthenticationService.Instance;
            if (!auth.IsSignedIn || EronyaGoogleSelection.ExpectedUgsPlayerId != null && auth.PlayerId != EronyaGoogleSelection.ExpectedUgsPlayerId)
                return null;
            return auth.PlayerId;
        }
        void DrawPublicPlayerId(RectTransform parent)
        {
            if (publicIdentity == null)
                publicIdentity = new EronyaPublicIdentity(PublicIdentitySubject, () =>
                    EronyaPublicIdentityHttp.FetchSelfAsync(publicIdentitySelfEndpoint, AuthenticationService.Instance.AccessToken));
            var text = LobbyNumber(parent, publicIdentity.Current != null ? "ID: " + publicIdentity.Current : (GameText.Spanish ? "ID: pendiente de conexión" : "ID: waiting for connection"), new Rect(18, 569, 456, 51), 18, LobbyPaper);
            text.supportRichText = false;
            // A card view never creates an anonymous account or replaces the offline identity.
            if (PublicIdentitySubject() != null && EronyaPublicIdentityHttp.IsConfigured(publicIdentitySelfEndpoint))
                RefreshPublicPlayerId(text, guestProfile?.ProfileId);
        }
        async void RefreshPublicPlayerId(UnityEngine.UI.Text label, string localProfile)
        {
            try
            {
                await publicIdentity.RefreshAsync();
                if (this != null && label != null && guestProfile?.ProfileId == localProfile)
                    label.text = publicIdentity.Current != null ? "ID: " + publicIdentity.Current : (GameText.Spanish ? "ID: pendiente de conexión" : "ID: waiting for connection");
            }
            catch (Exception)
            {
                // No raw server/credential details. A GUID, truncated UID or random local value is never a fallback ID.
                if (this != null && label != null) label.text = publicIdentity.Current != null ? "ID: " + publicIdentity.Current : (GameText.Spanish ? "ID: pendiente de conexión" : "ID: waiting for connection");
            }
        }
    }
}
