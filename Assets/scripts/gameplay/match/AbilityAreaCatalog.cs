using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    // An explicit allow-list. A range/radius parameter alone does NOT imply an area attack.
    public static class AbilityAreaCatalog
    {
        static readonly HashSet<string> Effects = new HashSet<string>(StringComparer.Ordinal) {
            "popow-sweep", "tina-frost-impact", "tamar-pushing-tide", "tamar-widening-tide", "sepora-storm", "pokrak-expanded-bubbles", "pokrak-pulse-bubbles", "veldor-rooting-seeds", "palko-whirling-burst", "akryn-draining-spin", "blotun-vanishing-escape", "stenko-shared-recharge", "suka-shield-burst", "kazuru-rising-rings", "pokrak-bubbles", "pokrak-wide-bubbles", "bugaloo-reflect", "bugaloo-revenge",
            JazzyReworkDefinition.Main,JazzyReworkDefinition.Expanded,WudoReworkDefinition.Legacy,HymalReworkDefinition.Focus, "anuik-revive-impact", GocharReworkDefinition.Main, GocharReworkDefinition.Expanded, "gochan-seal-burst", "gochan-expanded-seal", "jazar-cross",
            "sepora-stealth", "flo-flower", FloruReworkDefinition.Main, FloruReworkDefinition.Expanded, "kayon-dummy-legacy", "hymay-focus", "tokoro-ice-cream", "tsu-gum-cross",
            "martio-explosion", "cael-torbellino-de-hojas", "arboreo-abrazo-del-bosque",
            BrolReworkDefinition.Burst,BrolReworkDefinition.Pull,"arboreo-corazon-ancestral", "alboguera-compas-ascendente", "alboguera-afinacion",
            "alveyr-escudo-de-los-vientos", "cael-savia-dorada", "alveyr-circulo-de-calma", "zephalontropo-camara-de-precision", "serya-avance-de-la-llama",
            "canonero-del-orvek-bomba-de-crater", "canonero-del-orvek-horno-abierto", "golem-tectonico-guardia-de-piedra", "golem-tectonico-amparo", "la-minera-derrumbe", "korran-bastion-imperial", "korran-raiz-de-piedra",
            "drayven-marea-del-norte", "drayven-mar-obediente", "drayven-juramento-de-skeldris", "titanica-frente-helado", "maestro-de-las-mareas-manto-lunar",
            "protectora-del-mausoleo-sello-ancestral", "protectora-del-mausoleo-ultima-inscripcion"
        };
        public static IEnumerable<string> EffectIds => Effects.OrderBy(e => e, StringComparer.Ordinal);
        public static bool Supports(string effect) => effect != null && Effects.Contains(effect);
        public static bool IsOriginalGeometryParameter(string effect,string key) => Supports(effect) &&
            ((key=="propagationWidth"&&effect==CaelAreaGeometry.Main) || (key=="extraPropagationWidth"&&effect==CaelAreaGeometry.Expanded) || (key=="sideCells"&&effect=="popow-sweep") || key=="radius" || (key=="range"&&(effect=="sepora-storm"||effect=="protectora-del-mausoleo-sello-ancestral")) || (key=="width" && (effect=="veldor-rooting-seeds" || effect=="akryn-draining-spin" || effect=="blotun-vanishing-escape" || effect=="kazuru-rising-rings" || effect=="pokrak-bubbles" || effect=="hymay-focus")) ||
             (key=="height" && effect=="hymay-focus") || (key=="extension" && effect=="pokrak-wide-bubbles"));
        public static bool ImpactOrigin(string effect) => effect==JazzyReworkDefinition.Main || effect==JazzyReworkDefinition.Expanded || effect=="tina-frost-impact" || effect==GocharReworkDefinition.Main || effect==GocharReworkDefinition.Expanded || effect == "tsu-gum-cross" || effect == "gochan-seal-burst" || effect == "gochan-expanded-seal" ||
            effect == "jazar-cross" || effect == "martio-explosion" || effect == CaelAreaGeometry.Main || effect == CaelAreaGeometry.Expanded ||
            effect == "alboguera-compas-ascendente" || effect == "zephalontropo-esfera-comprimida" ||
            effect == "canonero-del-orvek-bomba-de-crater" || effect == "canonero-del-orvek-horno-abierto" ||
            effect == "zephalontropo-camara-de-precision" || effect == "suka-shield-burst" ||
            effect == BrolReworkDefinition.Burst || effect == BrolReworkDefinition.Pull ||
            effect == FloruReworkDefinition.Main || effect == FloruReworkDefinition.Expanded || effect == WudoReworkDefinition.Legacy ||
            effect == "drayven-mar-obediente" || effect == "la-minera-derrumbe" || effect=="protectora-del-mausoleo-ultima-inscripcion";
        public static bool SeparatePrimary(string effect) => effect == "gochan-expanded-seal" || effect == "jazar-cross" ||
            effect == "martio-explosion" || effect == "serya-avance-de-la-llama" || effect == "zephalontropo-esfera-comprimida" ||
            effect == "arboreo-corazon-ancestral" ||
            effect == "titanica-frente-helado";
        public static bool ExcludesCenter(string effect) => effect == "martio-explosion" ||
            effect == "alboguera-afinacion" ||
            effect == "arboreo-corazon-ancestral" || effect == "tokoro-ice-cream";

        // Original geometry for the inspector; Veldor also shares these potential search lanes with combat.
        // The exact stored values are read, including absent values and each historical rounding rule.
        public static AbilityAreaCell[] OriginalPreview(string effect, Func<string,string,float,float> value,
            Func<string,bool> owns, int originX, int originY, bool red = false)
        {
            var cells = new List<AbilityAreaCell>();
            int width = BoardManager.Width, height = BoardManager.Height;
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                int dx = x - originX, dy = y - originY;
                bool contains;
                if(effect==CaelAreaGeometry.Main || effect==CaelAreaGeometry.Expanded) {
                    var area=CaelAreaGeometry.Propagation(null,null,(int)Math.Round(value(CaelAreaGeometry.Main,"propagationWidth",3),MidpointRounding.AwayFromZero),
                        (int)Math.Round(value(CaelAreaGeometry.Expanded,"extraPropagationWidth",2),MidpointRounding.AwayFromZero),effect==CaelAreaGeometry.Expanded || owns(CaelAreaGeometry.Expanded));
                    contains=AbilityAreaResolver.Contains(area,dx,dy);
                }
                else if(effect=="drayven-marea-del-norte")contains=Math.Abs(dx)+Math.Abs(dy)<=Math.Max(0,(int)Math.Round(value(effect,"range",3)+
                    (owns("drayven-escarcha-del-puerto")?value("drayven-escarcha-del-puerto","extraRange",1):0),MidpointRounding.AwayFromZero));
                else if(effect=="canonero-del-orvek-bomba-de-crater"||effect=="golem-tectonico-guardia-de-piedra"||effect=="zephalontropo-camara-de-precision"||effect=="drayven-mar-obediente") {
                    string key=effect=="drayven-mar-obediente"?"explosionWidth":"width";
                    var area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=(int)Math.Round(value(effect,key,3),MidpointRounding.AwayFromZero)};
                    contains=AbilityAreaResolver.Contains(area,dx,dy);
                }
                else if(effect==HymalReworkDefinition.Focus)contains=false; // Runtime Original passes an empty footprint.
                else if(effect==WudoReworkDefinition.Legacy)contains=Math.Max(Math.Abs(dx),Math.Abs(dy))<=2;
                else if(effect==FloruReworkDefinition.Main||effect==FloruReworkDefinition.Expanded)contains=Math.Abs(dx)+Math.Abs(dy)<=(effect==FloruReworkDefinition.Expanded?4:2);
                else if(effect==JazzyReworkDefinition.Main||effect==JazzyReworkDefinition.Expanded)contains=Math.Max(Math.Abs(dx),Math.Abs(dy))<=1;
                else if(effect==GocharReworkDefinition.Main||effect==GocharReworkDefinition.Expanded)contains=Math.Max(Math.Abs(dx),Math.Abs(dy))<=1;
                else if(effect==BrolReworkDefinition.Burst)contains=Math.Max(Math.Abs(dx),Math.Abs(dy))<=1;
                else if(effect==BrolReworkDefinition.Pull)contains=Math.Abs(dx)+Math.Abs(dy)<=4;
                else if(effect=="golem-tectonico-amparo")contains=Math.Abs(dx)+Math.Abs(dy)<=Math.Max(0,(int)Math.Round(value(effect,"radius",5),MidpointRounding.AwayFromZero));
                else if(effect=="sepora-storm")contains=Math.Abs(dx)+Math.Abs(dy)<=Math.Max(0,(int)Math.Round(value(effect,"range",6)));
                else if(effect=="sepora-stealth")contains=Math.Max(Math.Abs(dx),Math.Abs(dy))<=Math.Max(0,(int)Math.Round(value(effect,"width",3))/2);
                else if(effect=="tamar-pushing-tide"||effect=="tamar-widening-tide"){int right=1+((effect=="tamar-widening-tide"||owns("tamar-widening-tide"))?Math.Max(0,(int)Math.Round(value("tamar-widening-tide","extraRight",2))):0);contains=(dx==0&&Math.Abs(dy)<=1)||(dy==0&&dx>=-1&&dx<=right);}
                else if(effect=="veldor-rooting-seeds") {
                    // Potential search lanes: each cast uses only the first row with free gaps.
                    int rows=Mathf.Clamp(Mathf.RoundToInt(value(effect,"rows",BoardManager.Height)),0,BoardManager.Height);
                    int maxWidth=BoardManager.Width*2+1;
                    int w=Math.Min(maxWidth,Mathf.RoundToInt(Mathf.Clamp(value(effect,"width",1),0,maxWidth))+(owns("veldor-broad-sowing")?Mathf.RoundToInt(Mathf.Clamp(value("veldor-broad-sowing","extraColumns",2),0,maxWidth)):0));
                    int forward=red?1:-1,ahead=dy*forward,lateral=dx*-forward;
                    contains=w>0&&lateral>=-(w-1)/2&&lateral<=w/2&&ahead>=1&&ahead<=rows;
                }
                else if(effect=="palko-whirling-burst"||effect=="akryn-draining-spin"||effect=="blotun-vanishing-escape")contains=Math.Max(Math.Abs(dx),Math.Abs(dy))<=Math.Max(0,(int)Math.Round(value(effect,"width",3))/2);
                else if(effect=="stenko-shared-recharge")contains=Math.Abs(dx)+Math.Abs(dy)<=1;
                else if(effect=="suka-shield-burst")contains=Math.Max(Math.Abs(dx),Math.Abs(dy))<=Math.Max(0,(int)Math.Round(value(effect,"width",3))/2);
                else if(effect=="pokrak-expanded-bubbles") contains=Math.Abs(dx)+Math.Abs(dy)<=Math.Max(0,(int)Math.Round(value(effect,"radius",2)));
                else if(effect=="pokrak-pulse-bubbles") contains=Math.Max(Math.Abs(dx),Math.Abs(dy))<=Math.Max(0,(int)Math.Round(value(effect,"width",3))/2);
                else if (effect == "kazuru-rising-rings" || effect == "pokrak-bubbles" || effect == "pokrak-wide-bubbles")
                {
                    string baseEffect = effect == "kazuru-rising-rings" ? effect : "pokrak-bubbles";
                    int radius = Mathf.Clamp(Mathf.RoundToInt(value(baseEffect,"width",3)) / 2, 0, BoardManager.Height);
                    int extension = effect != "kazuru-rising-rings" && (effect == "pokrak-wide-bubbles" || owns("pokrak-wide-bubbles")) ?
                        Mathf.Clamp(Mathf.RoundToInt(value("pokrak-wide-bubbles","extension",1)),0,BoardManager.Height) : 0;
                    contains = Math.Max(Math.Abs(dx),Math.Abs(dy)) <= radius ||
                        ((dx == 0 || dy == 0) && Math.Max(Math.Abs(dx),Math.Abs(dy)) <= radius + extension);
                }
                else if (effect == "hymay-focus")
                {
                    int w = Mathf.Clamp(Mathf.RoundToInt(value(effect,"width",2)),1,width);
                    int h = Mathf.Clamp(Mathf.RoundToInt(value(effect,"height",2)),1,height);
                    int forward = red ? 1 : -1;
                    int a = dx * -forward, b = dy * forward;
                    contains = a >= -(w-1)/2 && a <= w/2 && b >= -(h-1)/2 && b <= h/2;
                }
                else if (effect == "la-minera-derrumbe") contains=Math.Max(Math.Abs(dx),Math.Abs(dy))<=Math.Max(0,(int)Math.Round(value(effect,"radius",1)));
                else if (effect == "tokoro-ice-cream") contains = Math.Abs(dx) + Math.Abs(dy) <= 2;
                else if (effect == "tsu-gum-cross" || effect == "jazar-cross") contains = Math.Abs(dx) + Math.Abs(dy) <= 1;
                else if(effect=="popow-sweep")contains=CombatSimulation.SweepCellsForSides(new UnityEngine.Vector2Int(originX,originY),new UnityEngine.Vector2Int(originX,originY+1),Math.Max(0,(int)value(effect,"sideCells",2))).Contains(new UnityEngine.Vector2Int(x,y));
                else if (effect == "bugaloo-reflect") contains = Math.Abs(dx)+Math.Abs(dy) <= value(effect,"radius",3);
                else if (effect == "bugaloo-revenge") contains = Math.Max(Math.Abs(dx),Math.Abs(dy)) <= value(effect,"radius",1);
                else if (effect == "anuik-revive-impact" || effect == "gochan-seal-burst" || effect == "gochan-expanded-seal" ||
                    effect == "sepora-stealth" || effect == "flo-flower" || effect == "kayon-dummy-legacy" ||
                    effect == "martio-explosion") contains = Math.Max(Math.Abs(dx),Math.Abs(dy)) <= 1;
                else
                {
                    int fallback = effect == "serya-avance-de-la-llama"||effect=="tina-frost-impact" ? 2 : effect=="protectora-del-mausoleo-sello-ancestral"?4:1;
                    int radius = Math.Max(0,(int)Math.Round(value(effect,effect=="protectora-del-mausoleo-sello-ancestral"?"range":"radius",fallback),MidpointRounding.AwayFromZero));
                    contains = Math.Abs(dx) + Math.Abs(dy) <= radius;
                }
                if (contains && (!ExcludesCenter(effect) || dx != 0 || dy != 0)) cells.Add(new AbilityAreaCell(x,y));
            }
            return cells.ToArray();
        }
    }
}
