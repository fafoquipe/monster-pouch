using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Local
{
    // Pure presentation rules. No asset writes, IDs, networking or combat changes.
    public static class AuthoredNameTranslationPolicy
    {
        public static bool CanApply(string sourceAtSave,string currentSource,string targetAtSave,string currentTarget,string previousAutomatic)=>
            string.Equals(sourceAtSave,currentSource,StringComparison.Ordinal)&&
            string.Equals(targetAtSave,currentTarget,StringComparison.Ordinal)&&
            (string.IsNullOrWhiteSpace(currentTarget)||string.Equals(currentTarget,previousAutomatic,StringComparison.Ordinal));
    }
    public static class PlayerFacingDescription
    {
        static readonly Regex Number=new Regex(@"(?<![\p{L}\d])[-+]?\d+(?:[.,]\d+)?(?!\d|[.,]\d)",RegexOptions.CultureInvariant);
        public static string WithoutNotes(string text)
        {
            if(string.IsNullOrEmpty(text))return text;
            var visible=new StringBuilder();int depth=0;
            foreach(char c in text)
            {
                if(c=='('){depth++;continue;}
                if(c==')'&&depth>0){depth--;continue;}
                if(depth==0)visible.Append(c);
            }
            return Regex.Replace(visible.ToString(),@"[ \t]{2,}"," ").Trim();
        }
        // Field/sentence boundaries keep siblings intact. A comma within 0,1 is
        // a decimal separator; it is never a delimiter and never treated as zero.
        public static string OmitZeroStatistics(string text)
        {
            if(string.IsNullOrWhiteSpace(text))return text;
            var lines=text.Replace("\r\n","\n").Split('\n').Select(line=> {
                if(string.IsNullOrWhiteSpace(line))return string.Empty;
                var fields=Regex.Split(line,@"(?<=;)\s*|(?<=\.)\s+(?=\p{L})|,\s+(?=\p{L}[^:,\n]{0,35}:)|\s*[·|]\s*");
                string visible=string.Join(" ",fields.Where(field=>!OnlyZeroNumbers(field)).Select(OmitRoundDurations).Where(field=>!string.IsNullOrWhiteSpace(field)&&!OnlyZeroNumbers(field)).Select(field=>field.Trim())).Trim();
                return visible.Length==0?null:visible;
            });
            return string.Join("\n",lines.Where(line=>line!=null));
        }
        static bool OnlyZeroNumbers(string field)
        {
            var numbers=Number.Matches(field);
            if(numbers.Count==0)return false;
            foreach(Match number in numbers)
                if(!double.TryParse(number.Value.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||value!=0)return false;
            return true;
        }
        public static bool ShouldShowDuration(string parameterKey,float seconds)=>
            !RoundEffectDuration.IsDurationParameter(parameterKey)||!RoundEffectDuration.IsRoundLong(seconds);
        public static string PrepareTemplate(TrickDefinition ability,string template)
        {
            if(ability==null||string.IsNullOrEmpty(template))return template;
            const string hidden="\ue000";
            string prepared=Regex.Replace(template,@"\{(?<key>[A-Za-z][A-Za-z0-9]*)(?::[^}]+)?\}",match=> {
                string key=match.Groups["key"].Value;
                if(!RoundEffectDuration.IsDurationParameter(key))return match.Value;
                // New and editor-authored templates may already have a duration before a
                // catalog formatter knows about their effect. Use it as the fallback.
                var authored = ability.Parameters?.FirstOrDefault(parameter => parameter != null && parameter.Key == key);
                float value = AbilityBalance.Value(ability, key, authored?.Value ?? float.NaN);
                return !ShouldShowDuration(key,value)?hidden:match.Value;
            });
            prepared=Regex.Replace(prepared,@"(?:\b(?:duraci[oó]n|duration)\s*:\s*|\b(?:durante|for|por)\s+)?"+hidden+@"\s*(?:segundos?\b|seconds?\b|s\b)?[.,]?",string.Empty,RegexOptions.IgnoreCase);
            return Regex.Replace(prepared,@"(^|\n)\s*[.;,]\s*","$1").Trim();
        }
        static string OmitRoundDurations(string field)
        {
            const string pattern=@"(?<lead>\b(?:duraci[oó]n|duration)\s*:\s*|\b(?:durante|for|por)\s+|(?<status>\b(?:stun|aturdimiento|invulnerabilidad|invulnerability|invisibilidad|invisibility|quemadura|burn|veneno|poison|enraizamiento|root|ralentizaci[oó]n|slow|confusi[oó]n|confusion))\s*:?\s*)(?<seconds>\d+(?:[.,]\d+)?)\s*(?:segundos?\b|seconds?\b|s\b)[.,]?";
            string result=Regex.Replace(field,pattern,match=> {
                string prefix=field.Substring(0,match.Index);
                if(Regex.IsMatch(prefix,@"\b(?:intervalo?|cooldown|reload|recarga|preparation|preparaci[oó]n|recovery|recuperaci[oó]n|cast|hold|travel|stationary|entry|exit|delay|demora|inicio)\s*:?\s*$",RegexOptions.IgnoreCase))return match.Value;
                if(!float.TryParse(match.Groups["seconds"].Value.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out float seconds)||(seconds!=0&&ShouldShowDuration("duration",seconds)))return match.Value;
                return match.Groups["status"].Value;
            },RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            result=Regex.Replace(result,@"\s+(?:y|and)\s*$","",RegexOptions.IgnoreCase).Trim();
            result=Regex.Replace(result,@"[ \t]{2,}"," ");
            return result.Trim();
        }
        // Projectile flight settings remain editable in the editor. They are
        // implementation details, separate from range/width/impact in the card.
        public static string WithoutTechnicalFlight(string text)
        {
            if(string.IsNullOrEmpty(text))return text;
            text=Regex.Replace(text,@"(?:\s+|^)(?:a|at)\s+\d+(?:[.,]\d+)?\s+(?:casillas/s|tiles/s)\b","",RegexOptions.IgnoreCase);
            var lines=text.Replace("\r\n","\n").Split('\n');
            return string.Join("\n",lines.Where(line=>!Regex.IsMatch(line,@"^(?:velocidad (?:de vuelo|del proyectil)|(?:projectile|flight) speed|castDuration|recoveryDuration)\s*:",RegexOptions.IgnoreCase)));
        }
        public static string Clean(string text)=>OmitZeroStatistics(WithoutTechnicalFlight(WithoutGeometry(WithoutNotes(text)))).Trim();
        public static string WithoutGeometry(string text)
        {
            if(string.IsNullOrEmpty(text))return text;
            // Geometry belongs to the editable board preview, never to player copy.
            text=Regex.Replace(text,@"(?im)^[ \t]*(?:[áa]rea(?: de (?:efecto|impacto|alcance|explosi[oó]n|super|b[aá]sicos?))?|(?:super |basic |impact |range |explosion )?area|anchura|width|note width)\s*:[^\n]*","");
            text=Regex.Replace(text,@"\b(?:en|in|within)\s+(?:un [aá]rea de\s+|an area of\s+)?\d+\s*[×x]\s*\d+\b",m=>m.Value.StartsWith("en",StringComparison.OrdinalIgnoreCase)?"en el área":"in the area",RegexOptions.IgnoreCase);
            text=Regex.Replace(text,@"\b\d+\s*[×x]\s*\d+\b",string.Empty,RegexOptions.IgnoreCase);
            text=Regex.Replace(text,@"\b(?:rombo de radio|diamond radius|radius-?)\s*\d+\b",string.Empty,RegexOptions.IgnoreCase);
            return text;
        }
    }
}
