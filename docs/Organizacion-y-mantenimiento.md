# Organización y mantenimiento de Monsters of Eronya

La raíz del proyecto contiene `Assets/`, `ProjectSettings/` y `Packages/`. La versión del editor se obtiene de [ProjectVersion.txt](../ProjectSettings/ProjectVersion.txt). La lista de escenas que entran en el juego está en [EditorBuildSettings.asset](../ProjectSettings/EditorBuildSettings.asset).

## Dónde trabajar

| Tarea | Ruta | Qué comprobar |
|---|---|---|
| Escena del juego | [Assets/Scenes/main-scene.unity](../Assets/Scenes/main-scene.unity) | Escenas incluidas en el build y referencias de objetos. |
| Tablero de 6 × 10 | [gameplay/board](../Assets/scripts/gameplay/board) | Ocupación, rutas ortogonales, reservas, prioridades y desempates. |
| Partida y combate | [gameplay/match](../Assets/scripts/gameplay/match) | Tiempo de simulación, ataques, habilidades, terreno y reglas de ronda. |
| Entidades y estados | [units](../Assets/scripts/gameplay/units), [status](../Assets/scripts/gameplay/status), [characters](../Assets/scripts/gameplay/characters) | Identidad de las unidades, duración, limpieza y balance editable. |
| Progreso | [profiles](../Assets/scripts/gameplay/profiles), [progression](../Assets/scripts/gameplay/progression), [machines](../Assets/scripts/gameplay/machines) | Compatibilidad con perfiles y partidas existentes. |
| Interfaz y presentación | [local](../Assets/scripts/local), [presentation](../Assets/scripts/gameplay/presentation) | Eventos de la simulación, actualización del HUD y efectos visuales. |
| Arte | [Assets/art](../Assets/art), [Assets/resources/MonsterPouch](../Assets/resources/MonsterPouch), [StreamingAssets](../Assets/StreamingAssets) | GUID, importador, rutas dinámicas, tamaños Android, uso de memoria y lectura en CPU. |
| Herramientas | [Assets/Editor](../Assets/Editor), [tools](../tools), [BuildTools](../BuildTools) | Separación del código de ejecución y del editor. |
| Servicios | [backend/beta](../backend/beta) | Pruebas locales por servicio. El despliegue es una tarea separada. |
| Pruebas automatizadas | [Edit Mode](../Assets/tests/edit-mode/Tests), [Play Mode](../Assets/tests/play-mode) | Elegir pruebas según el cambio y revisar el XML. |

## Auditoría antes de mover recursos

Desde la raíz del proyecto, con Python 3.9 o posterior, ejecutar en PowerShell

```powershell
py -3 tools/audit-unity-assets.py --strict
py -3 tools/audit-unity-assets.py --duplicates --strict
```

El comando solo lee el árbol de importación. Devuelve JSON con tamaños de origen, archivos de recuperación, pares de recursos y metadatos, GUID inválidos y GUID repetidos. La opción `--strict` devuelve un código de error si hay incidencias de metadatos o residuos de escenas. Los archivos internos de un complemento Android `.androidlib` se listan por separado. La opción `--duplicates` compara SHA-256 entre archivos de igual tamaño de al menos 64 KiB.

Un contenido idéntico puede tener dos trabajos distintos. Por ejemplo, [la política de texturas](../Assets/Editor/MonsterPouchAndroidTexturePolicy.cs) usa los originales de `Assets/art/Lobbies/SeparatedNine20261029` y [el catálogo de vistas previas](../Assets/scripts/local/LobbySkinPreviewCatalog.cs) resuelve nombres en `MonsterPouch/UI/LobbyPreviews`. Antes de consolidar, revisar GUID en escenas y prefabs, rutas creadas en código, catálogos, importadores y pruebas de carga. Mover en Unity para conservar el GUID. En recuperaciones fuera del editor, conservar el recurso, su archivo `.meta` y los `.meta` de las carpetas correspondientes.

## Pruebas locales

Con el editor cerrado, usar un nombre de ejecución distinto en cada pase

