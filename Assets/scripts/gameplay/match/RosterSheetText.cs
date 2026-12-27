using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MonsterPouch.Gameplay.Match
{
    // Authoritative bilingual player copy. Values come from the same resolver as combat.
    // The common fallback and Local player consumers share this catalog, including ownerless instances.
    public static partial class RosterSheetText
    {
        static readonly Dictionary<string,string[]> Templates=Rows.Split('\n').Where(r=>!string.IsNullOrWhiteSpace(r))
            .Select(r=>r.Trim().Split('|')).ToDictionary(r=>r[0],r=>r,StringComparer.Ordinal);
        static readonly HashSet<string> CompositeIds=new HashSet<string>(new[]{
            "baltrik-hunters-fury","dagata-caza-de-brasas","korran-el-hogar-resiste","legionario-acero-vivo",
            "legionario-paso-ardiente","palko-rising-momentum","pinny-landed-escalation","pinny-peak-momentum",
            "sepora-kill-power","tauris-hunger","tauris-sweep","tina-victory-recharge","zarek-growing-pride"
        },StringComparer.Ordinal);
        static readonly Regex Token=new Regex(@"\{(?<key>[A-Za-z][A-Za-z0-9]*)(?::[^}]+)?\}");
        public static bool Knows(string id)=>id!=null&&(Templates.ContainsKey(id)||CompositeIds.Contains(id));
        static string N(float n)=>n.ToString("0.##",CultureInfo.InvariantCulture);
        static string CountUnits(string text)=>Regex.Replace(text,@"(?<![\d.,])1 (?<unit>casillas|tiles)\b",m=>m.Groups["unit"].Value=="casillas"?"1 casilla":"1 tile");
        public static bool Visible(float n)=>n>0&&!float.IsNaN(n)&&!float.IsInfinity(n);
        public static bool IsDurationKey(string key)=>RoundEffectDuration.IsDurationParameter(key)||key.EndsWith("Duration",StringComparison.Ordinal);
        public static bool Active(EffectPayload p)=>p!=null&&(!BasicEffectAssignment.HasAmount(p.Effect)||Visible(p.Amount)||
            (p.Effect==RuleEffectId.Enrage&&Visible(p.SecondaryAmount)));
        public static string EffectName(RuleEffectId id,bool es)
        {
            if(id==RuleEffectId.Heal)return es?"CURACIÓN":"HEALING";
            if(id==RuleEffectId.Recharge||id==RuleEffectId.RechargeOverTime)return es?"RECARGA":"RECHARGE";
            if(id==RuleEffectId.RootVines)return es?"RAÍCES":"ROOTS";
            if(id==RuleEffectId.RootGum)return es?"INMOVILIZACIÓN":"IMMOBILIZATION";
            var e=EffectCatalog.Get(id);return (es?e.Spanish:e.English).ToUpperInvariant();
        }
        public static bool TryDescribe(TrickDefinition a,UnitDefinition owner,bool es,out string text,string unitReference=null)
        {
            text=null;string id=a?.EffectId??a?.Id;if(!Knows(id))return false;
            // Resolve even purely verbal entries: invalid edited keys must remain diagnosable.
            var values=AbilityBalance.Resolve(a).ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
            if(CompositeIds.Contains(id)){text=CountUnits(Composite(id,owner,es));return true;}
            string template=Templates[id][es?1:2].Replace("\\n","\n");
            if(id=="brol-tree")template+=es?"\nMáximo: 2 árboles normales vivos por invocador. Los árboles de la tercera estrella no ocupan estas plazas.":"\nMaximum: 2 living normal trees per summoner. Third-star trees do not occupy these slots.";
            if(id=="jazzy-toxic-barrel")template+=es?"\nMáximo: 3 barriles vivos por invocador.":"\nMaximum: 3 living barrels per summoner.";
            if(unitReference!=null)template=template.Replace("{unit}",unitReference);
            var derived=new Dictionary<string,float>(StringComparer.Ordinal) {
                {"ownerBasicDamage",owner?.Damage??0}, {"basicSlowPercent",owner?.BasicSlowPercent??0},
                {"basicSlowDuration",owner?.BasicSlowDuration??0}, {"fixedDamage",Math.Max(0,AbilityBalance.ResolvedFixedDamage(a))}
            };
            if(id=="martio-moons")
            {
                int extras=MartioFanPattern.Groups(new ProjectileGridPoint(0,1),1,true).Count-1;
                derived["extraMars"]=extras;derived["extraMoons"]=extras*2;
            }
            // The typed slow belongs to the authored basic attack, which the barrel copies.
            if(id=="jazzy-toxic-barrel"&&owner?.BasicEffectsAuthored==true)
            {
                var slow=owner.BasicEffects?.Select(x=>x?.Payload).FirstOrDefault(p=>p?.Effect==RuleEffectId.Slow);
                derived["basicSlowPercent"]=slow?.Amount??0;derived["basicSlowDuration"]=slow?.DurationSeconds??0;
            }
            if(id=="sepora-stealth"&&values.TryGetValue("bonusToAllies",out var allies)&&allies<=0)
                template=template.Replace("ella y los aliados en un área obtienen INVISIBILIDAD y aumentan su daño","obtiene INVISIBILIDAD y aumenta su daño")
                    .Replace("she and allies in an area gain INVISIBILITY and increase their damage","gains INVISIBILITY and increases her damage");
            if(id=="veldor-broad-sowing"&&values.TryGetValue("seedLimit",out var limit)&&limit>0)
                template=es?"SUPER siembra los huecos de la primera fila frontal disponible: centro, derecha e izquierda. Sólo avanza cuando esa fila está llena.\nLímite de semillas activas: {seedLimit}.":
                    "SUPER sows the gaps in the nearest available forward row: center, right and left. Advances only when that row is full.\nActive seed limit: {seedLimit}.";
            var visible=new List<string>();
            foreach(string line in template.Split('\n'))
            {
                var tokens=Token.Matches(line).Cast<System.Text.RegularExpressions.Match>().Select(m=>m.Groups["key"].Value).Distinct().ToArray();
                bool hide=tokens.Any(k=>(values.TryGetValue(k,out var n)||derived.TryGetValue(k,out n))&&
                    IsDurationKey(k)&&RoundEffectDuration.IsRoundLong(n));
                var numeric=tokens.Where(k=>values.ContainsKey(k)||derived.ContainsKey(k)).Select(k=>values.TryGetValue(k,out var n)?n:derived[k]).ToArray();
                if(hide||(numeric.Length>0&&numeric.All(n=>!Visible(n))))continue;
                string result=line;foreach(var pair in derived)result=result.Replace("{"+pair.Key+"}",N(pair.Value));
                visible.Add(AbilityBalance.FormatDescription(a,owner,result,es));
            }
            text=CountUnits(string.Join("\n",visible));return true;
        }
        static string Composite(string id,UnitDefinition owner,bool es)
        {
            if(id=="pinny-peak-momentum")return es?"ESCALADOR acumula velocidad de ataque sin límite. Intervalo mínimo real y visual: 0,01 s.":"ESCALATOR stacks attack speed without a limit. Minimum gameplay and visual interval: 0.01 s.";
            bool escalator=id=="legionario-paso-ardiente"||id=="legionario-acero-vivo"||id=="pinny-landed-escalation"||id=="pinny-peak-momentum"||id=="palko-rising-momentum";
            var source=escalator?owner?.Effects?.Escalator:owner?.Effects?.Alarde;
            int slot=id=="legionario-paso-ardiente"||id=="pinny-landed-escalation"?-1:id=="palko-rising-momentum"?0:id=="tauris-sweep"||id=="baltrik-hunters-fury"?1:2;
            if(id=="legionario-acero-vivo"||id=="pinny-peak-momentum")
            {
                int upgrade=id=="legionario-acero-vivo"?0:1;
                var payloads=(source??Array.Empty<CompositeEffectProfile>()).Where(p=>p!=null&&p.Enabled).SelectMany(p=>p.Payloads??Array.Empty<EffectPayload>()).Where(p=>Active(p)&&p.StackLimitTrick==upgrade).ToArray();
                if(payloads.Length==0)return Empty(es);
                var extra=new StringBuilder(es?"ESCALADOR permite acumular más veces sus efectos.":"ESCALATOR allows its effects to stack more times.");
                foreach(var p in payloads)Field(extra,es?"Acumulaciones adicionales":"Additional stacks",p.AdditionalStacks,"",es,true);
                return extra.ToString();
            }
            var profiles=(source??Array.Empty<CompositeEffectProfile>()).Where(p=>p!=null&&p.Enabled&&p.RequiredTrick==slot).ToArray();
            var parts=new List<string>();
            var statistics=new List<string>();
            foreach(var profile in profiles)
            {
                // The Alarde runtime always dispatches on kills; its serialized Trigger is ignored.
                var triggerKind=escalator?profile.Trigger:EffectTrigger.Kills;
                string kind=escalator||id=="dagata-caza-de-brasas"?(es?"ESCALADOR: ":"ESCALATOR: "):"";
                if(triggerKind==EffectTrigger.Kills)kind=(es?"ALARDE: ":"TRIUMPH: ")+kind;
                string trigger=triggerKind==EffectTrigger.BasicHits?(es?"al acertar ataques básicos":"when landing basic attacks"):
                    triggerKind==EffectTrigger.Kills?(es?"al derrotar enemigos":"when defeating enemies"):(es?"periódicamente":"periodically");
                if(kind.Length==0)trigger=char.ToUpperInvariant(trigger[0])+trigger.Substring(1);
                foreach(var p in profile.Payloads??Array.Empty<EffectPayload>())
                {
                    if(!Active(p))continue;
                    if((p.Target==EffectTarget.AlliesInArea||p.Target==EffectTarget.EnemiesInArea)&&p.TargetLimit<=0)continue;
                    string action=kind+trigger+", "+Action(p,es)+".";
                    if(p.PersistBetweenRounds)action+=es?" Persiste entre rondas.":" Persists between rounds.";
                    parts.Add(action);
                    var paragraph=new StringBuilder();
                    PayloadFields(paragraph,p,es);
                    Field(paragraph,triggerKind==EffectTrigger.BasicHits?(es?"Impactos para activarse":"Hits to activate"):
                        triggerKind==EffectTrigger.Kills?(es?"Bajas para activarse":"Kills to activate"):(es?"Intervalo de activación":"Activation interval"),profile.Every,triggerKind==EffectTrigger.Time?" s":"",es);
                    Field(paragraph,es?"Activaciones máximas por ronda":"Maximum activations per round",profile.Charges,"",es);
                    if(profile.LifetimeSeconds>0&&!RoundEffectDuration.IsRoundLong(profile.LifetimeSeconds))Field(paragraph,es?"Duración del disparador":"Trigger lifetime",profile.LifetimeSeconds," s",es);
                    if(paragraph.Length>0)
                        statistics.Add(EffectName(p.Effect,es)+paragraph);
                }
            }
            if(parts.Count==0)return Empty(es);
            return string.Join("\n",parts)+(statistics.Count>0?"\n\n"+string.Join("\n\n",statistics):"");
        }
        static string Empty(bool es)=>es?"No hay efectos configurados.":"No effects are configured.";
        public static string Action(EffectPayload p,bool es,string destination=null)
        {
            string name=EffectName(p.Effect,es);
            string target=destination??(p.Target==EffectTarget.Self?(es?"a sí mismo":"to self"):
                p.Target==EffectTarget.NearestAlly?(es?"al aliado más cercano":"to the nearest ally"):
                p.Target==EffectTarget.NearestEnemy?(es?"al enemigo más cercano":"to the nearest enemy"):
                p.Target==EffectTarget.AlliesInArea?(es?"a los aliados en un área":"to allies in an area"):(es?"a los enemigos en un área":"to enemies in an area"));
            if(p.Target==EffectTarget.Self&&destination==null)
            {
                if(p.Effect==RuleEffectId.MaxHealthAdd)return es?"aumenta su vida máxima":"increases maximum health";
                if(p.Effect==RuleEffectId.Heal)return es?"se CURA":"HEALS itself";
                if((p.Effect==RuleEffectId.DamageAdd||p.Effect==RuleEffectId.DamageMultiply)&&p.DamageScope!=EffectDamageScope.All)
                    return (es?"obtiene ":"gains ")+name+(p.DamageScope==EffectDamageScope.Basic?(es?" para sus ataques básicos":" for basic attacks"):(es?" para SUPER":" for SUPER"));
                return (es?"obtiene ":"gains ")+name;
            }
            return (es?"aplica ":"applies ")+name+" "+target;
        }
        public static void Field(StringBuilder text,string label,float value,string suffix,bool es,bool plus=false)
        {if(Visible(value))text.Append('\n').Append(label).Append(": ").Append(plus?"+":"").Append(CountUnits(N(value)+suffix)).Append('.');}
        public static void PayloadFields(StringBuilder text,EffectPayload p,bool es,bool showTargetLimit=true)
        {
            string name=EffectName(p.Effect,es);string label=name,suffix="";
            switch(p.Effect)
            {
                case RuleEffectId.Enrage:
                    Field(text,es?"Velocidad de ataque adicional":"Additional attack speed",p.Amount," %",es,true);
                    Field(text,es?"Velocidad de movimiento adicional":"Additional movement speed",p.SecondaryAmount," %",es,true);break;
                default:
                    if(BasicEffectAssignment.HasAmount(p.Effect))
                    {
                        switch(p.Effect)
                        {
                            case RuleEffectId.Heal:case RuleEffectId.Regeneration:label=es?"CURACIÓN":"HEALING";break;
                            case RuleEffectId.DirectDamage:label=es?"Daño":"Damage";break;
                            case RuleEffectId.Burn:case RuleEffectId.Poison:label=es?"Daño por pulso":"Damage per tick";break;
                            case RuleEffectId.AbsorptionShield:label=es?"Vida del ESCUDO":"SHIELD health";break;
                            case RuleEffectId.ReductionShield:case RuleEffectId.WeaknessPercent:case RuleEffectId.WeaknessSubtract:label=es?"Reducción de daño":"Damage reduction";break;
                            case RuleEffectId.DamageAdd:case RuleEffectId.DamageMultiply:label=p.DamageScope==EffectDamageScope.Basic?(es?"Daño básico adicional":"Additional basic damage"):p.DamageScope==EffectDamageScope.Super?(es?"Daño adicional de SUPER":"Additional SUPER damage"):(es?"Daño adicional":"Additional damage");break;
                            case RuleEffectId.MaxHealthAdd:label=es?"Vida máxima adicional":"Additional maximum health";break;
                            case RuleEffectId.AntiHeal:label=es?"Reducción de CURACIÓN":"HEALING reduction";break;
                            case RuleEffectId.EnergyDrain:label=es?"Energía disipada":"Energy drained";break;
                            case RuleEffectId.Recharge:case RuleEffectId.RechargeOverTime:label=es?"Energía recibida":"Energy received";break;
                            case RuleEffectId.Totem:label=es?"Vida al revivir":"Health on revival";break;
                            case RuleEffectId.Push:label=es?"EMPUJE":"PUSH";suffix=es?" casillas":" tiles";break;
                            case RuleEffectId.ShieldBreakerAdd:case RuleEffectId.ShieldBreakerMultiply:label=es?"Daño adicional a ESCUDOS":"Additional damage to SHIELDS";break;
                        }
                        if(new[]{RuleEffectId.ReductionShield,RuleEffectId.Slow,RuleEffectId.DamageMultiply,RuleEffectId.VulnerabilityPercent,RuleEffectId.WeaknessPercent,RuleEffectId.AntiHeal,RuleEffectId.Totem,RuleEffectId.ShieldBreakerMultiply}.Contains(p.Effect))suffix=" %";
                        Field(text,label,p.Amount,suffix,es,p.Effect==RuleEffectId.DamageAdd||p.Effect==RuleEffectId.MaxHealthAdd);
                    }
                    break;
            }
            if(p.Effect==RuleEffectId.MaxHealthAdd)Field(text,es?"CURACIÓN":"HEALING",p.SecondaryAmount,"",es);
            if(p.Effect==RuleEffectId.Totem)Field(text,es?"Demora al revivir":"Revival delay",p.SecondaryAmount," s",es);
            if(showTargetLimit&&(p.Target==EffectTarget.AlliesInArea||p.Target==EffectTarget.EnemiesInArea))Field(text,es?"Objetivos máximos":"Maximum targets",p.TargetLimit,"",es);
            if(BasicEffectAssignment.HasDuration(p.Effect)&&!RoundEffectDuration.IsRoundLong(p.DurationSeconds))Field(text,es?"Duración":"Duration",p.DurationSeconds," s",es);
            if(BasicEffectAssignment.HasInterval(p.Effect))Field(text,es?"Intervalo":"Interval",p.IntervalSeconds," s",es);
            if(p.Stacking==EffectStacking.Accumulate)Field(text,es?"Acumulaciones máximas":"Maximum stacks",p.MaxStacks,"",es);
        }
    }
}
