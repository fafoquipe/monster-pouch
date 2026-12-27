# Monsters of Eronya

Juego de combate automático para Android, desarrollado con **Unity 6000.3.9f1**. Prepara tu equipo, compra figuras y Tricks con Moonkens y consigue tres victorias de ronda.

[Mapa del proyecto, auditoría de recursos y pruebas locales](docs/Organizacion-y-mantenimiento.md)

## Abrir el proyecto

```sh
git clone git@github.com:fafoquipe/monster-pouch.git
cd monster-pouch
```

Añade esta carpeta en Unity Hub usando la versión de `ProjectSettings/ProjectVersion.txt`. Abre `Assets/Scenes/main-scene.unity` y pulsa Play. El repositorio contiene los recursos, catálogos y metadatos necesarios; los importadores históricos de arte no son un paso de instalación.

El repositorio conserva temporalmente su URL anterior. Algunos identificadores internos, rutas de recursos y menús de herramientas también conservan `MonsterPouch` para mantener la compatibilidad con los guardados.

## Contenido y organización

Las fichas de los 45 personajes están en `Assets/resources/MonsterPouch/Characters/<id>/Character.asset`. Conserva los identificadores internos incluso cuando cambie el nombre visible. Las cinco facciones de Eronya son Naturalis, Aquarion, Geothar, Volkanar y Aireola.

| Área | Ubicación |
|---|---|
| Reglas, tablero y simulación | [Assets/scripts/gameplay](Assets/scripts/gameplay) |
| Interfaz, presentación local y conexión | [Assets/scripts/local](Assets/scripts/local) |
| Servicios de partidas, identidad y economía | [backend/beta](backend/beta) |
| Pruebas de Unity | [Assets/tests](Assets/tests) |
| Comprobaciones de recursos y compilaciones | [tools](tools) y [BuildTools](BuildTools) |

Los recursos compartidos se agrupan en `UI`, `Effects`, `Materials`, `Shaders` y `Config`. Los archivos `.meta` forman parte del proyecto y deben acompañar a sus recursos. Las imágenes se versionan directamente en Git, sin Git LFS.

## Compilar y probar

El destino principal es Android en orientación vertical. Usa **Monster Pouch → Build → Android APK** en Unity. La variante **Android Developer Build (todo desbloqueado)** se destina a pruebas y mantiene un identificador Android separado. Consulta [BuildTools/ANDROID.md](BuildTools/ANDROID.md) para conocer los requisitos y las opciones del script de compilación.

Las pruebas EditMode y PlayMode están en `Assets/tests/` y se ejecutan desde el Test Runner de Unity. Los informes de `docs/` describen entregas concretas; no todos representan el estado actual ni una validación completa del catálogo.

## Espacio en disco

`Assets`, `Packages` y `ProjectSettings` contienen el proyecto reproducible. `Library`, `Temp`, `obj`, `Logs` y los resultados de `Builds` son datos locales y no se publican. Unity genera sus cachés al importar y compilar, por lo que el tamaño de la carpeta de trabajo no equivale al tamaño del APK.

## Multijugador y seguridad

El proyecto incluye el [coordinador de partidas](backend/beta/rooms), los servicios de [progreso y economía](backend/beta/online-hosting) y sus pruebas. Para las pruebas locales de Node usa la versión 24 o posterior. Los despliegues remotos y la distribución Android son independientes del repositorio.

Los resultados online deben verificarse antes de entregar recompensas. Las búsquedas automáticas de las versiones de desarrollo y QA usan grupos separados de la versión normal. Configura las credenciales fuera del repositorio. Mantén locales los comandos del propietario que dependen de pruebas privadas de despliegue, las claves de firma, los archivos `.env` y los datos de cuentas.
