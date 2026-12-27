using System;using System.Collections.Generic;
namespace MonsterPouch.Gameplay.Match { public static partial class RosterSheetText {
public const string Rows=@"alveyr-escudo-de-los-vientos|Provoca a los enemigos en un área, obtiene ESCUDO REDUCTOR y devuelve el daño recibido al enemigo más cercano con REFLEJACIÓN CONCENTRADA.\nReducción de daño: {reduction:percent} %.\nDaño reflejado: {reflectPercent} %.\nDuración: {duration} s.|Taunts enemies in an area, gains a REDUCTION SHIELD and returns incoming damage to the nearest enemy through CONCENTRATED REFLECTION.\nDamage reduction: {reduction:percent} %.\nReflected damage: {reflectPercent} %.\nDuration: {duration} s.
alveyr-paso-de-nube|SUPER gana RECARGA al impactar a un enemigo.\nEnergía recibida: {energyPerImpact}.\nEnergía máxima por lanzamiento: {manaPerCastCap}.|SUPER gains RECHARGE when hitting an enemy.\nEnergy received: {energyPerImpact}.\nMaximum energy per cast: {manaPerCastCap}.
alveyr-viento-disciplinado|Gana RECARGA al recibir ATURDIMIENTO o CURACIÓN efectiva.\nEnergía al recibir ATURDIMIENTO: {energyOnStun}.\nEnergía al recibir CURACIÓN: {energyOnHeal}.|Gains RECHARGE when STUNNED or effectively HEALED.\nEnergy when STUNNED: {energyOnStun}.\nEnergy when HEALED: {energyOnHeal}.
alveyr-circulo-de-calma|Al usar SUPER, aplica ANTÍDOTO a los aliados en un área.|When using SUPER, applies ANTIDOTE to allies in an area.
miko-canopy-grip|Salta sobre su rival y se agarra a él. Golpea más rápido al saltar entre enemigos.\nIntervalo entre saltos: {chainInterval} s.|Leaps onto an enemy and holds on. Attacks faster as he jumps between enemies.\nTime between jumps: {chainInterval} s.
miko-long-vines|Extiende sus saltos entre enemigos.\nAlcance: {chainRange} casillas.|Jumps farther between enemies.\nRange: {chainRange} tiles.
miko-branch-rhythm|Miko gana +{damagePerJump} de daño por cada salto consecutivo.\nBonificación máxima: +{maxBonus}.|Miko gains +{damagePerJump} damage with each consecutive jump.\nMaximum bonus: +{maxBonus}.
miko-victory-shell|ALARDEO: Miko obtiene ESCUDO al derrotar a un enemigo.\nEscudo: {shield} PV durante {duration} s.|TRIUMPH: Miko gains a SHIELD when he defeats an enemy.\nShield: {shield} HP for {duration} s.
cael-torbellino-de-hojas|Lanza un espadazo que daña y EMPUJA al enemigo, lo INMOVILIZA con RAÍCES y propaga esas RAÍCES a otros enemigos.\nDaño: {damage}.\nEMPUJE: {pushCells} casillas.\nDuración de RAÍCES: {rootDuration} s.\nEnemigos de PROPAGACIÓN: {propagationTargets}.\nIntervalo de PROPAGACIÓN: {propagationInterval} s.|Slashes an enemy, dealing damage, PUSHING and ROOTING them, then spreads those ROOTS to other enemies.\nDamage: {damage}.\nPUSH: {pushCells} tiles.\nROOT duration: {rootDuration} s.\nPROPAGATION targets: {propagationTargets}.\nPROPAGATION interval: {propagationInterval} s.
cael-hojas-tenaces|Las RAÍCES de SUPER duran más.\nDuración adicional: {extraRootDuration} s.|The ROOTS from SUPER last longer.\nAdditional duration: {extraRootDuration} s.
cael-savia-dorada|SUPER propaga sus RAÍCES a más enemigos en una zona mayor.\nEnemigos adicionales: {extraPropagationTargets}.|SUPER spreads its ROOTS to more enemies across a larger area.\nAdditional enemies: {extraPropagationTargets}.
cael-mandato-de-raiz-madre|Los enemigos INMOVILIZADOS por las RAÍCES de SUPER sufren VULNERABILIDAD mientras duren esas RAÍCES.\nDaño recibido adicional: {vulnerabilityPercent} %.|Enemies ROOTED by SUPER suffer VULNERABILITY while those ROOTS last.\nAdditional damage taken: {vulnerabilityPercent} %.
drayven-dominio-de-las-mareas|Al completar una serie de ataques, añade daño al golpe que completa la serie y aplica RALENTIZACIÓN al enemigo.\nAtaques para activarse: {everyHits}.\nDaño adicional: {damage}.\nRALENTIZACIÓN: {slowPercent} %.\nDuración: {duration} s.|After a series of attacks, adds damage to the hit that completes the series and SLOWS the enemy.\nAttacks to activate: {everyHits}.\nAdditional damage: {damage}.\nSLOW: {slowPercent} %.\nDuration: {duration} s.
drayven-marea-del-norte|Lanza bolas de agua a enemigos distintos, infligiendo daño y RALENTIZACIÓN.\nEnemigos alcanzados: {targets}.\nDaño: {damage}.\nRALENTIZACIÓN: {slowPercent} %.\nDuración: {duration} s.|Launches water orbs at different enemies, dealing damage and applying SLOW.\nEnemies targeted: {targets}.\nDamage: {damage}.\nSLOW: {slowPercent} %.\nDuration: {duration} s.
drayven-escarcha-del-puerto|SUPER alcanza a más enemigos y puede buscar objetivos más lejanos.\nEnemigos adicionales: {extraTargets}.|SUPER reaches more enemies and can seek targets farther away.\nAdditional enemies: {extraTargets}.
drayven-mar-obediente|Las bolas de agua de SUPER explotan, dañando y RALENTIZANDO a los enemigos cercanos.\nDaño de explosión: {explosionDamage}.|The water orbs from SUPER explode, damaging and SLOWING nearby enemies.\nExplosion damage: {explosionDamage}.
drayven-juramento-de-skeldris|SUPER aplica una RALENTIZACIÓN más intensa y duradera.\nRALENTIZACIÓN adicional: {extraSlowPercent} %.\nDuración adicional: {extraDuration} s.|SUPER applies a stronger and longer SLOW.\nAdditional SLOW: {extraSlowPercent} %.\nAdditional duration: {extraDuration} s.
korran-juramento-de-permanencia|Gana ESCUDO REDUCTOR tras permanecer inmóvil y lo pierde al moverse.\nTiempo inmóvil requerido: {stationarySeconds} s.\nReducción de daño: {damageReductionPercent} %.|Gains a REDUCTION SHIELD after standing still and loses it when moving.\nTime standing still: {stationarySeconds} s.\nDamage reduction: {damageReductionPercent} %.
korran-bastion-imperial|Golpea el suelo, dañando y EMPUJANDO a los enemigos en un área; después les aplica ATURDIMIENTO.\nDaño: {damage}.\nEMPUJE: {pushCells} casillas.\nATURDIMIENTO: {stunDuration} s.|Slams the ground, damaging and PUSHING enemies in an area, then STUNS them.\nDamage: {damage}.\nPUSH: {pushCells} tiles.\nSTUN: {stunDuration} s.
korran-raiz-de-piedra|SUPER inflige más daño y prolonga el ATURDIMIENTO.\nDaño adicional: {extraDamage}.\nATURDIMIENTO adicional: {extraStunDuration} s.|SUPER deals more damage and extends the STUN.\nAdditional damage: {extraDamage}.\nAdditional STUN: {extraStunDuration} s.
korran-mandato-firme|Gana AISLAMIENTO: sus ataques básicos y SUPER infligen más daño a enemigos sin aliados cercanos.\nDaño básico adicional: {basicBonusDamage}.\nDaño adicional de SUPER: {superBonusDamage}.|Gains ISOLATION: basic attacks and SUPER deal more damage to enemies without nearby allies.\nAdditional basic damage: {basicBonusDamage}.\nAdditional SUPER damage: {superBonusDamage}.
serya-avance-de-la-llama|Potencia a sus aliados y a sí misma para que sus ataques apliquen QUEMADURA a los enemigos.\nDaño de QUEMADURA por segundo: {burnDamage}.\nDuración de QUEMADURA: {burnDuration} s.\nDuración de la mejora: {duration} s.|Empowers allies and herself so their attacks apply BURN to enemies.\nBURN damage per second: {burnDamage}.\nBURN duration: {burnDuration} s.\nEmpowerment duration: {duration} s.
serya-combustion|La QUEMADURA de sus ataques y de los aliados potenciados se propaga a otros enemigos.\nEnemigos de PROPAGACIÓN: {propagationTargets}.\nIntervalo de PROPAGACIÓN: {propagationInterval} s.|BURN from her attacks and empowered allies spreads to other enemies.\nPROPAGATION targets: {propagationTargets}.\nPROPAGATION interval: {propagationInterval} s.
serya-frente-abrasador|Gana ENFADO por cada enemigo con QUEMADURA.\nVelocidad de ataque por enemigo: +{attackSpeedPerBurningEnemy} %.|Gains ENRAGE for each enemy affected by BURN.\nAttack speed per enemy: +{attackSpeedPerBurningEnemy} %.
serya-conquista|Se CURA periódicamente por cada enemigo con QUEMADURA.\nCURACIÓN por enemigo y segundo: {healPerBurningEnemy}.|Periodically HEALS herself for each enemy affected by BURN.\nHEALING per enemy per second: {healPerBurningEnemy}.
anuik-clone|Crea clones de sí mismo que comparten su Trick con menor eficacia.\nClones máximos en campo: {maxClones}.\nVida del clon: {health}.\nDaño del clon: {damage}.\nEficacia del Trick: {trickEfficiency} %.|Creates clones of himself that share his Trick at reduced effectiveness.\nMaximum clones on the field: {maxClones}.\nClone health: {health}.\nClone damage: {damage}.\nTrick effectiveness: {trickEfficiency} %.
anuik-totem|Al caer derrotado, TÓTEM le permite revivir una vez.\nVida al revivir: {healthPercent} %.|When defeated, TOTEM allows him to revive once.\nHealth on revival: {healthPercent} %.
anuik-second-revive|TÓTEM le permite revivir más veces al caer derrotado.\nReapariciones: {revives}.\nVida al revivir: {healthPercent} %.|TOTEM allows him to revive more times when defeated.\nRevivals: {revives}.\nHealth on revival: {healthPercent} %.
anuik-bounce|Sus ataques básicos rebotan hacia otro enemigo y le dan RECARGA al impactar.\nDaño del rebote: {bounceDamageMultiplier:percent} %.\nEnergía recibida: {energy}.|His basic attacks bounce to another enemy and grant RECHARGE on impact.\nBounce damage: {bounceDamageMultiplier:percent} %.\nEnergy received: {energy}.
anuik-revive-impact|Al caer derrotado definitivamente, explota, dañando y EMPUJANDO a los enemigos cercanos y aplicándoles ATURDIMIENTO.\nDaño: {damage}.\nEMPUJE: {pushCells} casillas.\nATURDIMIENTO: {stunDuration} s.|When defeated for the final time, explodes, damaging and PUSHING nearby enemies and applying STUN.\nDamage: {damage}.\nPUSH: {pushCells} tiles.\nSTUN: {stunDuration} s.
bugaloo-reflect|Provoca a los enemigos en un área y obtiene REFLEJACIÓN CONJUNTA para devolver a cada atacante su propio daño.\nDaño reflejado: {reflectPercent} %.\nDuración de REFLEJACIÓN CONJUNTA: {duration} s.\nDuración de PROVOCACIÓN: {tauntDuration} s.|Taunts enemies in an area and gains JOINT REFLECTION, returning each attacker's own damage.\nReflected damage: {reflectPercent} %.\nJOINT REFLECTION duration: {duration} s.\nTAUNT duration: {tauntDuration} s.
bugaloo-protection|Gana ESCUDO REDUCTOR mientras dura SUPER.\nReducción de daño: {reduction} %.|Gains a REDUCTION SHIELD while SUPER is active.\nDamage reduction: {reduction} %.
bugaloo-revenge|Mientras dura SUPER, ABSORBE parte del daño recibido por los aliados cercanos y lo refleja.\nDaño absorbido: {absorbPercent} %.|While SUPER is active, ABSORBS part of the damage taken by nearby allies and reflects it.\nDamage absorbed: {absorbPercent} %.
bugaloo-healing|La CURACIÓN que recibe es más efectiva.\nCURACIÓN adicional: {bonusPercent} %.|The HEALING he receives is more effective.\nAdditional HEALING: {bonusPercent} %.
kazuru-rising-rings|Otorga DAÑO SUMADO a sus aliados en un área y a sí mismo.\nDaño adicional: {damage}.\nDuración: {duration} s.|Grants ADDED DAMAGE to allies in an area and himself.\nAdditional damage: {damage}.\nDuration: {duration} s.
kazuru-ring-throw|Gana ALARGAMIENTO y lanza sus aros en ráfaga; el siguiente aro inflige menos daño.\nDaño del siguiente aro: {secondRingPercent} %.\nIntervalo de la ráfaga: {burstInterval} s.|Gains LENGTHEN and throws his rings in a burst; the following ring deals less damage.\nFollowing ring damage: {secondRingPercent} %.\nBurst interval: {burstInterval} s.
kazuru-last-halo|Gana INVULNERABILIDAD antes de caer derrotado, una vez por combate.\nDuración: {duration} s.|Gains INVULNERABILITY before being defeated, once per battle.\nDuration: {duration} s.
kazuru-renewal|Al usar SUPER, obtiene REGENERACIÓN.\nCURACIÓN por segundo: {heal}.\nDuración: {duration} s.|When using SUPER, gains REGENERATION.\nHEALING per second: {heal}.\nDuration: {duration} s.
popow-dash|Embiste atravesando a los enemigos hasta llegar al más lejano, infligiendo daño y ATURDIMIENTO.\nDaño: {damage}.\nATURDIMIENTO: {duration} s.|Charges through enemies toward the farthest one, dealing damage and applying STUN.\nDamage: {damage}.\nSTUN: {duration} s.
popow-dash-stun|SUPER aplica un ATURDIMIENTO más duradero.\nATURDIMIENTO adicional: {duration:delta:popow-dash} s.|SUPER applies a longer STUN.\nAdditional STUN: {duration:delta:popow-dash} s.
popow-sweep|Al completar una serie de ataques básicos, golpea también a los enemigos a los lados y les aplica ATURDIMIENTO.\nAtaques para activarse: {every}.\nDaño: {damage}.\nATURDIMIENTO: {duration} s.|After a series of basic attacks, also strikes enemies to the sides and STUNS them.\nAttacks to activate: {every}.\nDamage: {damage}.\nSTUN: {duration} s.
popow-dash-charge|Por cada enemigo embestido, se CURA y potencia su próximo ataque básico; SUPER deja de aplicar ATURDIMIENTO.\nDaño adicional por enemigo: {damage}.\nCURACIÓN por enemigo: {healPerEnemy}.|For each enemy charged through, HEALS himself and empowers his next basic attack; SUPER no longer applies STUN.\nAdditional damage per enemy: {damage}.\nHEALING per enemy: {healPerEnemy}.
sepora-storm|Dispara rayos contra varios enemigos y aumenta su velocidad de ataque mientras dura SUPER.\nEnemigos alcanzados: {targets}.\nDaño: {damageOverride}.\nVelocidad de ataque adicional: {speedPercent} %.\nDuración: {duration} s.|Fires lightning at several enemies and increases her attack speed while SUPER is active.\nEnemies targeted: {targets}.\nDamage: {damageOverride}.\nAdditional attack speed: {speedPercent} %.\nDuration: {duration} s.
sepora-stealth|Al bajar su vida, ella y los aliados en un área obtienen INVISIBILIDAD y aumentan su daño.\nUmbral de vida: {threshold} %.\nDuración: {duration} s.\nDaño adicional: {damagePercent} %.|When her health drops, she and allies in an area gain INVISIBILITY and increase their damage.\nHealth threshold: {threshold} %.\nDuration: {duration} s.\nAdditional damage: {damagePercent} %.
sepora-multishot|Sus ataques básicos y SUPER alcanzan a más enemigos; los rayos de SUPER cambian su daño.\nEnemigos básicos adicionales: {targets}.\nEnemigos adicionales de SUPER: {superTargets}.\nDaño de SUPER: {damageOverride}.|Her basic attacks and SUPER reach more enemies; the lightning from SUPER changes its damage.\nAdditional basic targets: {targets}.\nAdditional SUPER targets: {superTargets}.\nSUPER damage: {damageOverride}.
tauris-execute|Muerde a un enemigo y lo derrota al instante.\nEnergía recuperada: {recharge}.|Bites an enemy and defeats them instantly.\nEnergy restored: {recharge}.
tauris-mark|Al inicio de la ronda, ruge y aplica MALDICIÓN a los enemigos en un área, impidiendo que se recoloquen en la siguiente preparación; gana RECARGA por enemigo afectado.\nEnergía por enemigo: {energy}.|At the start of the round, roars and CURSES enemies in an area, preventing them from being repositioned during the next preparation; gains RECHARGE for each affected enemy.\nEnergy per enemy: {energy}.
alvora-resounding-note|Al completar una serie de ataques, lanza una nota musical mayor que daña a los enemigos y CURA a los aliados que atraviesa.\nAtaques para activarse: {every}.\nDaño: {damage}.\nCURACIÓN: {heal}.|After a series of attacks, releases a larger musical note that damages enemies and HEALS allies it passes through.\nAttacks to activate: {every}.\nDamage: {damage}.\nHEALING: {heal}.
alvora-triple-notes|Sus ataques básicos y PASIVA lanzan más notas musicales.\nProyectiles adicionales: {extraProjectiles}.|Her basic attacks and PASSIVE release more musical notes.\nAdditional projectiles: {extraProjectiles}.
alvora-reviving-notes|Sus notas musicales otorgan TÓTEM a los aliados que atraviesan.\nDuración de TÓTEM: {duration} s.\nVida al revivir: {healthPercent} %.\nDemora al revivir: {reviveDelay} s.|Her musical notes grant TOTEM to allies they pass through.\nTOTEM duration: {duration} s.\nHealth on revival: {healthPercent} %.\nRevival delay: {reviveDelay} s.
alvora-opening-confusion|Al inicio de la ronda, aplica CONFUSIÓN a un enemigo.\nDuración: {duration} s.|At the start of the round, applies CONFUSION to an enemy.\nDuration: {duration} s.
nidra-healing-petal|Lanza un pétalo enorme hacia el aliado más lejano que CURA a los aliados a su paso y a ella misma.\nCURACIÓN de la vida faltante: {missingHealthPercent} %.|Sends a huge petal toward the farthest ally, HEALING allies along its path and herself.\nHEALING of missing health: {missingHealthPercent} %.
nidra-cleansing-petal|SUPER aplica ANTÍDOTO a los aliados que alcanza.|SUPER applies ANTIDOTE to allies it reaches.
nidra-poisoned-petal|SUPER aplica ENVENENAMIENTO a los enemigos que alcanza.\nDaño por pulso: {damage}.\nDuración: {duration} s.\nIntervalo: {interval} s.|SUPER applies POISON to enemies it reaches.\nDamage per tick: {damage}.\nDuration: {duration} s.\nInterval: {interval} s.
nidra-recharging-petal|SUPER da RECARGA a los aliados que alcanza y a ella misma.\nEnergía recibida: {energy}.|SUPER grants RECHARGE to allies it reaches and to herself.\nEnergy received: {energy}.
brol-decoy|Es INAMOVIBLE y, al recolocarse durante la preparación, deja un árbol señuelo en la casilla donde estuvo desplegado la ronda anterior.\nVida del árbol: {health}.|Is IMMOVABLE and, when repositioned during preparation, leaves a decoy tree on the tile where he was deployed in the previous round.\nTree health: {health}.
brol-tree|Planta un árbol en el centro de los enemigos.\nVida del árbol: {health}.|Plants a tree at the center of the enemy group.\nTree health: {health}.
brol-tree-burst|Los árboles explotan al caer derrotados y dañan a los enemigos cercanos.\nDaño: {damage}.|Trees explode when defeated and damage nearby enemies.\nDamage: {damage}.
brol-root-pull|Los árboles aplican JALÓN periódicamente a los enemigos más cercanos.\nIntervalo: {interval} s.\nEnemigos atraídos: {targets}.|Trees periodically PULL the nearest enemies.\nInterval: {interval} s.\nEnemies pulled: {targets}.
brol-death-grove|Al caer derrotado, deja un árbol en su posición; ese árbol genera nuevos árboles periódicamente.\nVida del árbol: {health}.\nIntervalo de crecimiento: {interval} s.|When defeated, leaves a tree at his position; that tree periodically grows new trees.\nTree health: {health}.\nGrowth interval: {interval} s.
canonero-del-orvek-bomba-de-crater|Lanza un cohete al enemigo más cercano que explota y daña a los enemigos en un área.\nDaño: {damage}.|Launches a rocket at the nearest enemy that explodes and damages enemies in an area.\nDamage: {damage}.
canonero-del-orvek-carga-fundida|SUPER lanza más cohetes a enemigos distintos, priorizando a los más cercanos y al más lejano.\nProyectiles adicionales: {extraProjectiles}.|SUPER launches more rockets at different enemies, prioritizing the nearest and farthest ones.\nAdditional projectiles: {extraProjectiles}.
canonero-del-orvek-ascuas-persistentes|Las explosiones de SUPER queman el suelo y dañan periódicamente a los enemigos que lo pisan.\nDaño por pulso: {damagePerPulse}.\nDuración: {duration} s.\nIntervalo: {pulseInterval} s.|Explosions from SUPER scorch the ground and periodically damage enemies standing on it.\nDamage per tick: {damagePerPulse}.\nDuration: {duration} s.\nInterval: {pulseInterval} s.
canonero-del-orvek-horno-abierto|Las explosiones de SUPER dañan a los enemigos en un área mayor.|Explosions from SUPER damage enemies across a larger area.
dagata-entrada-entre-humo|Si no hay enemigos cerca, SALTA junto al enemigo más lejano y su siguiente ataque se convierte en una ráfaga.\nAtaques de la ráfaga: {hitCount}.\nIntervalo de la ráfaga: {burstInterval} s.|If no enemies are nearby, JUMPS beside the farthest enemy and turns her next attack into a burst.\nBurst attacks: {hitCount}.\nBurst interval: {burstInterval} s.
dagata-hoja-oculta|Después de SALTAR, obtiene INVISIBILIDAD.\nDuración: {duration} s.|After JUMPING, gains INVISIBILITY.\nDuration: {duration} s.
dagata-humo-protector|ALARDE: al derrotar a un enemigo, SALTA automáticamente al siguiente aunque haya enemigos cerca.|TRIUMPH: after defeating an enemy, automatically JUMPS to the next one even if enemies are nearby.
golem-tectonico-guardia-de-piedra|Golpea con fuerza el suelo y daña a los enemigos en un área, aplicándoles ATURDIMIENTO.\nDaño: {damage}.\nATURDIMIENTO: {stunDuration} s.|Slams the ground, damaging enemies in an area and applying STUN.\nDamage: {damage}.\nSTUN: {stunDuration} s.
golem-tectonico-escudo-reforzado|SUPER prolonga el ATURDIMIENTO de los enemigos.\nATURDIMIENTO adicional: {extraStunDuration} s.|SUPER extends the STUN applied to enemies.\nAdditional STUN: {extraStunDuration} s.
golem-tectonico-amparo|SUPER daña y ATURDE a los enemigos en un área mayor.|SUPER damages and STUNS enemies across a larger area.
golem-tectonico-relevo-de-guardia|Gana RECARGA adicional al recibir daño.\nEnergía recibida: {energyOnReceivedHit}.|Gains additional RECHARGE when taking damage.\nEnergy received: {energyOnReceivedHit}.
veldor-stillness|Se CURA tras permanecer inmóvil durante un tiempo.\nCURACIÓN: {heal}.\nTiempo inmóvil requerido: {interval} s.|HEALS himself after standing still for a time.\nHEALING: {heal}.\nTime standing still: {interval} s.
veldor-rooting-seeds|Planta una semilla en la casilla libre más cercana de su carril frontal. INMOVILIZA con RAÍCES al enemigo que la pisa.\nDuración de RAÍCES: {rootDuration} s.\nLímite de semillas activas: {seedLimit}.|Plants one seed in the nearest free tile of his forward lane. ROOTS the enemy who steps on it.\nROOT duration: {rootDuration} s.\nActive seed limit: {seedLimit}.
veldor-harmful-seeds|Las RAÍCES de SUPER dañan periódicamente a los enemigos atrapados.\nDaño por pulso: {damage}.\nIntervalo: {interval} s.|The ROOTS from SUPER periodically damage trapped enemies.\nDamage per tick: {damage}.\nInterval: {interval} s.
veldor-lasting-roots|Las RAÍCES de SUPER duran más.\nDuración adicional: {extraDuration} s.|The ROOTS from SUPER last longer.\nAdditional duration: {extraDuration} s.
veldor-broad-sowing|SUPER siembra los huecos de la primera fila frontal disponible: centro, derecha e izquierda. Sólo avanza cuando esa fila está llena. Sin límite de semillas activas.|SUPER sows the gaps in the nearest available forward row: center, right and left. Advances only when that row is full. No active seed limit.
zarek-twin-javelins|Sus ataques básicos lanzan más proyectiles a enemigos distintos, priorizando a los más lejanos.\nProyectiles adicionales: {projectiles}.|His basic attacks launch more projectiles at different enemies, prioritizing the farthest ones.\nAdditional projectiles: {projectiles}.
zarek-reactive-rage|Cada vez que aumenta su daño, gana una acumulación de ENFADO.\nVelocidad de ataque adicional: {attackSpeed} %.|Whenever his damage increases, gains a stack of ENRAGE.\nAdditional attack speed: {attackSpeed} %.
la-minera-tunel-subterraneo|FLASH: al inicio de cada ronda, avanza recto bajo tierra atravesando unidades y obstáculos. Emerge al final del recorrido; si hay un ocupante, lo desplaza con un salto a la casilla libre más cercana. El borde limita el recorrido.\nAvance: {distance} casillas.\nVelocidad del flash: {initialStepSeconds} s/casilla.|FLASH: at the start of each round, advances straight underground through units and obstacles. Emerges at the endpoint; an occupant hops to the nearest free tile. The board edge limits travel.\nAdvance: {distance} tiles.\nFlash speed: {initialStepSeconds} s/tile.
la-minera-veta-expuesta|Se entierra cuando no tiene enemigos a los que atacar y emerge al encontrar un objetivo.|Burrows when there are no enemies to attack and emerges when she finds a target.
la-minera-recuperacion-de-veta|Al emerger, obtiene ESCUDO DE ABSORCIÓN.\nVida del ESCUDO: {shield}.\nDuración: {duration} s.|When emerging, gains an ABSORPTION SHIELD.\nSHIELD health: {shield}.\nDuration: {duration} s.
la-minera-derrumbe|Deja minas al moverse bajo tierra; explotan cuando un enemigo las pisa o tras pasar un tiempo.\nDaño: {damage}.\nDuración de las minas: {duration} s.|Leaves mines while moving underground; they explode when an enemy steps on them or after a time.\nDamage: {damage}.\nMine duration: {duration} s.
legionario-segunda-marcha|FLASH: al inicio de la ronda, obtiene ENFADO.\nVelocidad de ataque adicional: {attackSpeed} %.\nDuración: {boostDuration} s.|FLASH: at the start of the round, gains ENRAGE.\nAdditional attack speed: {attackSpeed} %.\nDuration: {boostDuration} s.
legionario-fuego-interior|Sus ataques aplican QUEMADURA a los enemigos y cada pulso de esa QUEMADURA lo CURA.\nDaño por pulso: {burnDamage}.\nCURACIÓN por pulso: {heal}.\nDuración de QUEMADURA: {burnDuration} s.\nIntervalo: {tickInterval} s.|His attacks apply BURN to enemies and each BURN tick HEALS him.\nDamage per tick: {burnDamage}.\nHEALING per tick: {heal}.\nBURN duration: {burnDuration} s.\nInterval: {tickInterval} s.
tamar-pushing-tide|Lanza una ola delante de sí que daña y EMPUJA a los enemigos que atraviesa.\nDaño: {damage}.\nEMPUJE: {push} casillas.|Sends a wave forward that damages and PUSHES enemies in its path.\nDamage: {damage}.\nPUSH: {push} tiles.
tamar-widening-tide|SUPER cubre una zona mayor y la ola llega más lejos.|SUPER covers a larger area and the wave travels farther.
tamar-crushing-tide|SUPER inflige más daño con su ola.\nDaño adicional: {extraDamage}.|SUPER deals more damage with its wave.\nAdditional damage: {extraDamage}.
tamar-slowing-tide|SUPER aplica RALENTIZACIÓN a los enemigos que alcanza con su ola.\nRALENTIZACIÓN: {slowPercent} %.\nDuración: {duration} s.|SUPER applies SLOW to enemies reached by its wave.\nSLOW: {slowPercent} %.\nDuration: {duration} s.
palko-whirling-burst|Lanza ataques básicos en ráfaga contra los enemigos a su alrededor.\nAtaques de la ráfaga: {strikes}.\nIntervalo de la ráfaga: {strikeInterval} s.|Performs a burst of basic attacks against enemies around him.\nBurst attacks: {strikes}.\nBurst interval: {strikeInterval} s.
palko-longer-burst|SUPER realiza más ataques básicos durante su ráfaga.\nAtaques adicionales: {extraStrikes}.|SUPER performs more basic attacks during its burst.\nAdditional attacks: {extraStrikes}.
palko-shieldbreaker|Gana ROMPEHIELOS: inflige más daño contra ESCUDOS.\nDaño adicional a ESCUDOS: {shieldDamagePercent} %.|Gains SHIELD BREAKER: deals more damage to SHIELDS.\nAdditional damage to SHIELDS: {shieldDamagePercent} %.
protectora-del-mausoleo-sello-ancestral|Da a sus aliados en un área ESCUDO REDUCTOR y REFLEJACIÓN ESPEJO, que devuelve los ataques a sus enemigos.\nReducción de daño: {reduction} %.\nDaño reflejado: {mirrorPercent} %.\nDuración: {duration} s.|Grants allies in an area a REDUCTION SHIELD and MIRROR REFLECTION, returning attacks to their enemies.\nDamage reduction: {reduction} %.\nReflected damage: {mirrorPercent} %.\nDuration: {duration} s.
protectora-del-mausoleo-nombre-protegido|Los ESCUDOS de SUPER reducen más daño recibido por los aliados.\nReducción de daño: {reduction} %.|The SHIELDS from SUPER reduce more damage taken by allies.\nDamage reduction: {reduction} %.
protectora-del-mausoleo-memoria-compartida|La REFLEJACIÓN ESPEJO de SUPER devuelve más daño a los enemigos.\nDaño reflejado: {mirrorPercent} %.|The MIRROR REFLECTION from SUPER returns more damage to enemies.\nReflected damage: {mirrorPercent} %.
protectora-del-mausoleo-ultima-inscripcion|SUPER protege a los aliados durante más tiempo.\nDuración adicional: {extraDuration} s.|SUPER protects allies for longer.\nAdditional duration: {extraDuration} s.
tina-periodic-guard|Obtiene INVULNERABILIDAD periódicamente.\nDuración: {duration} s.\nIntervalo: {interval} s.|Periodically gains INVULNERABILITY.\nDuration: {duration} s.\nInterval: {interval} s.
tina-frost-charge|Se lanza contra el enemigo con menor porcentaje de vida y lo daña según su vida máxima.\nDaño según la vida máxima enemiga: {healthPercent} %.|Charges at the enemy with the lowest health percentage and deals damage based on their maximum health.\nDamage as a share of enemy maximum health: {healthPercent} %.
tina-lethal-charge|SUPER inflige más daño según la vida máxima del enemigo.\nDaño según la vida máxima enemiga: {healthPercent} %.|SUPER deals more damage based on the enemy's maximum health.\nDamage as a share of enemy maximum health: {healthPercent} %.
tina-frost-impact|SUPER inflige su daño normal a los enemigos en un área y les aplica ATURDIMIENTO.\nATURDIMIENTO: {stunDuration} s.|SUPER deals its normal damage to enemies in an area and applies STUN.\nSTUN: {stunDuration} s.
zephalontropo-esfera-comprimida|Lanza aire comprimido que daña y EMPUJA al enemigo.\nDaño: {damage}.\nEMPUJE: {pushCells} casillas.|Launches compressed air that damages and PUSHES the enemy.\nDamage: {damage}.\nPUSH: {pushCells} tiles.
zephalontropo-camara-de-precision|SUPER también daña a los enemigos cercanos al objetivo principal.|SUPER also damages enemies near the main target.
zephalontropo-carga-expandida|SUPER lanza proyectiles adicionales a otros enemigos cercanos.\nProyectiles adicionales: {extraProjectiles}.|SUPER launches additional projectiles at other nearby enemies.\nAdditional projectiles: {extraProjectiles}.
zephalontropo-onda-de-choque|Gana ROMPEHIELOS: sus ataques básicos y SUPER infligen más daño contra ESCUDOS.\nDaño básico adicional a ESCUDOS: {basicShieldPercent} %.\nDaño adicional de SUPER a ESCUDOS: {superShieldPercent} %.|Gains SHIELD BREAKER: basic attacks and SUPER deal more damage to SHIELDS.\nAdditional basic damage to SHIELDS: {basicShieldPercent} %.\nAdditional SUPER damage to SHIELDS: {superShieldPercent} %.
akryn-draining-spin|Al completar una serie de ataques, gira, daña a los enemigos cercanos y les aplica DISIPACIÓN.\nAtaques para activarse: {every}.\nDaño: {damage}.\nEnergía disipada: {energyDrain}.|After a series of attacks, spins, damages nearby enemies and applies ENERGY DRAIN.\nAttacks to activate: {every}.\nDamage: {damage}.\nEnergy drained: {energyDrain}.
aky-opening-flight|FLASH: al inicio de la ronda, vuela hasta el fondo del campo enemigo.|FLASH: at the start of the round, flies to the back of the enemy side.
akryn-vital-drain|Se CURA por cada enemigo al que aplica DISIPACIÓN.\nCURACIÓN por enemigo: {heal}.|HEALS himself for each enemy affected by his ENERGY DRAIN.\nHEALING per enemy: {heal}.
akryn-emergency-veil|Al bajar su vida, obtiene INVISIBILIDAD.\nUmbral de vida: {threshold} %.\nDuración: {duration} s.|When his health drops, gains INVISIBILITY.\nHealth threshold: {threshold} %.\nDuration: {duration} s.
baltrik-opening-rage|FLASH: al inicio de la ronda, obtiene ENFADO.\nVelocidad de movimiento adicional: {moveSpeed} %.\nVelocidad de ataque adicional: {attackSpeed} %.\nDuración: {duration} s.|FLASH: at the start of the round, gains ENRAGE.\nAdditional movement speed: {moveSpeed} %.\nAdditional attack speed: {attackSpeed} %.\nDuration: {duration} s.
baltrik-stunning-headbutt|Da un cabezazo que daña al enemigo y le aplica ATURDIMIENTO.\nDaño: {damage}.\nATURDIMIENTO: {stunDuration} s.|Headbutts the enemy, dealing damage and applying STUN.\nDamage: {damage}.\nSTUN: {stunDuration} s.
baltrik-opening-shield|FLASH: al inicio de la ronda, obtiene ESCUDO REDUCTOR.\nReducción de daño: {reduction} %.\nDuración: {duration} s.|FLASH: at the start of the round, gains a REDUCTION SHIELD.\nDamage reduction: {reduction} %.\nDuration: {duration} s.
baltrik-haste-chase|Mientras no alcanza a su presa, acumula ENFADO periódicamente; lo pierde al alcanzarla.\nVelocidad de movimiento por acumulación: {moveSpeed} %.\nIntervalo: {interval} s.|While unable to reach his prey, periodically stacks ENRAGE; loses it when he reaches them.\nMovement speed per stack: {moveSpeed} %.\nInterval: {interval} s.
robtron-alternating-critical|Alterna un golpe normal y un golpe crítico contra sus enemigos.\nDaño crítico respecto al básico: {damagePercent} %.|Alternates normal and critical strikes against enemies.\nCritical damage relative to a basic attack: {damagePercent} %.
robtron-critical-force|Sus golpes críticos infligen más daño.\nDaño crítico respecto al básico: {damagePercent} %.|His critical strikes deal more damage.\nCritical damage relative to a basic attack: {damagePercent} %.
robtron-perfect-strike|Todos sus ataques básicos se convierten en golpes críticos.|All his basic attacks become critical strikes.
robtron-unshakable|FLASH: al inicio de la ronda, obtiene INAMOVIBLE.\nDuración: {duration} s.|FLASH: at the start of the round, gains IMMOVABLE.\nDuration: {duration} s.
pinny-extended-reach|Sus ataques básicos obtienen ALARGAMIENTO.|Her basic attacks gain LENGTHEN.
pinny-shieldbreaker|Gana ROMPEHIELOS: sus ataques básicos infligen más daño contra ESCUDOS.\nDaño adicional a ESCUDOS: {damage}.|Gains SHIELD BREAKER: her basic attacks deal more damage to SHIELDS.\nAdditional damage to SHIELDS: {damage}.
blotun-moonken-generation|Genera Moonkens periódicamente durante la ronda.\nMoonkens generados: {coins}.\nIntervalo de generación: {interval} s.|Periodically generates Moonkens during the round.\nMoonkens generated: {coins}.\nGeneration interval: {interval} s.
blotun-faster-income|Genera sus Moonkens con mayor frecuencia.\nReducción del intervalo: {intervalReduction} s.|Generates his Moonkens more frequently.\nInterval reduction: {intervalReduction} s.
blotun-vanishing-escape|Al generar Moonkens, obtiene INVISIBILIDAD y se teletransporta a una casilla aleatoria cercana.\nDuración: {duration} s.|When generating Moonkens, gains INVISIBILITY and teleports to a random nearby tile.\nDuration: {duration} s.
blotun-coin-heist|Si sobrevive hasta el final de la ronda, roba Moonkens al rival.\nMoonkens robados: {coins}.|If he survives until the end of the round, steals Moonkens from the opponent.\nMoonkens stolen: {coins}.
floru-daisy|Planta una margarita que, al ser destruida, CURA a los aliados en un área.\nVida de la margarita: {health}.\nCURACIÓN: {heal}.|Plants a daisy that HEALS allies in an area when destroyed.\nDaisy health: {health}.\nHEALING: {heal}.
flo-flower-heal|SUPER aumenta la CURACIÓN de la margarita al ser destruida.\nCURACIÓN: {heal}.|SUPER increases the HEALING provided by the daisy when destroyed.\nHEALING: {heal}.
floru-expanded-daisy|SUPER amplía la zona en la que la margarita CURA a los aliados al ser destruida.|SUPER expands the area in which the daisy HEALS allies when destroyed.
flo-flower-invulnerability|SUPER da INVULNERABILIDAD temporal a la margarita, que tiene menos vida.\nVida de la margarita: {health}.\nDuración: {duration} s.|SUPER grants temporary INVULNERABILITY to the daisy, which has less health.\nDaisy health: {health}.\nDuration: {duration} s.
gochar-explosive-leaf|Lanza una hoja explosiva que daña a los enemigos en un área.\nDaño: {damage}.|Launches an explosive leaf that damages enemies in an area.\nDamage: {damage}.
gochan-burn|Sus ataques básicos y SUPER aplican QUEMADURA a los enemigos que alcanzan.\nDaño por segundo: {damage}.\nDuración: {duration} s.|His basic attacks and SUPER apply BURN to enemies they hit.\nDamage per second: {damage}.\nDuration: {duration} s.
gochar-expanded-leaf|Sus ataques básicos y SUPER dañan a los enemigos en un área mayor.|His basic attacks and SUPER damage enemies across a larger area.
gochan-anti-heal|Sus ataques básicos aplican ANTICURA a los enemigos.\nReducción de CURACIÓN: {reduction} %.\nDuración: {duration} s.|His basic attacks apply ANTI-HEAL to enemies.\nHEALING reduction: {reduction} %.\nDuration: {duration} s.
hymal-stunning-pull|{unit} atrae a sus enemigos con JALÓN, les inflige daño y les aplica ATURDIMIENTO.\nDaño: {damage}.\nATURDIMIENTO: {stunDuration} s.|{unit} draws enemies closer with PULL, dealing damage and applying STUN.\nDamage: {damage}.\nSTUN: {stunDuration} s.
hymal-cross-focus|SUPER gana MOLESTIA. Los aliados en un área atacan al enemigo atraído.\nDuración: {duration} s.|SUPER gains FOCUS. Allies in an area attack the pulled enemy.\nDuration: {duration} s.
hymal-withering-pull|SUPER aplica DEBILITACIÓN a los enemigos atraídos.\nReducción de daño: {reduction} %.\nDuración: {duration} s.|SUPER applies WEAKNESS to pulled enemies.\nDamage reduction: {reduction} %.\nDuration: {duration} s.
hymal-long-backstep|Retrocede al usar SUPER y prolonga el ATURDIMIENTO de los enemigos.\nRetroceso: {distance} casillas.\nATURDIMIENTO: {stunDuration} s.|Jumps back when using SUPER and extends the STUN applied to enemies.\nBackstep: {distance} tiles.\nSTUN: {stunDuration} s.
jazzy-toxic-barrel|Lanza un barril detrás del enemigo más cercano; al recibir daño, explota, dañando y RALENTIZANDO a los enemigos cercanos.\nVida del barril: {health}.\nDaño de explosión: {damage}.\nRALENTIZACIÓN: {basicSlowPercent} %.\nDuración de RALENTIZACIÓN: {basicSlowDuration} s.|Throws a barrel behind the nearest enemy; when damaged, it explodes, damaging and SLOWING nearby enemies.\nBarrel health: {health}.\nExplosion damage: {damage}.\nSLOW: {basicSlowPercent} %.\nSLOW duration: {basicSlowDuration} s.
jazzy-potent-slow|Sus ataques básicos y barriles aplican una RALENTIZACIÓN más intensa.\nRALENTIZACIÓN: {reduction} %.|His basic attacks and barrels apply a stronger SLOW.\nSLOW: {reduction} %.
jazzy-wide-barrels|Sus ataques básicos y barriles dañan a los enemigos en un área mayor.|His basic attacks and barrels damage enemies across a larger area.
jazzy-extra-barrels|SUPER lanza más barriles.\nBarriles adicionales: {additionalBarrels}.|SUPER throws more barrels.\nAdditional barrels: {additionalBarrels}.
wudo-wooden-dolls|Invoca muñecos de madera que luchan a su lado.\nMuñecos por lanzamiento: {count}.\nVida del muñeco: {health}.\nMovimiento del muñeco: {moveInterval} s por casilla.\nIQ del muñeco: {iq}.\nObjetivo: enemigo más cercano.\nDaño del muñeco: {damage}.\nIntervalo de ataques del muñeco: {attackInterval} s.\nPrimer ataque del muñeco: {firstAttack} s.|Summons wooden dolls that fight alongside him.\nDolls per cast: {count}.\nDoll health: {health}.\nDoll movement: {moveInterval} s per tile.\nDoll IQ: {iq}.\nTarget: nearest enemy.\nDoll damage: {damage}.\nDoll attack interval: {attackInterval} s.\nDoll first attack: {firstAttack} s.
wudo-extra-dolls|Al usar SUPER, invoca más muñecos de madera.\nMuñecos adicionales: {additionalSummons}.|When using SUPER, summons more wooden dolls.\nAdditional dolls: {additionalSummons}.
wudo-reinforced-dolls|Los muñecos invocados por SUPER tienen más vida.\nVida adicional: {health}.|The dolls summoned by SUPER have more health.\nAdditional health: {health}.
wudo-doll-legacy|Al caer derrotado un muñeco de madera, otorga DAÑO SUMADO a los aliados cercanos.\nDaño adicional: {damage}.\nDuración: {duration} s.|When a wooden doll is defeated, grants ADDED DAMAGE to nearby allies.\nAdditional damage: {damage}.\nDuration: {duration} s.
martio-orbits|Lanza Marte y sus lunas contra un enemigo.\nDaño de Marte: {ownerBasicDamage}.\nDaño de la primera luna: {firstMoonDamage}.\nDaño de la segunda luna: {secondMoonDamage}.|Launches Mars and his moons at an enemy.\nMars damage: {ownerBasicDamage}.\nFirst moon damage: {firstMoonDamage}.\nSecond moon damage: {secondMoonDamage}.
martio-piercing|Sus proyectiles obtienen PERFORACIÓN y atraviesan a los enemigos.|His projectiles gain PIERCING and pass through enemies.
martio-explosion|Sus proyectiles explotan cada vez que dañan a un enemigo y alcanzan a otros enemigos cercanos.\nDaño de explosión de Marte: {marsDamage}.\nDaño de la primera luna: {firstMoonDamage}.\nDaño de la segunda luna: {secondMoonDamage}.|His projectiles explode whenever they damage an enemy, hitting other nearby enemies.\nMars explosion damage: {marsDamage}.\nFirst moon damage: {firstMoonDamage}.\nSecond moon damage: {secondMoonDamage}.
martio-moons|Sus ataques básicos lanzan más proyectiles de Marte y de sus lunas, que recorren menos distancia.\nProyectiles adicionales de Marte: {extraMars}.\nProyectiles adicionales de lunas: {extraMoons}.|His basic attacks launch more Mars and moon projectiles that travel a shorter distance.\nAdditional Mars projectiles: {extraMars}.\nAdditional moon projectiles: {extraMoons}.
pokrak-bubbles|Envuelve en burbujas a sus aliados y a sí mismo, otorgándoles ESCUDO REDUCTOR.\nReducción de daño: {reduction} %.\nDuración: {duration} s.|Wraps allies and himself in bubbles, granting a REDUCTION SHIELD.\nDamage reduction: {reduction} %.\nDuration: {duration} s.
pokrak-expanded-bubbles|SUPER protege a los aliados en un área mayor.|SUPER protects allies across a larger area.
pokrak-reinforced-bubbles|Con SUPER, sus burbujas reducen más daño recibido por los aliados.\nReducción de daño: {reduction} %.|With SUPER, his bubbles reduce more damage taken by allies.\nDamage reduction: {reduction} %.
pokrak-pulse-bubbles|Mientras dura SUPER, sus burbujas dañan periódicamente a los enemigos cercanos.\nDaño por pulso: {damage}.\nIntervalo: {interval} s.|While SUPER is active, its bubbles periodically damage nearby enemies.\nDamage per tick: {damage}.\nInterval: {interval} s.
rosie-healing-bloom|Lanza una rosa gigante hacia el aliado más cercano que CURA a los aliados a su paso y a ella misma.\nCURACIÓN: {heal}.|Sends a giant rose toward the nearest ally, HEALING allies along its path and herself.\nHEALING: {heal}.
rosie-swift-bloom|SUPER otorga ENFADO a los aliados que alcanza y a ella misma.\nVelocidad de ataque adicional: {attackSpeed} %.\nVelocidad de movimiento adicional: {moveSpeed} %.\nDuración: {duration} s.|SUPER grants ENRAGE to allies it reaches and to herself.\nAdditional attack speed: {attackSpeed} %.\nAdditional movement speed: {moveSpeed} %.\nDuration: {duration} s.
rosie-steadfast-bloom|SUPER otorga INAMOVIBLE a los aliados que alcanza y a ella misma.\nDuración: {duration} s.|SUPER grants IMMOVABLE to allies it reaches and to herself.\nDuration: {duration} s.
rosie-wider-bloom|SUPER CURA a los aliados en una zona más amplia.|SUPER HEALS allies across a wider area.
stenko-chain-lightning|Lanza rayos a enemigos distintos, infligiendo daño y ATURDIMIENTO.\nObjetivos: {targets}.\nATURDIMIENTO: {stunDuration} s.\nDaño: {damage}.|Fires lightning at different enemies, dealing damage and applying STUN.\nTargets: {targets}.\nSTUN: {stunDuration} s.\nDamage: {damage}.
stenko-more-targets|SUPER lanza rayos a más enemigos.\nEnemigos adicionales: {targetBonus}.|SUPER fires lightning at more enemies.\nAdditional enemies: {targetBonus}.
stenko-longer-stun|Los rayos de SUPER prolongan el ATURDIMIENTO de los enemigos.\nATURDIMIENTO adicional: {extraDuration} s.|The lightning from SUPER extends the STUN applied to enemies.\nAdditional STUN: {extraDuration} s.
stenko-shared-recharge|FLASH: al inicio de la ronda, reparte RECARGA entre los aliados en un área y él mismo.\nEnergía total repartida: {energy}.|FLASH: at the start of the round, shares RECHARGE among allies in an area and himself.\nTotal energy shared: {energy}.
suka-absorption-shield|Da ESCUDO DE ABSORCIÓN a sus aliados y a sí misma.\nVida del ESCUDO: {shield}.\nDuración: {duration} s.\nAliados adicionales protegidos: {targets}.|Grants ABSORPTION SHIELDS to allies and herself.\nSHIELD health: {shield}.\nDuration: {duration} s.\nAdditional allies protected: {targets}.
suka-shield-recharge|SUPER le da RECARGA cuando uno de sus ESCUDOS se consume por completo.\nEnergía recibida: {energy}.|SUPER grants her RECHARGE when one of her SHIELDS is fully consumed.\nEnergy received: {energy}.
suka-shield-burst|Los ESCUDOS de SUPER explotan al consumirse por completo y dañan a los enemigos cercanos.\nDaño: {damage}.|The SHIELDS from SUPER explode when fully consumed, damaging nearby enemies.\nDamage: {damage}.
suka-opening-shield|FLASH: al inicio de la ronda, lanza SUPER.|FLASH: at the start of the round, casts SUPER.
tokoro-headbutt|Da un cabezazo que aplica ATURDIMIENTO al enemigo y a él mismo.\nDaño: {fixedDamage}.\nATURDIMIENTO: {duration} s.|Headbutts an enemy, applying STUN to the enemy and himself.\nDamage: {fixedDamage}.\nSTUN: {duration} s.
tokoro-stun-heal|Mientras sufre ATURDIMIENTO, obtiene REGENERACIÓN.\nCURACIÓN por segundo: {heal}.|While STUNNED, gains REGENERATION.\nHEALING per second: {heal}.
tokoro-stun-recharge|Mientras sufre ATURDIMIENTO, obtiene RECARGA periódicamente.\nEnergía por segundo: {stunEnergy}.|While STUNNED, periodically gains RECHARGE.\nEnergy per second: {stunEnergy}.
tokoro-ice-cream|Al recibir un impacto que le aplica ATURDIMIENTO, genera helados cercanos que CURAN a los aliados y DEBILITAN a los enemigos que los pisan.\nCURACIÓN: {heal}.\nReducción de daño enemigo: {weaknessPercent} %.\nDuración de DEBILITACIÓN: {duration} s.|When hit by a STUN, creates nearby ice creams that HEAL allies and WEAKEN enemies who step on them.\nHEALING: {heal}.\nEnemy damage reduction: {weaknessPercent} %.\nWEAKNESS duration: {duration} s.
trimol-boulder|Al completar una serie de ataques, lanza una roca mayor que atraviesa a los enemigos, los daña y les aplica ATURDIMIENTO.\nAtaques para activarse: {every}.\nDaño: {damageOverride}.\nATURDIMIENTO: {duration} s.|After a series of attacks, throws a larger boulder that passes through enemies, damaging and STUNNING them.\nAttacks to activate: {every}.\nDamage: {damageOverride}.\nSTUN: {duration} s.
trimol-heavy-boulder|Aumenta el daño de la roca que lanza con PASIVA.\nDaño adicional: {bonusDamage}.|Increases the damage of the boulder thrown with PASSIVE.\nAdditional damage: {bonusDamage}.
trimol-stunning-boulder|PASIVA gana ATURDIMIENTO.\nATURDIMIENTO adicional: +{extraDuration} s.|PASSIVE gains STUN.\nAdditional STUN: +{extraDuration} s.
trimol-opening-boulder|FLASH: al inicio de la ronda, tiene lista PASIVA.|FLASH: at the start of the round, has PASSIVE ready.
tsu-root|Al completar una serie de ataques, cubre de chicle al enemigo y lo INMOVILIZA.\nAtaques para activarse: {every}.\nDuración de INMOVILIZACIÓN: {duration} s.|After a series of attacks, covers the enemy in gum and IMMOBILIZES them.\nAttacks to activate: {every}.\nIMMOBILIZATION duration: {duration} s.
tsu-death-trap|El chicle de PASIVA prolonga la INMOVILIZACIÓN de los enemigos.\nDuración adicional: {extraDuration} s.|The gum from PASSIVE extends the IMMOBILIZATION applied to enemies.\nAdditional duration: {extraDuration} s.
tsu-gum-cross|El chicle de PASIVA también INMOVILIZA a los enemigos cercanos al objetivo.|The gum from PASSIVE also IMMOBILIZES enemies near the target.
tsu-chocolate|El chicle de PASIVA daña a los enemigos mientras siguen INMOVILIZADOS.\nDaño por segundo: {damage}.|The gum from PASSIVE damages enemies while they remain IMMOBILIZED.\nDamage per second: {damage}.";
static readonly HashSet<string> StockSources=new HashSet<string>(new[]{
"Planta una semilla en la casilla libre más cercana de su carril frontal, con un límite de {seedLimit} semillas activas. Enraíza durante {rootDuration} s al pisarla.",
"Añade {extraColumns} carriles laterales: centro, derecha e izquierda. Siembra los huecos de la primera fila frontal disponible, sin límite de semillas activas.",
"+1 casilla de alcance para sus proyectiles.",
"+1 casilla de alcance.",
"+1 de alcance y +2 de daño. Lanza sus anillos a distancia.",
"+1 de energía por punto de daño absorbido por los escudos dados a aliados. Su propio escudo no activa este bonus.",
"+10 de escudo a su habilidad, también para Suki.",
"+12 de vida máxima para Kayon.",
"+18 de vida máxima al comenzar el combate.",
"+2 de alcance. Lanza 2 aros por ataque; el segundo causa el 50% del daño del primero.",
"+2 de alcance. Lanza 2 aros por ataque; el segundo causa el 70% del daño del primero.",
"+2 de daño en cada impacto.",
"+2 de daño en los ataques de Kayon.",
"+2 de daño por rayo.",
"+25 de vida y +2 de daño. La posición queda fija desde la próxima ronda.",
"+30 de vida y +2 de daño. Bloquea la posición desde la próxima ronda.",
"+{bonusPercent}% de curación recibida.",
"+{range} de alcance. Cada ataque lanza 2 aros en ráfaga: el segundo causa {secondRingPercent}% del daño del primero. Después retoma su cadencia normal.",
"ABSORCIÓN: absorbe {absorbPercent} % del daño recibido por aliados del área y lo refleja durante SUPER.",
"ABSORCIÓN: durante SUPER absorbe y refleja {absorbPercent} % del daño recibido por aliados del área.",
"ALARDE: gana velocidad de ataque, daño e invulnerabilidad. No acumulable. Valores en su perfil personal.",
"ALARDE: gana vida máxima acumulable y persistente entre rondas. Valores en su perfil personal.",
"ALARDE: por cada enemigo derrotado gana vida máxima, acumulable y persistente entre rondas. Valores en su perfil personal.",
"Abrazo: raíces {rootDuration} s a los afectados; inmoviliza, permite atacar.",
"Activa: Vida +{heal} si el objetivo ya estaba quemado.",
"Activa: daño físico {damage}.",
"Activa: impacto extra de {bonusDamage} si el objetivo inicia por debajo de {healthThreshold}% de Vida.",
"Activa: {damage} de daño al objetivo; {secondaryDamage} de daño a los demás.",
"Al aliado más herido a {range} casillas: Vida +{heal}; regenera {regen}/s, {duration} s. Energía: {manaCost}.",
"Al aliado más herido a {range} casillas: Vida +{heal}; regenera {regen}/s, {duration} s. Maná: {manaCost}.",
"Al bajar del {threshold}% de vida, ella y sus aliados cercanos se ocultan {duration} s.",
"Al caer definitivamente, explota en rombo. Daño: {damage}. Empuje: {pushCells} casillas. Aturdimiento: {stunDuration} s.",
"Al comenzar la ronda, avanza hasta {distance} casillas rectas bajo tierra a su velocidad normal.",
"Al comenzar la ronda, cava un túnel 5 casillas por delante.",
"Al comenzar la ronda, velocidad de ataque +{attackSpeed}% durante {boostDuration} segundos.",
"Al consumirse, el escudo inflige {damage} daño en {width}×{width}.",
"Al consumirse, el escudo inflige {damage} de daño a los rivales en {width}×{width}.",
"Al emerger obtiene {shield} de escudo de absorción durante {duration} s.",
"Al empezar el combate, marca enemigos hasta {range} casillas delante, en su columna. +{energy} de energía por marcado. No pueden recolocarse desde la siguiente preparación.",
"Al expirar o consumirse Guardia por daño: Vida +{heal}, si sigue vivo.",
"Al generar Moonkens, invisible durante {duration} s y teletransporte a una casilla libre del área.",
"Al inicio da 10 E de energía a los otros aliados adyacentes. No se aplica a sí misma.",
"Al inicio de la ronda cancela durante 3 s el daño del enemigo que tiene delante.",
"Al inicio y cuando cae su objetivo, salta junto al enemigo más lejano. Primer básico tras aterrizar: +{landingBonusDamage} de daño.",
"Al inicio, vuela al fondo de su columna en {duration} s. No puede ser atacado durante el vuelo.",
"Al inicio, vuela al fondo de su columna.",
"Al inicio: +25 de energía a Stein y a los aliados justo a su izquierda y derecha.",
"Al inicio: ARM +{armor} al otro aliado más cercano durante la ronda. Persiste si la Protectora cae.",
"Al lanzar Abrazo: escudo {shield}, {duration} s.",
"Al lanzar Ancla, escudo: {shield} durante {duration} s.",
"Al lanzar la ulti limpia los estados negativos de los aliados adyacentes.",
"Al llegar al {threshold} % de vida, invisible durante {duration} s una vez por ronda.",
"Al llegar al {threshold}% de vida, ella y los aliados del área obtienen invisibilidad durante {duration} s. Aumento de daño: {damagePercent}%.",
"Al morir un muñeco, los aliados del área ganan {damage} de daño sumado.",
"Al recibir daño gana {energyOnReceivedHit} de energía adicional.",
"Al recibir un aturdimiento, deja helados en el suelo.\nCuración a aliados: {heal}.\nReducción del daño que causa el rival: {weaknessPercent} %.\nDuración: {duration} s.",
"Al recibir un aturdimiento, deja helados en el suelo.\\nCuración a aliados: {heal}.\\nReducción del daño que causa el rival: {weaknessPercent} %.\\nDuración: {duration} s.",
"Al ser derrotado Brol, planta un árbol con {health} PV en su casilla. Después crece otro árbol cada {interval} s, hasta {maxTrees} árboles vivos.",
"Al ser derrotado, el árbol inflige {damage} de daño en el área.",
"Al usar el súper, retrocede hasta {distance} casillas y aumenta el aturdimiento a {stunDuration} s.",
"Al usar su habilidad aplica Antídoto a los aliados del área.",
"Alarde: al derrotar a un enemigo, salta al siguiente aunque haya rivales cercanos.",
"Alarde: gana daño al derrotar a un enemigo.",
"Alarde: gana daño de básico y de súper por cada enemigo derrotado.",
"Alarde: gana energía al eliminar a un enemigo.",
"Alarde: gana velocidad de ataque al eliminar un enemigo.",
"Alarde: gana velocidad de ataque por cada baja según su perfil personal. Persiste entre rondas.",
"Alarde: obtiene vida máxima y curación por baja según el conjunto de efectos de este Trick. La vida máxima persiste entre rondas.",
"Alcance {range}. Rayos a {targets} rivales: {damage} daño y {stunDuration} s de aturdimiento.",
"Alcance: +{extraRange} casillas. Objetivos: +{extraTargets}.",
"Alcance: +{range} casillas.",
"Alcance: {range}. Daño físico: {damage}. Raíces: {rootDuration} s; inmoviliza, permite atacar.",
"Alcance: {range}. Daño mágico: {damage}. Raíces: {rootDuration} s; inmoviliza, permite atacar.",
"Alcance: {range}. Daño: {damage}. Raíces: {rootDuration} s; inmoviliza, permite atacar.",
"Alcance: {range}. Línea de {length} casillas: {damage} de daño. Ralentiza {slowPercent}% durante {duration} s.",
"Alterna un golpe normal y un crítico. Daño crítico: {damagePercent} %.",
"Amplía el área en cruz de la ola. Alcance: +{extraLength}.",
"Anchura de la rosa: +{widthBonus}.",
"Ancla: los demás enemigos adyacentes a Titánica reciben {damage} de daño mágico y ralentización {slowPercent}% durante {duration} s.",
"Ancla: los demás enemigos adyacentes a Titánica reciben {damage} de daño y ralentización {slowPercent}% durante {duration} s.",
"Ancla: raíces {rootDuration} s; inmoviliza, permite atacar. Por cada {physicalEvery} ataques físicos recibidos, anula el último.",
"Ancla: raíces {rootDuration} s; inmoviliza, permite atacar. Por cada {physicalEvery} ataques recibidos, anula el último. Cuenta cada ataque básico o habilidad una vez; no cuenta daño periódico ni reflejos.",
"Ataca a distancia.",
"Ataca a un solo enemigo y carga energía para su súper.",
"Ataca cuerpo a cuerpo mordiendo.",
"Ataca cuerpo a cuerpo.",
"Ataques de la ráfaga: +{extraStrikes}.",
"Atrae al enemigo e inflige {damage} de daño. Aturde {stunDuration} s al llegar y recupera {recharge} de energía por enemigo arrastrado.",
"Atrae al enemigo frente a Hymal, inflige {damage} de daño y lo aturde {stunDuration} s al llegar. Recupera {recharge} de energía por enemigo arrastrado.",
"Atraviesa al enemigo más lejano y termina detrás. Aturde 1 s a quienes cruza.",
"Atraviesa al enemigo más lejano y termina detrás. Inflige {damage} de daño y aturde {duration} s a quienes cruza.",
"Atraviesan a los rivales hasta terminar su recorrido. Un impacto directo por rival y proyectil; las explosiones vecinas pueden volver a dañarlos.",
"Aturdimiento de la roca: +{extraDuration} s.",
"Aturdimiento del súper: +{extraDuration} s.",
"Aturdimiento del súper: +{extraStunDuration} s.",
"Aumenta el área de curación de la margarita.",
"Añade 1 casilla en el centro de cada lado del área.",
"Añade dos grupos de Marte y lunas a ±{fanAngleDegrees}°. Recorrido lateral: {lateralTravelRange} casillas. Conservan el daño base y las mejoras de explosión y perforación.",
"Baja propia: Vida +{heal} y vel. de ataque +{attackSpeed}% por {duration} s. Máx. {maxActivations}/ronda.",
"Bastión da escudo {allyShield}, {duration} s, a los otros aliados adyacentes.",
"Bomba: curación recibida -{healingReduction}% por {duration} s. No suma con veneno.",
"Bomba: daño {damage}.",
"Brote: Vida +{heal} a otro aliado más herido adyacente al objetivo.",
"Brote: Vida +{heal} inicial.",
"Burbujas en un área de 3×3, incluido Pokrak: reducen el 20% del daño recibido durante 2 s.",
"Burbujas en un área de {width}×{width}, incluido {unit}: reducen el {reduction}% del daño recibido durante {duration} s.",
"Busca al enemigo con menos vida.",
"Básico: +{projectiles} proyectil a otro enemigo lejano.",
"Básicos: quemadura {damage}/s, {duration} s.",
"Básicos: quemadura {damage}/s, {duration} s. No acumula.",
"Básicos: ralentiza {slowPercent}% durante {duration} s. Por cada {magicEvery} ataques recibidos, anula el último. Cuenta cada ataque básico o habilidad una vez; no cuenta daño periódico ni reflejos.",
"Cabezazo: {damage} de daño y {stunDuration} s de aturdimiento.",
"Cada 2 golpes, inflige 150% de daño.",
"Cada ataque básico aumenta la velocidad de ataque un {attackSpeed}%, hasta {maxStacks} acumulaciones.",
"Cada ataque da +5% de velocidad, sin límite.",
"Cada ataque da +5% de velocidad. Máximo 10 cargas.",
"Cada aumento de daño añade {attackSpeed} % de velocidad de ataque.",
"Cada baja aumenta 50% su velocidad.",
"Cada baja otorga +1 de daño esta ronda.",
"Cada baja otorga +{damage} de daño permanente. Máximo {maxPerRound} incrementos nuevos por ronda.",
"Cada básico acertado da +{speedPercent} % de velocidad de ataque. Máximo: {stacks} acumulaciones.",
"Cada básico rebota una vez. Daño: ×{bounceDamageMultiplier}. Alcance: {bounceRange} casillas. Energía por rebote: {energy}.",
"Cada básico rebota una vez. Daño: ×{bounceDamageMultiplier}. Alcance: {bounceRange}. Energía por rebote: {energy}.",
"Cada golpe roba 20 de energía al objetivo.",
"Cada impacto provoca una onda 3×3: Marte causa 6 y las lunas 3 y 3 de daño a los rivales adyacentes. El centro recibe solo el impacto.",
"Cada impacto provoca una onda 3×3: Marte causa {marsDamage} y las lunas {firstMoonDamage} y {secondMoonDamage} de daño a los rivales adyacentes. El centro recibe solo el impacto.",
"Cada súper recupera 10 de vida por segundo durante 3 s.",
"Cada súper recupera {heal} de vida por segundo durante {duration} s.",
"Cada tercer impacto inflige 3 de daño adicional.",
"Cada vez que genera monedas, Blotan desaparece durante 1 segundo y se teletransporta a una casilla libre aleatoria mientras saca sus monedas.",
"Cada {everyAttacks} básicos: Vida +{heal} al aliado más herido a {range} casillas; luego limpia un veneno o quemadura, prioriza veneno.",
"Cada {everyAttacks} básicos: raíces {rootDuration} s. Raíces: inmoviliza; permite atacar.",
"Cada {everyHits} ataques añade {damage} de daño y ralentiza {slowPercent} %.\nDuración: {duration} s.",
"Cada {everyHits} básicos, veneno: {damagePerSecond} de daño/s durante {duration} s. Curación recibida -{antiHealPercent}%.",
"Cada {everyHits} básicos: daño +{damage}. Ralentiza {slowPercent}% durante {duration} s.",
"Cada {every} ataques gira: {damage} de daño y {energyDrain} de disipación en el área.",
"Cada {every} ataques inmoviliza con chicle.\nDuración: {duration} s.",
"Cada {every} ataques inmoviliza con chicle.\\nDuración: {duration} s.",
"Cada {every} ataques lanza una roca que atraviesa enemigos.\nDaño: {damageOverride}.\nAturdimiento: {duration} s.\nAlcance: {range} casillas.\nRecorrido: {travelRange} casillas.",
"Cada {every} ataques lanza una roca que atraviesa enemigos.\\nDaño: {damageOverride}.\\nAturdimiento: {duration} s.\\nAlcance: {range} casillas.\\nRecorrido: {travelRange} casillas.",
"Cada {every} ataques, lanza una nota de {width} casillas de anchura que inflige {damage} de daño y cura {heal} PV a los aliados.",
"Cada {every} básicos, el golpe añade {sideCells} casillas laterales, inflige {damage} de daño y aturde {duration} s.",
"Cada {interval} s, el árbol atrae a los {targets} enemigos más cercanos del área.",
"Consigue 1 munken cada 20 s.",
"Consigue munkens cada 10 s.",
"Contra escudos, daño básico: +{damage}.",
"Crea un clon con {health} PV, {damage} de daño y {range} de alcance. Máximo: {maxClones} clones. Comparte su Trick con {trickEfficiency} % de eficacia.",
"Crea un clon con {health} PV, {damage} de daño y {range} de alcance. Máximo: {maxClones} clones. Comparte su Trick con {trickEfficiency}% de eficacia.",
"Cura {heal} PV por enemigo al que disipa energía.",
"Da un cabezazo que aturde al rival y a Toronko.\nAturdimiento: {duration} s.\nAutorrecarga: {energyRefund}.",
"Da un cabezazo que aturde al rival y a Toronko.\\nAturdimiento: {duration} s.\\nAutorrecarga: {energyRefund}.",
"Daño contra escudos: +{shieldDamagePercent} %.",
"Daño contra escudos: básicos +{basicShieldPercent} %; súper +{superShieldPercent} %.",
"Daño crítico: {damagePercent} %.",
"Daño de la ola: +{extraDamage}.",
"Daño de la roca: +{bonusDamage}.",
"Daño del súper: +{extraDamage}. Aturdimiento: +{extraStunDuration} s.",
"Daño del súper: {healthPercent} % de la vida máxima de cada objetivo.",
"Daño físico: 5. Alcance: 1. Cada 1,05 s.",
"Daño físico: 8. Alcance: 8. Cada 1,4 s.",
"Daño físico: {basicDamage}. Alcance: {basicRange}. Cada {basicInterval} s.",
"Daño físico: {damage}. Después, ARM -{armorReduction}, {duration} s, mínimo 0. Alcance: {range}. Maná: {manaCost}.",
"Daño mágico: 3. Alcance: 1. Cada 1 s.",
"Daño mágico: 3. Alcance: 5. Cada 1,4 s.",
"Daño mágico: {basicDamage}. Alcance: {basicRange}. Cada {basicInterval} s.",
"Daño mágico: {damage}. Alcance: {range}. Raíces {rootDuration} s: inmoviliza; permite atacar. Maná: {manaCost}.",
"Daño: 3. Alcance: 1. Cada 1 s.",
"Daño: 3. Alcance: 5. Cada 1,4 s.",
"Daño: 5. Alcance: 1. Cada 1,05 s.",
"Daño: 8. Alcance: 8. Cada 1,4 s.",
"Daño: {basicDamage}. Alcance: {basicRange}. Cada {basicInterval} s.",
"Daño: {damage} a enemigos adyacentes; provoca {tauntDuration} s. Requiere un objetivo. Energía: {manaCost}.",
"Daño: {damage} al objetivo a {range} casillas; {secondaryDamage} a los demás en radio {radius}. Energía: {manaCost}.",
"Daño: {damage}. Alcance: {range}. Raíces {rootDuration} s: inmoviliza; permite atacar. Energía: {manaCost}.",
"Deja minas al moverse bajo tierra. Explotan al pisarlas un rival o tras {duration} s: {damage} de daño en el área.",
"Dispara 1 rayo contra su objetivo.",
"Dispara rayos. Cada tercer impacto suma 4 de daño.",
"Drayven: guerrero y controlador.",
"Dummy temporal de Kayon. Desaparece al terminar la ronda y no se puede vender.",
"Duración de raíces: +{extraDuration} s.",
"Durante su habilidad gana {activeEnergyPerSecond} de energía por segundo.",
"Durante {duration} s, ataca a {targets} enemigos con rayos de {abilityDamage} y +{speedPercent}% de velocidad de ataque. Alcance: {range}.",
"Durante {duration} s: {abilityDamage} por rayo, {targets} objetivos y +{speedPercent}% de velocidad de ataque. No carga energía.",
"El bono de Presión calibrada pasa a +{shieldBonusDamage} de daño contra objetivos con escudo temporal.",
"El bono pasa a +30 % solo para el aliado con mayor DAÑO; los adyacentes conservan +20 %.",
"El chicle inmoviliza a los enemigos en una cruz alrededor del objetivo.",
"El escudo del súper reduce el daño recibido un {reduction}%.",
"El escudo explota al romperse o expirar e inflige {damage} de daño en el área.",
"El escudo principal aumenta a {shield} puntos.",
"El golpe de la mano derecha suma 1 de daño a cada impacto.",
"El impacto de Golpe pasa a 16.",
"El pétalo aplica Antídoto a sus aliados.",
"El pétalo envenena: {damage} de daño cada {interval} s durante {duration} s.",
"El súper alcanza a 4 enemigos distintos.",
"El súper aturde 1,5 segundos más: 3,5 segundos en total.",
"El súper dura {extraDuration} s más.",
"El súper inflige su daño en {width}×{width}. Sólo empuja al objetivo directo.",
"El súper inflige su daño normal en un rombo de radio {radius} y aturde durante {stunDuration} s. Gana {energyPerTarget} de energía por enemigo alcanzado.",
"El súper reduce el daño infligido por el enemigo en {reduction}% durante {duration} s.",
"El súper refleja el {mirrorPercent}% del daño recibido.",
"Elige al aliado con mayor DAÑO dentro de alcance 4; él y los aliados a radio 1 ganan +20 % de velocidad de ataque durante 4 s.",
"Elimina al objetivo de un mordisco y recupera {recharge} de energía.",
"Elimina al objetivo de un mordisco.",
"Energía inicial: {startingMana}.",
"Es inmune al aturdimiento.",
"Escalador de velocidad de ataque por cada impacto básico según su perfil personal.",
"Escalador permite más acumulaciones según su perfil personal.",
"Escalador: gana velocidad de ataque por cada enemigo alcanzado.",
"Escudo de Guardia: {shield}.",
"Escudo reductor del súper: {reduction} %.",
"Escudo reductor del {reduction}% y reflejación espejo del {mirrorPercent}% durante {duration} s a aliados del área.",
"Escudo reductor: {reduction} %. Área: {width}×{width}. Duración: {duration} s.",
"Escudo: {shield}, {duration} s, al aliado más herido a alcance {range}. Maná: {manaCost}.",
"Escudo: {shield}, {duration} s. Provoca a enemigos adyacentes que puedan alcanzarlo: {tauntDuration} s. Ruptura por daño: {breakDamage} de daño adyacente. Energía: {manaCost}.",
"Escudo: {shield}, {duration} s. Provoca a su objetivo básico a alcance {range}: {tauntDuration} s. Energía: {manaCost}.",
"Esfera empuja 1 casilla al objetivo principal y lo aturde 0,7 s.",
"Esfera pasa a 23 de daño principal y 12 de daño secundario.",
"FLASH: Inamovible durante {duration} s.",
"FLASH: escudo reductor del {reduction} % durante {duration} s.",
"FLASH: lanza su súper al comenzar la ronda.",
"FLASH: movimiento +{moveSpeed} % durante {duration} s.",
"FLASH: reparte {energy} de energía entre {unit} y los aliados del área.",
"FLASH: velocidad de ataque +{attackSpeed}% durante {boostDuration} s al comenzar la ronda.",
"Flash: aplica Confusión a un enemigo a {range} casillas durante {duration} s.",
"Flash: empieza la ronda con la roca lista para lanzar.",
"Fractura causa {secondaryDamage} físico a los demás enemigos en radio {radius} del objetivo; no reduce su ARM.",
"Fractura drena {manaDrain} de maná al objetivo.",
"Gana daño al derrotar a un enemigo.",
"Gana {attackSpeedPerBurningEnemy} % de velocidad de ataque por enemigo quemado.",
"Gana {energyOnStun} de energía al quedar aturdida y {energyOnHeal} al recibir curación efectiva.",
"Genera {coins} Moonken cada {interval} s.",
"Golpe también ralentiza al objetivo un 25 % durante 3 s.",
"Golpea con su látigo a un enemigo.",
"Golpea cuerpo a cuerpo con su ancla de hielo.",
"Golpea cuerpo a cuerpo con su báculo.",
"Golpea cuerpo a cuerpo con sus manoplas.",
"Golpea cuerpo a cuerpo con sus pinzas.",
"Golpea cuerpo a cuerpo.",
"Golpea directamente con sus puños.",
"Golpea el suelo en {width}×{width}: {damage} de daño y aturdimiento.\nAturdimiento: {stunDuration} s.",
"Golpea el suelo: {damage} de daño, empuje de {pushCells} casillas y aturdimiento tras el empuje.\nAturdimiento: {stunDuration} s.",
"Golpea rápidamente con sus anillos orbitantes.",
"Golpes lentos, poco frecuentes y letales.",
"Guardia da escudo {allyShield}, {duration} s, al otro aliado adyacente más herido.",
"Hasta {limitPerRound} vez por ronda, al terminar un paso vivo bajo {thresholdPercent}%: Vida +{heal} y +{allyHeal} a otros aliados adyacentes.",
"Héroe · guerrera y ejecutora",
"Inamovible. Al recolocarlo durante la preparación, deja un árbol con {health} PV en su casilla de colocación de la ronda anterior.",
"Inflige 12 de daño al objetivo y lo empuja 1 casilla.",
"Inflige 12 de daño mágico al objetivo y lo empuja 1 casilla.",
"Inflige 18 de daño al objetivo a alcance 4 y 9 a los demás enemigos a radio 1. La activa no hereda la penetración de la pasiva.",
"Inflige {damage} de daño cada {interval} s en {width}×{width} durante el súper.",
"Inmovilización: +{extraDuration} s.",
"Inmune a empuje, raíces y aturdimiento. Intento de raíz: ataque +{speedPercent}%, {duration} s; solo renueva.",
"Inmune al control durante los primeros 5 s.",
"Intervalo de ataque ×0,7 y +1 de daño. Bloquea la posición desde la próxima ronda.",
"Intervalo de ataque ×0,8 y +1 de daño. La posición queda fija desde la próxima ronda.",
"Invoca {additionalSummons} muñecos adicionales por súper.",
"Invoca {count} muñecos de madera: {health} PV, {damage} de daño, alcance {range}, intervalo de ataque {attackInterval} s, primer ataque {firstAttack} s, movimiento {moveInterval} s por casilla e IQ {iq}.",
"Jabalinero: hostigador.",
"Kazuru golpea con anillos orbitantes y fortalece el daño de los aliados con su Círculo Solar.",
"La curación recibida es {bonusPercent} % más efectiva.",
"La duración de Compás y de los escudos pasa a 6 s.",
"La embestida aturde durante 2 s.",
"La margarita cura {heal} PV al ser destruida.",
"La margarita tiene {health} PV y es invulnerable durante {duration} s.",
"La ola ralentiza ataque y movimiento un {slowPercent} % durante {duration} s.",
"La ralentización de básicos y barriles aumenta a {reduction}%.",
"La rosa cura {heal} PV a {unit} y aliados. Anchura: {width}.",
"La rosa da Inamovible durante {duration} s.",
"La rosa da {attackSpeed} % de velocidad de ataque y {moveSpeed} % de movimiento durante {duration} s.",
"La rosa da {attackSpeed}% de velocidad de ataque y {moveSpeed}% de movimiento durante {duration} s.",
"La rosa otorga +30% de velocidad de ataque durante 3 s, también a Rosie.",
"La rosa otorga inmunidad al control durante 3 s, también a Rosie.",
"La rosa otorga un escudo del 10% de vida máxima, también a Rosie.",
"Lanza Marte y dos lunas por una trayectoria entrelazada. Cada proyectil afecta la casilla que atraviesa.",
"Lanza aire comprimido: {damage} de daño y empuje de {pushCells} casillas. Alcance: {range} casillas.",
"Lanza corazones a distancia.",
"Lanza corazones. Una vez por combate, al caer espera 0,8 segundos y revive con el 50 % de su vida máxima.",
"Lanza el símbolo de su frente; daña en cruz alrededor del objetivo.",
"Lanza materia radiactiva a distancia.",
"Lanza monedas de oro a 4 casillas. Cada 6 s invoca un Dummy en una vecina libre: 14 de vida, 2 de daño. Máximo 2 vivos; temporales, sin copias ni oro.",
"Lanza monedas de oro a distancia.",
"Lanza pequeñas rosas a distancia.",
"Lanza pescados a los 3 aliados más cercanos. Cada uno y Suki reciben 15 de escudo durante 5 s. Absorbe daño antes que la vida.",
"Lanza rayos a {targets} rivales. Daño: {damage}. Aturdimiento: {stunDuration} s. Alcance: {range}.",
"Lanza su habilidad gratis al iniciar la ronda.",
"Lanza un barril con {health} PV. Al recibir daño, explota: inflige {damage} de daño y aplica la ralentización de sus básicos. Recupera {recharge} de energía.",
"Lanza un barril detrás del enemigo más cercano. Tiene {health} PV y, al recibir daño, explota: inflige {damage} de daño y aplica la ralentización de sus básicos. Recupera {recharge} de energía.",
"Lanza un cohete al enemigo más cercano. Explota en {width}×{width}: {damage} de daño.",
"Lanza un espadazo de {damage} de daño. Empuja {pushCells} casillas y enraíza al objetivo.\nRaíces: {rootDuration} s.\nPropaga las raíces a {propagationTargets} rivales, uno cada {propagationInterval} s, en {propagationWidth}×{propagationWidth}.",
"Lanza un proyectil de agua mágica.",
"Lanza un proyectil de agua.",
"Lanza un pétalo hacia el aliado más lejano. Cura el {missingHealthPercent} % de la vida faltante a los aliados a su paso y a {unit}. Anchura: {width}. Recupera {energyPerAlly} de energía por aliado curado.",
"Lanza una bola de chicle contra su objetivo.",
"Lanza una hoja que daña en cruz alrededor del objetivo.",
"Lanza una hoja que inflige {damage} de daño en el área y recupera {recharge} de energía.",
"Lanza una jabalina contra su objetivo.",
"Lanza una ola delante suyo: {damage} de daño y empuje de {push} casilla. Alcance: {length}. Área en cruz.",
"Lanza una rosa al aliado más cercano. Cura {heal} PV a {unit} y los aliados alcanzados. Anchura: {width}.",
"Lanza {additionalBarrels} barriles adicionales.",
"Lanza {extraProjectiles} cohetes adicionales a enemigos distintos: los dos más cercanos y el más lejano. Las explosiones del mismo lanzamiento no suman daño sobre un rival.",
"Lanza {extraProjectiles} notas adicionales con sus básicos y su nota especial.",
"Lanza {strikes} ataques básicos en ráfaga alrededor suyo.",
"Lanza {targets} bolas de agua a enemigos distintos. Daño: {damage}. Ralentización: {slowPercent} %.\nDuración: {duration} s.",
"Las bombas explotan en {explosionWidth}×{explosionWidth}: {explosionDamage} de daño y la ralentización del súper.",
"Las burbujas duran 3 s.",
"Las burbujas reducen el 25% del daño recibido.",
"Las explosiones dejan suelo abrasador: {damagePerPulse} de daño cada {pulseInterval} s.\nDuración: {duration} s.",
"Las notas otorgan Tótem durante {duration} s. Los aliados afectados reviven con el {healthPercent} % de su vida máxima.",
"Liana da escudo {shield}, {duration} s, al aliado más herido a {range} casillas.",
"Liana: daño mágico {damage}. Veneno: {poisonDamage}/s, {poisonDuration} s; reduce curación recibida.",
"Liana: daño {damage}. Veneno: {poisonDamage}/s, {poisonDuration} s; reduce curación recibida.",
"Liana: raíces {rootDuration} s; inmoviliza, permite atacar.",
"Los afectados reciben también 7 de escudo durante 4 s.",
"Los aliados alcanzados por el pétalo ganan {energy} de energía.",
"Los aliados del área concentran sus ataques en el enemigo alcanzado durante {duration} s.",
"Los ataques aplican quemadura de {burnDamage} de daño cada {tickInterval} segundos durante {burnDuration} segundos. Cada pulso cura {heal} de vida por acumulación.",
"Los ataques aplican {burnDamage} de quemadura por segundo durante {burnDuration} s. Cada pulso cura {heal}.",
"Los básicos afectan un cuadrado de {basicWidth} × {basicWidth}. El súper aumenta su área.",
"Los básicos afectan una cruz de brazos {basicWidth} × {basicDepth}. Aumenta el área de los barriles.",
"Los básicos causan +{shieldBonusDamage} de daño a objetivos con escudo temporal.",
"Los básicos reducen la curación recibida en {reduction}% durante {duration} s.",
"Los básicos y el súper aplican quemadura no acumulable: {damage} de daño por segundo durante {duration} s.",
"Los enemigos enraizados por su habilidad reciben {vulnerabilityPercent} % más daño mientras duren esas raíces.",
"Los enemigos enraizados por sus semillas reciben {damage} de daño cada {interval} s.",
"Los golpes críticos infligen 200% de daño.",
"Los muñecos obtienen {health} PV adicionales.",
"Maestro de las Mareas: mago y controlador.",
"Marea aturde {stunDuration} s al primer enemigo alcanzado.",
"Marea da escudo: {shield} durante {duration} s a Drayven y aliados adyacentes.",
"Marea del norte: daño {damage}.",
"Marte y dos lunas recorren hasta 7 casillas. Las lunas causan 3 y 3 de daño.",
"Marte y dos lunas recorren hasta {travelRange} casillas. Las lunas causan {firstMoonDamage} y {secondMoonDamage} de daño.",
"Martio lanza Marte y dos lunas por una trayectoria entrelazada. Sus mejoras añaden ondas expansivas, perforación y dos grupos planetarios laterales.",
"Memoria alcanza a los {targetCount} otros aliados más cercanos a alcance {range}.",
"Mientras dure el chicle:\nDaño por segundo: {damage}.",
"Mientras dure el chicle:\\nDaño por segundo: {damage}.",
"Mientras dure el escudo, velocidad de ataque +{attackSpeedPercent}%.",
"Mientras está aturdido:\nCuración por segundo: {heal}.",
"Mientras está aturdido:\nEnergía por segundo: {stunEnergy}.",
"Mientras está aturdido:\\nCuración por segundo: {heal}.",
"Mientras está aturdido:\\nEnergía por segundo: {stunEnergy}.",
"Mientras esté por debajo del 20 % de VIDA, la reducción y el reflejo de la ulti pasan al 50 %.",
"Mientras persigue, gana +{moveSpeed} % de movimiento cada {interval} s hasta alcanzar a su presa.",
"Mini · asesina",
"Mini · guerrero",
"Mini · lanzador de artillería",
"Muerde cuerpo a cuerpo. Cada cuarto impacto acertado elimina al objetivo, Whelp o Monster, e ignora su armadura.",
"Multiplica el intervalo de ataque de Kayon por 0,8. No acelera las invocaciones.",
"Multiplica el intervalo entre ataques por 0,75.",
"Multiplica el intervalo entre rayos por 0,8.",
"Máximo de Escalador: {stacks} acumulaciones.",
"Naturalis — controlador",
"Naturalis — guerrero y lanzador",
"Naturalis — sanadora",
"Naturalis — tanque",
"Objetivos adicionales: +{targets} en básicos y +{superTargets} en el súper. Daño del súper: {abilityDamage}.",
"Objetivos adicionales: {targetsDelta} en ataques básicos y {superTargetsDelta} durante el súper.",
"Objetivos del súper: +{targetBonus}.",
"Obtiene invulnerabilidad durante {duration} s cada {interval} s.",
"Ola de {width} casillas de ancho hasta la primera fila enemiga del corredor. Allí: {damage} de daño mágico y aturdimiento {stunDuration} s.",
"Oleaje cura Vida +{heal} a otros aliados en su recorrido.",
"Oleaje da escudo durante {duration} s: {selfShield} al Maestro y {allyShield} a aliados adyacentes.",
"Oleaje: daño mágico {damage} por enemigo.",
"Oleaje: daño {damage} por enemigo.",
"Otorga +15 de daño durante 5 s a los aliados en un área de 3×3, incluido Kazuru. Se suma antes de los críticos.",
"Otorga +{damage} de daño durante {duration} s a los aliados en un área de {width}×{width}, incluido {unit}. Se suma antes de los críticos.",
"Otorga {shield} de escudo durante {duration} segundos al aliado con menor porcentaje de vida en el área.",
"Paso ardiente: {duration} s.",
"Pequeña y frágil, Rosie ataca con rositas y cuida a su equipo con una gran rosa curativa.",
"Planta hasta {seedLimit} semillas en casillas libres delante suyo. Enraízan durante {rootDuration} s al pisarlas.",
"Planta un árbol con {health} PV en el centro de los enemigos.",
"Planta una margarita con {health} PV. Al ser destruida, cura {heal} PV a sus aliados en el área.",
"Pokrak ataca con sus pinzas y protege a sus aliados con burbujas que reducen el daño recibido.",
"Por enemigo embestido, el próximo básico gana {damage} de daño y Pombú se cura {healPerEnemy} PV. La embestida deja de aturdir.",
"Primer básico tras cada salto: +{bonusDamage} de daño si el objetivo tiene menos del {healthThreshold}% de vida.",
"Primer básico tras cada salto: daño adicional +{bonusDamage}.",
"Primer básico tras el salto inicial: daño físico +{bonusDamage}.",
"Propagación: +{extraPropagationTargets} rivales y +{extraPropagationWidth} al lado del área cuadrada.",
"Provoca a enemigos cercanos y refleja su daño durante 3 s.",
"Provoca a los enemigos del área. Recibe {reduction:percent} % menos de daño y refleja {reflectPercent} % del daño recibido al enemigo más cercano.\nDuración: {duration} s.",
"Provoca a todos los enemigos alcanzables. Durante 5 s reduce un 40 % el daño recibido y devuelve esa misma cantidad al atacante. Cada 100 de daño recibido recarga 10 E de energía, con máximo 30 E por uso. Alveyr no ataca durante la activa.",
"Provoca {tauntDuration} s a enemigos en el área. Refleja {reflectPercent} % del daño recibido durante {duration} s.",
"Punta tóxica: veneno {damagePerSecond} de daño/s.",
"Punta tóxica: veneno {damagePerSecond} mágico/s.",
"Quemadura de Bomba: {duration} s.",
"REFLEJACIÓN CONJUNTA: {reflectPercent} % durante {duration} s. Provoca {tauntDuration} s a enemigos del área.",
"Ralentización del súper: +{extraSlowPercent} %. Duración: +{extraDuration} s.",
"Raíces: +{extraRootDuration} s.",
"Recibe 20% menos de daño durante los primeros 5 s.",
"Recibe un 50% menos de daño durante su súper.",
"Recibe un 50% más de curación.",
"Recupera 2 de vida por impacto acertado, hasta su vida máxima.",
"Recupera 20 de vida por cada baja.",
"Recupera {healPerSecond} de vida al entrar bajo tierra.",
"Red aplica el veneno actual de Punta tóxica.",
"Red: raíces {rootDuration} s; inmoviliza, permite atacar.",
"Reduce cada impacto recibido en 1, con un mínimo de 1 de daño.",
"Reduce {intervalReduction} s el intervalo de generación.",
"Refleja el 150% del daño recibido durante su súper.",
"Regeneración de Brote: {duration} s.",
"Revive {revives} veces con {healthPercent} % de vida.",
"Revive {revives} veces con {healthPercent}% de vida.",
"Rosa de 3 casillas de ancho: cura el 25% de vida máxima al pasar, incluida Rosie. Última fila: aliado más cercano; otras filas: el más lejano.",
"Ruptura: {breakDamage} de daño. Provocación: {tauntDuration} s.",
"SUPER gana RECARGA al impactar a un enemigo.\nEnergía recibida: {energyPerImpact}.\nEnergía máxima por lanzamiento: {manaPerCastCap}.",
"Se cura el 50% de la energía que roba.",
"Se cura {healPerBurningEnemy} de vida por segundo por enemigo quemado.",
"Se cura {heal} PV cada {interval} s sin moverse.",
"Se entierra cuando no tiene enemigos en alcance; conserva movimiento y controles. Los ataques no la dañan bajo tierra.",
"Se entierra en {entryDuration} segundos. Se desplaza bajo tierra a su velocidad normal sin límite de tiempo. Emerge en {exitDuration} segundos antes de atacar.",
"Se lanza contra el enemigo con menor porcentaje de vida. Daño: {healthPercent} % de la vida máxima del objetivo.",
"Sello también da Vida +{heal}.",
"Si el daño consume Sello: velocidad de ataque +{attackSpeedPercent}%, {duration} s, al protegido. No se activa al expirar.",
"Si el objetivo no tiene aliados a {isolationRadius} casillas, daño básico +{basicBonusDamage} y daño de habilidad +{superBonusDamage}.",
"Si no hay enemigos cercanos, salta al más lejano. Siguiente ataque: {hitCount} impactos separados por {burstInterval} s.",
"Si sobrevive hasta el final de la ronda, roba {coins} Moonken.",
"Si sobrevive, roba 2 munkens al rival.",
"Siembra {extraRows} filas adicionales, sin límite de semillas.",
"Suki protege a su equipo con pescados que se convierten en escudos temporales de vida extra.",
"Suma 1 de armadura al Acolchado. El daño mínimo sigue siendo 1.",
"Sus aliados y ella añaden quemaduras acumulables a sus ataques: {burnDamage} de daño por segundo.\nQuemadura: {burnDuration} s.\nDuración de la mejora: {duration} s.",
"Sus ataques alcanzan todo el tablero.",
"Sus golpes alcanzan 3 casillas.",
"Sus quemaduras y las de sus aliados se propagan a {propagationTargets} rivales en {propagationWidth}×{propagationWidth}, uno cada {propagationInterval} s.",
"Súper: +{extraProjectiles} proyectil al siguiente enemigo más cercano. Cada proyectil tiene un objetivo distinto.",
"Súper: lanza 3 rayos a enemigos distintos y los aturde durante 2 segundos.",
"Titánica: tanque y controladora.",
"Todos sus golpes son críticos.",
"Torbellino ralentiza {slowPercent}% durante {duration} s a los afectados.",
"Torbellino: daño {damage}/{secondaryDamage}. Raíces al objetivo: {rootDuration} s; inmoviliza, permite atacar.",
"Tras Golpe gana +20 % de velocidad de ataque durante 3 s.",
"Tras Torbellino: Vida +{heal} propia y +{allyHeal} al otro aliado más herido a {range} casillas.",
"Tras cada salto, invisibilidad durante {duration} s.",
"Tras cada salto: escudo {shield}, {duration} s.",
"Tras el salto inicial: escudo {shield}, {duration} s.",
"Tras más de {stationarySeconds} s inmóvil: daño recibido -{damageReductionPercent}%. Se pierde al moverse.",
"Tras permanecer {stationarySeconds} s en la misma casilla, recibe {damageReductionPercent} % menos de daño hasta moverse.",
"Tras una baja: Vida +{healPerSecond}/s durante {duration} s.",
"Tras {attacksRequired} ataques básicos, el siguiente inflige {bonusDamage} de daño adicional.",
"Tras {stationaryDuration} s quieto, reduce el daño recibido un {reduction}% hasta empezar a moverse.",
"Tras {stationarySeconds} s inmóvil: daño recibido -{damageReductionPercent}%. Moverse reinicia la espera.",
"Tótem: revive una vez con {healthPercent} % de vida.",
"Tótem: revive una vez con {healthPercent}% de vida.",
"Una ola de {width} casillas de ancho recorre hasta {length} casillas a {waveSpeed} casillas/s. Atraviesa enemigos: {damage} de daño y aturdimiento {stunDuration} s una vez a cada uno. Termina al completar el recorrido o tocar el borde.",
"Una vez por combate, sobrevive a un golpe mortal con 1 de vida y bloquea todo el daño durante 2 s.",
"Una vez por combate, sobrevive a un golpe mortal con 1 de vida y bloquea todo el daño durante {duration} s.",
"Una vez por ronda, vivo con Vida <{healthThresholdPercent}% al terminar un paso: escudo {shield}, {duration} s, y limpieza.",
"Vel. de ataque +{attackSpeed}% mientras el objetivo esté quemado.",
"guerrera / infiltración táctica",
"soporte",
"tanque",
"tanque y comandante",
"{damage} de daño al enemigo más cercano y enemigos en radio {radius}. Quemadura: {burnDamage}/s, {burnDuration} s. Alcance: {range}. Energía: {manaCost}.",
"{damage} de daño al objetivo; {secondaryDamage} de daño a los demás enemigos en radio {radius} alrededor de Serya. Quemadura: {burnDamage}/s, {burnDuration} s. Alcance: {range}. Energía: {manaCost}.",
"{damage} físico. Quemadura: {burnDamage}/s, {burnDuration} s. Alcance: {range}. Maná: {manaCost}.",
"{durationDelta} s de aturdimiento en la embestida.",
"{hitCount} impactos simultáneos de {damagePerHit} físico. Alcance: {range}. Maná: {manaCost}.",
"{unit} gana {energy} de energía al consumirse por completo uno de sus escudos.",
"{unit} gana {energy} de energía cuando uno de sus escudos se consume por completo.",
"{unit} y {targets} aliados reciben {shield} de absorción durante {duration} s.",
"Área de explosión: rombo de radio {radius}.",
"Área del súper: rombo de radio {radius}.",
"−{reduction}% de daño recibido durante su súper."
},StringComparer.Ordinal);
public static bool IsStockSource(string source)=>string.IsNullOrWhiteSpace(source)||StockSources.Contains(source);
}}
