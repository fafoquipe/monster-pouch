using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace MonsterPouch.Local.Accounts
{
    // Private schema2 approval contract. Schema1 keeps its original stable JSON hash.
    public static class EronyaLegacyProposalCanonicalV2
    {
        const double MaxSafe = 9007199254740991d;
        public static byte[] Encode(JToken value)
        {
            using (var output = new MemoryStream())
            {
                var prefix = Encoding.ASCII.GetBytes("eronya-legacy-proposal-v2\n");
                output.Write(prefix, 0, prefix.Length); Write(output, value); return output.ToArray();
            }
        }
        public static string Hash(JToken value) => EronyaLegacyProposalBuilder.Hash(Encode(value));
        static void Count(Stream output, int value)
        {
            uint count = checked((uint)value);
            for (int shift = 24; shift >= 0; shift -= 8) output.WriteByte((byte)(count >> shift));
        }
        static void String(Stream output, string value)
        {
            output.WriteByte((byte)'s'); Count(output, value.Length);
            // Encoding.UTF8 replaces isolated surrogates. This contract preserves UTF16 units.
            foreach (char unit in value) { output.WriteByte((byte)(unit >> 8)); output.WriteByte((byte)unit); }
        }
        static void Write(Stream output, JToken value)
        {
            if (value == null || value.Type == JTokenType.Null) { output.WriteByte((byte)'n'); return; }
            switch (value.Type)
            {
                case JTokenType.Boolean: output.WriteByte((byte)(value.Value<bool>() ? 't' : 'f')); return;
                case JTokenType.String: String(output, value.Value<string>()); return;
                case JTokenType.Integer:
                case JTokenType.Float:
                    // Check integer tokens before conversion; 2^53+1 must not round to 2^53.
                    decimal exact = 0m;
                    if (value.Type == JTokenType.Integer &&
                        !decimal.TryParse(value.ToString(), System.Globalization.NumberStyles.Integer,
                            System.Globalization.CultureInfo.InvariantCulture, out exact))
                        throw new InvalidDataException("legacy-number-not-js-safe");
                    if (value.Type == JTokenType.Integer && (exact < -9007199254740991m || exact > 9007199254740991m))
                        throw new InvalidDataException("legacy-number-not-js-safe");
                    double number = value.Value<double>();
                    if (double.IsNaN(number) || double.IsInfinity(number) || Math.Truncate(number) == number && Math.Abs(number) > MaxSafe)
                        throw new InvalidDataException("legacy-number-not-js-safe");
                    output.WriteByte((byte)'d');
                    var bytes = BitConverter.GetBytes(number == 0d ? 0d : number);
                    if (BitConverter.IsLittleEndian) Array.Reverse(bytes);
                    output.Write(bytes, 0, bytes.Length); return;
                case JTokenType.Array:
                    var array = (JArray)value; output.WriteByte((byte)'a'); Count(output, array.Count);
                    foreach (var item in array) Write(output, item); return;
                case JTokenType.Object:
                    var properties = ((JObject)value).Properties().OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
                    output.WriteByte((byte)'o'); Count(output, properties.Length);
                    foreach (var property in properties) { String(output, property.Name); Write(output, property.Value); } return;
                default: throw new InvalidDataException("unsupported-legacy-canonical-type");
            }
        }
    }
}
