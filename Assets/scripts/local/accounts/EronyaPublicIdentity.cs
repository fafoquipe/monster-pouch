using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MonsterPouch.Local.Accounts
{
    // Presentation handle only. Allocation/collision retries and permissions remain server-owned.
    public sealed class EronyaPublicIdentity
    {
        public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        readonly Dictionary<string, string> assigned = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly Func<string> subject;
        readonly Func<Task<string>> fetchSelf;
        bool pending;
        public EronyaPublicIdentity(Func<string> currentSubject, Func<Task<string>> fetchAuthenticatedSelf)
        {
            subject = currentSubject ?? throw new ArgumentNullException(nameof(currentSubject));
            fetchSelf = fetchAuthenticatedSelf ?? throw new ArgumentNullException(nameof(fetchAuthenticatedSelf));
        }
        public static string Normalize(string value)
        {
            if (value == null || value.Length > 32) return null;
            value = value.Trim();
            if (value.Length != 8) return null;
            char[] chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (c >= 'a' && c <= 'z') c = (char)(c - 'a' + 'A');
                if (Alphabet.IndexOf(c) < 0) return null;
                chars[i] = c;
            }
            return new string(chars);
        }
        public string Current
        {
            get
            {
                string current = subject();
                return !string.IsNullOrEmpty(current) && assigned.TryGetValue(current, out var id) ? id : null;
            }
        }
        public async Task<string> RefreshAsync()
        {
            if (pending) throw new EronyaAccountException("public-id-busy");
            string owner = subject();
            if (string.IsNullOrEmpty(owner)) throw new EronyaAccountException("public-id-authentication-required");
            pending = true;
            try
            {
                string id = await fetchSelf();
                if (subject() != owner) throw new EronyaAccountException("public-id-account-changed");
                if (string.IsNullOrEmpty(id) || Normalize(id) != id) throw new EronyaAccountException("public-id-invalid-response");
                if (assigned.TryGetValue(owner, out var existing) && existing != id)
                    throw new EronyaAccountException("public-id-mapping-changed");
                // Bounded, in-memory presentation cache. Never upload this as proof of ownership.
                if (assigned.Count >= 8 && !assigned.ContainsKey(owner)) assigned.Clear();
                assigned[owner] = id;
                return id;
            }
            finally { pending = false; }
        }
    }
}
