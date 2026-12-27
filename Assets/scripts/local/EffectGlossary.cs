using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Local
{
    public static class EffectGlossary
    {
        static readonly Dictionary<RuleEffectId,(string es,string en)> text = new Dictionary<RuleEffectId,(string,string)> {
            {RuleEffectId.Heal,("Recupera vida al instante.","Restores health immediately.")},
            {RuleEffectId.Regeneration,("Recupera vida a intervalos.","Restores health at intervals.")},
            {RuleEffectId.ReductionShield,("Reduce el daño que recibe quien lleva el escudo.","Reduces the damage its bearer takes.")},
            {RuleEffectId.AbsorptionShield,("El escudo pierde puntos antes de que el golpe quite vida.","The shield loses points before a hit takes health.")},
            {RuleEffectId.Invulnerable,("Protege de todo el daño mientras está activo.","Prevents all damage while active.")},
            {RuleEffectId.Antidote,("Elimina los estados que cura Antídoto. La casilla continúa activa.","Clears the statuses covered by Antidote. The tile remains active.")},
            {RuleEffectId.Totem,("Al caer, el portador revive tras una breve espera.","The bearer revives after a delay when defeated.")},
            {RuleEffectId.DirectDamage,("Quita vida en un solo impacto.","Deals damage in a single hit.")},
            {RuleEffectId.Burn,("El fuego causa daño a intervalos.","Fire deals damage at intervals.")},
            {RuleEffectId.Poison,("El veneno causa daño a intervalos.","Poison deals damage at intervals.")},
            {RuleEffectId.GumExplosives,("El chicle adherido inflige daño periódico.","Attached gum deals damage at intervals.")},
            {RuleEffectId.DamageAdd,("Suma una cantidad fija al daño.","Adds a fixed amount of damage.")},
            {RuleEffectId.DamageMultiply,("Multiplica el daño después de sumar los aumentos fijos.","Multiplies damage after flat bonuses are added.")},
            {RuleEffectId.VulnerabilityAdd,("Cada impacto que recibe el objetivo inflige daño adicional fijo.","Each incoming hit deals extra flat damage.")},
            {RuleEffectId.VulnerabilityPercent,("Aumenta en un porcentaje el daño que recibe el objetivo.","Increases incoming damage by a percentage.")},
            {RuleEffectId.WeaknessSubtract,("Resta una cantidad fija al daño que causa el objetivo.","Reduces the target’s outgoing damage by a flat amount.")},
            {RuleEffectId.WeaknessPercent,("Reduce en un porcentaje el daño que causa el objetivo.","Reduces the target’s outgoing damage by a percentage.")},
            {RuleEffectId.Slow,("Alarga el intervalo entre ataques: 50 % significa un 50 % más de tiempo; 100 %, el doble. El personaje sigue atacando. También afecta al movimiento según la habilidad.","Lengthens the interval between attacks: 50% adds 50% more time; 100% doubles it. The character keeps attacking. Also affects movement as specified by the ability.")},
            {RuleEffectId.Enrage,("Aumenta la velocidad de ataque o movimiento según la habilidad.","Speeds up attacks or movement as specified by the ability.")},
            {RuleEffectId.RootGum,("El chicle impide moverse. La unidad aún puede atacar.","Gum holds a unit in place. It can still attack.")},
            {RuleEffectId.RootVines,("Las raíces impiden moverse. La unidad aún puede atacar.","Roots hold a unit in place. It can still attack.")},
            {RuleEffectId.Focus,("Los aliados concentran sus ataques en el objetivo señalado.","Allies focus their attacks on the marked target.")},
            {RuleEffectId.Stun,("Interrumpe las acciones e impide atacar o moverse.","Interrupts actions and prevents attacks and movement.")},
            {RuleEffectId.JumpCells,("Salta la cantidad de casillas que indica la habilidad.","Jumps the number of tiles specified by the ability.")},
            {RuleEffectId.JumpTarget,("Salta hacia el objetivo elegido por la habilidad.","Jumps toward the ability’s chosen target.")},
            {RuleEffectId.Lengthen,("Aumenta el alcance del ataque.","Increases attack range.")},
            {RuleEffectId.Shorten,("Reduce el alcance del ataque.","Reduces attack range.")},
            {RuleEffectId.Shrink,("Reduce el tamaño del objetivo y aplica los efectos de Encogimiento.","Shrinks the target and applies the effects bundled with Shrink.")},
            {RuleEffectId.Triumph,("Al derrotar a un rival, activa los efectos de Alarde de ese personaje.","Defeating an enemy activates that character’s Triumph effects.")},
            {RuleEffectId.Escalator,("Acumula los beneficios que indica la ficha del personaje.","Builds up the bonuses listed on the character’s card.")},
            {RuleEffectId.AntiHeal,("Reduce la vida que recupera el objetivo al curarse.","Reduces the health the target gains from healing.")},
            {RuleEffectId.ShieldBreakerMultiply,("Multiplica el daño contra objetivos con escudo.","Multiplies damage against shielded targets.")},
            {RuleEffectId.ShieldBreakerAdd,("Añade daño fijo contra objetivos con escudo.","Adds flat damage against shielded targets.")},
            {RuleEffectId.EnergyDrain,("Quita energía de súper al objetivo.","Drains the target’s super energy.")},
            {RuleEffectId.Curse,("Impide recolocar al personaje en la siguiente preparación.","Prevents repositioning the character during the next preparation.")},
            {RuleEffectId.Inhibit,("Impide activar habilidades.","Prevents the use of abilities.")},
            {RuleEffectId.Disarm,("Impide realizar ataques básicos.","Prevents basic attacks.")},
            {RuleEffectId.RechargeOverTime,("Entrega energía a intervalos.","Grants energy at intervals.")},
            {RuleEffectId.Recharge,("Entrega energía al instante.","Grants energy immediately.")},
            {RuleEffectId.Clone,("Crea una copia del personaje. El icono identifica al clon.","Creates a copy of the character. The icon marks the clone.")},
            {RuleEffectId.Isolation,("Aumenta el daño del básico contra un rival sin aliados cerca.","Boosts basic damage against an enemy with no allies nearby.")},
            {RuleEffectId.Solitary,("Aumenta el daño del básico cuando el atacante está solo.","Boosts basic damage while the attacker has no allies nearby.")},
            {RuleEffectId.Execute,("El siguiente impacto derrota a un rival bajo el umbral de vida.","The next hit defeats an enemy below the health threshold.")},
            {RuleEffectId.Propagation,("El efecto alcanza otros objetivos desde su primer objetivo.","Spreads an effect from its first target to others.")},
            {RuleEffectId.Piercing,("El proyectil atraviesa rivales y sigue su recorrido.","The projectile passes through enemies and keeps travelling.")},
            {RuleEffectId.Push,("Desplaza al objetivo lejos del origen del empuje.","Moves the target away from the source of the push.")},
            {RuleEffectId.Invisible,("Impide que los rivales elijan a la unidad como objetivo.","Prevents enemies from selecting the unit as their target.")},
            {RuleEffectId.Taunt,("Obliga a los rivales afectados a centrarse en quien provoca.","Forces affected enemies to focus on the taunting unit.")},
            {RuleEffectId.ReflectConcentrated,("Devuelve el daño recibido a un solo rival.","Returns incoming damage to a single enemy.")},
            {RuleEffectId.ReflectJoint,("Devuelve a cada atacante parte de su propio daño.","Returns a portion of each attacker’s own damage.")},
            {RuleEffectId.ReflectMirror,("Devuelve el ataque al origen con sus efectos y su área.","Sends an attack back to its source with its effects and area.")},
            {RuleEffectId.Immovable,("Bloquea los controles incluidos en Inamovible.","Blocks the control effects covered by Immovable.")},
            {RuleEffectId.Pull,("Acerca al rival mientras dura el arrastre.","Draws the enemy closer for the duration of the pull.")},
            {RuleEffectId.Confusion,("El rival cambia de bando temporalmente.","The enemy temporarily changes sides.")},
            {RuleEffectId.Absorb,("Asume parte del daño de los aliados en el área.","Takes a share of damage directed at allies in the area.")},
            {RuleEffectId.MaxHealthAdd,("Aumenta la vida máxima del personaje.","Raises the character’s maximum health.")}
        };
        public static string Meaning(RuleEffectId id,bool spanish)
        {
            var entry=text[id];
            return spanish?entry.es:entry.en;
        }
    }
}
