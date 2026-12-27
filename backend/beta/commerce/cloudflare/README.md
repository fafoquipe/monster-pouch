# Host gratuito de comercio: preparado, sin activar

Este host reutiliza common/service/google-play/http/offers y el mismo ledger-core que el host Node. Sólo cambia la conexión SQLite: Node mantiene WAL/FULL/BEGIN IMMEDIATE; Durable Objects usa sql.exec + transactionSync. Las reglas de crédito, compra, reembolso y deuda no se duplican.

Un único DO con nombre estable `commerce-ledger-v1` contiene todas las cuentas y recibos. Separar por jugador rompería la unicidad global del purchaseToken. No cambiar nombre, namespace ni clave para recuperarse de una incidencia: eso crearía otro ledger o impediría descifrar los recibos pendientes. No existe migración automática de un ledger Node ya usado. Si hubo cobros en Node, parar aquí y preparar una migración verificada antes de dar acceso al DO vacío.

La configuración entregada tiene HOST_READY, PURCHASES_ENABLED, AUTHORITATIVE_SPENDING_READY y ALLOW_TEST_PURCHASES en false. No escucha, instala ni despliega al importar los módulos. Con HOST_READY=false devuelve 503 sin abrir ledger ni consultar Google/Unity. Cobros y gasto requieren además los dos gates del servicio y una identidad vinculada confirmada por el servidor.

UGS valida RS256, JWKS fijo de Unity, iss exacto, project_id, exp/nbf/iat y los tres aud exactos upid/envId/envName. No usa un issuer, JWKS URL, cuenta o commerceLinked procedente del cuerpo/headers del teléfono. Después consulta GET oficial /v1/users/<sub> con el bearer verificado y ProjectId; sólo externalIds google-play-games habilita el vínculo. Los vínculos no se cachean. JWKS se cachea ocho horas y como máximo se refresca una vez por minuto, con consultas concurrentes unificadas. Los errores y estados disabled fallan cerrados. Aún falta verificar con una sesión UGS real de este juego y fijar ID/nombre exactos del entorno, sin imprimir tokens.

El proveedor OAuth recibe exclusivamente Workers Secrets PLAY_CLIENT_EMAIL y PLAY_PRIVATE_KEY_PEM. Firma la aserción server-to-server limitada a androidpublisher y URL oficial, comparte renovaciones concurrentes y cachea el access token hasta un minuto antes de caducar. La obtención completa (incluido body) tiene límite de 5 segundos/16 KiB. Nunca acepta OAuth del cliente, registra URLs de recibos ni devuelve secretos. No se emitieron claves reales. LEDGER_ENCRYPTION_KEY_B64 es otro Workers Secret: clave AES-256 estable de 32 bytes en base64 canónico, conservada en custodia fuera del repo. No poner estos valores en vars, JSON, APK, historial de shell o chat.

storage.sync se espera antes de cada salida Google, incluido OAuth, GET y consume. La confirmación de crédito y el lease quedan persistidos antes del efecto remoto. Una respuesta consume perdida se resuelve con GET posterior y la fila durable; no se acredita otra vez.

El Cron de 15 minutos llama sólo por binding a /_scheduled. El router público devuelve 404 a esa ruta, a cursores y a toda administración. Lote máximo: dos consumos pendientes y dos recibos de conciliación por tick. Lease de 15 minutos y estado RETRY_PENDING viven en SQLite. Cada recibo conserva intentos y next_at; el backoff va de 15 minutos a 6 horas. Un fallo no bloquea otros recibos. El cursor es diagnóstico, no controla la planificación. El proceso sólo es eventual: no sustituye RTDN y puede tardar múltiples ticks en detectar un reembolso.

Hay un cupo local conservador de 500 HTTP/día UTC y 96 ticks/día, compartido por toda la beta y persistido. Sólo descuenta el cupo útil tras verificar una cuenta vinculada. El abuso se limita por separado a 120 solicitudes/minuto por hash de origen sobrescrito en el borde; no confía en headers de vínculo del cliente. Responde 503 al agotar cupo útil y no migra a pago. La revisión R3 sigue abierta: retirar el polling del cliente de 30 segundos antes de habilitar comercio; no aumentar el cupo para ocultarlo. No es una garantía contra consumir la cuota Cloudflare: Worker/DO cobran solicitudes rechazadas y cada escritura de índice también cuenta. Los contadores y el rate limit por cuenta de http.mjs tienen objetivos diferentes. No aumentar el cupo antes de medir.

## Pruebas y pasos pendientes

Node 24.16: 51/51 tras revisión independiente (44 casos previos y 7 regresiones R1/R2). El adaptador DO se probó mediante un doble de la API storage ejecutando SQLite real Node. Eso comprueba SQL, rollback, deuda, unicidad, recuperación de archivo y reglas comunes; NO comprueba workerd, API remota, CPU de Workers, output gates ni bundling Wrangler.

