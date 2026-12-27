using System;
using System.Collections.Generic;
using System.Linq;

namespace MonsterPouch.Gameplay.Match
{
    // Append-only serialized IDs. Do not rename existing character/ability IDs.
    public enum RuleEffectId { Heal,Regeneration,ReductionShield,AbsorptionShield,Invulnerable,Antidote,Totem,
        DirectDamage,Burn,Poison,GumExplosives,DamageAdd,DamageMultiply,VulnerabilityAdd,VulnerabilityPercent,
        WeaknessSubtract,WeaknessPercent,Slow,Enrage,RootGum,RootVines,Focus,Stun,JumpCells,JumpTarget,
        Lengthen,Shorten,Shrink,Triumph,Escalator,AntiHeal,ShieldBreakerMultiply,ShieldBreakerAdd,EnergyDrain,
        Curse,Inhibit,Disarm,RechargeOverTime,Recharge,Clone,Isolation,Solitary,Execute,Propagation,Piercing,
        Push,Invisible,Taunt,ReflectConcentrated,ReflectJoint,ReflectMirror,Immovable,Pull,Confusion,Absorb,MaxHealthAdd }
    public enum EffectDamageScope { All=0,Basic=1,Super=2 }
    public enum EffectTarget { Self,NearestAlly,NearestEnemy,AlliesInArea,EnemiesInArea }
    public enum EffectTrigger { Time,BasicHits,Kills }
    public enum EffectStacking { RefreshStrongest,Accumulate }
    [Serializable] public sealed class EffectPayload
    {
#if !ERONYA_BOT_BETA
        internal EffectPayload WithAmount(float amount)
        {
            var next = (EffectPayload)MemberwiseClone();
            next.Amount = amount;
            return next;
        }
#endif
        public RuleEffectId Effect;
        public EffectDamageScope DamageScope;
        public float Amount=1, SecondaryAmount;
        public float DurationSeconds=1, IntervalSeconds=1;
        public EffectTarget Target;
        public int TargetLimit=1;
        public AbilityAreaDefinition Area=new AbilityAreaDefinition {Shape=AbilityAreaShape.Diamond,DiamondRadius=0,IncludeCenter=true};
        public EffectStacking Stacking;
        public int MaxStacks=1;
        public int StackLimitTrick=-1, AdditionalStacks;
        public bool PersistBetweenRounds; // Only this match-owned copy persists; new OwnedUnit starts empty.
    }
    [Serializable] public sealed class CompositeEffectProfile
    {
        public bool Enabled;
        public int RequiredTrick=-1; // -1 = passive; 0..2 = purchased trick slot.
        public EffectTrigger Trigger;
        public float Every=1;
        public int Charges; // zero = no trigger limit, independent of stack cap.
        public float LifetimeSeconds; // zero = rest of combat.
        public EffectPayload[] Payloads=Array.Empty<EffectPayload>();
#if !ERONYA_BOT_BETA
        internal CompositeEffectProfile WithAmount(int slot, float amount)
        {
            var next = (CompositeEffectProfile)MemberwiseClone();
            next.Payloads = (EffectPayload[])Payloads.Clone();
            next.Payloads[slot] = Payloads[slot].WithAmount(amount);
            return next;
        }
#endif
    }
    [Serializable] public sealed class CharacterEffectProfiles
    {
        public CompositeEffectProfile[] Alarde=Array.Empty<CompositeEffectProfile>();
        public CompositeEffectProfile[] Escalator=Array.Empty<CompositeEffectProfile>();
#if !ERONYA_BOT_BETA
        internal CharacterEffectProfiles WithEscalationAmount(int row, int slot, float amount)
        {
            var next = (CharacterEffectProfiles)MemberwiseClone();
            next.Escalator = (CompositeEffectProfile[])Escalator.Clone();
            next.Escalator[row] = Escalator[row].WithAmount(slot, amount);
            return next;
        }
#endif
    }
    [Serializable] public sealed class GlobalEffectRules
    {
        public RuleEffectId[] AntidoteCures={RuleEffectId.Burn,RuleEffectId.Poison,RuleEffectId.GumExplosives,RuleEffectId.RootGum,RuleEffectId.RootVines,RuleEffectId.Stun,RuleEffectId.Slow,RuleEffectId.Taunt,RuleEffectId.AntiHeal,RuleEffectId.VulnerabilityPercent,RuleEffectId.Focus};
        public RuleEffectId[] ImmovableBlocks={RuleEffectId.Slow,RuleEffectId.Stun,RuleEffectId.RootGum,RuleEffectId.RootVines,RuleEffectId.VulnerabilityPercent,RuleEffectId.Push,RuleEffectId.Pull,RuleEffectId.Taunt,RuleEffectId.Focus};
        public float ShrinkScale=.8f;
        public EffectPayload[] ShrinkEffects=Array.Empty<EffectPayload>();
        public bool Cures(RuleEffectId id)=>EffectCatalog.CanCleanse(id)&&Array.IndexOf(AntidoteCures??Array.Empty<RuleEffectId>(),id)>=0;
        public bool Blocks(RuleEffectId id)=>EffectCatalog.CanBlock(id)&&Array.IndexOf(ImmovableBlocks??Array.Empty<RuleEffectId>(),id)>=0;
    }
    public sealed class EffectCatalogEntry
    {
        public readonly RuleEffectId Id; public readonly string Spanish,English,Consumer;public readonly bool PayloadImplemented;
        public EffectCatalogEntry(RuleEffectId id,string es,string en,string consumer,bool implemented=false){Id=id;Spanish=es;English=en;Consumer=consumer;PayloadImplemented=implemented;}
    }
    public static class EffectCatalog
    {
        static EffectCatalogEntry E(RuleEffectId id,string es,string en,string consumer,bool ready=false)=>new EffectCatalogEntry(id,es,en,consumer,ready);
        public static readonly EffectCatalogEntry[] All={
            E(RuleEffectId.Heal,"Curación instantánea","Instant healing","EronyaHeal / Heal",true),
            E(RuleEffectId.Regeneration,"Regeneración","Regeneration","EronyaPeriodicLedger",true),
            E(RuleEffectId.ReductionShield,"Escudo reductor","Reduction shield","EronyaApplyStatus / damage reduction",true),
            E(RuleEffectId.AbsorptionShield,"Escudo de absorción","Absorption shield","EronyaShieldLedger",true),
            E(RuleEffectId.Invulnerable,"Invulnerabilidad","Invulnerability","InvulnerableUntil / damage pipeline",true),
            E(RuleEffectId.Antidote,"Antídoto","Antidote","ApplyRuleAntidote / global membership",true),
            E(RuleEffectId.Totem,"Tótem","Totem","Temporary revival token / common death lifecycle",true),
            E(RuleEffectId.DirectDamage,"Daño instantáneo","Instant damage","EronyaDealDamage / DirectDamage",true),
            E(RuleEffectId.Burn,"Quemadura","Burn","EronyaPeriodicLedger / legacy burns",true),
            E(RuleEffectId.Poison,"Envenenamiento","Poison","EronyaPeriodicLedger",true),
            E(RuleEffectId.GumExplosives,"Explosivos de chicle","Gum explosives","Legacy ChocolateSource; generic delivery pending"),
            E(RuleEffectId.DamageAdd,"Daño sumado","Added damage","Rule runtime modifier",true),
            E(RuleEffectId.DamageMultiply,"Daño multiplicado","Multiplied damage","Rule runtime modifier",true),
            E(RuleEffectId.VulnerabilityAdd,"Vulnerabilidad sumada","Added vulnerability","Generic incoming modifier pending"),
            E(RuleEffectId.VulnerabilityPercent,"Vulnerabilidad porcentual","Percent vulnerability","Legacy WeakUntil; generic payload pending"),
            E(RuleEffectId.WeaknessSubtract,"Debilitación restada","Subtracted weakness","Generic outgoing modifier pending"),
            E(RuleEffectId.WeaknessPercent,"Debilitación porcentual","Percent weakness","Outgoing damage reduction",true),
            E(RuleEffectId.Slow,"Ralentización","Slow","EronyaApplyStatus / Radiation",true),
            E(RuleEffectId.Enrage,"Enfado","Enrage","Rule attack/movement modifiers",true),
            E(RuleEffectId.RootGum,"Inmovilización: chicle","Immobilization: gum","Eronya root / legacy gum",true),
            E(RuleEffectId.RootVines,"Inmovilización: raíces","Immobilization: vines","Eronya root / trap",true),
            E(RuleEffectId.Focus,"Molestia","Focus","Legacy FocusTarget; generic target contract pending"),
            E(RuleEffectId.Stun,"Aturdimiento","Stun","EronyaApplyStatus / Stun",true),
            E(RuleEffectId.JumpCells,"Salto por casillas","Jump by cells","Dagata/Minra displacement; generic trajectory pending"),
            E(RuleEffectId.JumpTarget,"Salto a objetivo","Jump to target","Dagata/Minra displacement; generic trajectory pending"),
            E(RuleEffectId.Lengthen,"Alargamiento","Lengthen","Legacy character range; generic modifier pending"),
            E(RuleEffectId.Shorten,"Acortamiento","Shorten","Runtime consumer pending"),
            E(RuleEffectId.Shrink,"Encogimiento","Shrink","Global payload list and reversible actor visual scale",true),
            E(RuleEffectId.Triumph,"Alarde","Triumph","Per-character kill composite",true),
            E(RuleEffectId.Escalator,"Escalador","Escalator","Per-character timed/hit/kill composite",true),
            E(RuleEffectId.AntiHeal,"Anticura","Anti-heal","EronyaAntiHeal / ApplyAntiHeal",true),
            E(RuleEffectId.ShieldBreakerMultiply,"Rompehielos multiplicado","Multiplied shield breaker","Legacy shield damage; generic payload pending"),
            E(RuleEffectId.ShieldBreakerAdd,"Rompehielos sumado","Added shield breaker","Generic shield modifier pending"),
            E(RuleEffectId.EnergyDrain,"Disipación","Energy drain","EronyaDrainMana / legacy energy",true),
            E(RuleEffectId.Curse,"Maldición","Curse","Next preparation contract pending"),
            E(RuleEffectId.Inhibit,"Inhibidor","Inhibit","Generic ability-block contract pending"),
            E(RuleEffectId.Disarm,"Desarmar","Disarm","ApplyBasicDisarm / attack-block slot",true),
            E(RuleEffectId.RechargeOverTime,"Recarga en el tiempo","Recharge over time","Generic pulse consumer pending"),
            E(RuleEffectId.Recharge,"Recarga instantánea","Instant recharge","EronyaManaLedger / AddEnergy",true),
            E(RuleEffectId.Clone,"Clonación","Cloning","Character summon consumer; generic clone contract pending"),
            E(RuleEffectId.Isolation,"Aislamiento","Isolation","Character-specific damage; generic payload pending"),
            E(RuleEffectId.Solitary,"Solitario","Solitary","Generic neighborhood contract pending"),
            E(RuleEffectId.Execute,"Fructífero","Execution","Tauruk/legacy lethal attacks; generic threshold pending"),
            E(RuleEffectId.Propagation,"Propagación","Propagation","Character-specific propagation; generic round identity pending"),
            E(RuleEffectId.Piercing,"Perforación","Piercing","Martio/Alvora trajectories; generic projectile contract pending"),
            E(RuleEffectId.Push,"Empuje","Push","EronyaPush / TryReposition",true),
            E(RuleEffectId.Invisible,"Invisibilidad","Invisibility","StealthUntil",true),
            E(RuleEffectId.Taunt,"Provocación","Taunt","EronyaApplyStatus / TauntTarget",true),
            E(RuleEffectId.ReflectConcentrated,"Reflejación concentrada","Concentrated reflection","Faction reflection; generic route pending"),
            E(RuleEffectId.ReflectJoint,"Reflejación conjunta","Joint reflection","Faction/legacy reflection; generic route pending"),
            E(RuleEffectId.ReflectMirror,"Reflejación espejo","Mirror reflection","Mara reflection; generic packet ownership pending"),
            E(RuleEffectId.Immovable,"Inamovible","Immovable","RuleBlocks / global membership",true),
            E(RuleEffectId.Pull,"Jalón","Pull","Hook motion; generic endpoint contract pending"),
            E(RuleEffectId.Confusion,"Confusión","Confusion","Temporary combat team / original round ownership",true),
            E(RuleEffectId.MaxHealthAdd,"Vida máxima sumada","Added maximum health","Match-owned maximum health and healing",true),
            E(RuleEffectId.Absorb,"Absorción","Absorption","Character damage sharing; generic recursion contract pending")
        };
        public static EffectCatalogEntry Get(RuleEffectId id)=>All.First(e=>e.Id==id);
        public static bool IsUnitStatus(RuleEffectId id)=>id!=RuleEffectId.DirectDamage&&id!=RuleEffectId.Heal&&id!=RuleEffectId.Recharge&&id!=RuleEffectId.JumpCells&&id!=RuleEffectId.JumpTarget&&id!=RuleEffectId.MaxHealthAdd;
        public static bool CanPayload(RuleEffectId id)=>Get(id).PayloadImplemented&&id!=RuleEffectId.Triumph&&id!=RuleEffectId.Escalator;
        public static bool CanAccumulate(RuleEffectId id)=>new[]{RuleEffectId.Regeneration,RuleEffectId.ReductionShield,RuleEffectId.AbsorptionShield,RuleEffectId.Burn,RuleEffectId.Poison,RuleEffectId.DamageAdd,RuleEffectId.DamageMultiply,RuleEffectId.Slow,RuleEffectId.Enrage,RuleEffectId.AntiHeal}.Contains(id);
        public static bool CanCleanse(RuleEffectId id)=>new[]{RuleEffectId.Burn,RuleEffectId.Poison,RuleEffectId.GumExplosives,RuleEffectId.RootGum,RuleEffectId.RootVines,RuleEffectId.Stun,RuleEffectId.Slow,RuleEffectId.Taunt,RuleEffectId.AntiHeal,RuleEffectId.VulnerabilityPercent,RuleEffectId.Focus,RuleEffectId.Pull,RuleEffectId.WeaknessPercent,RuleEffectId.Disarm,RuleEffectId.Confusion}.Contains(id);
        public static bool CanBlock(RuleEffectId id)=>CanCleanse(id)||id==RuleEffectId.Push;
        public static void Validate(GlobalEffectRules rules)
        {
            if(rules==null||rules.ShrinkScale<=0||float.IsNaN(rules.ShrinkScale)||float.IsInfinity(rules.ShrinkScale))throw new InvalidOperationException("Invalid global effect rules.");
            if((rules.AntidoteCures??Array.Empty<RuleEffectId>()).Any(id=>!CanCleanse(id))||(rules.ImmovableBlocks??Array.Empty<RuleEffectId>()).Any(id=>!CanBlock(id)))throw new InvalidOperationException("Global membership has no unit-status consumer.");
            if((rules.ShrinkEffects??Array.Empty<EffectPayload>()).Any(p=>p==null||p.Effect==RuleEffectId.Shrink))throw new InvalidOperationException("Recursive shrink composition.");
            Validate(new CompositeEffectProfile {Enabled=true,Payloads=rules.ShrinkEffects});
        }
        public static void Validate(CompositeEffectProfile p)
        {
            if(p==null||!p.Enabled)return;
            if(p.RequiredTrick < -1 || p.RequiredTrick>2||p.Charges<0||p.Every<=0||float.IsNaN(p.Every)||float.IsInfinity(p.Every)||p.LifetimeSeconds<0)throw new InvalidOperationException("Invalid composite trigger.");
            foreach(var effect in p.Payloads??Array.Empty<EffectPayload>()) {
                if(effect!=null&&effect.PersistBetweenRounds&&effect.Effect!=RuleEffectId.MaxHealthAdd&&(effect.Target!=EffectTarget.Self || (effect.Effect!=RuleEffectId.Enrage&&effect.Effect!=RuleEffectId.DamageAdd&&effect.Effect!=RuleEffectId.DamageMultiply)))throw new InvalidOperationException("Persistent payload must be a self modifier.");
                if(effect==null||!CanPayload(effect.Effect))throw new InvalidOperationException("Effect has no generic consumer.");
                if(effect.Stacking==EffectStacking.Accumulate&&!CanAccumulate(effect.Effect))throw new InvalidOperationException("This effect refreshes; magnitude stacking is unavailable.");
                if(!Enum.IsDefined(typeof(EffectDamageScope),effect.DamageScope))throw new InvalidOperationException("Invalid damage scope.");
                if(effect.Amount<0||effect.SecondaryAmount<0||float.IsNaN(effect.Amount)||float.IsInfinity(effect.Amount)||float.IsNaN(effect.SecondaryAmount)||float.IsInfinity(effect.SecondaryAmount)||float.IsNaN(effect.DurationSeconds)||float.IsInfinity(effect.DurationSeconds)||float.IsNaN(effect.IntervalSeconds)||float.IsInfinity(effect.IntervalSeconds)||effect.DurationSeconds<0||effect.IntervalSeconds<=0||effect.MaxStacks<1||effect.StackLimitTrick < -1||effect.StackLimitTrick>2||effect.AdditionalStacks<0||effect.TargetLimit<1||effect.Area==null)throw new InvalidOperationException("Invalid effect payload.");
            }
        }
    }
}
