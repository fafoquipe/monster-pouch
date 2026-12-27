using System;
using System.Collections.Generic;
using System.Globalization;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    [Serializable] public sealed class AbilityUiEntry
    {
        public string key,resource,spriteName,titleEs,titleEn,descriptionEs,descriptionEn;
    }
    [Serializable] public sealed class AbilityUiManifest { public AbilityUiEntry[] entries; }
    // Presentation catalog only. Stable effect IDs and resolved parameters remain owned by combat.
    public static class AbilityUiCatalog
    {
        static readonly Dictionary<string,AbilityUiEntry> Entries=new Dictionary<string,AbilityUiEntry>(StringComparer.Ordinal);
        static readonly Dictionary<string,Sprite> Sprites=new Dictionary<string,Sprite>(StringComparer.Ordinal);
        static bool loaded;
        static void Load()
        {
            if(loaded)return;loaded=true;
            var source=Resources.Load<TextAsset>("MonsterPouch/UI/AbilityArt/catalog");
            var manifest=source!=null?JsonUtility.FromJson<AbilityUiManifest>(source.text):null;
            if(manifest?.entries==null)return;
            foreach(var entry in manifest.entries)
                if(entry!=null&&!string.IsNullOrEmpty(entry.key))Entries[entry.key]=entry;
        }
        public static bool Contains(string key){Load();return key!=null&&Entries.ContainsKey(key);}
        public static bool HasDescription(string key)
        {Load();return key!=null&&Entries.TryGetValue(key,out var e)&&!string.IsNullOrWhiteSpace(e.descriptionEs)&&!string.IsNullOrWhiteSpace(e.descriptionEn);}
        public static bool HasManaCost(string key,bool spanish)
        {Load();return key!=null&&Entries.TryGetValue(key,out var e)&&(spanish?e.descriptionEs:e.descriptionEn)?.Contains("{manaCost}")==true;}
        public static string Title(string key,bool spanish)
        {Load();return key!=null&&Entries.TryGetValue(key,out var entry)?(spanish?entry.titleEs:entry.titleEn):null;}
        static readonly Dictionary<string,string> ArtworkAliases=new Dictionary<string,string>(StringComparer.Ordinal) {
            ["wudo-wooden-dolls"]="kayon-summon",["wudo-extra-dolls"]="kayon-double-summon",["wudo-reinforced-dolls"]="kayon-dummy-health",["wudo-doll-legacy"]="kayon-dummy-legacy",
            ["jazzy-toxic-barrel"]="jazar-radiation",["jazzy-potent-slow"]="jazar-intense-radiation",["jazzy-wide-barrels"]="jazar-cross",["jazzy-extra-barrels"]="jazar-front-row",
            ["alvora-resounding-note"]="alboguera-compas-ascendente",
            ["alvora-triple-notes"]="alboguera-armonia-protectora",
            ["alvora-reviving-notes"]="alboguera-tempo-vivo",
            ["alvora-opening-confusion"]="alboguera-final-sostenido",
            ["hymal-stunning-pull"]="hymay-pull",["hymal-cross-focus"]="hymay-focus",["hymal-withering-pull"]="hymay-weakness",["hymal-long-backstep"]="hymay-backstep",
            ["tina-periodic-guard"]="titanica-hielo-firme",
            ["tina-frost-charge"]="titanica-ancla-glacial",
            ["tina-lethal-charge"]="titanica-hielo-grueso",
            ["tina-frost-impact"]="titanica-ancla-profunda",
            ["tina-victory-recharge"]="titanica-frente-helado",
            ["tamar-pushing-tide"]="maestro-de-las-mareas-oleaje",
            ["tamar-widening-tide"]="maestro-de-las-mareas-luz-sobre-el-agua",
            ["tamar-crushing-tide"]="maestro-de-las-mareas-manto-lunar",
            ["tamar-slowing-tide"]="maestro-de-las-mareas-marea-compartida",
            ["gochar-explosive-leaf"]="gochan-seal-burst",["gochar-expanded-leaf"]="gochan-expanded-seal",
            ["veldor-stillness"]="guarda-veterano-dialogo-con-la-raiz",
            ["veldor-rooting-seeds"]="guarda-veterano-liana-vinculante",
            ["veldor-harmful-seeds"]="guarda-veterano-vinculo-profundo",
            ["veldor-lasting-roots"]="guarda-veterano-corteza-compartida",
            ["veldor-broad-sowing"]="guarda-veterano-zarza-despierta",
            ["brol-tree"]="arboreo-abrazo-del-bosque",["brol-decoy"]="arboreo-raices-profundas",["brol-tree-burst"]="arboreo-corteza-renovada",["brol-root-pull"]="arboreo-bosque-cerrado",["brol-death-grove"]="arboreo-corazon-ancestral",
            ["floru-daisy"]="flo-flower",["floru-expanded-daisy"]="flo-full-energy",
            ["nidra-healing-petal"]="antidota-brote-vital",
            ["nidra-cleansing-petal"]="antidota-raiz-nutritiva",
            ["nidra-poisoned-petal"]="antidota-ciclo-fertil",
            ["nidra-recharging-petal"]="antidota-floracion",
            ["palko-whirling-burst"]="palista-golpe-de-vendaval",
            ["palko-rising-momentum"]="palista-palma-firme",
            ["palko-longer-burst"]="palista-paso-ligero",
            ["palko-shieldbreaker"]="palista-aire-cortante",
            ["akryn-draining-spin"]="aky-energy-drain",
            ["akryn-vital-drain"]="aky-drain-heal",
            ["akryn-emergency-veil"]="aky-sweep",
            ["baltrik-opening-rage"]="atori-hunt",
            ["baltrik-stunning-headbutt"]="atori-hunt",
            ["baltrik-opening-shield"]="atori-hard-head",
            ["baltrik-hunters-fury"]="atori-hunt-speed",
            ["baltrik-haste-chase"]="atori-kill-heal",
            ["blotun-moonken-generation"]="blotan-income",
            ["blotun-faster-income"]="blotan-fast-income",
            ["blotun-vanishing-escape"]="blotan-health",
            ["blotun-coin-heist"]="blotan-steal",
            ["robtron-alternating-critical"]="atong-critical",
            ["robtron-critical-force"]="atong-critical-damage",
            ["robtron-perfect-strike"]="atong-always-critical",
            ["robtron-unshakable"]="atong-control-immunity",
            ["pinny-landed-escalation"]="bugui-rhythm",
            ["pinny-extended-reach"]="bugui-unlimited-range",
            ["pinny-peak-momentum"]="bugui-unlimited-stacks",
            ["pinny-shieldbreaker"]="bugui-kill-power",
            ["rosie-healing-bloom"]="rosie-healing-rose",["rosie-swift-bloom"]="rosie-haste",["rosie-steadfast-bloom"]="rosie-shield",["rosie-wider-bloom"]="rosie-control-immunity",
            ["stenko-chain-lightning"]="stein-stun",["stenko-more-targets"]="stein-long-stun",["stenko-longer-stun"]="stein-triple",["stenko-shared-recharge"]="stein-energy-gift",
            ["suka-absorption-shield"]="suki-fish-shield",["suka-shield-recharge"]="suki-shield-energy",["suka-shield-burst"]="suki-opening-shield",["suka-opening-shield"]="suki-extra-shield"
        };
        static Sprite OriginalArtwork(string key)=>key!=null&&ArtworkAliases.TryGetValue(key,out var original)?AbilityArtwork.GetCatalog(original):null;
        public static Sprite Get(string key)=>SkillArtworkSlots.Get(key)??GetLegacy(key);
        internal static Sprite GetLegacy(string key)=>UiSpriteReferences.GetLegacy(key)??GetCatalog(key);
        internal static Sprite GetCatalog(string key)
        {
            Load();if(key==null||!Entries.TryGetValue(key,out var entry)||string.IsNullOrEmpty(entry.resource))return OriginalArtwork(key);
            if(Sprites.TryGetValue(key,out var sprite)&&sprite!=null)return sprite;
            if(string.IsNullOrEmpty(entry.spriteName))sprite=Resources.Load<Sprite>(entry.resource);
            else foreach(var candidate in Resources.LoadAll<Sprite>(entry.resource))
                if(candidate.name==entry.spriteName){sprite=candidate;break;}
            if(sprite!=null)Sprites[key]=sprite;return sprite;
        }
        public static bool TryDescription(TrickDefinition effect,UnitDefinition owner,bool spanish,out string text)
        {
            Load();text=null;var key=effect?.EffectId??effect?.Id;
            if(key==null||!Entries.TryGetValue(key,out var entry))return false;
            var template=spanish?entry.descriptionEs:entry.descriptionEn;
            if(string.IsNullOrWhiteSpace(template))return false;
            text=FormatTemplate(effect,owner,template,spanish);return true;
        }
        public static bool TryBasicDescription(string key,MonsterPouch.Gameplay.Units.UnitStats stats,bool spanish,out string text)
        {
            Load();text=null;
            if(!Entries.TryGetValue(key,out var entry))return false;
            string template=spanish?entry.descriptionEs:entry.descriptionEn;
            if(string.IsNullOrWhiteSpace(template))return false;
            text=template.Replace("{basicDamage}",stats.Attack.ToString(CultureInfo.InvariantCulture))
                .Replace("{basicRange}",stats.AttackRange.ToString(CultureInfo.InvariantCulture))
                .Replace("{basicInterval}",stats.AttackInterval.ToString("0.##",CultureInfo.InvariantCulture));
            return true;
        }
        public static string FormatTemplate(TrickDefinition effect,UnitDefinition owner,string template,bool spanish)
        {
            // Fractions and upgrade comparisons share the core's resolved formatter.
            return PlayerDescriptionFormatter.FormatTemplate(effect,owner,PlayerFacingDescription.PrepareTemplate(effect,template),spanish);
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache(){loaded=false;Entries.Clear();Sprites.Clear();}
    }
}
