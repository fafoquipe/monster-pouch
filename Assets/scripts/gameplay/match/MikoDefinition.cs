using System;

namespace MonsterPouch.Gameplay.Match
{
    // A Whelp: IsMonster stays false and its ID is NOT in EronyaRoster's leader/Erony set.
    public static class MikoDefinition
    {
        public const string Id = "miko", Grip = "miko-canopy-grip", Reach = "miko-long-vines",
            Momentum = "miko-branch-rhythm", Shield = "miko-victory-shell";

        static AbilityParameter P(string key, float value) => new AbilityParameter { Key=key, Value=value };
        static TrickDefinition Skill(string id, string es, string en, string description, int cost,
            params AbilityParameter[] parameters) => new TrickDefinition {
                Id=id, EffectId=id, Trigger=AbilityTrigger.Passive, Name=es, NameEs=es, NameEn=en,
                Description=description, Cost=cost, Parameters=parameters
            };

        public static UnitDefinition Create() => new UnitDefinition {
            Id=Id, DisplayName="Miko", IsMonster=false, Ruleset=CombatRuleset.Eronya,
            UsesDocumentedRules=true, HasProvisionalBalance=true,
            SourceDocument="QA32; decisiones expresas del usuario; balance inicial editable",
            MaxHealth=30, Damage=3, AttackInterval=1f, AttackWindup=.2f,
            AttackHold=0, AttackRecovery=0, AttackRange=1, AttackKind=AttackKind.Melee,
            MoveInterval=.65f, IQSpeed=7, BaseCost=3, Formation=FormationPreference.FrontMiddle,
            TargetPolicy=TargetPolicy.NearestReachable,
            BasicAttackName="Manotazo", BasicAttackNameEs="Manotazo", BasicAttackNameEn="Palm tap",
            BasicAttackDescription="Daño: {basicDamage}. Alcance inicial: {basicRange}. Cada {basicInterval} s.",
            EnergyMax=0, EnergyPerAttack=0, EnergyOnDamage=0, EnergyPerSecond=0,
            BaseAbility=null,
            PassiveAbility=Skill(Grip,"De rama en rama","Canopy grip",
                "Se acerca y se agarra a un enemigo cuerpo a cuerpo. Sigue siendo atacable y sigue sus movimientos. " +
                "Golpea por {basicDamage} cada {basicInterval} s; si hay otro enemigo a {chainRange} casilla, " +
                "salta sobre él cada {chainInterval} s. Al morir su huésped se baja y vuelve a acercarse.",0,
                P("chainRange",1),P("chainInterval",.5f),P("jumpDuration",.2f),P("dismountDuration",.2f)),
            Tricks=new[] {
                Skill(Reach,"Lianas largas","Long vines",
                    "El encadenamiento alcanza {chainRange} casillas. El primer agarre sigue siendo cuerpo a cuerpo.",2,P("chainRange",2)),
                Skill(Momentum,"Ritmo de ramas","Branch rhythm",
                    "Cada salto consecutivo suma {damagePerJump} de daño, hasta +{maxBonus}. " +
                    "Se reinicia al romper la cadena y al empezar cada ronda.",3,P("damagePerJump",1),P("maxBonus",6)),
                Skill(Shield,"Coraza de triunfo","Victory shell",
                    "Cada enemigo que Miko derrota le otorga {shield} de escudo de absorción durante {duration} s. " +
                    "No se acumula. Absorbe daño antes que la vida.",3,P("shield",20),P("duration",3))
            }
        };
    }
}
