# Monsters of Eronia — entrega Android para jugadores / Google Play

Fecha de referencia: 26/11/2026, America/La_Paz. Preparar un paquete subible no publica la app. Raíz integra y opera Unity. Este documento distingue la preparación local de los pasos que exigen el artefacto final o la cuenta del titular.

## Identidad y primera versión

El titular confirmó que aún no ha subido ningún APK/AAB. Primera receta: package `monsters_of_eronya.moe`, nombre `Monsters of Eronia`, `versionCode=1`, `versionName=1.0`, máximo código anterior `0`. Las capturas de creación muestran Juego, Gratis, en-US; el panel confirma la app creada (ID 4973686503440937449). No acreditan una subida. No sustituir el identificador DEV en los ajustes globales: la receta fija temporalmente el de jugadores y restaura los ajustes.

El package `com.monsterpouch.game.devbuild` y su guardado son otra aplicación. Su progreso no migra automáticamente al package nuevo. No copiar cuentas ni desbloqueos DEV al primer usuario real.

## Integración y firma

Integrar en un único lote `MonsterPouchPlayerBuildMenu.cs`, `MonsterPouchReleaseSigning.cs` y el parche mínimo de `MonsterPouchAndroidBuild.cs`: el menú nuevo usa el campo de receta `useStoredUploadKey` que añade ese parche. No copiar el builder compartido completo sobre cambios ajenos. El menú nuevo tiene APK firmado para jugadores y AAB firmado para Play; ambos son release sin desbloqueos. No crean claves ni suben archivos. El flujo DEV existente se conserva separado.

Sólo se localizó la ruta de la clave debug estándar y la configuración viva sin keystore/alias. Esto no prueba que no exista una clave de subida en otro lugar. Antes de crear otra, el titular/coordinador debe localizar o confirmar la ausencia de la existente. No usar debug para jugadores/Play.

Ejecutar el configurador integrado desde **PowerShell 7.2+ (`pwsh`)**, en una sesión interactiva privada. No funciona con Windows PowerShell 5.1. Las contraseñas se introducen como SecureString, sin pasarlas en argumentos ni pegarlas en el chat.

```powershell
# Preferir la clave existente. Sustituir ruta/alias por los reales, sin contraseñas.
pwsh -NoProfile -File .\BuildTools\Configure-AndroidUploadSigning.ps1 -Mode RegisterExisting -KeystorePath 'D:\firma-segura\upload.jks' -Alias 'alias-real'

# Sólo tras confirmar que no existe una clave de subida que deba conservarse:
pwsh -NoProfile -File .\BuildTools\Configure-AndroidUploadSigning.ps1 -Mode InitializeNew -Alias 'eronya-upload'
```

El almacén local es `%LOCALAPPDATA%\MonstersOfEronya\AndroidSigning`: metadatos públicos en `upload-key.json`; contraseñas cifradas DPAPI en `storepass.dpapi`/`aliaspass.dpapi`; clave nueva, si se pide explícitamente, en `upload.jks`. Nunca añadirlos a Git, Assets, APK, Drive público ni a la entrega. El directorio dedicado recibe ACL de usuario actual y SYSTEM. Registrar una clave externa no cambia sus permisos: el titular debe conservarla en almacenamiento privado.

El configurador conserva claves/configuración existentes, rechaza el certificado Android Debug, comprueba PrivateKeyEntry y la contraseña de la clave mediante CSR pública capturada en memoria. No envía esa CSR ni certificados a un servicio. Si falla después de crear una clave, ésta se conserva: usar RegisterExisting al corregir el dato; no regenerarla. Un alta interrumpida con ficheros DPAPI parciales requiere resolver explícitamente esos ficheros, sin borrar la clave.

DPAPI está ligado a la cuenta Windows y normalmente a la máquina; no sustituye una copia privada del keystore y las contraseñas en un gestor seguro. El helper carga las contraseñas sólo durante BuildPlayer, limpia búferes nativos y restaura PlayerSettings en finally. Las cadenas que requieren Unity/.NET siguen sujetas a su gestión de memoria; no se promete borrado perfecto de todas las copias. Unity y Gradle pueden guardar rutas/configuración intermedia: no distribuir Library, Logs completos sin revisión, BackUpThisFolder ni BurstDebugInformation. [Microsoft DPAPI](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptunprotectdata), [ConvertFrom-SecureString](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.security/convertfrom-securestring), [Unity keystorePass](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/PlayerSettings.Android-keystorePass.html).

