using System;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace MonsterPouch.Local.Accounts
{
    public static class EronyaPublicIdentityHttp
    {
        [Serializable] sealed class Response { public string publicId; }
        public static bool IsConfigured(string endpoint) => Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo) &&
            string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);
        // Must be called on Unity's main thread. The configured self endpoint verifies UGS JWT
        // and derives ugs:<subject> server-side. No UID/candidate/context is sent in URL or JSON.
        public static async Task<string> FetchSelfAsync(string endpoint, string ugsAccessToken)
        {
            if (!IsConfigured(endpoint)) throw new EronyaAccountException("public-id-endpoint-missing");
            if (string.IsNullOrEmpty(ugsAccessToken) || ugsAccessToken.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                throw new EronyaAccountException("public-id-authentication-required");
            using (var body = new LimitedBody())
            using (var request = new UnityWebRequest(endpoint, UnityWebRequest.kHttpVerbGET))
            {
                request.downloadHandler = body;
                request.disposeDownloadHandlerOnDispose = false;
                request.timeout = 15;
                request.redirectLimit = 0; // A redirect must not forward credentials to a different host.
                request.SetRequestHeader("Authorization", "Bearer " + ugsAccessToken);
                request.SetRequestHeader("Accept", "application/json");
                request.SetRequestHeader("Cache-Control", "no-store");
                var done = new TaskCompletionSource<bool>();
                var operation = request.SendWebRequest();
                operation.completed += _ => done.TrySetResult(true);
                if (operation.isDone) done.TrySetResult(true);
                await done.Task;
                // No client retry: allocation exhaustion/rate limiting must remain bounded on server.
                if (request.result != UnityWebRequest.Result.Success || request.responseCode != 200)
                    throw new EronyaAccountException(request.responseCode == 401 ? "public-id-authentication-required" :
                        request.responseCode == 503 ? "public-id-allocation-unavailable" : "public-id-unavailable");
                string type = request.GetResponseHeader("Content-Type");
                if (type == null || !type.Split(';')[0].Trim().Equals("application/json", StringComparison.OrdinalIgnoreCase))
                    throw new EronyaAccountException("public-id-invalid-response");
                try
                {
                    string json = body.Text;
                    var response = JsonUtility.FromJson<Response>(json);
                    if (response == null || EronyaPublicIdentity.Normalize(response.publicId) != response.publicId || string.IsNullOrEmpty(response.publicId))
                        throw new EronyaAccountException("public-id-invalid-response");
                    return response.publicId;
                }
                catch (ArgumentException) { throw new EronyaAccountException("public-id-invalid-response"); }
            }
        }
        sealed class LimitedBody : DownloadHandlerScript
        {
            readonly byte[] content = new byte[2048];
            int count;
            public LimitedBody() : base(new byte[1024]) { }
            protected override bool ReceiveData(byte[] bytes, int length)
            {
                if (bytes == null || length < 0 || length > content.Length - count) return false;
                Buffer.BlockCopy(bytes, 0, content, count, length); count += length; return true;
            }
            public string Text => new UTF8Encoding(false, true).GetString(content, 0, count);
        }
    }
}
