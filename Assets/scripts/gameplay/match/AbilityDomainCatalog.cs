using System;
namespace MonsterPouch.Gameplay.Match
{
    // Explicit acquisition contracts. Parameters called range do not universally mean an AoE.
    // These previews describe possible cells, before occupancy, team, life and recipient limits.
    public static class AbilityDomainCatalog
    {
        public static bool HasEffectFootprint(string effect) => effect!="korran-raiz-de-piedra" &&
            effect!="drayven-juramento-de-skeldris" && effect!="protectora-del-mausoleo-ultima-inscripcion";
        public static bool TryTarget(string effect,UnitDefinition owner,Func<string,string,float,float> value,
            out AbilityAreaDefinition area,out string caption,bool red=false,bool upgraded=false)
        {
            area=null;caption=null;if(owner==null||effect==null)return false;
            int Range(string key,int fallback)=>(int)Math.Round(value(effect,key,fallback),MidpointRounding.AwayFromZero);
            AbilityAreaDefinition Square(int radius)=>CaelAreaGeometry.Range(null,radius);
            AbilityAreaDefinition Diamond(int radius)=>new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=radius};
            if(effect=="anuik-bounce") {area=Square(Range("bounceRange",3));caption="bounce / rebote desde el primer impacto";return true;}
            if(effect=="tauris-mark") {int depth=Math.Max(0,Math.Min(9,Range("range",5)));area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Cross,
                UpWidth=1,UpDepth=red?depth:0,DownWidth=1,DownDepth=red?0:depth};caption="mark · deployed forward column / marca · columna frontal desplegada";return true;}
            if(effect=="alvora-opening-confusion") {area=Diamond(Range("range",5));caption="opening enemy / rival inicial";return true;}
            if(effect!=(owner.BaseAbility?.EffectId??owner.BaseAbility?.Id))return false;
            switch(owner.Id) {
                case "cael":area=CaelAreaGeometry.Range(owner.BaseAbility.RangeArea,Range("range",3));caption="SUPER target range / alcance de objetivo del SÚPER";break;
                // Runtime guards use Chebyshev offsets, independent of the impact footprint.
                case "korran":case "golem-tectonico":case "serya":
                    area=Square(Range("range",1));caption="SUPER · square / cuadrado";break;
                case "zephalontropo":area=Square(Range("range",7));caption="SUPER · square / cuadrado";break;
                case "hymay":area=Square(Range("range",10));caption="pull / jalón";break;
                case "stein":area=Square(Range("range",10));caption="lightning / rayos";break;
                case "trimol":area=Square(Range("range",10));caption="special basic / básico especial";break;
                case "canonero-del-orvek":area=Diamond(Range("range",8));caption="bomb target / objetivo de bomba";break;
                case "drayven":area=Diamond(Math.Max(0,Range("range",3)+(upgraded?(int)Math.Round(value("drayven-escarcha-del-puerto","extraRange",1),MidpointRounding.AwayFromZero):0)));
                    caption="SUPER activation range before effect recipients / alcance de activación del SÚPER antes de receptores";break;
                case "sepora":case "protectora-del-mausoleo":
                    area=owner.BaseAbility.Area?.IsEdited==true?owner.BaseAbility.Area.Copy():Diamond(Range("range",owner.Id=="protectora-del-mausoleo"?4:owner.Id=="sepora"?6:3));
                    caption="SUPER · shared target/effect domain / dominio de objetivos y efecto";break;
                case "antidota":case "rosie":case "suki":case "titanica":case "arboreo":case "jazar":
                    area=Square(20);caption="whole board; recipient selection applies / tablero; se seleccionan receptores";break;
                case "aky":case "atong":case "atori":case "gochan":case "martio":case "palista":case "tauris":case "tokoro":case "tsu":case "alboguera":
                    area=owner.BasicRangeArea?.IsEdited==true?owner.BasicRangeArea.Copy():Square(owner.AttackRange);
                    caption="basic target / objetivo del básico";break;
                // No enemy acquisition radius: activation, spawning or support begins on self.
                case "anuik":case "blotan":case "bugaloo":case "bugui":case "flo":
                case "kayon":case "kazuru":case "pokrak":case "alveyr":
                    area=Square(0);caption="self activation / activación propia";break;
                case "popow":area=Square(20);caption="dash target; path is separate / objetivo de salto; recorrido separado";break;
                // Veldor uses forward seed-search lanes, already rendered as its effect domain.
                case "guarda-veterano":case "maestro-de-las-mareas":return false;
                default:return false;
            }
            return true;
        }
    }
}