La clave de subida del AAB y la clave con que Play firma los APK distribuidos pueden ser distintas. Registrar/verificar la huella pública de cada una en Console. Una huella de archivo AAB no equivale a la huella de certificado. [Firma oficial Android](https://developer.android.com/studio/publish/app-signing).

## Requisitos comprobados en fuentes oficiales actuales

| Comprobación | Criterio actual y estado local |
|---|---|
| Target API | Apps nuevas y actualizaciones móviles: API 36+ desde 31/08/2026; la extensión a 01/11/2026 ya terminó. El parche fija 36 para Beta/Play. SDK36 instalado. Confirmar manifest final. [Google](https://support.google.com/googleplay/android-developer/answer/11926878?hl=en). |
| AAB y 64 bits | Apps nuevas usan AAB. La receta mantiene IL2CPP ARM64; no es necesario añadir ARMv7. El APK anterior tenía siete bibliotecas ARM64. [AAB](https://developer.android.com/guide/app-bundle/faq), [64 bits](https://developer.android.com/google/play/requirements/64-bit). |
| Páginas 16 KB | La página vigente exige soporte para API35+ y anuncia bloqueo de actualizaciones sin él desde 01/02/2027. No repetir el calendario antiguo de 2025 como fecha vigente. Comprobar ELF, empaquetado de APKs generados y ejecución en sistema16KB. El APK anterior pasó ELF y zipalign; no acredita el AAB nuevo ni runtime. [Android](https://developer.android.com/guide/practices/page-sizes). |
| Motor/herramientas | Proyecto6000.3.9f1; instalación observada: NDK27.2.12479018/r27c, JDK17.0.9, build-tools36.0.0, AGP8.10.0 del template local. La documentación6.3 actual puede describir parches posteriores: no sustituir AGP por9 basándose sólo en ella. r27 exige flags/alineación correctos, no basta su versión. [Unity dependencias](https://docs.unity3d.com/6000.3/Documentation/Manual/android-supported-dependency-versions.html). |
| Tamaño Play | Fuente específica vigente: base500MB, feature500MB, asset pack1.5GB, total inicial4GB, on-demand/fast-follow30GB; total34GB. Son descargas comprimidas calculadas por Play, no bytes de carpeta/APK/AAB.200MB es aviso móvil no bloqueante. Otras páginas generales oficiales aún dicen200MB; se prioriza la guía específica y FAQ coincidentes. [Límites](https://support.google.com/googleplay/android-developer/answer/9859372?hl=en), [FAQ](https://developer.android.com/guide/app-bundle/faq?hl=en). |
| Presupuesto del proyecto | 700,000,000 bytes por archivo es un requisito local del builder. No garantiza base<=500MB. El APKDEV anterior medía577,865,562 bytes (551.10MiB). Medir AAB/splits nuevos; si la descarga base excede500MB, optimizar o separar recursos con Play Asset Delivery. No usar OBB para AAB. |
| Billing | Si se integra facturación, PBL7 ya agotó plazo31/08/2026 y extensión01/11/2026. PBL8 sigue admitida hasta31/08/2027 (extensión01/11/2027). Esta entrega no añade Billing/AdMob/IAP. No instalar un SDK sólo por tener un botón próximamente. [Android](https://developer.android.com/google/play/billing/deprecation-faq). |
| Permisos | El APK previo tenía INTERNET, ACCESS_NETWORK_STATE y permiso propio DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION de nivel signature. No se observaron BILLING, AD_ID, ubicación runtime, cámara, micro, contactos o almacenamiento amplio en él. Repetir sobre manifest fusionado release. Un SDK puede enviar IP/ubicación aproximada sin pedir permiso de GPS. |

## Validar el artefacto sin construir ni subir

`verify_play_artifact.py` no compila, firma, sube ni abre keystores. Python estándar3; en este equipo usar Python313 real o `py -3` porque el alias WindowsApps `python` no arranca. El informe existente nunca se sobrescribe. Exige referencia de package, código anterior y huella pública esperada del certificado de subida. Sin huella deja la firma incompleta. Rechaza certificado Android Debug aunque se le pase su huella como esperada. Para AAB verifica bundletool/JAR y su configuración16KB; APK es diagnóstico y falla la puerta de formato AAB. La etiqueta de app que sea referencia a recurso requiere resolverla en APK/dispositivo y queda incompleta.

```powershell
py -3 .\BuildTools\verify_play_artifact.py 'RUTA\release.aab' --android-player 'C:\Program Files\Unity\Hub\Editor\6000.3.9f1\Editor\Data\PlaybackEngines\AndroidPlayer' --expected-package monsters_of_eronya.moe --last-uploaded-version-code 0 --expected-certificate-sha256 'HUELLA_PUBLICA_SHA256_64_HEX' --output 'RUTA\checks-nuevo.json'
```

Revisar cada permiso inesperado. El permiso AndroidX generado por la propia app puede autorizarse tras comprobar que su protección declarada es `signature`, mediante `--allow-permission monsters_of_eronya.moe.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION`. No aprobar permisos sensibles sólo para conseguir exit0.

Exit0 significa únicamente que pasaron las comprobaciones estáticas enumeradas;1 indica fallo y2 incompleto. No mide descarga comprimida ni funcionalidad. Completar con `bundletool get-size total --apks=...` sobre splits generados por el coordinador para dispositivos representativos y contrastar Console. La estimación de bundletool no es idéntica al cálculo de Play. Conservar el APK anterior hasta que raíz valide el nuevo.

## Pruebas que debe cerrar raíz

1. Integración conjunta, compilación Unity y pruebas EditMode/PlayMode dirigidas; probar restauración de targetSDK/nombre/identidad/firma tras éxito y fallo. Menú Jugadores no puede activar DEVELOPMENT_BUILD, extra define DEV ni cuentas de prueba.
2. Primera instalación con package jugadores, sin fixtures ni overrides: elección inicial, tutorial, monedas/colección iniciales y progreso legibles; guardar, terminar proceso, reabrir, actualizar. Conservar backups/versiones futuras/corrupción y mostrar error recuperable real. DEV usa un directorio de cuentas separado y no demuestra que estos pasos funcionen.
3. Android ARM64 real: UI/área segura/Back/suspender/reanudar, audio, memoria/temperatura/fps y red. Android16KB real/emulador: `adb shell getconf PAGE_SIZE` debe devolver16384; iniciar y jugar, no sólo instalar. Probar también dispositivo4KB.
4. AAB firmado, certificado esperado, manifest, símbolos nativos, ausencia de contenidos/defines DEV, tamaño base/splits. Instalar los APKs generados por Play y comprobar guardado actualizado; un APK local con uploadkey no necesariamente actualiza uno firmado por Play.
5. Prueba interna y Play pre-launch cuando se autorice la subida; hasta100 testers. Esto no sustituye acceso a producción. La captura del panel pide prueba cerrada; cuentas personales nuevas aplicables necesitan12 testers optados continuamente14 días y solicitar acceso. [Pistas](https://support.google.com/googleplay/android-developer/answer/9845334?hl=en), [acceso producción](https://support.google.com/googleplay/android-developer/answer/14151465?hl=en).

## Datos del titular y formularios pendientes

No faltan el nombre/package/idioma ni el código inicial. Verificar el contacto de soporte y privacidad de la ficha en Play Console. Público confirmado: 13+. La cuenta Console está registrada: conservar los datos existentes y no solicitar registro de nuevo. Sí faltan: ubicación de clave existente o confirmación de ausencia (sin contraseña por chat), alias/configuración privada y huellas públicas; identidad pública/legal responsable si no consta en Console; países y respuestas IARC reales; URL pública de política y recurso de borrado si corresponde, retención y proveedor final aprobados. No requieren compartir documentos de identidad, contraseñas o datos bancarios con el agente.

La auditoría en `datos-ficha/` del staging describe Authentication/Lobby/Relay, alias/metadatos y guardados. Actualizarla tras el lote online y nuevo Google login; no declarar cero datos. No activar compras reales, productos ni anuncios desde esta receta. Las probabilidades deben aparecer antes/cerca de gasto aleatorio aplicable; la revisión estática no confirma todas las pantallas. Falta política enlazada dentro de la app y URL accesible, comprobación de borrado, icono512/feature1024×500 finales y capturas reales de release. Los borradores no son declaraciones legales enviadas.

Internal testing exclusivo tiene exención del formulario Data safety; la salida cerrada/abierta/pública requiere completarlo conforme al comportamiento final y SDKs. La exención interna no valida el tratamiento de datos ni permite anuncios/pagos ficticios. [Data safety](https://support.google.com/googleplay/android-developer/answer/10787469?hl=en), [User data](https://support.google.com/googleplay/android-developer/answer/10144311?hl=en), [borrado](https://support.google.com/googleplay/android-developer/answer/13327111?hl=en).

La marca actual es Monsters of Eronya. El nombre DEV y sus archivos pasan a MoE dev, constante idempotente, sin concatenar DEV ni renombrar package/guardados.
