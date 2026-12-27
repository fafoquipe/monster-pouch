# Monsters of Eronia — herramientas Android

Recetas vigentes: `Assets/Editor/MonsterPouchAndroidBuild.cs`,
`MonsterPouchAndroidDeveloperVariant.cs` y `MonsterPouchPlayerBuildMenu.cs`.
La raíz coordina compilaciones y mantiene un solo operador de Unity.

## Tres entradas de compilación

En Unity, abre **Monster Pouch → Build**:

| Entrada | Resultado | Identidad y contenido |
| --- | --- | --- |
| **Desarrollo APK (todo desbloqueado)** | APK de desarrollo, IL2CPP, firma Android de depuración | Nombre `MoE dev`, identificador normal con sufijo `.devbuild`, catálogo desbloqueado. |
| **Jugadores APK...** | APK release firmado con la clave de subida registrada | Nombre `Monsters of Eronia`, package `monsters_of_eronya.moe`, perfil normal. |
| **Play AAB...** | AAB release ARM64 firmado con la clave de subida registrada | Misma identidad de jugadores; crea un artefacto local para revisar. |

Guarda las escenas y espera a que terminen Play Mode, pruebas, compilación e importación.
Los botones encolan el trabajo en el editor abierto. No compilan al importar scripts.
Los métodos públicos para QA, bridge y batch se conservan por compatibilidad.

DEV guarda cada resultado en una carpeta nueva bajo `Builds/ANDROID DEVBUILD/`.
El APK se llama `MoE dev_<fecha y hora>.apk`; su hora final usa `America/La_Paz`.
Jugadores/Play crean por defecto una carpeta bajo `Builds/Android/`.
El constructor rechaza una carpeta que ya tenga un informe o APK/AAB.
La ruta efectiva se muestra al terminar y queda en `build-report.json`.
No se mantiene un enlace `latest/Monster-Pouch.apk` en la receta actual.

DEV aplica la marca `MONSTER_POUCH_ANDROID_DEVBUILD` sólo al build y separa el
progreso mediante `.devbuild`. Jugadores/Play no admiten desbloqueos DEV.
El constructor restaura los ajustes temporales y, al usar el editor, la plataforma
anterior. El informe registra si esa restauración terminó.

## Jugadores y Play

El panel pide versión visible, nuevo código y mayor código ya subido a cualquier pista.
El titular confirmó que todavía no subió ningún paquete: la referencia inicial es `0`.
La firma debe estar registrada mediante `BuildTools/Configure-AndroidUploadSigning.ps1`;
se reutiliza la clave existente, almacenada fuera del repositorio. El panel no crea claves.

Consulta [PLAY_RELEASE.md](PLAY_RELEASE.md) para comprobar identidad, firma, SDK,
permisos, formato y alineación del artefacto. Una compilación correcta no sustituye
la inspección del paquete ni las pruebas en Android. El AAB local no publica la app.

## Estado del lanzador PowerShell antiguo

`BuildTools/Build-Android.ps1` conserva una interfaz previa. Su ruta de compilación
no es la entrada recomendada: aporta un identificador antiguo y espera el informe
en su carpeta solicitada, mientras la receta DEV vigente elige otra carpeta nueva.
La reparación del lanzador requiere coordinar ambos contratos antes de volver a usarlo
para compilar. No confundir su carpeta o mensaje `latest` con la salida actual de Unity.

`-CheckOnly` sigue siendo una consulta local del entorno, sin iniciar Unity ni compilar.
Los tres menús anteriores son la referencia para generar los artefactos vigentes.

## Inspección del paquete

Las tres herramientas cumplen funciones distintas y se mantienen en `BuildTools/`:

| Herramienta | Comprueba |
| --- | --- |
| `verify-apk-packaging.py` | CRC, ABI, bytes, huecos ZIP y comparación del payload con un APK anterior. |
| `inspect_android_package.py` | Formato, dimensiones, filtrado y hashes de los atlases de ambiente compilados; compara Gradle y APK. |
| `verify_play_artifact.py` | Identidad, versión, SDK, firma y alineación del APK/AAB mediante las herramientas Android existentes. |

El lector de atlases usa UnityPy 1.25.4 desde `Library/MonsterPouchApkInspection`,
fuera de `Assets`. Requiere los datos Gradle correspondientes al mismo build en
`Library/Bee/Android/Prj/IL2CPP/Gradle`. Conserva ese build hasta terminar la inspección.
Usa un intérprete Python real que ya tenga las dependencias indicadas; en este equipo
los alias de WindowsApps y `py -3` no resolvieron la instalación durante esta revisión.

```powershell
& 'RUTA\python.exe' BuildTools/inspect_android_package.py --apk 'RUTA\resultado.apk' --all-scenery-atlases --output 'RUTA\atlas-checks.json'

# Sólo para inspeccionar un APK histórico que deba contener ARM64 + ARMv7:
& 'RUTA\python.exe' BuildTools/inspect_android_package.py --apk 'RUTA\universal.apk' --expected-architectures Universal --all-scenery-atlases --output 'RUTA\universal-checks.json'
```

La arquitectura esperada por defecto es **ARM64**, como en las recetas vigentes.
`--expected-architectures Universal` exige ambas ABI históricas; ninguna opción acepta
ABI extra. `--baseline 'RUTA\anterior.apk'` añade la diferencia de tamaño total.
El lector conserva las comprobaciones de CRC, hashes y contrato de los atlases;
no construye, firma, instala ni modifica imágenes.

Las evidencias y backups permanecen fuera de `Assets`. No mover Resources ni recursos
con referencias/GUID por estética, ni limpiar cachés activos para ordenar carpetas.
