using System;
using System.Linq;
namespace MonsterPouch.Gameplay.Match
{
    public static class PombuSheetDefinition
    {
        static AbilityParameter P(string key,float value)=>new AbilityParameter{Key=key,Value=value};
        public static UnitDefinition Apply(UnitDefinition d)
        {
            if(d?.Id!="popow"||d.Tricks?[2]?.Parameters?.Any(p=>p.Key=="healPerEnemy")==true)return d;
            d.BaseAbility.Parameters=(d.BaseAbility.Parameters??Array.Empty<AbilityParameter>()).Where(p=>p.Key!="damage"&&p.Key!="energyPerEnemy").Concat(new[]{P("damage",3),P("energyPerEnemy",1)}).ToArray();
            if(d.Tricks[0].Parameters==null||d.Tricks[0].Parameters.Length==0)d.Tricks[0].Parameters=new[]{P("duration",5.5f)};
            d.Tricks[1].Parameters=new[]{P("every",3),P("sideCells",2),P("duration",1),P("damage",5)};
            d.Tricks[1].Description="Cada {every} básicos, el golpe añade {sideCells} casillas laterales, inflige {damage} de daño y aturde {duration} s.";
            d.Tricks[2].Parameters=new[]{P("damage",3),P("healPerEnemy",4)};
            d.Tricks[2].Description="Por enemigo embestido, el próximo básico gana {damage} de daño y Pombú se cura {healPerEnemy} PV. La embestida deja de aturdir.";
            return d;
        }
    }
}