```powershell
$run = 'tablero-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
& './tools/Invoke-RoadmapTests.ps1' -Mode EditMode -Filter 'BoardPathfinderTests;BoardMovementResolverTests;BoardReservationResolverTests;CombatTargetSelectorTests;CombatSimulationTests;RuntimeHotloopTests' -RunName $run
```

El comando inicia Unity y devuelve el identificador del proceso. Al finalizar, comprobar en `Logs/roadmap-v1.2/` que el XML tenga pruebas ejecutadas y consultar el registro para errores de compilación. Para validar la interfaz, probar en Play Mode y después en un dispositivo Android con la misma escena, semilla, plantel y configuración gráfica.

Para SQLite local, ejecutar desde `backend/beta/rooms/` con Node compatible con `node:sqlite`

```powershell
node --test --test-concurrency=1 sqlite-statement-cache.test.mjs persistent-match.test.mjs round-introduction.test.mjs persistent-match-store-efficiency.test.mjs
```

## Qué archivar y cómo medir el tamaño

- Guardar recuperaciones manuales en `Backups/` fuera del árbol que Unity importa, con ruta original y hash. Revisar las escenas de prueba abandonadas solo cuando el editor esté cerrado.
- Conservar en `Builds/` los artefactos y sus datos de diagnóstico por compilación. Los archivos generados en `il2cppOutput` corresponden a esa compilación. Para cambios de código usar `Assets/scripts/`.
- Mantener `Library/`, `obj/` y los registros generados separados del código fuente. Reconstruir la caché del editor cuesta tiempo y memoria.
- Medir por separado bytes del archivo original, bytes importados según `build-size-report.json`, tamaño del APK o AAB y memoria residente en Android. La compresión del disco local afecta al almacenamiento de la máquina de trabajo.

## Comprobar el tablero y la galería

Las figuras rivales en preparación muestran la posición inicial del héroe en la primera ronda y la formación revelada de la ronda anterior en las siguientes. El búfer de pantalla se reutiliza. Las copias que se entregan a otros consumidores deben conservar sus valores aunque cambie el tablero.

El selector de fondos carga las miniaturas de `Assets/resources/MonsterPouch/UI/LobbyPreviews` con un máximo de 256 píxeles. Aunque los PNG sean idénticos a los originales, tienen metadatos y ciclos de carga distintos. Comparar los GUID, los ajustes de importación y las rutas de carga antes de eliminar duplicados.

Estas pruebas cubren el cambio de fase, los señuelos, los movimientos privados y el reciclaje de filas. Ejecutar cada tanda después de que cierre la anterior.

```powershell
$run = Get-Date -Format 'yyyyMMdd-HHmmss'
./tools/Invoke-RoadmapTests.ps1 -Mode EditMode -Filter 'PreparationShadowTests;PreparationFigureTransportTests;BotArenaMatchPrivacyTests;BrolReworkTests;LobbyCosmeticIdentityTests' -RunName "tablero-$run"
```

```powershell
$run = Get-Date -Format 'yyyyMMdd-HHmmss'
./tools/Invoke-RoadmapTests.ps1 -Mode PlayMode -Filter 'ClashPolishPlayTests.FirstRoundBotContactStaysPrivateUntilCombat;PreparationFigureContinuityPlayTests;LobbySkinScrollPlayTests' -RunName "galeria-$run"
```

## Salidas locales

| Herramienta | Carpeta predeterminada | Variable opcional |
|---|---|---|
| Capturas de aceptación | `Logs/visual-acceptance` | `MONSTER_POUCH_RELEASE_CAPTURES` |
| Capturas de tienda | `Logs/store-listing` | |
| Comparación de simulaciones | `Logs/simulation-parity` | `MOE_PARITY_OUTPUT` |
| Avatares y fondos | `Logs/profile-avatar` y `Logs/lobby-artwork` | |

Los archivos de firma y los comandos de inventario o despliegue que usan la identidad del propietario se mantienen en la máquina autorizada. Para compilar o probar el cliente localmente no se necesita ejecutar esos comandos.
