using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Local
{
    // Match-only presentation. Never edits definitions or calls the lobby text
    // formatter to remove numbers. Names remain in GameText.AbilityName.
    public static partial class MatchAbilitySummaries
    {
        static readonly Dictionary<string,string[]> Copy=Rows.Split('\n').Where(r=>!string.IsNullOrWhiteSpace(r))
            .Select(r=>r.Trim().Split('|')).ToDictionary(r=>r[0],r=>r,StringComparer.Ordinal);
        static readonly HashSet<string> CompositeIds=new HashSet<string>(new[]{
            "baltrik-hunters-fury","dagata-caza-de-brasas","korran-el-hogar-resiste","legionario-acero-vivo",
            "legionario-paso-ardiente","palko-rising-momentum","pinny-landed-escalation","pinny-peak-momentum",
            "sepora-kill-power","tauris-hunger","tauris-sweep","tina-victory-recharge","zarek-growing-pride"
        },StringComparer.Ordinal);
        public static bool Knows(TrickDefinition ability)
        {
            string id=Identity(ability);
            return id!=null&&(Copy.ContainsKey(id)||CompositeIds.Contains(id));
        }
        static string Identity(TrickDefinition ability)=>!string.IsNullOrWhiteSpace(ability?.EffectId)?ability.EffectId:ability?.Id;
        public static PlayerDescriptionContent Content(TrickDefinition ability,UnitDefinition owner,bool spanish)
            =>PlayerDescriptionFormatter.Content(Describe(ability,owner,spanish),owner,spanish);
        public static string Describe(TrickDefinition ability,UnitDefinition owner,bool es)
        {
            string id=Identity(ability);
            if(id==null)return string.Empty;
            if(CompositeIds.Contains(id))return Composite(id,owner,es);
            // This branch follows the same editable ally flag as RosterSheetText.
            if(id=="sepora-stealth")return AbilityBalance.Value(ability,"bonusToAllies",1)>0?
                (es?"Al bajar su vida, ella y sus aliados se ocultan y ganan daño.":"When her health drops, she and allies hide and gain damage."):
                (es?"Al bajar su vida, se vuelve invisible y gana daño.":"When her health drops, becomes invisible and gains damage.");
            if(!Copy.TryGetValue(id,out var row))
                return es?"Consulta esta habilidad en el lobby.":"View this ability in the lobby.";
            string text=row[es?1:2];
            if(id=="miko-branch-rhythm")
            {
                int bonus=Math.Max(0,(int)Math.Round(AbilityBalance.Value(ability,"damagePerJump",1)));
                text=text.Replace("{damagePerJump}",bonus.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            return text;
        }
        static string Composite(string id,UnitDefinition owner,bool es)
        {
            if(id=="pinny-peak-momentum")return es?"ESCALADOR acumula velocidad de ataque sin límite.":"ESCALATOR stacks attack speed without a limit.";
            bool escalator=id=="legionario-paso-ardiente"||id=="legionario-acero-vivo"||id=="pinny-landed-escalation"||id=="pinny-peak-momentum"||id=="palko-rising-momentum";
            var source=(escalator?owner?.Effects?.Escalator:owner?.Effects?.Alarde)??Array.Empty<CompositeEffectProfile>();
            if(id=="legionario-acero-vivo"||id=="pinny-peak-momentum")
            {
                int upgrade=id=="legionario-acero-vivo"?0:1;
                return source.Where(p=>p!=null&&p.Enabled).SelectMany(p=>p.Payloads??Array.Empty<EffectPayload>())
                    .Any(p=>RosterSheetText.Active(p)&&p.StackLimitTrick==upgrade)?
                    (es?"Permite acumular más efectos de Escalador.":"Allows more Escalator effect stacks."):Empty(es);
            }
            int slot=id=="legionario-paso-ardiente"||id=="pinny-landed-escalation"?-1:id=="palko-rising-momentum"?0:id=="tauris-sweep"||id=="baltrik-hunters-fury"?1:2;
            var parts=new List<string>();
            foreach(var profile in source.Where(p=>p!=null&&p.Enabled&&p.RequiredTrick==slot))
            {
                var trigger=escalator?profile.Trigger:EffectTrigger.Kills;
                string when=trigger==EffectTrigger.BasicHits?(es?"Al acertar básicos, ":"On basic hits, "):
                    trigger==EffectTrigger.Kills?(es?"Al derrotar enemigos, ":"On defeating enemies, "):(es?"Periódicamente, ":"Periodically, ");
                foreach(var p in profile.Payloads??Array.Empty<EffectPayload>())
                {
                    if(!RosterSheetText.Active(p))continue;
                    if((p.Target==EffectTarget.AlliesInArea||p.Target==EffectTarget.EnemiesInArea)&&p.TargetLimit<=0)continue;
                    parts.Add(when+RosterSheetText.Action(p,es)+".");
                }
            }
            return parts.Count==0?Empty(es):string.Join(" ",parts.Distinct());
        }
        static string Empty(bool es)=>es?"Sin efectos configurados.":"No effects configured.";
        // Keep recipients and ground placement in the short copy; quantities stay in the lobby.
        static string BriefBasicEffect(BasicEffectAssignment effect,bool es)
        {
            bool ally=BasicEffectAssignment.Friendly(effect.Payload.Effect);
            string target;
            if(effect.Destination==BasicEffectDestination.Ground)
                target=es?(ally?" en el suelo para aliados":" en el suelo para enemigos"):
                    (ally?" on the ground for allies":" on the ground for enemies");
            else if(effect.Destination==BasicEffectDestination.Area)
                target=es?(ally?" a aliados en un área":" a enemigos en un área"):
                    (ally?" to allies in an area":" to enemies in an area");
            else target=es?(ally?" a un aliado":" al enemigo"):(ally?" to an ally":" to the enemy");
            return RosterSheetText.EffectName(effect.Payload.Effect,es)+target;
        }
        public static PlayerDescriptionContent BasicContent(OwnedUnit owned,bool es)
            =>PlayerDescriptionFormatter.Content(Basic(owned,es),owned?.Definition,es);
        public static string Basic(OwnedUnit owned,bool es)
        {
            if(owned?.Definition==null)return string.Empty;
            var d=owned.Definition;var stats=UnitStats.FromDefinition(d,owned,false);
            string text=d.Id=="miko"?(es?"Golpea a su rival con la palma.":"Strikes his foe with an open palm."):
                d.Id=="martio"?(es?"Lanza Marte y sus lunas.":"Launches Mars and his moons."):
                d.Id=="alboguera"?(es?"Lanza notas musicales.":"Fires musical notes."):
                d.Id=="sepora"?(es?"Lanza rayos a sus enemigos.":"Fires lightning at enemies."):
                d.Id=="gochan"?(es?"Lanza hojas que dañan en área.":"Throws leaves that damage an area."):
                d.Id=="palista"?(es?"Golpea a los enemigos a su alrededor.":"Strikes enemies around him."):
                d.AttackKind==AttackKind.Ranged?(es?"Lanza un proyectil al enemigo.":"Fires a projectile at the enemy."):
                (es?"Golpea al enemigo cuerpo a cuerpo.":"Strikes the enemy in melee.");
            var effects=stats.BasicEffectsAuthored?stats.BasicEffects:BasicEffectAssignment.Legacy(stats.BasicSlowPercent,stats.BasicSlowDuration,
                stats.BasicBurnDamage,stats.BasicBurnDuration,stats.BasicStunDuration,stats.BasicEnergyDrain,stats.BasicDisarmDuration,stats.BasicAllyHeal);
            var active=(effects??Array.Empty<BasicEffectAssignment>()).Where(a=>RosterSheetText.Active(a?.Payload))
                .Select(a=>BriefBasicEffect(a,es)).Distinct().ToList();
            if(stats.BasicPiercing)active.Add(es?"PERFORACIÓN":"PIERCING");
            if(active.Count>0)text+=(es?" Aplica ":" Applies ")+string.Join(", ",active.Distinct())+".";
            return text;
        }
    }
}
