using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using System.Globalization;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        public static PlayerDescriptionContent AbilityDetailContent(OwnedUnit owned,TrickDefinition ability)=>GameText.AbilityDescriptionContent(ability,owned.Definition);
        public static string AbilityDetailText(OwnedUnit owned,TrickDefinition ability)
            =>GameText.AbilityDescription(ability,owned.Definition);
        static string BasicFieldText(UnitStats stats,bool es) {
            string result="";
            if(stats.BasicPiercing)result+=es?"\nPerforación.":"\nPiercing.";
            if(stats.BasicAllyHeal>0)result+=(es?"\nCura a aliados: ":"\nAlly healing: ")+stats.BasicAllyHeal.ToString("0.##",CultureInfo.InvariantCulture)+(es?" PV.":" HP.");
            if(stats.BasicProjectileWidth>0)result+=(es?"\nAnchura de la nota: ":"\nNote width: ")+stats.BasicProjectileWidth.ToString("0.##",CultureInfo.InvariantCulture)+(es?" casillas.":" tiles.");
            if(stats.BasicProjectileRange>0)result+=(es?"\nRecorrido de la nota: ":"\nNote travel: ")+stats.BasicProjectileRange.ToString("0.##",CultureInfo.InvariantCulture)+(es?" casillas.":" tiles.");
            if(stats.BasicEnergyDrain>0)result+=(es?"\nDisipación: ":"\nEnergy drain: ")+stats.BasicEnergyDrain.ToString("0.##",CultureInfo.InvariantCulture)+".";
            if(stats.BasicDisarmDuration>0)result+=(es?"\nDesarmar":"\nDisarm")+(stats.BasicDisarmDuration<40?": "+stats.BasicDisarmDuration.ToString("0.##",CultureInfo.InvariantCulture)+" s.":".");
            if(stats.BasicImpactArea?.IsEdited==true)result+=(es?"\nÁrea de impacto: ":"\nImpact area: ")+AbilityAreaDescription(stats.BasicImpactArea,es)+(stats.BasicImpactAtCaster?(es?" Alrededor del personaje.":" Around the caster."):(es?" Alrededor del objetivo.":" Around the target."));
            if(stats.BasicRangeArea?.IsEdited==true)result+=(es?"\nÁrea de alcance: ":"\nRange area: ")+AbilityAreaDescription(stats.BasicRangeArea,es);
            return result;
        }
        static string AbilityAreaDescription(AbilityAreaDefinition area,bool es) {
            if(area.Shape==AbilityAreaShape.Diamond)return (es?"rombo de radio ":"diamond radius ")+area.DiamondRadius+".";
            if(area.Shape==AbilityAreaShape.Square)return area.SquareSize+"×"+area.SquareSize+".";
            return (es?"cruz ":"cross ")+area.UpWidth+"×"+area.UpDepth+", "+area.RightWidth+"×"+area.RightDepth+", "+area.DownWidth+"×"+area.DownDepth+", "+area.LeftWidth+"×"+area.LeftDepth+".";
        }
        static string BasicStunText(UnitStats stats,bool es)
        {
            if(stats.BasicStunDuration<=0)return string.Empty;
            return (es?"\nAturdimiento":"\nStun")+(stats.BasicStunDuration<40?": "+stats.BasicStunDuration.ToString("0.##",CultureInfo.InvariantCulture)+" s.":".");
        }
        static string BasicBurnText(UnitStats stats,bool es)
        {
            if(stats.BasicBurnDamage<=0||stats.BasicBurnDuration<=0)return string.Empty;
            return (es?"\nQuemadura: ":"\nBurn: ")+stats.BasicBurnDamage.ToString("0.##",CultureInfo.InvariantCulture)+
                (es?" de daño por segundo":" damage per second")+(stats.BasicBurnDuration<40?
                (es?" durante ":" for ")+stats.BasicBurnDuration.ToString("0.##",CultureInfo.InvariantCulture)+" s.":".");
        }
        static string BasicSlowText(UnitStats stats,bool es)
        {
            if(stats.BasicSlowPercent<=0||stats.BasicSlowDuration<=0)return string.Empty;
            return (es?"\nRalentización: ":"\nSlow: ")+stats.BasicSlowPercent.ToString("0.##",CultureInfo.InvariantCulture)+" %"+
                (stats.BasicSlowDuration<40?(es?" durante ":" for ")+stats.BasicSlowDuration.ToString("0.##",CultureInfo.InvariantCulture)+" s.":".");
        }
        public static PlayerDescriptionContent BasicAttackDetailContent(OwnedUnit owned)=>PlayerDescriptionFormatter.Content(PlayerFacingDescription.Clean(SheetDescriptionCatalog.Basic(owned)),owned?.Definition,GameText.Spanish);
        public static string BasicAttackDetailText(OwnedUnit owned)=>BasicAttackDetailContent(owned).Plain;
        static string BasicAttackDetailTextRaw(OwnedUnit owned)
        {
            if(owned==null)return string.Empty;
            var stats=UnitStats.FromDefinition(owned.Definition,owned,false);
            bool es=GameText.Spanish;
            if (owned.Definition.BaseAbility?.EffectId == "martio-orbits")
            {
                var orbit = owned.Definition.BaseAbility;
                float travel = AbilityBalance.Value(orbit, "travelRange", 6);
                float firstMoon = AbilityBalance.Value(orbit, "firstMoonDamage", 2);
                float secondMoon = AbilityBalance.Value(orbit, "secondMoonDamage", 2);
                string template = es
                    ? "Marte: {0} de daño.\nPrimera luna: {1} de daño.\nSegunda luna: {2} de daño.\nAlcance: {3} casillas.\nRecorrido: {4} casillas.\nIntervalo: {5:0.##} s."
                    : "Mars: {0} damage.\nFirst moon: {1} damage.\nSecond moon: {2} damage.\nRange: {3} tiles.\nTravel: {4} tiles.\nInterval: {5:0.##} s.";
                return string.Format(CultureInfo.InvariantCulture, template, stats.Attack, firstMoon, secondMoon,
                    stats.AttackRange, travel, stats.AttackInterval);
            }
            if(AbilityUiCatalog.TryBasicDescription(owned.Definition.Id+"/basic",stats,es,out string basic))return basic+BasicSlowText(stats,es)+BasicBurnText(stats,es)+BasicStunText(stats,es)+BasicFieldText(stats,es);
            string range=stats.HasEffect("bugui-unlimited-range")?(es?"todo el tablero":"whole board"):
                stats.AttackRange+(es?" casillas":" tiles");
            return (es?"Daño":"Damage")+": "+stats.Attack+".\n"+
                (es?"Alcance: ":"Range: ")+range+".\n"+
                (es?"Intervalo: ":"Interval: ")+stats.AttackInterval.ToString("0.##",CultureInfo.InvariantCulture)+" s."+BasicSlowText(stats,es)+BasicBurnText(stats,es)+BasicStunText(stats,es)+BasicFieldText(stats,es);
        }
    }
}
