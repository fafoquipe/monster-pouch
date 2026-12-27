using System;
using System.Globalization;
using System.Linq;
using System.Text;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Local
{
    public static partial class SheetDescriptionCatalog
    {
        public static bool TryDescribe(TrickDefinition ability,UnitDefinition owner,bool spanish,out string text,string unitReference=null)
            =>RosterSheetText.TryDescribe(ability,owner,spanish,out text,unitReference);
        public static string Basic(OwnedUnit owned)=>Basic(owned,GameText.Spanish);
        public static string Basic(OwnedUnit owned,bool es)
        {
            if(owned?.Definition==null)return string.Empty;
            var d=owned.Definition;var stats=UnitStats.FromDefinition(d,owned,false);
            string lead=d.Id=="martio"?(es?"Lanza Marte y sus lunas contra un enemigo.":"Launches Mars and his moons at an enemy."):
                d.Id=="sepora"?(es?"Lanza un rayo que impacta al instante en su objetivo.":"Fires a ray that instantly hits the target."):
                d.Id=="alboguera"?(es?"Lanza notas musicales contra los enemigos.":"Launches musical notes at enemies."):
                d.Id=="gochan"?(es?"Lanza una hoja que daña a los enemigos en una zona.":"Throws a leaf that damages enemies in an area."):
                d.Id=="palista"?(es?"Golpea a los enemigos a su alrededor.":"Strikes enemies around him."):
                d.AttackKind==AttackKind.Ranged?(es?"Lanza un proyectil contra su objetivo.":"Launches a projectile at the target."):
                (es?"Golpea a su objetivo cuerpo a cuerpo.":"Strikes the target in melee.");
            var actions=new StringBuilder(lead);
            if(stats.BasicPiercing)actions.Append(es?"\n\nSus proyectiles tienen PERFORACIÓN y atraviesan a los enemigos.":"\n\nIts projectiles have PIERCING and pass through enemies.");
            // The authored sequence, including an intentionally empty sequence, overrides legacy fields.
            var assignments=stats.BasicEffectsAuthored?stats.BasicEffects:
                BasicEffectAssignment.Legacy(stats.BasicSlowPercent,stats.BasicSlowDuration,stats.BasicBurnDamage,
                    stats.BasicBurnDuration,stats.BasicStunDuration,stats.BasicEnergyDrain,stats.BasicDisarmDuration,stats.BasicAllyHeal);
            var details=new StringBuilder();
            BasicEffectDescriptions.Append(assignments,es,actions,details);
            var text=actions.Append('\n');
            void Field(string s,string e,float n,string unit=""){if(n>0)text.Append('\n').Append(es?s:e).Append(": ").Append(n.ToString("0.##",CultureInfo.InvariantCulture)).Append(unit).Append('.');}
            if(d.Id=="martio")
            {
                Field("Daño de Marte","Mars damage",stats.Attack);
                Field("Daño de la primera luna","First moon damage",AbilityBalance.Value(d.BaseAbility,"firstMoonDamage",0));
                Field("Daño de la segunda luna","Second moon damage",AbilityBalance.Value(d.BaseAbility,"secondMoonDamage",0));
            }
            else Field("Daño","Damage",stats.Attack);
            Field("Intervalo de ataques","Attack interval",stats.AttackInterval," s");
            Field("Primer ataque","First attack",stats.AttackWindup," s");
            text.Append(details);
            return text.ToString();
        }
    }
}
