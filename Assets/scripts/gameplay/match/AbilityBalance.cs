using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    // Shared by combat, the inspector and the player-facing ability cards.
    public static partial class AbilityBalance
    {
        const string Rows = @"martio-orbits|Marte y dos lunas recorren hasta {travelRange} casillas. Las lunas causan {firstMoonDamage} y {secondMoonDamage} de daño.|firstMoonDamage=2,secondMoonDamage=2,travelRange=6
miko-canopy-grip|Se agarra a un rival cercano y salta a otro cada {chainInterval} s.|chainRange=1,chainInterval=0.5,jumpDuration=0.2,dismountDuration=0.2
miko-long-vines|Amplía solo los saltos encadenados a {chainRange} casillas.|chainRange=2
miko-branch-rhythm|Cada salto consecutivo añade {damagePerJump} de daño hasta +{maxBonus}.|damagePerJump=1,maxBonus=6
miko-victory-shell|Gana un escudo de absorción de {shield} al derrotar a un enemigo.|shield=20,duration=3
martio-explosion|Cada impacto provoca una onda 3×3: Marte causa {marsDamage} y las lunas {firstMoonDamage} y {secondMoonDamage} de daño a los rivales adyacentes. El centro recibe solo el impacto.|marsDamage=2,firstMoonDamage=1,secondMoonDamage=1
martio-piercing|Atraviesan a los rivales hasta terminar su recorrido. Un impacto directo por rival y proyectil; las explosiones vecinas pueden volver a dañarlos.|
martio-moons|Añade dos grupos de Marte y lunas a ±{fanAngleDegrees}°. Recorrido lateral: {lateralTravelRange} casillas. Conservan el daño base y las mejoras de explosión y perforación.|lateralTravelRange=3,fanAngleDegrees=30
kazuru-rising-rings|Otorga +{damage} de daño durante {duration} s a los aliados en un área de {width}×{width}, incluido {unit}. Se suma antes de los críticos.|damage=6,duration=3.5,width=3,castDuration=0.3,holdDuration=0.1,recoveryDuration=0.2
kazuru-ring-throw|+{range} de alcance. Cada ataque lanza 2 aros en ráfaga: el segundo causa {secondRingPercent}% del daño del primero. Después retoma su cadencia normal.|secondRingPercent=50,burstInterval=0.2
kazuru-last-halo|Una vez por combate, sobrevive a un golpe mortal con 1 de vida y bloquea todo el daño durante {duration} s.|duration=2.5
kazuru-renewal|Cada súper recupera {heal} de vida por segundo durante {duration} s.|heal=20,duration=3
pokrak-bubbles|Burbujas en un área de {width}×{width}, incluido {unit}: reducen el {reduction}% del daño recibido durante {duration} s.|width=3,reduction=25,duration=3,energyPerAlly=2,castDuration=0.3,holdDuration=0.1,recoveryDuration=0.25
pokrak-long-bubbles|Las burbujas duran {duration} s.|duration=3
pokrak-wide-bubbles|Añade {extension} casilla en el centro de cada lado del área.|extension=1
pokrak-strong-bubbles|Las burbujas reducen el {reduction}% del daño recibido.|reduction=25
pokrak-expanded-bubbles|Área del súper: rombo de radio {radius}.|radius=2
pokrak-reinforced-bubbles|Escudo reductor del súper: {reduction} %.|reduction=30
pokrak-pulse-bubbles|Inflige {damage} de daño cada {interval} s en {width}×{width} durante el súper.|damage=1,interval=0.5,width=3
zarek-twin-javelins|Básico: +{projectiles} proyectil a otro enemigo lejano.|projectiles=1
zarek-reactive-rage|Cada aumento de daño añade {attackSpeed} % de velocidad de ataque.|attackSpeed=15
zarek-growing-pride|Alarde: gana daño al derrotar a un enemigo.|
rosie-healing-bloom|La rosa cura {heal} PV a {unit} y aliados. Anchura: {width}.|heal=25,width=2,energyPerAlly=1,projectileSpeed=3,castDuration=0.3,holdDuration=0.1,recoveryDuration=0.2
rosie-swift-bloom|La rosa da {attackSpeed}% de velocidad de ataque y {moveSpeed}% de movimiento durante {duration} s.|attackSpeed=50,moveSpeed=50,duration=3
rosie-steadfast-bloom|La rosa da Inamovible durante {duration} s.|duration=5
rosie-wider-bloom|Anchura de la rosa: +{widthBonus}.|widthBonus=1
stenko-chain-lightning|Alcance {range}. Rayos a {targets} rivales: {damage} daño y {stunDuration} s de aturdimiento.|range=10,targets=3,damage=5,stunDuration=2.5,energyPerTarget=1,castDuration=0.3,holdDuration=0.1,recoveryDuration=0.2
stenko-more-targets|Objetivos del súper: +{targetBonus}.|targetBonus=2
stenko-longer-stun|Aturdimiento del súper: +{extraDuration} s.|extraDuration=1.5
stenko-shared-recharge|FLASH: reparte {energy} de energía entre {unit} y los aliados del área.|energy=20,openingDelay=0
suka-absorption-shield|{unit} y {targets} aliados reciben {shield} de absorción durante {duration} s.|shield=10,duration=3,targets=3,travelDuration=0.7,castDuration=0.3,holdDuration=0.1,recoveryDuration=0.2
suka-shield-recharge|{unit} gana {energy} de energía al consumirse por completo uno de sus escudos.|energy=2
suka-shield-burst|Al consumirse, el escudo inflige {damage} daño en {width}×{width}.|damage=3,width=3
suka-opening-shield|FLASH: lanza su súper al comenzar la ronda.|openingDelay=0,castDuration=0.2,holdDuration=0.35,recoveryDuration=0.25
suki-fish-shield|Lanza pescados a los {targets} aliados más cercanos. Cada uno y {unit} reciben {shield} de escudo durante {duration} s. Absorbe daño antes que la vida.|shield=15,duration=5,targets=3,travelDuration=0.7,castDuration=0.3,holdDuration=0.1,recoveryDuration=0.25
suki-shield-energy|+{energyPerShieldDamage} de energía por punto de daño absorbido por los escudos dados a aliados. Su propio escudo no activa este bonus.|energyPerShieldDamage=1
suki-opening-shield|Lanza su habilidad gratis al iniciar la ronda.|castDuration=0.2,holdDuration=0.35,recoveryDuration=0.25
suki-extra-shield|+{shieldBonus} de escudo a su habilidad, también para {unit}.|shieldBonus=10
rosie-healing-rose|Rosa de {width} casillas de ancho: cura el {healPercent}% de vida máxima, incluida {unit}, y sigue recta hasta salir del tablero. Apunta al aliado más cercano desde la última fila; al más lejano desde las demás.|healPercent=25,width=3,projectileSpeed=3,castDuration=0.3,holdDuration=0,recoveryDuration=0.2
rosie-haste|La rosa otorga +{speedPercent}% de velocidad de ataque durante {duration} s, también a {unit}.|speedPercent=30,duration=3
rosie-shield|La rosa otorga un escudo del {shieldHealthPercent}% de vida máxima, también a {unit}.|shieldHealthPercent=10
rosie-control-immunity|Elimina y bloquea stun, ralentización y demás controles durante {duration} s, también en {unit}.|duration=3
anuik-revive|Revive una vez con el 50% de vida.|
anuik-clone|Crea un clon con {health} PV, {damage} de daño y {range} de alcance. Máximo: {maxClones} clones. Comparte su Trick con {trickEfficiency}% de eficacia.|health=1,damage=2,range=2,maxClones=2,trickEfficiency=50,cloneRevives=1,cloneBouncePercent=50,castDuration=0.3,holdDuration=0.1,recoveryDuration=0.2
anuik-totem|Tótem: revive una vez con {healthPercent}% de vida.|healthPercent=50
anuik-second-revive|Revive {revives} veces con {healthPercent}% de vida.|revives=2,healthPercent=50
anuik-revive-impact|Al caer definitivamente, explota en rombo. Daño: {damage}. Empuje: {pushCells} casillas. Aturdimiento: {stunDuration} s.|damage=10,pushCells=2,pushTravelSeconds=0.3,stunDuration=2
anuik-bounce|Cada básico rebota una vez. Daño: ×{bounceDamageMultiplier}. Alcance: {bounceRange} casillas. Energía por rebote: {energy}.|bounceDamageMultiplier=0.8,bounceRange=3,energy=1
bugaloo-reflect|Provoca {tauntDuration} s a enemigos en el área. Refleja {reflectPercent} % del daño recibido durante {duration} s.|duration=5,radius=3,tauntDuration=4,tauntGroundDuration=0.1,reflectPercent=100,castDuration=0,holdDuration=0,recoveryDuration=0.18
bugaloo-protection|−{reduction}% de daño recibido durante su súper.|reduction=50
bugaloo-revenge|ABSORCIÓN: durante SUPER absorbe y refleja {absorbPercent} % del daño recibido por aliados del área.|absorbPercent=15,radius=1
bugaloo-healing|+{bonusPercent}% de curación recibida.|bonusPercent=100
popow-dash|Atraviesa al enemigo más lejano y termina detrás. Inflige {damage} de daño y aturde {duration} s a quienes cruza.|damage=3,energyPerEnemy=1,duration=2.5,travelDuration=0.38,width=1,castDuration=0,holdDuration=0,recoveryDuration=0
popow-dash-stun|{durationDelta} s de aturdimiento en la embestida.|duration=5.5
popow-sweep|Cada {every} básicos, el golpe añade {sideCells} casillas laterales, inflige {damage} de daño y aturde {duration} s.|every=3,sideCells=2,duration=1,damage=5
popow-dash-charge|Por enemigo embestido, el próximo básico gana {damage} de daño y Pombú se cura {healPerEnemy} PV. La embestida deja de aturdir.|damage=3,healPerEnemy=4
sepora-storm|Durante {duration} s, ataca a {targets} enemigos con rayos de {abilityDamage} y +{speedPercent}% de velocidad de ataque. Alcance: {range}.|duration=5,targets=3,speedPercent=100,damageOverride=5,range=6,rechargePerTarget=1,castDuration=0.6,holdDuration=0.1,recoveryDuration=0.2
sepora-stealth|Al llegar al {threshold}% de vida, ella y los aliados del área obtienen invisibilidad durante {duration} s. Aumento de daño: {damagePercent}%.|threshold=50,duration=4,damagePercent=25,width=3,maxTriggers=1,bonusToAllies=1,animationDuration=0.4
sepora-multishot|Objetivos adicionales: +{targets} en básicos y +{superTargets} en el súper. Daño del súper: {abilityDamage}.|targets=2,superTargets=5,damageOverride=3
sepora-kill-power|Alarde: gana daño de básico y de súper por cada enemigo derrotado.|
tauris-execute|Elimina al objetivo de un mordisco y recupera {recharge} de energía.|recharge=10,castDuration=0.65,holdDuration=0,recoveryDuration=0.18
tauris-mark|Al empezar el combate, marca enemigos hasta {range} casillas delante, en su columna. +{energy} de energía por marcado. No pueden recolocarse desde la siguiente preparación.|energy=25,range=5
tauris-sweep|ALARDE: gana vida máxima acumulable y persistente entre rondas. Valores en su perfil personal.|
tauris-hunger|ALARDE: gana velocidad de ataque, daño e invulnerabilidad. No acumulable. Valores en su perfil personal.|
atori-hunt|Busca al enemigo con menos vida.|
atori-hard-head|−{reduction}% de daño recibido durante los primeros {duration} s.|reduction=20,duration=5
atori-hunt-speed|+{speedPercent}% de velocidad de ataque y movimiento por cada baja.|speedPercent=50
atori-kill-heal|+{heal} de vida por cada baja.|heal=20
blotan-income|+{coins} Moonkens cada {interval} s.|coins=1,interval=20,animationDuration=0
blotan-fast-income|{intervalDelta} s entre entregas de Moonkens.|interval=10
blotan-health|Al generar Moonkens, se vuelve invisible para las tropas durante {duration} s y se teletransporta a una casilla libre aleatoria hasta {radiusX} casillas en horizontal y {radiusY} en vertical.|duration=0.5,radiusX=2,radiusY=2
blotan-steal|Si sobrevive, roba {coins} Moonkens al rival.|coins=2
robtron-alternating-critical|Alterna un golpe normal y un crítico. Daño crítico: {damagePercent} %.|every=2,damagePercent=150,castDuration=-1,holdDuration=0,recoveryDuration=0,damageOverride=-1
robtron-critical-force|Daño crítico: {damagePercent} %.|damagePercent=200,damageOverride=-1
robtron-perfect-strike|Todos sus golpes son críticos.|
robtron-unshakable|FLASH: Inamovible durante {duration} s.|duration=15
pinny-landed-escalation|Cada básico acertado da +{speedPercent} % de velocidad de ataque. Máximo: {stacks} acumulaciones.|speedPercent=15,stacks=10,initialInterval=2.8
pinny-extended-reach|Alcance: +{range} casillas.|range=20
pinny-peak-momentum|Escalador se acumula sin límite. Intervalo mínimo real y visual: 0,01 s.|
pinny-shieldbreaker|Contra escudos, daño básico: +{damage}.|damage=5
akryn-draining-spin|Cada {every} ataques gira: {damage} de daño y {energyDrain} de disipación en el área.|every=3,damage=5,energyDrain=10,width=3
akryn-vital-drain|Cura {heal} PV por enemigo al que disipa energía.|heal=10
akryn-emergency-veil|Al llegar al {threshold} % de vida, invisible durante {duration} s una vez por ronda.|threshold=50,duration=3
baltrik-stunning-headbutt|Cabezazo: {damage} de daño y {stunDuration} s de aturdimiento.|damage=7,stunDuration=2,energyPerTarget=1,castDuration=0.3,holdDuration=0.1,recoveryDuration=0.2
baltrik-opening-shield|FLASH: escudo reductor del {reduction} % durante {duration} s.|reduction=50,duration=5
baltrik-hunters-fury|Alarde: gana velocidad de ataque al eliminar un enemigo.|
baltrik-haste-chase|Mientras persigue, gana +{moveSpeed} % de movimiento cada {interval} s hasta alcanzar a su presa.|moveSpeed=20,interval=0.5
blotun-moonken-generation|Genera {coins} Moonken cada {interval} s.|interval=15,coins=1,animationDuration=0
blotun-faster-income|Reduce {intervalReduction} s el intervalo de generación.|intervalReduction=5
blotun-vanishing-escape|Al generar Moonkens, invisible durante {duration} s y teletransporte a una casilla libre del área.|duration=1,width=3
blotun-coin-heist|Si sobrevive hasta el final de la ronda, roba {coins} Moonken.|coins=1
baltrik-opening-rage|FLASH: movimiento +{moveSpeed} % durante {duration} s.|moveSpeed=15,attackSpeed=0,duration=2
nidra-healing-petal|Lanza un pétalo hacia el aliado más lejano. Cura el {missingHealthPercent} % de la vida faltante a los aliados a su paso y a {unit}. Anchura: {width}. Recupera {energyPerAlly} de energía por aliado curado.|missingHealthPercent=30,width=3,energyPerAlly=1,projectileSpeed=3,castDuration=0.3,holdDuration=0.1,recoveryDuration=0.2
nidra-cleansing-petal|El pétalo aplica Antídoto a sus aliados.|
nidra-poisoned-petal|El pétalo envenena: {damage} de daño cada {interval} s durante {duration} s.|damage=2,duration=2,interval=0.5,antiHealPercent=0
nidra-recharging-petal|Los aliados alcanzados por el pétalo ganan {energy} de energía.|energy=5
palko-whirling-burst|Lanza {strikes} ataques básicos en ráfaga alrededor suyo.|strikes=3,strikeInterval=0.2,width=3,rechargePerTarget=2,castDuration=0.3,holdDuration=0.1,recoveryDuration=0.2
palko-rising-momentum|Escalador: gana velocidad de ataque por cada enemigo alcanzado.|
palko-longer-burst|Ataques de la ráfaga: +{extraStrikes}.|extraStrikes=2
palko-shieldbreaker|Daño contra escudos: +{shieldDamagePercent} %.|shieldDamagePercent=100
veldor-stillness|Se cura {heal} PV cada {interval} s sin moverse.|heal=5,interval=5
veldor-rooting-seeds|Planta una semilla en la casilla libre más cercana de su carril frontal, con un límite de {seedLimit} semillas activas. Enraíza durante {rootDuration} s al pisarla.|rootDuration=2,seedLimit=3,width=1,rows=10,seedDuration=0,castDuration=0.3,holdDuration=0.1,recoveryDuration=0.2
veldor-harmful-seeds|Los enemigos enraizados por sus semillas reciben {damage} de daño cada {interval} s.|damage=4,interval=1
veldor-lasting-roots|Duración de raíces: +{extraDuration} s.|extraDuration=1.5
veldor-broad-sowing|Añade {extraColumns} carriles laterales: centro, derecha e izquierda. Siembra los huecos de la primera fila frontal disponible, sin límite de semillas activas.|extraColumns=2,seedLimit=0
tamar-pushing-tide|Lanza una ola delante suyo: {damage} de daño y empuje de {push} casilla. Alcance: {length}. Área en cruz.|damage=7,push=1,pushTravelSeconds=0.3,length=8,waveSpeed=5.5,rechargePerTarget=2,castDuration=0.3,holdDuration=0.1,recoveryDuration=0.2
tamar-widening-tide|Amplía el área en cruz de la ola. Alcance: +{extraLength}.|extraLength=2,extraRight=2
tamar-crushing-tide|Daño de la ola: +{extraDamage}.|extraDamage=7
tamar-slowing-tide|La ola ralentiza ataque y movimiento un {slowPercent} % durante {duration} s.|slowPercent=25,duration=2
tina-periodic-guard|Obtiene invulnerabilidad durante {duration} s cada {interval} s.|duration=0.5,interval=4
tina-frost-charge|Se lanza contra el enemigo con menor porcentaje de vida. Daño: {healthPercent} % de la vida máxima del objetivo.|healthPercent=20,chargeSpeed=10,jumpHeight=1.5,travelDuration=0.6,castDuration=0.3,holdDuration=0.1,recoveryDuration=0.2
tina-lethal-charge|Daño del súper: {healthPercent} % de la vida máxima de cada objetivo.|healthPercent=30
tina-frost-impact|El súper inflige su daño normal en un rombo de radio {radius} y aturde durante {stunDuration} s. Gana {energyPerTarget} de energía por enemigo alcanzado.|radius=2,stunDuration=2,energyPerTarget=1
tina-victory-recharge|Alarde: gana energía al eliminar a un enemigo.|
alvora-resounding-note|Cada {every} ataques, lanza una nota de {width} casillas de anchura que inflige {damage} de daño y cura {heal} PV a los aliados.|every=3,width=3,damage=8,heal=8
alvora-triple-notes|Lanza {extraProjectiles} notas adicionales con sus básicos y su nota especial.|extraProjectiles=2,angleDegrees=30
alvora-reviving-notes|Las notas otorgan Tótem durante {duration} s. Los aliados afectados reviven con el {healthPercent} % de su vida máxima.|duration=0.2,healthPercent=10,reviveDelay=0.8
alvora-opening-confusion|Flash: aplica Confusión a un enemigo a {range} casillas durante {duration} s.|range=5,duration=10,openingDelay=0.2
bugui-rhythm|Cada ataque da +{speedPercent}% de velocidad de ataque. Máximo {stacks} cargas.|speedPercent=5,stacks=10
bugui-unlimited-range|Sus ataques alcanzan todo el tablero.|
bugui-unlimited-stacks|Cada ataque da +{speedPercent}% de velocidad de ataque, sin límite.|speedPercent=5
bugui-kill-power|Cada baja otorga +{damage} de daño esta ronda.|damage=1
floru-daisy|Planta una margarita con {health} PV. Al ser destruida, cura {heal} PV a sus aliados en el área.|health=25,heal=20,castDuration=0.45,holdDuration=0,recoveryDuration=0
floru-expanded-daisy|Aumenta el área de curación de la margarita.|
flo-flower|Planta una margarita con {health} PV. Al ser destruida, cura {heal} PV a sus aliados en el área.|health=25,heal=20,castDuration=0.45,holdDuration=0,recoveryDuration=0
flo-flower-heal|La margarita cura {heal} PV al ser destruida.|heal=30
flo-full-energy|Empieza con la energía al máximo.|
flo-flower-invulnerability|La margarita tiene {health} PV y es invulnerable durante {duration} s.|health=5,duration=2
gochar-explosive-leaf|Lanza una hoja que inflige {damage} de daño en el área y recupera {recharge} de energía.|damage=20,recharge=2,castDuration=0.4,holdDuration=0.1,recoveryDuration=0.2
gochar-expanded-leaf|Los básicos afectan un cuadrado de {basicWidth} × {basicWidth}. El súper aumenta su área.|basicWidth=3
gochan-seal-burst|Causa {abilityDamage} en un área de 3 × 3 casillas.|damage=20,castDuration=0.4,holdDuration=0.1,recoveryDuration=0.2
gochan-anti-heal|Los básicos reducen la curación recibida en {reduction}% durante {duration} s.|reduction=80,duration=2
gochan-burn|Los básicos y el súper aplican quemadura no acumulable: {damage} de daño por segundo durante {duration} s.|damage=2,duration=3
gochan-expanded-seal|+4 casillas diagonales al área del ataque básico: completa un área de 3 × 3.|
jazzy-toxic-barrel|Lanza un barril con {health} PV. Al recibir daño, explota: inflige {damage} de daño y aplica la ralentización de sus básicos. Recupera {recharge} de energía.|health=3,damage=5,recharge=2,travelDuration=0.4,castDuration=0.35,holdDuration=0.1,recoveryDuration=0.2
jazzy-potent-slow|La ralentización de básicos y barriles aumenta a {reduction}%.|reduction=100
jazzy-wide-barrels|Los básicos afectan una cruz de brazos {basicWidth} × {basicDepth}. Aumenta el área de los barriles.|basicWidth=1,basicDepth=1
jazzy-extra-barrels|Lanza {additionalBarrels} barriles adicionales.|additionalBarrels=2
jazar-radiation|Sus ataques aplican −{reduction}% de velocidad de ataque al objetivo.|reduction=25
jazar-cross|Añade daño en las 4 casillas adyacentes al objetivo, formando una cruz.|
jazar-intense-radiation|{reductionDelta} puntos porcentuales de reducción de velocidad de ataque con Radiación.|reduction=50
jazar-front-row|Al inicio, contamina la primera fila enemiga durante {duration} s; los afectados quedan ralentizados hasta el final de la ronda.|duration=3
wudo-wooden-dolls|Invoca {count} muñecos de madera: {health} PV, {damage} de daño, alcance {range}, intervalo de ataque {attackInterval} s, primer ataque {firstAttack} s, movimiento {moveInterval} s por casilla e IQ {iq}.|count=2,health=3,damage=7,range=1,attackInterval=1,firstAttack=0.5,moveInterval=0.8,iq=5,maxSummons=20,castDuration=0.35,holdDuration=0,recoveryDuration=0.2
wudo-extra-dolls|Invoca {additionalSummons} muñecos adicionales por súper.|additionalSummons=3,maxSummons=25
wudo-reinforced-dolls|Los muñecos obtienen {health} PV adicionales.|health=7
wudo-doll-legacy|Al morir un muñeco, los aliados del área ganan {damage} de daño sumado.|damage=10,duration=40,maxStacks=1
kayon-summon|Invoca {count} Dummy para luchar a su lado.|count=1,castDuration=0.35,holdDuration=0,recoveryDuration=0.2
kayon-double-summon|Invocaciones adicionales de Dummy por súper: {countDelta}.|count=2
kayon-dummy-legacy|Al caer un Dummy, los aliados cercanos ganan +{damage} de daño.|damage=1
kayon-dummy-health|Los Dummys tienen +{health} de vida.|health=4
stein-stun|Lanza {targets} rayos a enemigos distintos. Cada rayo causa {abilityDamage} y aturde {duration} s.|targets=3,duration=2,castDuration=0.65,holdDuration=0.1,recoveryDuration=0.2,damageOverride=-1
stein-long-stun|+{extraDuration} s de aturdimiento para los rayos del súper.|extraDuration=1.5,duration=3.5
stein-energy-gift|Al inicio: +{energy} de energía a {unit} y a los aliados justo a su izquierda y derecha.|energy=25
stein-triple|Objetivos adicionales para los rayos del súper: {targetsDelta}.|targets=4
trimol-boulder|Cada {every} ataques lanza una roca que atraviesa enemigos.\nDaño: {damageOverride}.\nAturdimiento: {duration} s.\nAlcance: {range} casillas.\nRecorrido: {travelRange} casillas.|every=3,damageOverride=10,duration=2,range=10,travelRange=10,castDuration=0.25,holdDuration=0,recoveryDuration=0.15
trimol-heavy-boulder|Daño de la roca: +{bonusDamage}.|bonusDamage=10
trimol-stunning-boulder|Aturdimiento de la roca: +{extraDuration} s.|extraDuration=1.5
trimol-opening-boulder|Flash: empieza la ronda con la roca lista para lanzar.|
tsu-root|Cada {every} ataques inmoviliza con chicle.\nDuración: {duration} s.|every=3,duration=1.5,damageOverride=-1
tsu-death-trap|Inmovilización: +{extraDuration} s.|extraDuration=2
tsu-gum-cross|El chicle inmoviliza a los enemigos en una cruz alrededor del objetivo.|
tsu-chocolate|Mientras dure el chicle:\nDaño por segundo: {damage}.|damage=5
atong-critical|Cada {every} golpes, hace un crítico: {abilityDamage}.|every=2,damagePercent=150,castDuration=-1,holdDuration=0,recoveryDuration=0,damageOverride=-1
atong-critical-damage|Daño de los golpes críticos: {abilityDamage}.|damagePercent=200,damageOverride=-1
atong-always-critical|Todos sus golpes son críticos.|
atong-control-immunity|Inmune al control durante los primeros {duration} s.|duration=5
tokoro-headbutt|Da un cabezazo que aturde al rival y a Toronko.\nAturdimiento: {duration} s.\nAutorrecarga: {energyRefund}.|damageOverride=0,duration=2,energyRefund=2,castDuration=0.5,holdDuration=1,recoveryDuration=0.2
tokoro-stun-heal|Mientras está aturdido:\nCuración por segundo: {heal}.|heal=15
tokoro-stun-recharge|Mientras está aturdido:\nEnergía por segundo: {stunEnergy}.|stunEnergy=1
tokoro-ice-cream|Al recibir un aturdimiento, deja helados en el suelo.\nCuración a aliados: {heal}.\nReducción del daño que causa el rival: {weaknessPercent} %.\nDuración: {duration} s.|heal=5,weaknessPercent=10,duration=3,travelDuration=0.4
aky-energy-drain|Cada golpe roba {energy} de energía al objetivo.|energy=20
aky-opening-flight|Al inicio, vuela al fondo de su columna en {duration} s. No puede ser atacado durante el vuelo.|duration=1.5,castDuration=0,holdDuration=0,recoveryDuration=0
aky-drain-heal|Se cura el {healPercent}% de la energía que roba.|healPercent=50
aky-sweep|+2 casillas de alcance lateral en sus golpes.|
hymal-stunning-pull|Atrae al enemigo e inflige {damage} de daño. Aturde {stunDuration} s al llegar y recupera {recharge} de energía por enemigo arrastrado.|damage=8,stunDuration=1,recharge=2,range=10,pullDuration=0.6,castDuration=0.3,holdDuration=0.2,recoveryDuration=0.15
hymal-cross-focus|Los aliados del área concentran sus ataques en el enemigo alcanzado durante {duration} s.|duration=3
hymal-withering-pull|El súper reduce el daño infligido por el enemigo en {reduction}% durante {duration} s.|reduction=50,duration=3
hymal-long-backstep|Al usar el súper, retrocede hasta {distance} casillas y aumenta el aturdimiento a {stunDuration} s.|distance=5,stunDuration=3,travelDuration=0.7
hymay-pull|Atrae al objetivo en {pullDuration} s y causa {abilityDamage}. Aturde durante el tirón y +{postArrivalStun} s al llegar.|pullDuration=0.45,postArrivalStun=1,castDuration=0.3,holdDuration=0,recoveryDuration=0.15,damageOverride=-1
hymay-focus|Al atraer a un enemigo, los aliados en un área de {width} × {height} casillas junto a {unit} concentran sus ataques en él.|width=2,height=2
hymay-weakness|+{bonusPercent}% de daño recibido por el enemigo atraído.|bonusPercent=25
hymay-backstep|Tras atraer al enemigo, salta {distance} casilla hacia atrás. Invulnerable durante {travelDuration} s.|distance=1,travelDuration=0.7";
        static readonly Dictionary<string,string[]> Entries = Rows.Split('\n').Select(line=>line.Trim().Split('|')).ToDictionary(row=>row[0],row=>row,StringComparer.Ordinal);
        public static bool IsRetiredArmorEffect(string effectId) =>
            effectId=="padding"||effectId=="reinforced";
        public static bool IsRetiredArmorParameter(string effectId,string key) =>
            IsRetiredArmorEffect(effectId)||key=="armor"||key=="armorReduction"||key=="armorPenetration"||
            (effectId=="la-minera-fractura"&&key=="duration");
        public static AbilityParameter[] Resolve(TrickDefinition effect) =>
            OpeningFlashTiming.Resolve(effect, ResolveCore(effect));
        static AbilityParameter[] ResolveCore(TrickDefinition effect)
        {
            if (EronyaAbilityParameters.Knows(effect?.EffectId ?? effect?.Id)) return EronyaAbilityParameters.Resolve(effect);
            if(effect==null||!Entries.TryGetValue(effect.EffectId??effect.Id??"",out var entry)||entry.Length<3||entry[2].Length==0)return Array.Empty<AbilityParameter>();
            return entry[2].Split(',').Select(part=>{
                var pair=part.Split('=');float value=float.Parse(pair[1],CultureInfo.InvariantCulture);
                if(pair[0]=="every" && effect.EveryAttacks>0)value=effect.EveryAttacks;
                var edited=effect.Parameters?.FirstOrDefault(p=>p!=null&&p.Key==pair[0]);
                // Old saved abilities shared one duration; preserve their custom timing.
                if(pair[0]=="tauntDuration" && effect.EffectId=="bugaloo-reflect" && edited==null)
                {
                    var duration=effect.Parameters?.FirstOrDefault(p=>p!=null&&p.Key=="duration");
                    if(duration!=null&&!float.IsNaN(duration.Value)&&!float.IsInfinity(duration.Value))value=Mathf.Max(0,duration.Value);
                }
                if(edited!=null&&!float.IsNaN(edited.Value)&&!float.IsInfinity(edited.Value))value=Mathf.Max(pair[0]=="damageOverride"||pair[0]=="castDuration"?-1:0,edited.Value);
                if((effect.EffectId=="blotan-health"&&pair[0]=="duration") ||
                    (effect.EffectId=="aky-opening-flight"&&pair[0]=="duration") ||
                    (effect.EffectId=="popow-dash"&&pair[0]=="travelDuration") ||
                    (effect.EffectId=="hymay-pull"&&pair[0]=="pullDuration") ||
                    (effect.EffectId=="hymay-backstep"&&pair[0]=="travelDuration"))
                    value=Mathf.Max(1,Mathf.CeilToInt(value/CombatSimulation.TickDuration-.00001f))*CombatSimulation.TickDuration;
                if(effect.EffectId=="hymay-focus" && (pair[0]=="width" || pair[0]=="height"))
                    value=Mathf.Clamp(Mathf.RoundToInt(value),1,pair[0]=="width"?BoardManager.Width:BoardManager.Height);
                if(effect.EffectId=="blotan-health"&&(pair[0]=="radiusX"||pair[0]=="radiusY"))
                    value=Mathf.Clamp(Mathf.RoundToInt(value),0,pair[0]=="radiusX"?BoardManager.Width-1:BoardManager.Height-1);
                if(effect.EffectId=="tauris-mark"&&pair[0]=="range")
                    value=TaurisMarkGeometry.NormalizeRange(value);
                return new AbilityParameter{Key=pair[0],Value=MartioBalanceValues.Normalize(effect.EffectId??effect.Id,pair[0],value)};
            }).ToArray();
        }
        public static bool IsReadOnlyParameter(string effectId,string key) => EronyaAbilityParameters.IsReadOnlyParameter(effectId,key);
        public static float Value(TrickDefinition effect, string key, float fallback = 0f)
        {
            var parameter = Resolve(effect).FirstOrDefault(p => p.Key == key);
            return parameter == null ? fallback : parameter.Value;
        }
        public static string Description(TrickDefinition effect, UnitDefinition owner = null)
        {
            if(effect==null)return "";
            string id=effect.EffectId??effect.Id??"";
            // Unit-level mechanics use the same balance fields as combat, never a saved sentence.
            if(id=="anuik-revive" && owner!=null)
            {
                int revives=Mathf.Max(0,owner.RevivesPerCombat);
                if(revives==0)return "No revive.";
                string times=revives==1?"una vez":revives.ToString(CultureInfo.InvariantCulture)+" veces";
                string health=(Mathf.Clamp(owner.ReviveHealthFraction,.01f,1f)*100f).ToString("0.##",CultureInfo.InvariantCulture);
                return "Revive "+times+" con el "+health+"% de vida.";
            }
            string text=Entries.TryGetValue(id,out var entry)?entry[1]:CurrentFallbackDescription(effect,owner);
            // Stock copy always uses the bilingual sheet format, even without an owner.
            // Preserve deliberately custom fallback templates and their unknown-token diagnostics.
            if((Entries.ContainsKey(id)||RosterSheetText.IsStockSource(effect.Description)||text!=(effect.Description??""))&&
                RosterSheetText.TryDescribe(effect,owner,true,out var current))return current;
            return FormatDescription(effect,owner,text);
        }
    }
}