No había Wrangler en PATH, npm global, cache npx ni plugins cache consultados; no se instalaron dependencias durante la build Unity. El jefe exige Wrangler/workerd local real y revisión independiente antes de deploy. Hay harness local separado en verification/workerd, fuera del payload productivo. Usa sólo ledger sintético aislado, sin secretos. Debe compilar también la importación del worker productivo.

Con Wrangler disponible, desde el staging raíz ejecutar `wrangler dev --local --config verification/workerd/wrangler.jsonc --persist-to verification/workerd/state`. Solicitar http://127.0.0.1:8787/ y exigir pass=true; cerrar el servidor, reiniciar con el mismo persist-to y pedir /persisted, exigiendo pass=true. Borrar el estado QA sólo cuando se haya conservado evidencia de esa restauración. No ejecutar deploy con el harness.

Después: prueba real del router, UGS con cuenta ligada/no ligada, caducidad/entorno incorrecto y revocación de vínculo; OAuth de servicio y permiso de consulta Play con secreto protegido; proceso de compra de licencia/QA en Android, consume perdido/reembolso/gasto/deuda y recuperación tras restart. No activar cobro hasta catálogo útil, saldo visible y entrega pagada verificados en cliente.

Para producción el entrypoint es cloudflare/worker.mjs y la configuración es cloudflare/wrangler.jsonc. El alta/deploy sólo debe usar la cuenta Free existente; no activar Paid, trials ni tarjeta. Este paquete no contiene credenciales Cloudflare, account_id, API token ni operación de despliegue.

## Cuotas oficiales consultadas el 27-11-2026

Workers Free: 100.000 solicitudes/día, CPU 10 ms por petición, memoria 128 MB, 50 subrequests; validar CPU observada del forwarding. [Workers limits](https://developers.cloudflare.com/workers/platform/limits/).

DO Free SQLite: 100.000 solicitudes/día, 13.000 GB-s/día, 5 millones de filas leídas/día, 100.000 escritas/día y 5 GB totales. Free no factura exceso de SQLite, pero rechaza cuando se llega al límite. Los índices incrementan filas escritas. [Pricing](https://developers.cloudflare.com/durable-objects/platform/pricing/), [SQLite](https://developers.cloudflare.com/durable-objects/api/sqlite-storage-api/), [Free no se cobra](https://developers.cloudflare.com/changelog/post/2025-12-12-durable-objects-sqlite-storage-billing/).

La página de límites muestra 10 GB en la tabla general, pero la explicación de SQLITE_FULL distingue Free 1 GB por objeto; usar el menor (1 GB) hasta confirmarlo en plataforma. [Límites DO](https://developers.cloudflare.com/durable-objects/platform/limits/). No confundir 5 GB de cuenta con capacidad de un único objeto.

node:sqlite figura como stub, no implementación persistente; por eso el worker nunca importa ledger.mjs Node. node:crypto/Buffer se habilitan con nodejs_compat. [Node compatibility](https://developers.cloudflare.com/workers/runtime-apis/nodejs/).

UGS GET de jugador, JWKS e issuer: [Client auth](https://docs.unity.com/en-us/services-web-apis/client-auth). Estructura aud con proyecto y entorno: [Unity Vivox UAS](https://docs.unity.com/en-us/vivox-unity/developer-guide/vivox-unity-sdk-basics/using-vivox-access-tokens-together-with-uas). Literal google-play-games cotejado además con IdProviderKeys.cs del SDK Authentication instalado. El API oficial indica 15/s y 600/h por IP como límite general, con excepción GET Player usando player token de 600/min por jugador. El backend no debe consultar en cada frame ni reintentar en bucle. [Player Authentication API](https://docs.unity.com/en-us/oas-player-auth-client/1.0.0).

OAuth JWT aserción y token server-side: [Google server-to-server](https://developers.google.com/identity/protocols/oauth2/service-account). Secret bindings: [Cloudflare Secrets](https://developers.cloudflare.com/workers/configuration/secrets/).

La duración/red, CPU efectiva, lecturas/escrituras por operación, tamaño de base y tráfico NO se han medido en Cloudflare. Antes de abrir: registrar counters agregados de Analytics sin bearer/recibo, CPU p95/máxima, rowsRead/rowsWritten, databaseSize y bytes de requests/responses. Ensayo gradual con 2/10/25/50 clientes dentro del límite; no se declara esa carga soportada. Exportación/restore operativo y política de retención de recibos/clave pendientes; nunca borrar filas de compras para ahorrar espacio porque permitiría perder idempotencia/reembolso.
