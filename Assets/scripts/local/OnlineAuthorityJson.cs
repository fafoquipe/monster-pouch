using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MonsterPouch.Local
{
    // Small bounded wire reader: no coercion, duplicate keys, trailing data or permissive JsonUtility defaults.
    internal sealed class OnlineAuthorityJson
    {
        // Keep the original wire format for signatures and journal replay. Only
        // materialize the slices actually consumed; never copy every ancestor.
        string source;
        int start, length;
        internal string Raw => source.Substring(start, length);
        internal int RawByteCount => Encoding.UTF8.GetByteCount(source, start, length);
        internal string Text;
        internal Dictionary<string, OnlineAuthorityJson> Fields;
        internal List<OnlineAuthorityJson> Items;
        internal char Kind;
        internal static InvalidOperationException Invalid() => new InvalidOperationException("invalid-authority-json");
        internal static OnlineAuthorityJson Parse(string text, int limit)
            => Parse(text, limit, 20000, 40);
        // Explicit opt-in for the larger canonical schema2 snapshot. Existing callers keep their exact bounds.
        internal static OnlineAuthorityJson Parse(string text, int limit, int maxNodes, int maxDepth)
        {
            if (maxNodes < 1 || maxNodes > 100000 || maxDepth < 0 || maxDepth > 64) throw Invalid();
            if (text == null || Encoding.UTF8.GetByteCount(text) > limit) throw Invalid();
            var p = new Reader(text, maxNodes, maxDepth); var value = p.Value(0); p.Space();
            if (p.Position != text.Length) throw Invalid(); return value;
        }
        internal OnlineAuthorityJson Get(string key) { if (Fields == null || !Fields.TryGetValue(key, out var v)) throw Invalid(); return v; }
        internal bool Has(string key) => Fields != null && Fields.ContainsKey(key);
        // Schema names are supplied by the client code. Reuse only definitions,
        // never response keys, player values or parsed documents.
        sealed class Schema
        {
            internal readonly string[] Required;
            internal readonly HashSet<string> Allowed;
            internal Schema(string required, string optional)
            {
                Required = required.Split(',');
                Allowed = new HashSet<string>(Required, StringComparer.Ordinal);
                if (optional.Length > 0) Allowed.UnionWith(optional.Split(','));
                Allowed.Remove(string.Empty);
            }
        }
        static readonly Dictionary<(string, string), Schema> Schemas = new Dictionary<(string, string), Schema>();
        static Schema ResolveSchema(string required, string optional)
        {
            if (required == null || optional == null) throw Invalid();
            if (required.Length > 1024 || optional.Length > 1024) return new Schema(required, optional);
            var key = (required, optional);
            lock (Schemas)
            {
                if (Schemas.TryGetValue(key, out var cached)) return cached;
                var schema = new Schema(required, optional);
                if (Schemas.Count < 192) Schemas.Add(key, schema);
                return schema;
            }
        }
        internal void Keys(string required, string optional = "")
        {
            if (Fields == null) throw Invalid();
            var schema = ResolveSchema(required, optional);
            foreach (var key in Fields.Keys) if (!schema.Allowed.Contains(key)) throw Invalid();
            foreach (var key in schema.Required) if (key.Length > 0 && !Fields.ContainsKey(key)) throw Invalid();
        }

        internal string String() { if (Kind != 's') throw Invalid(); return Text; }
        internal string NullableString() => Kind == 'n' ? null : String();
        internal bool Boolean() { if (Kind != 'b') throw Invalid(); return Text == "true"; }
        internal long Integer(long min = 0, long max = 9007199254740991L)
        {
            if (Kind != 'd' || !long.TryParse(source.AsSpan(start, length), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) || n < min || n > max) throw Invalid();
            return n;
        }
        internal long? NullableInteger() => Kind == 'n' ? (long?)null : Integer();
        internal List<OnlineAuthorityJson> Array() { if (Items == null) throw Invalid(); return Items; }
        internal static string Quote(string text)
        {
            if (text == null) return "null";
            var b = new StringBuilder("\"");
            foreach (char c in text)
            {
                if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c < 32 || char.IsSurrogate(c)) b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else b.Append(c);
            }
            return b.Append('"').ToString();
        }
        sealed class Reader
        {
            readonly string source; readonly int maxNodes, maxDepth; internal int Position; int nodes;
            internal Reader(string value, int maxNodes, int maxDepth) { source = value; this.maxNodes = maxNodes; this.maxDepth = maxDepth; }
            internal void Space() { while (Position < source.Length && (source[Position] == ' ' || source[Position] == '\t' || source[Position] == '\n' || source[Position] == '\r')) Position++; }
            char Take() { if (Position >= source.Length) throw Invalid(); return source[Position++]; }
            internal OnlineAuthorityJson Value(int depth)
            {
                Space(); int start = Position;
                if (depth > maxDepth || ++nodes > maxNodes) throw Invalid();
                char c = Take(); var v = new OnlineAuthorityJson();
                if (c == '{')
                {
                    v.Kind = 'o'; v.Fields = new Dictionary<string, OnlineAuthorityJson>(StringComparer.Ordinal); Space();
                    if (Position < source.Length && source[Position] == '}') Position++;
                    else while (true)
                    {
                        Space(); if (Take() != '"') throw Invalid(); string key = ReadString(); Space(); if (Take() != ':') throw Invalid();
                        if (v.Fields.ContainsKey(key)) throw Invalid(); v.Fields.Add(key, Value(depth + 1)); Space(); c = Take();
                        if (c == '}') break; if (c != ',') throw Invalid();
                    }
                }
                else if (c == '[')
                {
                    v.Kind = 'a'; v.Items = new List<OnlineAuthorityJson>(); Space();
                    if (Position < source.Length && source[Position] == ']') Position++;
                    else while (true) { v.Items.Add(Value(depth + 1)); Space(); c = Take(); if (c == ']') break; if (c != ',') throw Invalid(); }
                }
                else if (c == '"') { v.Kind = 's'; v.Text = ReadString(); }
                else if (c == 't' || c == 'f' || c == 'n')
                {
                    string word = c == 't' ? "true" : c == 'f' ? "false" : "null";
                    for (int i = 1; i < word.Length; i++) if (Take() != word[i]) throw Invalid();
                    v.Kind = c == 'n' ? 'n' : 'b'; v.Text = word;
                }
                else
                {
                    Position--; ReadNumber(); v.Kind = 'd';
                }
                v.source = source; v.start = start; v.length = Position - start; return v;
            }
            string ReadString()
            {
                int segment = Position;
                StringBuilder b = null;
                while (true)
                {
                    char c = Take();
                    if (c == '"')
                    {
                        int size = Position - segment - 1;
                        return b == null ? source.Substring(segment, size) : b.Append(source, segment, size).ToString();
                    }
                    if (c < 32) throw Invalid();
                    if (c == '\\')
                    {
                        if (b == null) b = new StringBuilder();
                        b.Append(source, segment, Position - segment - 1);
                        c = Take();
                        switch (c)
                        {
                            case '"': case '\\': case '/': b.Append(c); break;
                            case 'b': b.Append('\b'); break; case 'f': b.Append('\f'); break;
                            case 'n': b.Append('\n'); break; case 'r': b.Append('\r'); break; case 't': b.Append('\t'); break;
                            case 'u':
                                int n = 0;
                                for (int i = 0; i < 4; i++) { char h = Take(); int digit = h >= '0' && h <= '9' ? h - '0' : h >= 'a' && h <= 'f' ? h - 'a' + 10 : h >= 'A' && h <= 'F' ? h - 'A' + 10 : -1; if (digit < 0) throw Invalid(); n = n * 16 + digit; }
                                b.Append((char)n); break;
                            default: throw Invalid();
                        }
                        segment = Position;
                    }
                }
            }
            bool Digit() => Position < source.Length && source[Position] >= '0' && source[Position] <= '9';
            void ReadNumber()
            {
                if (Position < source.Length && source[Position] == '-') Position++;
                if (!Digit()) throw Invalid();
                if (source[Position++] != '0') while (Digit()) Position++;
                if (Position < source.Length && source[Position] == '.') { Position++; if (!Digit()) throw Invalid(); while (Digit()) Position++; }
                if (Position < source.Length && (source[Position] == 'e' || source[Position] == 'E'))
                { Position++; if (Position < source.Length && (source[Position] == '+' || source[Position] == '-')) Position++; if (!Digit()) throw Invalid(); while (Digit()) Position++; }
            }
        }
    }
}
