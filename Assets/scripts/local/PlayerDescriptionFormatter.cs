using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    internal readonly struct PlayerDescriptionPart
    {
        internal readonly string Text;internal readonly RuleEffectId? Effect;
        internal PlayerDescriptionPart(string text,RuleEffectId? effect=null){Text=text;Effect=effect;}
    }
    public sealed class PlayerDescriptionContent
    {
        internal readonly PlayerDescriptionPart[] Parts;
        public string Plain {get;}
        internal PlayerDescriptionContent(PlayerDescriptionPart[] parts){Parts=parts;Plain=string.Concat(parts.Select(p=>p.Text));}
    }
    // One lexical pass, in authored order. Never sorts sentences or payloads.
    public static class PlayerDescriptionFormatter
    {
        static readonly Dictionary<string,RuleEffectId> Terms=BuildTerms();
        static Dictionary<string,RuleEffectId> BuildTerms()
        {
            var result=new Dictionary<string,RuleEffectId>(StringComparer.OrdinalIgnoreCase);
            foreach(var effect in EffectCatalog.All){result[effect.Spanish]=effect.Id;result[effect.English]=effect.Id;}
            Add(result,RuleEffectId.Heal,"cura|curación|curacion|curarse|curan|healing|heals|heal|healed");
            Add(result,RuleEffectId.JumpCells,"salto|jump");
            Add(result,RuleEffectId.DamageAdd,"daño incrementado|danio incrementado");
            Add(result,RuleEffectId.Regeneration,"regeneracion|regeneración");
            Add(result,RuleEffectId.ReductionShield,"escudo|escudos|shield|shields|escudo reductor|damage reduction");
            Add(result,RuleEffectId.AbsorptionShield,"escudo de absorcion|escudo de absorción|absorption shield");
            Add(result,RuleEffectId.Invulnerable,"invulnerable|invulnerabilidad|invulnerability");
            Add(result,RuleEffectId.Totem,"totem|tótem");
            Add(result,RuleEffectId.Burn,"queman|quema|quemaduras|quemado|quemados|burns|burning");
            Add(result,RuleEffectId.Poison,"veneno|envenenamiento|envenena|envenenan|poisons|poison");
            Add(result,RuleEffectId.Enrage,"enfado|enfados|haste");
            Add(result,RuleEffectId.RootVines,"raíces|raices|enraizamiento|enraiza|enraizan|enraizados|roots|rooted|root");
            Add(result,RuleEffectId.RootGum,"inmovilización|inmovilizacion|inmovilizados|immobilized|immobilization");
            Add(result,RuleEffectId.Stun,"aturdimiento|aturde|aturden|aturdido|aturdida|stuns|stunned");
            Add(result,RuleEffectId.Triumph,"alarde|alardeo|triunfo|triunfos");
            Add(result,RuleEffectId.Slow,"ralentizacion|realentizacion|ralentiza|ralentizan|slows");
            Add(result,RuleEffectId.VulnerabilityPercent,"vulnerabilidad|vulnerable");
            Add(result,RuleEffectId.WeaknessPercent,"debilitación|debilitacion|debilidad|debilita|debilitan|weakness|weakens");
            Add(result,RuleEffectId.RootGum,"immobilizes");
            Add(result,RuleEffectId.ShieldBreakerAdd,"rompehielos|shield breaker");
            Add(result,RuleEffectId.EnergyDrain,"disipacion|disipación|drain");
            Add(result,RuleEffectId.Recharge,"recarga|recharge");
            Add(result,RuleEffectId.Clone,"clonacion|clonación|clone|cloning");
            Add(result,RuleEffectId.Invisible,"invisible|invisibilidad|invisibility");
            Add(result,RuleEffectId.Taunt,"provocacion|provoca|provocan|taunts");
            Add(result,RuleEffectId.Pull,"jalon|jalón|pulls");
            Add(result,RuleEffectId.Push,"empuja|empujan|pushes");
            Add(result,RuleEffectId.Confusion,"confusion|confusión");
            Add(result,RuleEffectId.ReflectMirror,"reflejación espejo|reflejacion espejo|mirror reflection");
            Add(result,RuleEffectId.ReflectJoint,"reflejación conjunta|reflejacion conjunta|joint reflection");
            Add(result,RuleEffectId.ReflectConcentrated,"reflejación concentrada|reflejacion concentrada|concentrated reflection");
            Add(result,RuleEffectId.JumpCells,"salta|saltan|saltar|saltando|jumps|jumping");
            Add(result,RuleEffectId.Slow,"ralentizando|ralentizado|ralentizada|ralentizados|ralentizadas|slowing|slowed");
            Add(result,RuleEffectId.RootVines,"rooting");
            Add(result,RuleEffectId.RootGum,"inmoviliza|inmovilizan|inmovilizado|inmovilizada|immobilizing");
            Add(result,RuleEffectId.Stun,"aturdiendo|aturdidos|aturdidas|stunning");
            Add(result,RuleEffectId.Absorb,"absorbe|absorben|absorber|absorbs|absorb|absorbing");
            Add(result,RuleEffectId.Curse,"maldice|maldicen|curses|cursed");
            Add(result,RuleEffectId.Poison,"envenenando|poisoning|poisoned");
            Add(result,RuleEffectId.WeaknessPercent,"debilitando|weaken|weakening|weakened");
            return result;
        }
        static void Add(Dictionary<string,RuleEffectId> terms,RuleEffectId effect,string aliases)
        {foreach(string term in aliases.Split('|'))terms[term]=effect;}
        internal const string UnitReference="\ue001player-unit\ue002";
        internal static string FormatTemplate(TrickDefinition ability,UnitDefinition owner,string template,bool spanish=true)
            =>AbilityBalance.FormatDescription(ability,owner,(template??string.Empty).Replace("{unit}",UnitReference),spanish);
        static readonly Regex Tokens=new Regex(@"(?<![\p{L}\d])(?:"+Regex.Escape(UnitReference)+@"|S[ÚU]PER|PASIVA|PASSIVE|"+
            string.Join("|",Terms.Keys.OrderByDescending(k=>k.Length).Select(Regex.Escape))+@")(?![\p{L}\d])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        public static PlayerDescriptionContent Content(string source,UnitDefinition owner=null,bool spanish=true)
        {
            source=Regex.Replace(source??string.Empty,@"(\d+(?:[.,]\d+)?)\s*/\s*s\b",spanish?"$1 por segundo":"$1 per second",RegexOptions.IgnoreCase);
            var parts=new List<PlayerDescriptionPart>();int cursor=0;
            foreach(Match match in Tokens.Matches(source))
            {
                if(match.Index>cursor)parts.Add(new PlayerDescriptionPart(source.Substring(cursor,match.Index-cursor)));
                string token=match.Value;string upper=token.ToUpperInvariant();
                if(token==UnitReference)parts.Add(new PlayerDescriptionPart(!string.IsNullOrWhiteSpace(owner?.DisplayName)?owner.DisplayName:spanish?"el personaje":"the character"));
                else if(upper=="SUPER"||upper=="SÚPER"||upper=="PASIVA"||upper=="PASSIVE")
                {
                    var passive=owner?.PassiveAbility;
                    bool hasPassive=passive!=null&&!string.IsNullOrWhiteSpace(passive.EffectId??passive.Id);
                    var ability=upper.StartsWith("P",StringComparison.Ordinal)?(hasPassive?passive:owner?.BaseAbility):owner?.BaseAbility??(hasPassive?passive:null);
                    // Names are plain parts. They are never classified as effects after insertion.
                    parts.Add(new PlayerDescriptionPart(ability==null?token:GameText.AbilityName(ability,spanish)));
                }
                else if(Terms.TryGetValue(token,out var effect))parts.Add(new PlayerDescriptionPart(upper,effect));
                else parts.Add(new PlayerDescriptionPart(token));
                cursor=match.Index+match.Length;
            }
            if(cursor<source.Length)parts.Add(new PlayerDescriptionPart(source.Substring(cursor)));
            return new PlayerDescriptionContent(parts.ToArray());
        }
        public static string Plain(string source,UnitDefinition owner=null,bool spanish=true)=>Content(source,owner,spanish).Plain;
        static string Escape(string text)=>text.Replace("<","‹").Replace(">","›");
        public static string Rich(PlayerDescriptionContent content,Color background)
        {
            if(content==null)return string.Empty;
            var rich=new StringBuilder();
            foreach(var part in content.Parts)
            {
                if(part.Effect.HasValue)rich.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(EffectColor(part.Effect.Value,background))).Append('>');
                rich.Append(Escape(part.Text));
                if(part.Effect.HasValue)rich.Append("</color>");
            }
            return rich.ToString();
        }
        // This overload accepts source text without editable references. Owned player
        // descriptions pass Content explicitly so rendering cannot classify words twice.
        public static string Rich(string source,Color background)=>Rich(Content(source),background);
        public static void Set(Text target,PlayerDescriptionContent content,Color background)
        {target.supportRichText=true;target.text=Rich(content,background);}
        public static void Set(Text target,string source,Color background)=>Set(target,Content(source),background);
        public static string WithoutMarkup(string rich)=>Regex.Replace(rich??string.Empty,@"</?color(?:=#[0-9a-fA-F]{6,8})?>",string.Empty);
        static float Channel(float v)=>v<=.04045f?v/12.92f:Mathf.Pow((v+.055f)/1.055f,2.4f);
        static float Luminance(Color c)=>.2126f*Channel(c.r)+.7152f*Channel(c.g)+.0722f*Channel(c.b);
        public static float Contrast(Color a,Color b)
        {float x=Luminance(a),y=Luminance(b);return (Mathf.Max(x,y)+.05f)/(Mathf.Min(x,y)+.05f);}
        public static Color EffectColor(RuleEffectId effect,Color background)
        {
            var icon=RuleEffectHudIcons.Tint(effect);
            if(Contrast(icon,background)>=4.6f)return icon;
            var end=Contrast(Color.black,background)>Contrast(Color.white,background)?Color.black:Color.white;
            for(int i=1;i<=100;i++){var color=Color.Lerp(icon,end,i/100f);if(Contrast(color,background)>=4.6f)return color;}
            return end;
        }
    }
}
