// Generated from the staging backend's actual schema3 read, synthetic only.
namespace MonsterPouch.Tests
{
    internal static class OnlineCanonicalEnrollmentFixtures
    {
        internal const string Fresh = @"{""schema"":3,""userId"":""ugs:New1"",""catalogueSha256"":""bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399"",""revision"":1,""trophies"":0,""highestTrophies"":0,""earthkens"":0,""sunkens"":0,""earnedSaturnkens"":0,""inventory"":{""characterIds"":[""arboreo"",""cael"",""guarda-veterano""],""abilityAccess"":{""unrestricted"":false,""entries"":[{""characterId"":""arboreo"",""abilityIds"":[""arboreo-bosque-cerrado"",""arboreo-corazon-ancestral"",""arboreo-corteza-renovada""]},{""characterId"":""cael"",""abilityIds"":[""cael-hojas-tenaces"",""cael-mandato-de-raiz-madre"",""cael-savia-dorada""]},{""characterId"":""guarda-veterano"",""abilityIds"":[""guarda-veterano-corteza-compartida"",""guarda-veterano-vinculo-profundo"",""guarda-veterano-zarza-despierta""]}]}},""progress"":{""level"":1,""experience"":0,""unlocks"":[],""completedMatches"":[]},""selectedLoadout"":{""sourceRevision"":0,""selection"":{""monsterId"":""cael"",""whelpIds"":[""arboreo"",""guarda-veterano""],""catalogueSha256"":""bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399""}},""origin"":{""schema"":1,""source"":""server-created"",""requestId"":""enrollment_request_0001"",""starterId"":""cael"",""policyId"":""starter:v3-naturalis"",""catalogueSha256"":""bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399"",""createdAt"":100000},""receipt"":null}";
        internal const string Advanced = @"{""schema"":3,""userId"":""ugs:New1"",""catalogueSha256"":""bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399"",""revision"":2,""trophies"":30,""highestTrophies"":30,""earthkens"":20,""sunkens"":20,""earnedSaturnkens"":0,""inventory"":{""characterIds"":[""arboreo"",""cael"",""guarda-veterano""],""abilityAccess"":{""unrestricted"":false,""entries"":[{""characterId"":""arboreo"",""abilityIds"":[""arboreo-bosque-cerrado"",""arboreo-corazon-ancestral"",""arboreo-corteza-renovada""]},{""characterId"":""cael"",""abilityIds"":[""cael-hojas-tenaces"",""cael-mandato-de-raiz-madre"",""cael-savia-dorada""]},{""characterId"":""guarda-veterano"",""abilityIds"":[""guarda-veterano-corteza-compartida"",""guarda-veterano-vinculo-profundo"",""guarda-veterano-zarza-despierta""]}]}},""progress"":{""level"":1,""experience"":0,""unlocks"":[],""completedMatches"":[]},""selectedLoadout"":{""sourceRevision"":0,""selection"":{""monsterId"":""cael"",""whelpIds"":[""arboreo"",""guarda-veterano""],""catalogueSha256"":""bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399""}},""origin"":{""schema"":1,""source"":""server-created"",""requestId"":""enrollment_request_0001"",""starterId"":""cael"",""policyId"":""starter:v3-naturalis"",""catalogueSha256"":""bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399"",""createdAt"":100000},""receipt"":null}";
        internal static MonsterPouch.Local.OnlineCanonicalCatalogue Catalogue() => new MonsterPouch.Local.OnlineCanonicalCatalogue("bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399", new[] {
            new MonsterPouch.Local.OnlineCanonicalUnit("aky", false, new[] { "aky-drain-heal", "aky-opening-flight", "aky-sweep" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("alboguera", false, new[] { "alboguera-armonia-protectora", "alboguera-final-sostenido", "alboguera-tempo-vivo" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("alveyr", true, new[] { "alveyr-circulo-de-calma", "alveyr-paso-de-nube", "alveyr-viento-disciplinado" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("antidota", false, new[] { "antidota-ciclo-fertil", "antidota-floracion", "antidota-raiz-nutritiva" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("anuik", true, new[] { "anuik-bounce", "anuik-revive-impact", "anuik-second-revive" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("arboreo", false, new[] { "arboreo-bosque-cerrado", "arboreo-corazon-ancestral", "arboreo-corteza-renovada" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("atong", false, new[] { "atong-always-critical", "atong-control-immunity", "atong-critical-damage" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("atori", false, new[] { "atori-hard-head", "atori-hunt-speed", "atori-kill-heal" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("blotan", false, new[] { "blotan-fast-income", "blotan-health", "blotan-steal" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("bugaloo", true, new[] { "bugaloo-healing", "bugaloo-protection", "bugaloo-revenge" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("bugui", false, new[] { "bugui-kill-power", "bugui-unlimited-range", "bugui-unlimited-stacks" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("cael", true, new[] { "cael-hojas-tenaces", "cael-mandato-de-raiz-madre", "cael-savia-dorada" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("canonero-del-orvek", false, new[] { "canonero-del-orvek-ascuas-persistentes", "canonero-del-orvek-carga-fundida", "canonero-del-orvek-horno-abierto" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("dagata", false, new[] { "dagata-caza-de-brasas", "dagata-hoja-oculta", "dagata-humo-protector" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("drayven", true, new[] { "drayven-escarcha-del-puerto", "drayven-juramento-de-skeldris", "drayven-mar-obediente" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("flo", false, new[] { "flo-flower-heal", "flo-flower-invulnerability", "flo-full-energy" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("gochan", false, new[] { "gochan-anti-heal", "gochan-burn", "gochan-expanded-seal" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("golem-tectonico", false, new[] { "golem-tectonico-amparo", "golem-tectonico-escudo-reforzado", "golem-tectonico-relevo-de-guardia" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("guarda-veterano", false, new[] { "guarda-veterano-corteza-compartida", "guarda-veterano-vinculo-profundo", "guarda-veterano-zarza-despierta" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("hymay", false, new[] { "hymay-backstep", "hymay-focus", "hymay-weakness" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("jabalinero", false, new[] { "jabalinero-cienaga-cerrada", "jabalinero-red-lastrada", "jabalinero-veneno-maduro" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("jazar", false, new[] { "jazar-cross", "jazar-front-row", "jazar-intense-radiation" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("kayon", false, new[] { "kayon-double-summon", "kayon-dummy-health", "kayon-dummy-legacy" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("kazuru", true, new[] { "kazuru-last-halo", "kazuru-renewal", "kazuru-ring-throw" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("korran", true, new[] { "korran-el-hogar-resiste", "korran-mandato-firme", "korran-raiz-de-piedra" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("la-minera", false, new[] { "la-minera-derrumbe", "la-minera-recuperacion-de-veta", "la-minera-veta-expuesta" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("legionario", false, new[] { "legionario-acero-vivo", "legionario-fuego-interior", "legionario-segunda-marcha" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("maestro-de-las-mareas", false, new[] { "maestro-de-las-mareas-luz-sobre-el-agua", "maestro-de-las-mareas-manto-lunar", "maestro-de-las-mareas-marea-compartida" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("martio", false, new[] { "martio-explosion", "martio-moons", "martio-piercing" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("palista", false, new[] { "palista-aire-cortante", "palista-palma-firme", "palista-paso-ligero" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("pokrak", false, new[] { "pokrak-long-bubbles", "pokrak-strong-bubbles", "pokrak-wide-bubbles" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("popow", true, new[] { "popow-dash-charge", "popow-dash-stun", "popow-sweep" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("protectora-del-mausoleo", false, new[] { "protectora-del-mausoleo-memoria-compartida", "protectora-del-mausoleo-nombre-protegido", "protectora-del-mausoleo-ultima-inscripcion" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("rosie", false, new[] { "rosie-control-immunity", "rosie-haste", "rosie-shield" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("sepora", true, new[] { "sepora-kill-power", "sepora-multishot", "sepora-stealth" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("serya", true, new[] { "serya-combustion", "serya-conquista", "serya-frente-abrasador" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("stein", false, new[] { "stein-energy-gift", "stein-long-stun", "stein-triple" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("suki", false, new[] { "suki-extra-shield", "suki-opening-shield", "suki-shield-energy" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("tauris", true, new[] { "tauris-hunger", "tauris-mark", "tauris-sweep" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("titanica", false, new[] { "titanica-ancla-profunda", "titanica-frente-helado", "titanica-hielo-grueso" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("tokoro", false, new[] { "tokoro-ice-cream", "tokoro-sleep", "tokoro-stun-heal" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("trimol", false, new[] { "trimol-brutal-boulder", "trimol-infinite-boulder", "trimol-opening-boulder" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("tsu", false, new[] { "tsu-chocolate", "tsu-colored-gum", "tsu-death-trap" }),
            new MonsterPouch.Local.OnlineCanonicalUnit("zephalontropo", false, new[] { "zephalontropo-camara-de-precision", "zephalontropo-carga-expandida", "zephalontropo-onda-de-choque" })
        });
    }
}
