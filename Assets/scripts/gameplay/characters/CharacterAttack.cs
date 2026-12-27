using MonsterPouch.Gameplay.Match;
using UnityEngine;
namespace MonsterPouch.Gameplay.Characters
{
    [CreateAssetMenu(menuName="Monster Pouch/Characters/Attack")]
    public sealed class CharacterAttack : ScriptableObject
    {
        public bool EffectsAuthored;
        public BasicEffectAssignment[] BasicEffects=System.Array.Empty<BasicEffectAssignment>();
        public BasicEffectAssignment[] EffectiveEffects() => EffectsAuthored ? BasicEffectAssignment.Copy(BasicEffects) :
            BasicEffectAssignment.Legacy(SlowPercent,SlowDuration,BurnDamage,BurnDuration,StunDuration,EnergyDrain,DisarmDuration,AllyHeal);
        public AttackKind Kind;
        [Range(0,100)] public float SlowPercent;
        [Min(0)] public float SlowDuration;
        [Min(0)] public float BurnDamage,BurnDuration;
        [Min(0)] public float StunDuration;
        [Min(0)] public float EnergyDrain,DisarmDuration;
        public bool Piercing;
        [Min(0)] public float AllyHeal,TravelRange,Width;
        public AbilityAreaDefinition RangeArea=new AbilityAreaDefinition();
        public AbilityAreaDefinition ImpactArea=new AbilityAreaDefinition();
        public bool ImpactAtCaster;
        public string DisplayName;
        public string DisplayNameEs,DisplayNameEn;
        [HideInInspector] public string AutoDisplayNameEs,AutoDisplayNameEn;
        [TextArea] public string Description;
        [Min(0)] public int Damage;
        [Min(1)] public int Range;
        [Min(.01f)] public float Interval,Windup;
        public float Hold=-1,Recovery=-1;
        [Min(.1f)] public float ProjectileSpeed=10;
        public MonsterPouch.Gameplay.Presentation.ProjectileVisualSlot[] ProjectileVisuals = System.Array.Empty<MonsterPouch.Gameplay.Presentation.ProjectileVisualSlot>();
        public GameObject ProjectilePrefab;
        public AudioClip Sound;
        public void Import(UnitDefinition d)
        {if(!EffectsAuthored||d.BasicEffectsAuthored){EffectsAuthored=d.BasicEffectsAuthored;BasicEffects=BasicEffectAssignment.Copy(d.BasicEffects);}Piercing=d.BasicPiercing;AllyHeal=d.BasicAllyHeal;TravelRange=d.BasicProjectileRange;Width=d.BasicProjectileWidth;ImpactArea=d.BasicImpactArea?.Copy()??new AbilityAreaDefinition();ImpactAtCaster=d.BasicImpactAtCaster;EnergyDrain=d.BasicEnergyDrain;DisarmDuration=d.BasicDisarmDuration;RangeArea=d.BasicRangeArea?.Copy()??new AbilityAreaDefinition();StunDuration=d.BasicStunDuration;BurnDamage=d.BasicBurnDamage;BurnDuration=d.BasicBurnDuration;SlowPercent=d.BasicSlowPercent;SlowDuration=d.BasicSlowDuration;Kind=d.AttackKind;DisplayName=d.BasicAttackName;DisplayNameEs=d.BasicAttackNameEs;DisplayNameEn=d.BasicAttackNameEn;Description=d.BasicAttackDescription;Damage=d.Damage;Range=d.AttackRange;Interval=d.AttackInterval;Windup=d.AttackWindup;Hold=d.AttackHold;Recovery=d.AttackRecovery;ProjectileSpeed=d.ProjectileSpeed;}
        public void Apply(UnitDefinition d)
        {d.BasicEffectsAuthored=EffectsAuthored;d.BasicEffects=BasicEffectAssignment.Copy(BasicEffects);d.BasicPiercing=Piercing;d.BasicAllyHeal=AllyHeal;d.BasicProjectileRange=TravelRange;d.BasicProjectileWidth=Width;d.BasicImpactArea=ImpactArea?.Copy()??new AbilityAreaDefinition();d.BasicImpactAtCaster=ImpactAtCaster;d.BasicEnergyDrain=EnergyDrain;d.BasicDisarmDuration=DisarmDuration;d.BasicRangeArea=RangeArea?.Copy()??new AbilityAreaDefinition();d.BasicStunDuration=StunDuration;d.BasicBurnDamage=BurnDamage;d.BasicBurnDuration=BurnDuration;d.BasicSlowPercent=SlowPercent;d.BasicSlowDuration=SlowDuration;d.AttackKind=Kind;d.BasicAttackName=DisplayName;d.BasicAttackNameEs=DisplayNameEs;d.BasicAttackNameEn=DisplayNameEn;d.BasicAttackDescription=Description;d.Damage=Damage;d.AttackRange=Range;d.AttackInterval=Interval;d.AttackWindup=Windup;d.AttackHold=Hold;d.AttackRecovery=Recovery;d.ProjectileSpeed=ProjectileSpeed;}
    }
}
