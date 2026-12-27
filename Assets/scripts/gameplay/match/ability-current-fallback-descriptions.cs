using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MonsterPouch.Gameplay.Match
{
    public static partial class AbilityBalance
    {
        sealed class FallbackDescriptionMigration
        {
            internal readonly HashSet<string> RetiredKeys;
            internal readonly Func<UnitDefinition,string> Current;
            internal FallbackDescriptionMigration(string retired,Func<UnitDefinition,string> current)
            {RetiredKeys=new HashSet<string>(retired.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries),StringComparer.Ordinal);Current=current;}
        }
        static FallbackDescriptionMigration Template(string retired,string current)=>new FallbackDescriptionMigration(retired,owner=>current);
        // These authored fallback sentences predate their reworks. Migrations use
        // current resolver keys or the owner's actual composite payloads, never
        // a replacement value for an unknown token. The explicit player catalog
        // and the numeric/combat parameter registries remain independent.
        static readonly Dictionary<string,FallbackDescriptionMigration> CurrentFallbackDescriptions=new Dictionary<string,FallbackDescriptionMigration>(StringComparer.Ordinal)
        {
            {"la-minera-recuperacion-de-veta",Template("healPerSecond,healPercent","Al emerger, obtiene {shield} de escudo de absorción durante {duration} s.")},
            {"la-minera-derrumbe",Template("attacksRequired,bonusDamage,secondaryDamage","Deja minas al moverse bajo tierra. Explotan cuando un enemigo las pisa o pasado el tiempo.\nDuración de minas: {duration} s.\nDaño: {damage}.")},
            {"protectora-del-mausoleo-sello-ancestral",Template("shield","Da a sus aliados escudos que reflejan el daño recibido.\nREFLEJACIÓN ESPEJO: devuelve el ataque al enemigo.\nDaño reflejado: {mirrorPercent} %.\nESCUDO REDUCTOR: {reduction} %.\nDuración: {duration} s.")},
            {"protectora-del-mausoleo-nombre-protegido",Template("attackSpeedPercent","El escudo del súper es más resistente.\nESCUDO REDUCTOR: {reduction} %.")},
            {"protectora-del-mausoleo-memoria-compartida",Template("shield","El súper refleja más daño.\nREFLEJACIÓN ESPEJO: {mirrorPercent} % del daño recibido.")},
            {"protectora-del-mausoleo-ultima-inscripcion",Template("damage","El súper aumenta su duración.\nDuración adicional: {extraDuration} s.")},
            {"dagata-entrada-entre-humo",Template("landingBonusDamage","SALTO: si no hay enemigos cerca, salta junto al enemigo más lejano.\nTras saltar, el siguiente ataque es una ráfaga de {hitCount} impactos.\nIntervalo: {burstInterval} s.")},
            {"dagata-hoja-oculta",Template("bonusDamage","Tras saltar, gana INVISIBILIDAD.\nDuración: {duration} s.")},
            {"dagata-humo-protector",Template("shield,duration","ALARDE: al derrotar a un enemigo, salta automáticamente al siguiente aunque haya enemigos cerca.")},
            {"dagata-caza-de-brasas",new FallbackDescriptionMigration("bonusDamage,healthThreshold",DagataFallbackEscalator)},
            {"legionario-paso-ardiente",new FallbackDescriptionMigration("attackSpeed,maxStacks",IgnarFallbackEscalator)},
            {"legionario-acero-vivo",new FallbackDescriptionMigration("attackSpeed,maxStacks",IgnarFallbackExtraStacks)}
        };
        static string CurrentFallbackDescription(TrickDefinition ability,UnitDefinition owner)
        {
            string source=ability.Description??string.Empty,id=ability.EffectId??ability.Id??string.Empty;
            if(!CurrentFallbackDescriptions.TryGetValue(id,out var migration))return source;
            var tokens=Regex.Matches(source,@"\{(?<token>[^{}]*)\}").Cast<System.Text.RegularExpressions.Match>().Select(m=>m.Groups["token"].Value).ToArray();
            var keys=tokens.Select(token=>token.Split(':')[0]).ToArray();
            if(!string.IsNullOrWhiteSpace(source)&&!keys.Any(migration.RetiredKeys.Contains))return source;
            // Historical fallback tokens were plain values. Preserve custom format
            // expressions instead of replacing an authored expression we do not own.
            if(tokens.Any(token=>token.Contains(":")))return source;
            var known=new HashSet<string>(Resolve(ability).Select(p=>p.Key),StringComparer.Ordinal);
            foreach(string key in new[]{"unit","abilityDamage","energyMax","energyPerAttack","energyPerSecond","energyOnDamage","manaCost","baseArmor","basicDamage","basicRange","basicInterval"})known.Add(key);
            // A genuinely unknown authored placeholder remains visible for diagnosis,
            // including when it occurs beside a recognized retired placeholder.
            if(keys.Any(key=>!known.Contains(key)&&!migration.RetiredKeys.Contains(key)))return source;
            return migration.Current(owner);
        }
        static EffectPayload FallbackPayload(CompositeEffectProfile[] profiles,int trick,RuleEffectId effect)
            =>profiles?.Where(p=>p!=null&&p.Enabled&&p.RequiredTrick==trick).SelectMany(p=>p.Payloads??Array.Empty<EffectPayload>()).FirstOrDefault(p=>p!=null&&p.Effect==effect);
        static string IgnarFallbackEscalator(UnitDefinition owner)
        {
            var payload=FallbackPayload(owner?.Effects?.Escalator,-1,RuleEffectId.Enrage);
            string text="ESCALADOR:\nENFADO.";
            if(payload?.Amount>0)text+="\nVelocidad de ataque: +"+Number(payload.Amount)+" %.";
            if(payload?.MaxStacks>0)text+="\nLímite de acumulaciones: "+payload.MaxStacks+".";
            return text;
        }
        static string IgnarFallbackExtraStacks(UnitDefinition owner)
        {
            var payload=owner?.Effects?.Escalator?.Where(p=>p!=null&&p.Enabled).SelectMany(p=>p.Payloads??Array.Empty<EffectPayload>()).FirstOrDefault(p=>p!=null&&p.StackLimitTrick==0);
            return "ESCALADOR."+(payload?.AdditionalStacks>0?"\nAcumulaciones adicionales: +"+payload.AdditionalStacks+".":string.Empty);
        }
        static string DagataFallbackEscalator(UnitDefinition owner)
        {
            var payload=FallbackPayload(owner?.Effects?.Alarde,2,RuleEffectId.Enrage);
            string text="ALARDE: ESCALADOR.\nENFADO al derrotar a un enemigo.";
            if(payload?.Amount>0)text+="\nVelocidad de ataque: +"+Number(payload.Amount)+" %.";
            if(payload?.DurationSeconds>0&&payload.DurationSeconds<40)text+="\nDuración: "+Number(payload.DurationSeconds)+" s.";
            return text;
        }
    }
}
