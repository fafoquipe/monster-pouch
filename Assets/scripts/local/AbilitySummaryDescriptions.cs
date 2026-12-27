using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Player-facing summaries only. Numeric values come from the same resolved
    // abilities as combat; this class never changes assets or balance parameters.
    public static class AbilitySummaryDescriptions
    {
        const string Rows=@"alvora-resounding-note|Cada {every} ataques, lanza una nota de {width} casillas de anchura que inflige {damage} de daño y cura {heal} PV a los aliados.|Every {every} attacks, releases a {width}-tile-wide note that deals {damage} damage and heals allies for {heal} HP.
alvora-triple-notes|Lanza {extraProjectiles} notas adicionales con sus básicos y su nota especial.|Releases {extraProjectiles} additional notes with basic attacks and her special note.
alvora-reviving-notes|Las notas otorgan Tótem durante {duration} s. Los aliados afectados reviven con el {healthPercent} % de su vida máxima.|Notes grant Totem for {duration} s. Affected allies revive with {healthPercent} % of their maximum health.
alvora-opening-confusion|Flash: aplica Confusión a un enemigo a {range} casillas durante {duration} s.|Flash: applies Confusion to an enemy within {range} tiles for {duration} s.
tina-periodic-guard|Obtiene invulnerabilidad durante {duration} s cada {interval} s.|Gains invulnerability for {duration} s every {interval} s.
tina-frost-charge|Se lanza contra el enemigo con menor porcentaje de vida. Daño: {healthPercent} % de la vida máxima del objetivo.|Charges at the enemy with the lowest health percentage. Damage: {healthPercent} % of the target’s maximum health.
tina-lethal-charge|Daño del súper: {healthPercent} % de la vida máxima de cada objetivo.|Super damage: {healthPercent} % of each target’s maximum health.
tina-frost-impact|El súper inflige su daño normal en un rombo de radio {radius} y aturde durante {stunDuration} s. Gana {energyPerTarget} de energía por enemigo alcanzado.|The Super deals its normal damage in a radius-{radius} diamond and stuns for {stunDuration} s. Gains {energyPerTarget} energy per enemy hit.
tina-victory-recharge|Alarde: gana energía al eliminar a un enemigo.|Triumph: gains energy after defeating an enemy.
tamar-pushing-tide|Lanza una ola delante suyo: {damage} de daño y empuje de {push} casilla. Alcance: {length}. Área en cruz.|Sends a wave forward: {damage} damage and a {push}-tile push. Range: {length}. Cross area.
tamar-widening-tide|Amplía el área en cruz de la ola. Alcance: +{extraLength}.|Expands the wave’s cross area. Range: +{extraLength}.
tamar-crushing-tide|Daño de la ola: +{extraDamage}.|Wave damage: +{extraDamage}.
tamar-slowing-tide|La ola ralentiza ataque y movimiento un {slowPercent} % durante {duration} s.|The wave slows attack and movement by {slowPercent} % for {duration} s.
veldor-stillness|Se cura {heal} PV cada {interval} s sin moverse.|Heals {heal} HP every {interval} s while stationary.
veldor-rooting-seeds|Planta una semilla en la casilla libre más cercana de su carril frontal, con un límite de {seedLimit} semillas activas. Enraíza durante {rootDuration} s al pisarla.|Plants one seed in the nearest free tile of his forward lane, with a limit of {seedLimit} active seeds. It roots an enemy for {rootDuration} s when stepped on.
veldor-harmful-seeds|Los enemigos enraizados por sus semillas reciben {damage} de daño cada {interval} s.|Enemies rooted by his seeds take {damage} damage every {interval} s.
veldor-lasting-roots|Duración de raíces: +{extraDuration} s.|Root duration: +{extraDuration} s.
veldor-broad-sowing|Añade {extraColumns} carriles laterales: centro, derecha e izquierda. Siembra los huecos de la primera fila frontal disponible, sin límite de semillas activas.|Adds {extraColumns} side lanes: center, right and left. Sows the gaps in the nearest available forward row, with no active seed limit.
nidra-healing-petal|Lanza una margarita gigante hacia el aliado más lejano. Cura el {missingHealthPercent} % de la vida faltante a los aliados a su paso y a {unit}. Anchura: {width}. Recupera {energyPerAlly} de energía por aliado curado.|Sends a giant daisy toward the farthest ally. Heals {missingHealthPercent} % missing health to allies along its path and {unit}. Width: {width}. Restores {energyPerAlly} energy per healed ally.
nidra-cleansing-petal|El pétalo aplica Antídoto a sus aliados.|The petal applies Antidote to allies.
nidra-poisoned-petal|El pétalo envenena: {damage} de daño cada {interval} s durante {duration} s.|The petal poisons: {damage} damage every {interval} s for {duration} s.
nidra-recharging-petal|Los aliados alcanzados por el pétalo ganan {energy} de energía.|Allies touched by the petal gain {energy} energy.
palko-whirling-burst|Lanza {strikes} ataques básicos en ráfaga alrededor suyo.|Performs {strikes} basic strikes in a burst around himself.
palko-rising-momentum|Escalador: gana velocidad de ataque por cada enemigo alcanzado.|Escalator: gains attack speed for every enemy hit.
palko-longer-burst|Ataques de la ráfaga: +{extraStrikes}.|Burst strikes: +{extraStrikes}.
palko-shieldbreaker|Daño contra escudos: +{shieldDamagePercent} %.|Damage against shields: +{shieldDamagePercent} %.
akryn-draining-spin|Cada {every} ataques gira: {damage} de daño y {energyDrain} de disipación en el área.|Every {every} attacks spins: {damage} damage and {energyDrain} energy drain in the area.
akryn-vital-drain|Cura {heal} PV por enemigo al que disipa energía.|Heals {heal} HP per enemy whose energy is drained.
akryn-emergency-veil|Al llegar al {threshold} % de vida, invisible durante {duration} s una vez por ronda.|On reaching {threshold} % health, becomes invisible for {duration} s once per round.
baltrik-stunning-headbutt|Cabezazo: {damage} de daño y {stunDuration} s de aturdimiento.|Headbutt: {damage} damage and {stunDuration} s stun.
baltrik-opening-shield|FLASH: escudo reductor del {reduction} % durante {duration} s.|FLASH: {reduction} % damage reduction for {duration} s.
baltrik-hunters-fury|Alarde: gana velocidad de ataque al eliminar un enemigo.|Triumph: gains attack speed after eliminating an enemy.
baltrik-haste-chase|Mientras persigue, gana +{moveSpeed} % de movimiento cada {interval} s hasta alcanzar a su presa.|While chasing, gains +{moveSpeed} % movement every {interval} s until reaching his prey.
blotun-moonken-generation|Genera {coins} Moonken cada {interval} s.|Generates {coins} Moonken every {interval} s.
blotun-faster-income|Reduce {intervalReduction} s el intervalo de generación.|Reduces the generation interval by {intervalReduction} s.
blotun-vanishing-escape|Al generar Moonkens, invisible durante {duration} s y teletransporte a una casilla libre del área.|When generating Moonkens, invisible for {duration} s and teleports to an empty tile in the area.
blotun-coin-heist|Si sobrevive hasta el final de la ronda, roba {coins} Moonken.|If he survives to round end, steals {coins} Moonken.
baltrik-opening-rage|FLASH: movimiento +{moveSpeed} % durante {duration} s.|FLASH: movement +{moveSpeed} % for {duration} s.
robtron-alternating-critical|Alterna un golpe normal y un crítico. Daño crítico: {damagePercent} %.|Alternates a normal strike and a critical strike. Critical damage: {damagePercent} %.
robtron-critical-force|Daño crítico: {damagePercent} %.|Critical damage: {damagePercent} %.
robtron-perfect-strike|Todos sus golpes son críticos.|Every strike is critical.
robtron-unshakable|FLASH: Inamovible durante {duration} s.|FLASH: Immovable for {duration} s.
pinny-landed-escalation|Cada básico acertado da +{speedPercent} % de velocidad de ataque. Máximo: {stacks} acumulaciones.|Each landed basic grants +{speedPercent} % attack speed. Maximum: {stacks} stacks.
pinny-extended-reach|Alcance: +{range} casillas.|Range: +{range} tiles.
pinny-peak-momentum|Escalador se acumula sin límite. Intervalo mínimo real y visual: 0,01 s.|Escalator stacks without a limit. Minimum gameplay and visual interval: 0.01 s.
pinny-shieldbreaker|Contra escudos, daño básico: +{damage}.|Basic damage against shields: +{damage}.
martio-orbits|Marte y dos lunas.\nRecorrido: {travelRange} casillas.\nDaño de las lunas: {firstMoonDamage} y {secondMoonDamage}.|Mars and two moons.\nTravel: {travelRange} tiles.\nMoon damage: {firstMoonDamage} and {secondMoonDamage}.
martio-explosion|Cada impacto: onda 3×3.\nDaño adyacente: Marte {marsDamage}; lunas {firstMoonDamage} y {secondMoonDamage}.\nEl centro solo recibe el impacto.|Each impact: 3×3 wave.\nAdjacent damage: Mars {marsDamage}; moons {firstMoonDamage} and {secondMoonDamage}.\nThe center takes only the direct hit.
martio-piercing|Los proyectiles atraviesan rivales hasta terminar el recorrido.\nUn impacto directo por rival y proyectil. Las ondas vecinas pueden volver a dañarlo.|Projectiles pass through enemies until their path ends.\nOne direct hit per enemy per projectile. Nearby waves can hit again.
martio-moons|Añade dos grupos de Marte y lunas a ±{fanAngleDegrees}°.\nRecorrido lateral: {lateralTravelRange} casillas.\nConservan el daño base y las mejoras de explosión y perforación.|Adds two Mars-and-moons groups at ±{fanAngleDegrees}°.\nSide travel: {lateralTravelRange} tiles.\nThey retain base damage and the explosion and piercing upgrades.
kazuru-rising-rings|Aliados y {unit}, área {areaWidth}×{areaWidth}.\nDaño +{damage}.\nDuración: {duration} s.|Allies and {unit}, {areaWidth}×{areaWidth} area.\nDamage +{damage}.\nDuration: {duration} s.
kazuru-ring-throw|Alcance +{range} casillas.\nLanza 2 aros por ataque.\nSegundo aro: {secondRingPercent} % de daño.|Range +{range} tiles.\nThrows 2 rings per attack.\nSecond ring: {secondRingPercent} % damage.
kazuru-last-halo|Sobrevive con 1 de vida.\nINVULNERABILIDAD: {duration} s.\nUna vez por combate.|Survives with 1 health.\nINVULNERABILITY: {duration} s.\nOnce per battle.
kazuru-renewal|Al usar el súper:\nVida +{heal}/s.\nDuración: {duration} s.|After each Super:\nHealth +{heal}/s.\nDuration: {duration} s.
pokrak-bubbles|Protege a {unit} y aliados en {areaWidth}×{areaWidth}.\nDaño recibido: −{reduction} %.\nDuración: {duration} s.|Protects {unit} and allies in {areaWidth}×{areaWidth}.\nDamage taken: −{reduction} %.\nDuration: {duration} s.
pokrak-long-bubbles|Burbujas:\nDuración: {duration} s.|Bubbles:\nDuration: {duration} s.
pokrak-wide-bubbles|Área de burbujas:\n+{extension} casilla en el centro de cada lado.|Bubble area:\n+{extension} tile at the center of each side.
pokrak-strong-bubbles|Burbujas:\nDaño recibido: −{reduction} %.|Bubbles:\nDamage taken: −{reduction} %.
suki-fish-shield|{unit} y {targets} aliados cercanos:\nEscudo: {shield}.\nDuración: {duration} s.|{unit} and {targets} nearby allies:\nShield: {shield}.\nDuration: {duration} s.
suki-shield-energy|Escudos de sus aliados:\nEnergía +{energyPerShieldDamage} por daño absorbido.\nSu propio escudo no cuenta.|Allied shields:\nEnergy +{energyPerShieldDamage} per damage absorbed.\nHer own shield does not count.
suki-opening-shield|Usa su habilidad al comenzar la ronda.\nCoste de energía: 0.|Uses her ability at round start.\nEnergy cost: 0.
suki-extra-shield|Escudos de {unit} y sus aliados:\nEscudo +{shieldBonus}.|Shields for {unit} and allies:\nShield +{shieldBonus}.
rosie-healing-rose|Cura a {unit} y aliados que alcanza.\nVida +{healPercent} % de la máxima.\nAncho: {width} casillas.|Heals {unit} and allies reached.\nHealth +{healPercent} % of maximum.\nWidth: {width} tiles.
rosie-haste|Aliados que alcanza la rosa:\nVelocidad de ataque +{speedPercent} %.\nDuración: {duration} s.|Allies reached by the rose:\nAttack speed +{speedPercent} %.\nDuration: {duration} s.
rosie-shield|Aliados que alcanza la rosa:\nEscudo: {shieldHealthPercent} % de vida máxima.|Allies reached by the rose:\nShield: {shieldHealthPercent} % of maximum health.
rosie-control-immunity|La rosa elimina el control.\nInmunidad al control: {duration} s.|The rose removes control effects.\nControl immunity: {duration} s.
anuik-clone|Crea un clon.\nVida: {health} PV. Daño: {damage}. Alcance: {range}.\nMáximo: {maxClones} clones.\nCopia su Trick con {trickEfficiency} % de eficacia. Si copia Tótem, revive {cloneRevives} vez con {health} PV. Si copia Rebote, inflige {cloneBouncePercent} %.|Creates a clone.\nHealth: {health} HP. Damage: {damage}. Range: {range}.\nMaximum: {maxClones} clones.\nCopies its Trick at {trickEfficiency} % efficiency. If copying Totem, revives {cloneRevives} time with {health} HP. If copying Bounce, deals {cloneBouncePercent} %.
anuik-totem|Tótem: revive una vez con {healthPercent} % de vida.|Totem: revives once with {healthPercent} % health.
anuik-second-revive|Resurrecciones: {revives}.\nVida al revivir: {healthPercent} %.|Revivals: {revives}.\nRevival health: {healthPercent} %.
anuik-revive-impact|Al caer definitivamente, explota.\nDaño: {damage}. Empuje: {pushCells} casillas.\nAturdimiento: {stunDuration} s.|On final defeat, explodes.\nDamage: {damage}. Push: {pushCells} tiles.\nStun: {stunDuration} s.
anuik-bounce|Rebotes: +1.\nDaño: {bouncePercent} %. Alcance: {bounceRange} casillas.\nEnergía por rebote: {energy}.|Bounces: +1.\nDamage: {bouncePercent} %. Range: {bounceRange} tiles.\nEnergy per bounce: {energy}.
bugaloo-reflect|Provoca a enemigos cercanos para que lo ataquen: {tauntDuration} s.\nDevuelve el daño recibido: {duration} s.|Taunts nearby enemies into attacking him: {tauntDuration} s.\nReflects damage taken: {duration} s.
bugaloo-protection|Durante el súper:\nDaño recibido: −{reduction} %.|During Super:\nDamage taken: −{reduction} %.
bugaloo-revenge|Durante el súper:\nDaño reflejado: {reflectPercent} % del recibido.|During Super:\nReflected damage: {reflectPercent} % of damage taken.
bugaloo-healing|Cura recibida: +{bonusPercent} %.|Healing received: +{bonusPercent} %.
popow-dash|Embestida: atraviesa al rival más lejano y aturde {duration} s.|Dash: crosses the farthest enemy and stuns for {duration} s.
popow-dash-stun|Embestida:\nAturdimiento: {duration} s.|Dash:\nStun: {duration} s.
popow-sweep|Cada {every} ataques:\nGolpea 2 casillas laterales más.\nAturdimiento: {duration} s.|Every {every} attacks:\nHits 2 extra side tiles.\nStun: {duration} s.
popow-dash-charge|Siguiente golpe tras embestir:\nDaño +{damage} puntos por enemigo alcanzado.|Next hit after dashing:\nDamage +{damage} points per enemy hit.
sepora-storm|Durante {duration} s, ataca a {targets} enemigos con rayos de {abilityDamage} y +{speedPercent}% de velocidad de ataque. Alcance: {range}.|For {duration} s, attacks {targets} enemies with {abilityDamage} bolts and +{speedPercent}% attack speed. Range: {range}.
sepora-stealth|Al llegar al {threshold}% de vida, ella y los aliados del área obtienen invisibilidad durante {duration} s. Aumento de daño: {damagePercent}%.|At {threshold}% health, she and allies in the area gain invisibility for {duration} s. Damage increase: {damagePercent}%.
sepora-multishot|Objetivos adicionales: +{targets} en básicos y +{superTargets} en el súper. Daño del súper: {abilityDamage}.|Additional targets: +{targets} for basics and +{superTargets} for the Super. Super damage: {abilityDamage}.
sepora-kill-power|Alarde: gana daño de básico y de súper por cada enemigo derrotado.|Triumph: gains basic and Super damage for each enemy defeated.
tauris-execute|Su mordisco elimina al objetivo.|His bite eliminates the target.
tauris-mark|Marca enemigos hasta {range} casillas delante al iniciar.\nEnergía +{energy} por marcado.\nNo pueden recolocarse en la siguiente preparación.|Marks enemies up to {range} tiles ahead at the start.\nEnergy +{energy} per marked enemy.\nThey cannot be moved in the next preparation.
tauris-sweep|Mordisco:\nGolpea 2 casillas laterales más.|Bite:\nHits 2 extra side tiles.
tauris-hunger|Por baja, {unit}: +{healthPerKill} vida máxima y cura; +{damagePercent} % daño esta ronda.\nSúper: quita {healthPercent} % de vida actual.\nLa vida máxima ganada dura toda la partida.|Per elimination, {unit}: +{healthPerKill} max health and healing; +{damagePercent} % damage this round.\nSuper: removes {healthPercent} % current health.\nGained max health lasts the whole match.
atori-hunt|Cacería: ataca al rival con menos vida.|Hunt: attacks the enemy with the least health.
atori-hard-head|Al comenzar la ronda:\nDaño recibido: −{reduction} %.\nDuración: {duration} s.|At round start:\nDamage taken: −{reduction} %.\nDuration: {duration} s.
atori-hunt-speed|Por baja:\nVelocidad de ataque y movimiento: +{speedPercent} %.|Per elimination:\nAttack and movement speed: +{speedPercent} %.
atori-kill-heal|Por baja:\nVida +{heal}.|Per elimination:\nHealth +{heal}.
blotan-income|Moonkens +{coins}.\nCada {interval} s.|Moonkens +{coins}.\nEvery {interval} s.
blotan-fast-income|Generación de Moonkens:\nIntervalo: {interval} s.|Moonken generation:\nInterval: {interval} s.
blotan-health|Al generar Moonkens:\nInvisibilidad: {duration} s.\nTeletransporte a una casilla libre aleatoria: hasta {radiusX} horizontal y {radiusY} vertical.|When generating Moonkens:\nInvisibility: {duration} s.\nTeleports to a random empty tile: up to {radiusX} horizontally and {radiusY} vertically.
blotan-steal|Si sobrevive la ronda:\nRoba {coins} Moonkens al rival.|If he survives the round:\nSteals {coins} Moonkens from the opponent.
bugui-rhythm|Por ataque:\nVelocidad de ataque +{speedPercent} %.\nMáximo: {stacks} acumulaciones.|Per attack:\nAttack speed +{speedPercent} %.\nMaximum: {stacks} stacks.
bugui-unlimited-range|Alcance: sus ataques llegan a todo el tablero.|Range: attacks reach the entire board.
bugui-unlimited-stacks|Por ataque:\nVelocidad de ataque +{speedPercent} %.\nSin límite de acumulaciones.|Per attack:\nAttack speed +{speedPercent} %.\nUnlimited stacks.
bugui-kill-power|Por baja:\nDaño +{damage} punto esta ronda.|Per elimination:\nDamage +{damage} point this round.
brol-decoy|Inamovible.\nAl recolocarlo durante la preparación, deja un árbol en su casilla de colocación de la ronda anterior.\nVida del árbol: {health} PV.|Immovable.\nRepositioning during preparation leaves a tree on his deployment tile from the previous round.\nTree health: {health} HP.
brol-tree|Planta un árbol en el centro de los enemigos.\nVida: {health} PV.|Plants a tree among the enemies.\nHealth: {health} HP.
brol-tree-burst|Al ser derrotado un árbol:\nDaño en el área: {damage}.|When a tree is defeated:\nArea damage: {damage}.
brol-root-pull|Cada {interval} s, el árbol atrae a los {targets} enemigos más cercanos del área.|Every {interval} s, the tree pulls the {targets} nearest enemies in the area.
brol-death-grove|Al ser derrotado Brol, planta un árbol en su casilla.\nVida: {health} PV.\nDespués crece otro cada {interval} s.\nLímite: {maxTrees} árboles vivos.|When Brol is defeated, plants a tree on his tile.\nHealth: {health} HP.\nAnother grows every {interval} s.\nLimit: {maxTrees} living trees.
flo-flower|Invoca una flor.\nVida: {health}.\nAl caer, cura aliados cercanos: +{heal}.|Summons a flower.\nHealth: {health}.\nOn defeat, heals nearby allies: +{heal}.
floru-daisy|Planta una margarita.\nVida: {health} PV.\nAl ser destruida, cura {heal} PV a los aliados del área.|Plants a daisy.\nHealth: {health} HP.\nWhen destroyed, heals allies in the area for {heal} HP.
floru-expanded-daisy|Aumenta el área de curación de la margarita.|Increases the daisy’s healing area.
flo-flower-heal|Al ser destruida la margarita:\nCura: {heal} PV.|When the daisy is destroyed:\nHealing: {heal} HP.
flo-full-energy|Energía inicial: 100 %.|Starting energy: 100 %.
flo-flower-invulnerability|La flor tiene {health} de vida.\nINVULNERABILIDAD: {duration} s.|The flower has {health} health.\nINVULNERABILITY: {duration} s.
gochar-explosive-leaf|Lanza una hoja explosiva.\nDaño: {damage}.\nRecupera {recharge} de energía.|Throws an explosive leaf.\nDamage: {damage}.\nRestores {recharge} energy.
gochar-expanded-leaf|Área de los básicos: {basicWidth} × {basicWidth}.\nAumenta el área del súper.|Basic attack area: {basicWidth} × {basicWidth}.\nIncreases the Super area.
gochan-seal-burst|Área: 3×3 casillas.\nDaño: {hitDamage}.|Area: 3×3 tiles.\nDamage: {hitDamage}.
gochan-anti-heal|Los básicos reducen la cura rival.\nCura recibida: −{reduction} %.\nDuración: {duration} s.|Basic attacks reduce enemy healing.\nHealing received: −{reduction} %.\nDuration: {duration} s.
gochan-burn|Los básicos y el súper aplican quemadura no acumulable.\nDaño: {damage}/s.\nDuración: {duration} s.|Basic attacks and Super apply a non-stacking burn.\nDamage: {damage}/s.\nDuration: {duration} s.
gochan-expanded-seal|Ataque básico:\nÁrea: 3×3 casillas.|Basic attack:\nArea: 3×3 tiles.
jazzy-toxic-barrel|Lanza un barril detrás del enemigo más cercano.\nVida: {health} PV.\nAl recibir daño, explota: {damage} de daño y ralentización de sus básicos.\nRecupera {recharge} de energía.|Throws a barrel behind the nearest enemy.\nHealth: {health} HP.\nWhen damaged, explodes for {damage} damage and applies its basic attack slow.\nRestores {recharge} energy.
jazzy-potent-slow|Ralentización de básicos y barriles: {reduction} %.|Basic attack and barrel slow: {reduction} %.
jazzy-wide-barrels|Los básicos afectan una cruz de brazos {basicWidth} × {basicDepth}.\nAumenta el área de explosión de los barriles.|Basic attacks hit a cross with {basicWidth} × {basicDepth} arms.\nIncreases barrel blast area.
jazzy-extra-barrels|Lanza {additionalBarrels} barriles adicionales: delante de Jazzy y detrás de los dos enemigos más cercanos.|Throws {additionalBarrels} extra barrels: in front of Jazzy and behind the two nearest enemies.
jazar-radiation|Al golpear al enemigo:\nVelocidad de ataque: −{reduction} %.|On hitting an enemy:\nAttack speed: −{reduction} %.
jazar-cross|Ataque en cruz: golpea las 4 casillas junto al objetivo.|Cross attack: hits the 4 tiles next to the target.
jazar-intense-radiation|Radiación, velocidad de ataque rival:\nReducción: {reduction} %.|Radiation, enemy attack speed:\nReduction: {reduction} %.
jazar-front-row|Al inicio, contamina la primera fila rival: {duration} s.\nLos afectados quedan ralentizados toda la ronda.|At the start, contaminates the enemy front row: {duration} s.\nAffected enemies stay slowed for the round.
wudo-wooden-dolls|Invoca {count} muñecos de madera.\nVida: {health} PV.\nDaño: {damage}.\nAlcance: {range}.\nIntervalo de ataque: {attackInterval} s.\nPrimer ataque: {firstAttack} s.\nMovimiento: {moveInterval} s por casilla.\nIQ: {iq}.|Summons {count} wooden dolls.\nHealth: {health} HP.\nDamage: {damage}.\nRange: {range}.\nAttack interval: {attackInterval} s.\nFirst attack: {firstAttack} s.\nMovement: {moveInterval} s per tile.\nIQ: {iq}.
wudo-extra-dolls|Invoca {additionalSummons} muñecos adicionales por súper.|Summons {additionalSummons} extra dolls per Super.
wudo-reinforced-dolls|Vida de los muñecos: +{health} PV.|Doll health: +{health} HP.
wudo-doll-legacy|Al morir un muñeco, los aliados del área ganan {damage} de daño sumado.|When a doll dies, allies in the area gain {damage} added damage.
kayon-summon|{unit} invoca {count} Dummy para combatir.|{unit} summons {count} Dummy to fight.
kayon-double-summon|Dummys por súper: {count}.|Dummies per Super: {count}.
kayon-dummy-legacy|Al caer un Dummy, aliados cercanos:\nDaño +{damage}.|When a Dummy falls, nearby allies:\nDamage +{damage}.
kayon-dummy-health|Dummys:\nVida +{health}.|Dummies:\nHealth +{health}.
stein-stun|Objetivos: {targets}.\nDaño por rayo: {hitDamage}.\nAturdimiento: {duration} s.|Targets: {targets}.\nDamage per bolt: {hitDamage}.\nStun: {duration} s.
stein-long-stun|Rayos del súper:\nAturdimiento: +{extraDuration} s.|Super bolts:\nStun: +{extraDuration} s.
stein-energy-gift|Al inicio, {unit} y los aliados a sus lados:\nEnergía +{energy}.|At the start, {unit} and allies beside him:\nEnergy +{energy}.
stein-triple|Objetivos del súper: {targets}.|Super targets: {targets}.
trimol-boulder|Cada {every} ataques lanza una roca que atraviesa enemigos.\nDaño: {damageOverride}.\nAturdimiento: {duration} s.\nAlcance: {range} casillas.\nRecorrido: {travelRange} casillas.|Every {every} attacks, throws a boulder that pierces enemies.\nDamage: {damageOverride}.\nStun: {duration} s.\nRange: {range} tiles.\nTravel: {travelRange} tiles.
trimol-heavy-boulder|Daño de la roca: +{bonusDamage}.|Boulder damage: +{bonusDamage}.
trimol-stunning-boulder|Aturdimiento de la roca: +{extraDuration} s.|Boulder stun: +{extraDuration} s.
trimol-opening-boulder|Flash: empieza la ronda con la roca lista para lanzar.|Flash: starts the round ready to throw a boulder.
tsu-root|Cada {every} ataques inmoviliza con chicle.\nDuración: {duration} s.|Every {every} attacks, roots the target with gum.\nDuration: {duration} s.
tsu-death-trap|Inmovilización: +{extraDuration} s.|Root duration: +{extraDuration} s.
tsu-gum-cross|El chicle inmoviliza a los enemigos en una cruz alrededor del objetivo.|Gum roots enemies in a cross around the target.
tsu-chocolate|Mientras dure el chicle:\nDaño por segundo: {damage}.|While the gum lasts:\nDamage per second: {damage}.
atong-critical|Crítico cada {every} golpes.\nDaño crítico: {hitDamage}.|Critical hit every {every} hits.\nCritical damage: {hitDamage}.
atong-critical-damage|Daño crítico: {hitDamage}.|Critical damage: {hitDamage}.
atong-always-critical|Críticos: todos sus ataques son críticos.|Criticals: every attack is a critical hit.
atong-control-immunity|Al comenzar la ronda:\nInmunidad al control: {duration} s.|At round start:\nControl immunity: {duration} s.
tokoro-headbutt|Da un cabezazo que aturde al rival y a Toronko.\nAturdimiento: {duration} s.\nAutorrecarga: {energyRefund}.|Headbutts the target, stunning both fighters.\nStun: {duration} s.\nSelf-recharge: {energyRefund}.
tokoro-stun-heal|Mientras está aturdido:\nCuración por segundo: {heal}.|While stunned:\nHealing per second: {heal}.
tokoro-stun-recharge|Mientras está aturdido:\nEnergía por segundo: {stunEnergy}.|While stunned:\nEnergy per second: {stunEnergy}.
tokoro-ice-cream|Al recibir un aturdimiento, deja helados en el suelo.\nCuración a aliados: {heal}.\nReducción del daño que causa el rival: {weaknessPercent} %.\nDuración: {duration} s.|When stunned, leaves ice cream on the ground.\nAlly healing: {heal}.\nEnemy damage dealt reduction: {weaknessPercent} %.\nDuration: {duration} s.
aky-energy-drain|Por golpe:\nRoba {energy} de energía al objetivo.|Per hit:\nSteals {energy} energy from the target.
aky-opening-flight|Al inicio, vuela al fondo de su columna.\nDuración: {duration} s. No puede ser atacado durante el vuelo.|At the start, flies to the back of its column.\nDuration: {duration} s. Cannot be targeted during flight.
aky-drain-heal|Vida +{healPercent} % de la energía robada.|Health +{healPercent} % of energy stolen.
aky-sweep|Sus ataques golpean 2 casillas laterales más.|Attacks hit 2 extra side tiles.
hymal-stunning-pull|Atrae al enemigo frente a Hymal.\nDaño: {damage}.\nAturdimiento al llegar: {stunDuration} s.\nRecupera {recharge} de energía por enemigo arrastrado.|Pulls the enemy in front of Hymal.\nDamage: {damage}.\nStun on arrival: {stunDuration} s.\nRestores {recharge} energy per enemy dragged.
hymal-cross-focus|Los aliados del área concentran sus ataques en el enemigo alcanzado.\nDuración: {duration} s.|Allies in the area focus their attacks on the enemy hit.\nDuration: {duration} s.
hymal-withering-pull|El súper debilita al enemigo.\nDaño infligido: −{reduction} %.\nDuración: {duration} s.|Super weakens the enemy.\nDamage dealt: −{reduction} %.\nDuration: {duration} s.
hymal-long-backstep|Al usar el súper, salta hacia atrás hasta {distance} casillas.\nAturdimiento al llegar: {stunDuration} s.|When using Super, jumps back up to {distance} tiles.\nStun on arrival: {stunDuration} s.
hymay-pull|Atrae al objetivo.\nDaño: {hitDamage}.\nAturde durante el tirón y {postArrivalStun} s después.|Pulls the target.\nDamage: {hitDamage}.\nStuns during the pull and {postArrivalStun} s afterward.
hymay-focus|Aliados junto a {unit}, área {width}×{height}:\nAtacan al enemigo atraído.|Allies near {unit}, {width}×{height} area:\nAttack the pulled enemy.
hymay-weakness|Enemigo atraído:\nDaño recibido: +{bonusPercent} %.|Pulled enemy:\nDamage taken: +{bonusPercent} %.
hymay-backstep|Tras atraer, retrocede {distance} casilla.\nInvulnerabilidad durante el salto: {travelDuration} s.|After pulling, jumps back {distance} tile.\nInvulnerability during the jump: {travelDuration} s.";
        static readonly Dictionary<string,string[]> Summaries=Rows.Split('\n').Select(row=>row.Trim().Split('|'))
            .ToDictionary(row=>row[0],row=>row,StringComparer.Ordinal);
        static readonly HashSet<string> TriumphEffects=new HashSet<string>(StringComparer.Ordinal) {
            "bugui-kill-power","atori-hunt-speed","atori-kill-heal","tauris-hunger"
        };

        public static bool HasSummary(string effectId)=>RosterSheetText.Knows(effectId)||effectId=="canonero-del-orvek-bomba-de-crater" || effectId=="canonero-del-orvek-carga-fundida" || effectId=="canonero-del-orvek-ascuas-persistentes" || effectId=="canonero-del-orvek-horno-abierto" || effectId=="golem-tectonico-guardia-de-piedra" || effectId=="golem-tectonico-escudo-reforzado" || effectId=="golem-tectonico-amparo" || effectId=="golem-tectonico-relevo-de-guardia" || effectId=="zephalontropo-esfera-comprimida" || effectId=="zephalontropo-camara-de-precision" || effectId=="zephalontropo-carga-expandida" || effectId=="zephalontropo-onda-de-choque" || effectId=="pokrak-expanded-bubbles" || effectId=="pokrak-reinforced-bubbles" || effectId=="pokrak-pulse-bubbles" || effectId=="zarek-twin-javelins" || effectId=="zarek-reactive-rage" || effectId=="zarek-growing-pride" || effectId=="drayven-dominio-de-las-mareas" || effectId=="drayven-marea-del-norte" || effectId=="drayven-escarcha-del-puerto" || effectId=="drayven-mar-obediente" || effectId=="drayven-juramento-de-skeldris" || effectId=="korran-juramento-de-permanencia" || effectId=="korran-bastion-imperial" || effectId=="korran-raiz-de-piedra" || effectId=="korran-mandato-firme" || effectId=="korran-el-hogar-resiste" || effectId=="serya-impetu" || effectId=="serya-avance-de-la-llama" || effectId=="serya-combustion" || effectId=="serya-frente-abrasador" || effectId=="serya-conquista" || effectId=="alveyr-escudo-de-los-vientos" || effectId=="alveyr-paso-de-nube" || effectId=="alveyr-viento-disciplinado" || effectId=="alveyr-circulo-de-calma" || effectId=="cael-torbellino-de-hojas" || effectId=="cael-hojas-tenaces" || effectId=="cael-savia-dorada" || effectId=="cael-mandato-de-raiz-madre" || effectId=="anuik-revive" || effectId=="dagata-entrada-entre-humo" ||
            effectId=="dagata-hoja-oculta" || effectId=="dagata-caza-de-brasas" ||
            effectId=="la-minera-tunel-subterraneo" || effectId=="la-minera-veta-expuesta" || effectId=="la-minera-recuperacion-de-veta" || effectId=="la-minera-derrumbe" ||
            effectId=="legionario-paso-ardiente" || effectId=="legionario-acero-vivo" || effectId=="legionario-segunda-marcha" || effectId=="legionario-fuego-interior" ||
            effectId=="protectora-del-mausoleo-sello-ancestral" || effectId=="protectora-del-mausoleo-nombre-protegido" ||
            effectId=="protectora-del-mausoleo-memoria-compartida" || effectId=="protectora-del-mausoleo-ultima-inscripcion" ||
            effectId!=null&&(Summaries.ContainsKey(effectId)||AbilityUiCatalog.HasDescription(effectId));

        public static string Describe(TrickDefinition ability,UnitDefinition owner,bool spanish)=>Content(ability,owner,spanish).Plain;
        public static PlayerDescriptionContent Content(TrickDefinition ability,UnitDefinition owner,bool spanish)
        {
            bool sheet=SheetDescriptionCatalog.TryDescribe(ability,owner,spanish,out var authored,PlayerDescriptionFormatter.UnitReference);
            string text=sheet?authored:DescribeRaw(ability,owner,spanish);
            if(!sheet&&TriumphEffects.Contains(ability?.EffectId??ability?.Id??string.Empty))text=(spanish?"ALARDE: ":"TRIUMPH: ")+text;
            return PlayerDescriptionFormatter.Content(GameText.NormalizeCurrencyName(PlayerFacingDescription.Clean(text)),owner,spanish);
        }

        static string DescribeRaw(TrickDefinition ability,UnitDefinition owner,bool spanish)
        {
            if(ability==null)return string.Empty;
            if(AbilityBalance.IsRetiredArmorEffect(ability.EffectId??ability.Id))return spanish?"Efecto retirado.":"Retired effect.";
            string id=ability.EffectId??ability.Id??string.Empty;
            if(id=="sepora-kill-power")return SeloraSheetDefinition.AlardeText(owner,spanish);
            if (id == "tokoro-headbutt")
            {
                string headbutt = Summaries[id][spanish ? 1 : 2].Replace("\\n", "\n");
                float damage = AbilityBalance.ResolvedFixedDamage(ability);
                if (damage > 0) headbutt += (spanish ? "\nDaño: " : "\nDamage: ") + Number(damage) + ".";
                return FormatSummary(ability, owner, headbutt, spanish);
            }
            if(id=="alveyr-escudo-de-los-vientos")return FormatSummary(ability,owner,spanish?"Provoca a los enemigos del área. Recibe {reduction:percent} % menos de daño y refleja {reflectPercent} % del daño recibido al enemigo más cercano.\nDuración: {duration} s.":"Taunts enemies in the area. Takes {reduction:percent} % less damage and reflects {reflectPercent} % of damage received to the nearest enemy.\nDuration: {duration} s.",spanish);
            if(id=="alveyr-paso-de-nube")return FormatSummary(ability,owner,spanish?"Durante su habilidad gana {activeEnergyPerSecond} de energía por segundo.":"Gains {activeEnergyPerSecond} energy per second while her ability is active.",spanish);
            if(id=="alveyr-viento-disciplinado")return FormatSummary(ability,owner,spanish?"Gana {energyOnStun} de energía al quedar aturdida y {energyOnHeal} al recibir curación efectiva.":"Gains {energyOnStun} energy when stunned and {energyOnHeal} when effectively healed.",spanish);
            if(id=="alveyr-circulo-de-calma")return FormatSummary(ability,owner,spanish?"Al usar su habilidad aplica Antídoto a los aliados del área.":"Applies Antidote to allies in the area when using her ability.",spanish);
            if(id=="cael-torbellino-de-hojas")return FormatSummary(ability,owner,spanish?"Lanza un espadazo de {damage} de daño. Empuja {pushCells} casillas y enraíza al objetivo.\nRaíces: {rootDuration} s.\nPropaga las raíces a {propagationTargets} rivales, uno cada {propagationInterval} s, en {propagationWidth}×{propagationWidth}.":"Slashes for {damage} damage. Pushes the target {pushCells} tiles and roots it.\nRoots: {rootDuration} s.\nSpreads roots to {propagationTargets} enemies, one every {propagationInterval} s, within {propagationWidth}×{propagationWidth}.",spanish);
            if(id=="cael-hojas-tenaces")return FormatSummary(ability,owner,spanish?"Raíces: +{extraRootDuration} s.":"Roots: +{extraRootDuration} s.",spanish);
            if(id=="cael-savia-dorada")return FormatSummary(ability,owner,spanish?"Propagación: +{extraPropagationTargets} rivales y +{extraPropagationWidth} al lado del área cuadrada.":"Propagation: +{extraPropagationTargets} enemies and +{extraPropagationWidth} to the square area side.",spanish);
            if(id=="cael-mandato-de-raiz-madre")return FormatSummary(ability,owner,spanish?"Los enemigos enraizados por su habilidad reciben {vulnerabilityPercent} % más daño mientras duren esas raíces.":"Enemies rooted by his ability take {vulnerabilityPercent} % more damage while those roots last.",spanish);
            if(id=="drayven-dominio-de-las-mareas")return FormatSummary(ability,owner,spanish?"Cada {everyHits} ataques añade {damage} de daño y ralentiza {slowPercent} %.\nDuración: {duration} s.":"Every {everyHits} attacks adds {damage} damage and slows by {slowPercent} %.\nDuration: {duration} s.",spanish);
            if(id=="drayven-marea-del-norte")return FormatSummary(ability,owner,spanish?"Lanza {targets} bolas de agua a enemigos distintos. Daño: {damage}. Ralentización: {slowPercent} %.\nDuración: {duration} s.":"Launches {targets} water bombs at different enemies. Damage: {damage}. Slow: {slowPercent} %.\nDuration: {duration} s.",spanish);
            if(id=="drayven-escarcha-del-puerto")return FormatSummary(ability,owner,spanish?"Alcance: +{extraRange} casillas. Objetivos: +{extraTargets}.":"Range: +{extraRange} tiles. Targets: +{extraTargets}.",spanish);
            if(id=="drayven-mar-obediente")return FormatSummary(ability,owner,spanish?"Las bombas explotan en {explosionWidth}×{explosionWidth}: {explosionDamage} de daño y la ralentización del súper.":"Bombs explode in {explosionWidth}×{explosionWidth}: {explosionDamage} damage and the ability’s slow.",spanish);
            if(id=="drayven-juramento-de-skeldris")return FormatSummary(ability,owner,spanish?"Ralentización del súper: +{extraSlowPercent} %. Duración: +{extraDuration} s.":"Ability slow: +{extraSlowPercent} %. Duration: +{extraDuration} s.",spanish);
            if(id=="korran-juramento-de-permanencia")return FormatSummary(ability,owner,spanish?"Tras permanecer {stationarySeconds} s en la misma casilla, recibe {damageReductionPercent} % menos de daño hasta moverse.":"After staying on the same tile for {stationarySeconds} s, takes {damageReductionPercent} % less damage until moving.",spanish);
            if(id=="korran-bastion-imperial")return FormatSummary(ability,owner,spanish?"Golpea el suelo: {damage} de daño, empuje de {pushCells} casillas y aturdimiento tras el empuje.\nAturdimiento: {stunDuration} s.":"Strikes the ground: {damage} damage, pushes {pushCells} tiles and stuns after the push.\nStun: {stunDuration} s.",spanish);
            if(id=="korran-raiz-de-piedra")return FormatSummary(ability,owner,spanish?"Daño del súper: +{extraDamage}. Aturdimiento: +{extraStunDuration} s.":"Ability damage: +{extraDamage}. Stun: +{extraStunDuration} s.",spanish);
            if(id=="korran-mandato-firme")return FormatSummary(ability,owner,spanish?"Si el objetivo no tiene aliados a {isolationRadius} casillas, daño básico +{basicBonusDamage} y daño de habilidad +{superBonusDamage}.":"If the target has no allies within {isolationRadius} tiles, basic damage +{basicBonusDamage} and ability damage +{superBonusDamage}.",spanish);
            if(id=="korran-el-hogar-resiste") {
                var effects=owner?.Effects?.Alarde?.Where(p=>p.Enabled&&p.RequiredTrick==2).SelectMany(p=>p.Payloads??Array.Empty<EffectPayload>()).ToArray()??Array.Empty<EffectPayload>();
                var health=effects.FirstOrDefault(p=>p.Effect==RuleEffectId.MaxHealthAdd);
                return (spanish?"Alarde: por baja, vida máxima +":"Triumph: per defeat, maximum health +")+Number(health?.Amount??0)+
                    (spanish?" y cura ":" and heals ")+Number(health?.SecondaryAmount??0)+(spanish?". Persiste entre rondas.":". Carries over between rounds.");
            }
            if(id=="serya-impetu")return FormatSummary(ability,owner,spanish?"Sus básicos queman por {damage} de daño por segundo.\nQuemadura: {duration} s.":"Basic attacks burn for {damage} damage per second.\nBurn: {duration} s.",spanish);
            if(id=="serya-avance-de-la-llama")return FormatSummary(ability,owner,spanish?"Sus aliados y ella añaden quemaduras acumulables a sus ataques: {burnDamage} de daño por segundo.\nQuemadura: {burnDuration} s.\nDuración de la mejora: {duration} s.":"Allies and herself add stacking burns to attacks: {burnDamage} damage per second.\nBurn: {burnDuration} s.\nBuff duration: {duration} s.",spanish);
            if(id=="serya-combustion")return FormatSummary(ability,owner,spanish?"Sus quemaduras y las de sus aliados se propagan a {propagationTargets} rivales en {propagationWidth}×{propagationWidth}, uno cada {propagationInterval} s.":"Her burns and those of allies spread to {propagationTargets} enemies within {propagationWidth}×{propagationWidth}, one every {propagationInterval} s.",spanish);
            if(id=="serya-frente-abrasador")return FormatSummary(ability,owner,spanish?"Gana {attackSpeedPerBurningEnemy} % de velocidad de ataque por enemigo quemado.":"Gains {attackSpeedPerBurningEnemy} % attack speed per burning enemy.",spanish);
            if(id=="serya-conquista")return FormatSummary(ability,owner,spanish?"Se cura {healPerBurningEnemy} de vida por segundo por enemigo quemado.":"Heals {healPerBurningEnemy} health per second per burning enemy.",spanish);
            if(id=="canonero-del-orvek-bomba-de-crater")return FormatSummary(ability,owner,spanish?"Lanza un cohete al enemigo más cercano. Explota en {width}×{width}: {damage} de daño.":"Fires a rocket at the nearest enemy. Explodes in {width}×{width} for {damage} damage.",spanish);
            if(id=="canonero-del-orvek-carga-fundida")return FormatSummary(ability,owner,spanish?"Lanza {extraProjectiles} cohetes adicionales a enemigos distintos: los dos más cercanos y el más lejano. Las explosiones del mismo lanzamiento no suman daño sobre un rival.":"Launches {extraProjectiles} extra rockets at distinct enemies: the two nearest and the farthest. Explosions from the same cast do not stack damage on an enemy.",spanish);
            if(id=="canonero-del-orvek-ascuas-persistentes")return FormatSummary(ability,owner,spanish?"Las explosiones dejan suelo abrasador: {damagePerPulse} de daño cada {pulseInterval} s.\nDuración: {duration} s.":"Explosions leave scorched ground: {damagePerPulse} damage every {pulseInterval} s.\nDuration: {duration} s.",spanish);
            if(id=="canonero-del-orvek-horno-abierto")return FormatSummary(ability,owner,spanish?"Área de explosión: rombo de radio {radius}.":"Explosion area: diamond radius {radius}.",spanish);
            if(id=="golem-tectonico-guardia-de-piedra")return FormatSummary(ability,owner,spanish?"Golpea el suelo en {width}×{width}: {damage} de daño y aturdimiento.\nAturdimiento: {stunDuration} s.":"Strikes the ground in {width}×{width}: {damage} damage and stun.\nStun: {stunDuration} s.",spanish);
            if(id=="golem-tectonico-escudo-reforzado")return FormatSummary(ability,owner,spanish?"Aturdimiento del súper: +{extraStunDuration} s.":"Ability stun: +{extraStunDuration} s.",spanish);
            if(id=="golem-tectonico-amparo")return FormatSummary(ability,owner,spanish?"Área del súper: rombo de radio {radius}.":"Ability area: diamond radius {radius}.",spanish);
            if(id=="golem-tectonico-relevo-de-guardia")return FormatSummary(ability,owner,spanish?"Al recibir daño gana {energyOnReceivedHit} de energía adicional.":"Gains {energyOnReceivedHit} extra energy when damaged.",spanish);
            if(id=="zephalontropo-esfera-comprimida")return FormatSummary(ability,owner,spanish?"Lanza aire comprimido: {damage} de daño y empuje de {pushCells} casillas. Alcance: {range} casillas.":"Fires compressed air: {damage} damage and pushes {pushCells} tiles. Range: {range} tiles.",spanish);
            if(id=="zephalontropo-camara-de-precision")return FormatSummary(ability,owner,spanish?"El súper inflige su daño en {width}×{width}. Sólo empuja al objetivo directo.":"The ability deals its damage in {width}×{width}. Only pushes the direct target.",spanish);
            if(id=="zephalontropo-carga-expandida")return FormatSummary(ability,owner,spanish?"Súper: +{extraProjectiles} proyectil al siguiente enemigo más cercano. Cada proyectil tiene un objetivo distinto.":"Ability: +{extraProjectiles} projectile at the next nearest enemy. Every projectile has a distinct target.",spanish);
            if(id=="zephalontropo-onda-de-choque")return FormatSummary(ability,owner,spanish?"Daño contra escudos: básicos +{basicShieldPercent} %; súper +{superShieldPercent} %.":"Damage against shields: basics +{basicShieldPercent} %; ability +{superShieldPercent} %.",spanish);
            if(id=="pokrak-bubbles")return PlayerDescriptionFormatter.FormatTemplate(ability,owner,
                (spanish?"Protege a {unit} y aliados. Escudo reductor: {reduction} %. Área: {width}×{width}.":"Protects {unit} and allies. Damage reduction: {reduction} %. Area: {width}×{width}.")+
                (Value(ability,"duration",3)>0&&Value(ability,"duration",3)<40?(spanish?" Duración: {duration} s.":" Duration: {duration} s."):""),spanish);
            if(id=="pokrak-expanded-bubbles")return PlayerDescriptionFormatter.FormatTemplate(ability,owner,spanish?"Área del súper: rombo de radio {radius}.":"Super area: diamond radius {radius}.",spanish);
            if(id=="pokrak-reinforced-bubbles")return PlayerDescriptionFormatter.FormatTemplate(ability,owner,spanish?"Escudo reductor del súper: {reduction} %.":"Super damage reduction: {reduction} %.",spanish);
            if(id=="pokrak-pulse-bubbles")return PlayerDescriptionFormatter.FormatTemplate(ability,owner,spanish?"Inflige {damage} de daño cada {interval} s en {width}×{width} durante el súper.":"Deals {damage} damage every {interval} s in {width}×{width} during the Super.",spanish);
            if(id=="zarek-twin-javelins")return PlayerDescriptionFormatter.FormatTemplate(ability,owner,spanish?"Básico: +{projectiles} proyectil a otro enemigo lejano.":"Basic: +{projectiles} projectile at another distant enemy.",spanish);
            if(id=="zarek-reactive-rage")return PlayerDescriptionFormatter.FormatTemplate(ability,owner,spanish?"Cada aumento de daño añade {attackSpeed} % de velocidad de ataque.":"Each damage increase adds {attackSpeed} % attack speed.",spanish);
            if(id=="zarek-growing-pride") {
                var payload=owner?.Effects?.Alarde?.Where(p=>p.Enabled&&p.RequiredTrick==2).SelectMany(p=>p.Payloads??Array.Empty<EffectPayload>()).FirstOrDefault(p=>p.Effect==RuleEffectId.DamageAdd);
                return (spanish?"Por baja: +":"Per defeat: +")+Number(payload?.Amount??1)+(spanish?" de daño.":" damage.");
            }
            if(id=="la-minera-tunel-subterraneo")return FormatSummary(ability,owner,
                spanish?"Al comenzar cada ronda, avanza {distance} casillas rectas bajo tierra a {initialStepSeconds} s/casilla, atravesando unidades y obstáculos, y emerge al final. Si hay un ocupante, lo desplaza con un salto a la casilla libre más cercana. El borde limita el recorrido.":"At each round start, advances {distance} tiles straight underground at {initialStepSeconds} s/tile, crossing units and obstacles, then emerges at the endpoint. An occupant hops to the nearest free tile. The board edge limits travel.",spanish);
            if(id=="la-minera-veta-expuesta")return FormatSummary(ability,owner,
                spanish?"Sin enemigos en alcance, se entierra y se mueve a su velocidad normal. Los ataques no la dañan bajo tierra; los efectos y controles siguen activos. Emerge antes de atacar.":
                    "With no enemies in range, burrows and moves at normal speed. Attacks cannot damage her underground; effects and controls remain active. Emerges before attacking.",spanish);
            if(id=="la-minera-recuperacion-de-veta")return FormatSummary(ability,owner,
                spanish?"Al emerger, obtiene {shield} de escudo de absorción durante {duration} s.":"On emerging, gains {shield} absorption shield for {duration} s.",spanish);
            if(id=="la-minera-derrumbe")return FormatSummary(ability,owner,
                spanish?"Deja minas al moverse bajo tierra. Explotan al pisarlas un enemigo o tras {duration} s e infligen {damage} de daño en el área.":
                    "Drops mines while moving underground. They explode when stepped on by an enemy or after {duration} s, dealing {damage} area damage.",spanish);
            if(id=="tina-victory-recharge"){var p=owner?.Effects?.Alarde?.FirstOrDefault(e=>e.Enabled&&e.RequiredTrick==2)?.Payloads?.FirstOrDefault(e=>e.Effect==RuleEffectId.Recharge);return (spanish?"Alarde: gana ":"Triumph: gains ")+Number(p?.Amount??20)+(spanish?" de energía al eliminar a un enemigo.":" energy after defeating an enemy.");}
            if(id=="palko-rising-momentum") {
                var p=owner?.Effects?.Escalator?.FirstOrDefault(e=>e.Enabled&&e.RequiredTrick==0)?.Payloads?.FirstOrDefault(e=>e.Effect==RuleEffectId.Enrage);
                return (spanish?"Escalador por enemigo alcanzado: velocidad de ataque +":"Escalator per enemy hit: attack speed +")+Number(p?.Amount??7)+" %. "+(spanish?"Máximo: ":"Maximum: ")+(p?.MaxStacks??10)+".";
            }
            if(id=="baltrik-hunters-fury") {
                var p=owner?.Effects?.Alarde?.FirstOrDefault(e=>e.Enabled&&e.RequiredTrick==1)?.Payloads?.FirstOrDefault(e=>e.Effect==RuleEffectId.Enrage);
                return (spanish?"Alarde: velocidad de ataque +":"Triumph: attack speed +")+Number(p?.Amount??10)+" %"+((p?.DurationSeconds??20)>0&&(p?.DurationSeconds??20)<40?(spanish?" durante ":" for ")+Number(p?.DurationSeconds??20)+" s.":".");
            }
            if(id=="pinny-landed-escalation"||id=="legionario-paso-ardiente")
            {
                var payload=owner?.Effects?.Escalator?.FirstOrDefault(p=>p!=null&&p.Enabled&&p.RequiredTrick==-1)?.Payloads?.FirstOrDefault(p=>p.Effect==RuleEffectId.Enrage);
                return (spanish?"Escalador: cada impacto básico gana ":"Escalator: each basic hit grants ")+Number(payload?.Amount??15)+(spanish?" % de velocidad de ataque. Máximo: ":" % attack speed. Maximum: ")+(payload?.MaxStacks??10)+(spanish?" acumulaciones.":" stacks.");
            }
            if(id=="pinny-peak-momentum")return spanish?"Escalador se acumula sin límite. Intervalo mínimo real y visual: 0,01 s.":"Escalator stacks without a limit. Minimum gameplay and visual interval: 0.01 s.";
            if(id=="legionario-acero-vivo")
            {
                var payload=owner?.Effects?.Escalator?.FirstOrDefault(p=>p!=null&&p.Enabled&&p.RequiredTrick==-1)?.Payloads?.FirstOrDefault(p=>p.StackLimitTrick==0);
                return (spanish?"Escalador permite ":"Escalator allows ")+(payload?.AdditionalStacks??10)+(spanish?" acumulaciones adicionales.":" additional stacks.");
            }
            if(id=="legionario-segunda-marcha")return FormatSummary(ability,owner,
                spanish?"Al comenzar la ronda, velocidad de ataque +{attackSpeed} % durante {boostDuration} segundos.":"At round start, gain {attackSpeed} % attack speed for {boostDuration} seconds.",spanish);
            if(id=="legionario-fuego-interior")return FormatSummary(ability,owner,
                (spanish?"Los ataques aplican {burnDamage} de daño por quemadura cada {tickInterval} segundos durante {burnDuration} segundos. Cada pulso cura {heal} de vida por acumulación. Máximo: {maxStacks}.":
                    "Attacks apply {burnDamage} burn damage every {tickInterval} seconds for {burnDuration} seconds. Each tick restores {heal} health per stack. Maximum: {maxStacks}.")+
                (Value(ability,"refreshOnHit",1)>0?(spanish?" Los golpes renuevan la duración.":" Hits refresh the duration."):""),spanish);
            if(id=="protectora-del-mausoleo-sello-ancestral")return FormatSummary(ability,owner,
                spanish?"Aliados en el área: escudo reductor del {reduction} % durante {duration} s y reflejación espejo del {mirrorPercent} % del daño recibido. Gana autorecarga por cada impacto reflejado.":
                    "Allies in the area gain {reduction} % damage reduction for {duration} s and mirror {mirrorPercent} % of received damage. Each reflected impact grants Super recharge.",spanish);
            if(id=="protectora-del-mausoleo-nombre-protegido")return FormatSummary(ability,owner,
                spanish?"El escudo del súper reduce el daño recibido un {reduction} %.":"Super shields reduce incoming damage by {reduction} %.",spanish);
            if(id=="protectora-del-mausoleo-memoria-compartida")return FormatSummary(ability,owner,
                spanish?"Reflejación espejo del súper: {mirrorPercent} % del daño recibido.":"Super mirror reflection: {mirrorPercent} % of received damage.",spanish);
            if(id=="protectora-del-mausoleo-ultima-inscripcion")return FormatSummary(ability,owner,
                spanish?"El súper dura {extraDuration} s más.":"Super duration increases by {extraDuration} s.",spanish);
            if(id=="dagata-entrada-entre-humo")return FormatSummary(ability,owner,
                spanish?"Si no hay enemigos en su alcance de {nearbyRange}, salta junto al enemigo más lejano. El siguiente ataque realiza {hitCount} impactos separados por {burstInterval} s.":
                    "When no enemy is within {nearbyRange} range, jumps beside the farthest enemy. Her next attack delivers {hitCount} hits separated by {burstInterval} s.",spanish);
            if(id=="dagata-hoja-oculta")return FormatSummary(ability,owner,
                spanish?"Tras aterrizar, se vuelve invisible durante {duration} s.":"After landing, becomes invisible for {duration} s.",spanish);
            if(id=="dagata-humo-protector")return spanish?"Alarde: al derrotar a un enemigo, salta al siguiente aunque haya rivales cercanos.":"Triumph: defeating an enemy triggers another jump, even with enemies nearby.";
            if(id=="dagata-caza-de-brasas")
            {
                var payload=owner?.Effects?.Alarde?.Where(p=>p!=null&&p.Enabled&&p.RequiredTrick==2).SelectMany(p=>p.Payloads??Array.Empty<EffectPayload>()).FirstOrDefault(p=>p.Effect==RuleEffectId.Enrage);
                string text=(spanish?"Alarde: por cada baja gana ":"Triumph: each kill grants ")+Number(payload?.Amount??5)+(spanish?" % de velocidad de ataque.":" % attack speed.");
                if(payload?.PersistBetweenRounds??true)text+=spanish?" Persiste entre rondas.":" Persists between rounds.";
                return text;
            }
            if(AbilityUiCatalog.TryDescription(ability,owner,spanish,out var authored))return authored;
            if(id=="anuik-revive")
            {
                int count=owner==null?1:Mathf.Max(0,owner.RevivesPerCombat);
                if(count==0)return spanish?"No revive.":"Does not revive.";
                float health=owner==null?50:Mathf.Clamp(owner.ReviveHealthFraction,.01f,1)*100;
                return (spanish?"Resurrecciones: ":"Revivals: ")+count+".\n"+
                    (spanish?"Vida al revivir: ":"Revival health: ")+Number(health)+" %.";
            }
            if(!Summaries.TryGetValue(id,out var row))return AbilityBalance.Description(ability,owner);
            string template=row[spanish?1:2].Replace("\\n","\n");
            template=template.Replace("{hitDamage}",HitDamage(ability,spanish))
                .Replace("{bouncePercent}",Number(Value(ability,"bounceDamageMultiplier",.5f)*100));
            if(id=="kazuru-rising-rings"||id=="pokrak-bubbles")
            {
                var cells=CombatSimulation.PokrakBubbleCells(Vector2Int.zero,Mathf.RoundToInt(Value(ability,"width",3)));
                template=template.Replace("{areaWidth}",(cells.Max(c=>c.x)-cells.Min(c=>c.x)+1).ToString(CultureInfo.InvariantCulture));
            }
            return FormatSummary(ability,owner,template,spanish);
        }

        static string FormatSummary(TrickDefinition ability,UnitDefinition owner,string template,bool spanish)=>
            PlayerDescriptionFormatter.FormatTemplate(ability,owner,PlayerFacingDescription.PrepareTemplate(ability,template),spanish);
        static float Value(TrickDefinition ability,string key,float fallback)=>AbilityBalance.Value(ability,key,fallback);
        static string Number(float value)=>value.ToString("0.##",CultureInfo.InvariantCulture);
        static string HitDamage(TrickDefinition ability,bool spanish)
        {
            float damage=AbilityBalance.ResolvedFixedDamage(ability);
            if(damage>=0)return Mathf.RoundToInt(damage).ToString(CultureInfo.InvariantCulture);
            float percent=ability.EffectId=="atong-critical"||ability.EffectId=="atong-critical-damage"
                ?Value(ability,"damagePercent",100):Value(ability,"multiplier",1)*100;
            return Number(percent)+(spanish?" % del ataque":" % of attack");
        }
    }
}
