# Jugar a Monsters of Eronya

## Desde el editor

1. Abre en Unity Hub la carpeta que contiene `Assets`, `Packages` y `ProjectSettings`. Comprueba la [versión del editor](../ProjectSettings/ProjectVersion.txt), actualmente 6000.3.9f1.
2. Espera a que termine la importación. Abre [main-scene.unity](../Assets/Scenes/main-scene.unity) y pulsa **Play**.
3. Sigue el tutorial si aparece. En el lobby, revisa el equipo y elige el modo de batalla disponible.
4. En la preparación, coloca las unidades en tu lado del tablero de 6 × 10. Revisa las ofertas y los costes en Moonkens antes de comprar una unidad o un Trick.
5. Observa el combate automático y ajusta la formación entre rondas. En el duelo al mejor de cinco gana quien consigue tres victorias.

## Android

Consulta las [variantes y el proceso de compilación](../BuildTools/ANDROID.md). Una APK de desarrollo puede incluir contenido de prueba. Verifica siempre el identificador del paquete y el canal antes de comparar perfiles o resultados con la beta.

## Si algo falla

Confirma que abriste la escena incluida en [EditorBuildSettings](../ProjectSettings/EditorBuildSettings.asset). Revisa el primer error de la consola y la [guía de mantenimiento](Organizacion-y-mantenimiento.md). Evita ejecutar importadores históricos de balance o arte para iniciar el juego. Pueden sobrescribir valores editados.
