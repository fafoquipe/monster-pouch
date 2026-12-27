using System;

namespace MonsterPouch.Local
{
    // Private schema2 text domain. The generic binary encoder still accepts any UTF16 units.
    // ReadString decodes escapes without replacement, so validation sees the original units.
    internal static class OnlineLegacyUnicode
    {
        internal static OnlineAuthorityJson Parse(string text, int limit, bool validate = true)
        {
            var node = OnlineAuthorityJson.Parse(text, limit, 100000, 64);
            if (validate) Validate(node);
            return node;
        }
        internal static void String(string text)
        {
            if (text == null) return;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsHighSurrogate(c))
                {
                    if (++i >= text.Length || !char.IsLowSurrogate(text[i])) throw Invalid();
                }
                else if (char.IsLowSurrogate(c)) throw Invalid();
            }
        }
        internal static void Validate(OnlineAuthorityJson node)
        {
            if (node.Kind == 's') String(node.Text);
            if (node.Fields != null)
                foreach (var field in node.Fields) { String(field.Key); Validate(field.Value); }
            if (node.Items != null)
                foreach (var item in node.Items) Validate(item);
        }
        static InvalidOperationException Invalid() => new InvalidOperationException("invalid-legacy-unicode");
    }
}
