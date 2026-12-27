# SAL-01 · prototipo local de salas

Coordinador de emparejamiento beta independiente. No modifica Unity Lobby/Relay ni la verificación entre pares de producción. No ejecuta combate, entrega recompensas, cambia trofeos ni despliega infraestructura.

## Ejecutar

Requiere Node 24 con `node:sqlite`; no necesita paquetes ni credenciales.

```powershell
npm test
node demo.mjs
node benchmark.mjs
node soak.mjs
```

`demo.mjs` inicia el servidor efímero en `127.0.0.1`, autentica dos clientes HTTP distintos, reserva una sala, recibe ambos `ready`, imprime `active` y cierra. Los perfiles/tokens son dobles de ensayo explícitos y no se usan fuera de loopback. Este entorno necesitó una ejecución autorizada fuera del sandbox de red para permitir conexiones loopback; el código no requiere acceso externo.

## Contrato implementado

- Una autoridad fija `beta-fixed-v1` para toda la beta. El cliente no selecciona el coordinador. En local, un único proceso con transacciones SQLite `BEGIN IMMEDIATE`; el adaptador Durable Object usa `storage.transactionSync` y SQLite.
- Admisión máxima inicial de 50 sesiones: una activación nueva recibe `503 capacity_reached` si no hay plaza; las activaciones actuales pueden consultar, recuperar, hacer heartbeat y salir. Es un tope de seguridad, no una afirmación de capacidad pública.
- Un usuario autenticado tiene una activación vigente y, como máximo, un ticket/sala. Identidad y trofeos provienen del verificador; el servidor rechaza campos cliente que intenten sobreescribirlos. El ID canónico de cuenta usa letras ASCII, dígitos, `_` y `-`, máximo 96 caracteres.
- `challenge({})` emite nonce servidor efímero o recupera la sesión vigente. `activate({requestId,nonce})` consume ese nonce y asigna un ID nuevo. Repetir la activación original vigente es seguro; un nonce consumido nunca vuelve a crear una sesión después de purgar historial.
- Cada mutación exige `activationId`, `requestId` y `seq` creciente. El registro persistente conserva respuesta y firma durante 120 s; luego una secuencia antigua se rechaza sin repetir la acción. Las respuestas repetidas son instantáneas históricas: el cliente debe consultar `status` para la vista actual. `leave` terminal también es idempotente tras una reactivación.
- Compatibilidad exacta: región `beta-fixed`, modo `casual`, protocolo `1`, contenido `beta-1`, reglas `casual-1`. Se rechazan otras versiones antes de entrar en cola. Cada ticket persiste estas cinco dimensiones y el matcher vuelve a compararlas: un cambio de versión del coordinador no mezcla esperas persistidas de contenido anterior.
- Rango bilateral inicial de 100 trofeos, aumenta 100 cada 5 s, hasta 1000. Latencia inicial 80 ms, aumenta 40 cada 5 s, hasta 200 ms. Ambos jugadores deben aceptar la diferencia y el límite de latencia. La latencia es una señal declarada por el cliente, no una medida de confianza ni una prueba de ubicación. Tick local cada 250 ms y alarma DO cada 1 s amplían parejas entre jugadores que ya estaban esperando.
- Reserva atómica de exactamente dos tickets. Estado `preparing` durante 10 s; ambos `ready` con ticket y sala correctos son necesarios para `active`. Sin servidor de juego ni asignación Relay en este prototipo.
- Cancelación exige el ticket actual y, durante prepare, el ID de sala actual. Una cancelación antigua de cola no destruye una reserva y ninguna cancelación de búsqueda destruye una sala activa. `leave` sí abandona la sesión actual. Al romper una reserva, el compañero vuelve a cola con ticket nuevo y conserva la antigüedad: comandos atrasados no pueden afectar su próxima reserva.
- Activación caduca tras 60 s sin heartbeat; heartbeat renueva. La señal explícita de desconexión permite 15 s de reconexión. Repetir disconnect no amplía ese límite: sólo heartbeat recupera presencia. Sin esa señal, falta de heartbeat durante 10 s + 15 s cierra la sala. Una sala cerrada no revive; se requiere nueva búsqueda. Salida, timeout o caducidad no atribuyen victoria ni cambian economía.
- SQLite conserva activaciones, tickets, salas y operaciones para reinicio. No depende de memoria del proceso para recuperar prepare, idempotencia o límites de reconexión.

HTTP: solo `POST /v1/{challenge,activate,queue,status,cancel,ready,heartbeat,disconnect,leave}`, JSON hasta 4096 bytes y `Authorization: Bearer ...`. `client.mjs` muestra los payloads. `status` también usa POST para mantener un contrato simple y sin IDs en URLs. El servidor local no se puede enlazar a interfaces públicas, incluso con verificador personalizado. No contiene endpoint administrativo ni acceso a salas ajenas.

El cuerpo se limita por bytes antes de acumularlo completo; UTF-8 inválido se rechaza. `RequestLimiter` admite 120 peticiones/minuto por cuenta autenticada y conserva un máximo de 256 cuentas por instancia. Consume también solicitudes que posteriormente fallan en el coordinador. Se reinicia con la instancia: no es una cuota durable, ni defensa contra el gasto de autenticación previo al límite. Los IDs canónicos `__proto__`, `constructor` y `toString` se tratan como cuentas ordinarias sin heredar estados de objetos JavaScript.

El snapshot tiene un tope de crecimiento de 1 MiB: la transacción que lo supere revierte con `503 state_capacity_reached`. Status sin cambios y limpieza que reduzca el estado siguen disponibles. El contrato v2 descrito abajo purga historial expirado con fencing por nonce/secuencia y conserva activos. El tope sigue como última defensa: una ráfaga que lo alcance puede impedir nuevas operaciones hasta liberar espacio; no es una garantía de disponibilidad pública.

## Adaptador Cloudflare

`cloudflare-worker.mjs` contiene el encaminamiento fijo y `RegionCoordinator` con SQLite y alarmas; no hay credenciales, `wrangler.toml` ni despliegue. Requiere bindings `ROOMS` (Durable Object con SQLite) y `AUTH_SERVICE` (servicio privado que valida token real y devuelve `{id,trophies}` canónicos). Sin auth real responde 503; no acepta cabeceras de identidad públicas ni importa dobles locales.

Esta revisión verifica el adaptador con SQLite real y un emulador mínimo de `storage.sql`/`transactionSync`; alarmas de retención incluidas. El lote de auditoría anterior se probó con workerd local, pero el nuevo contrato de retención requiere repetir esa comprobación por raíz. Esto no acredita despliegue Cloudflare remoto. Interfaces: [SQLite Storage API](https://developers.cloudflare.com/durable-objects/api/sqlite-storage-api/) y [alarmas](https://developers.cloudflare.com/durable-objects/api/alarms/).

## Evidencia y límites

Auditoría 2026-11-26: `npm test` pasa 32/32 en Node 24.16.0. Baseline original: 21/21. Las 11 regresiones nuevas cubren IDs especiales, ambos ready, desconexión repetida, admisión, primitivas/resultados falsos, ausencia de UPDATE sin cambios, exportación/restauración, UTF-8/límite incremental, frecuencia y tope atómico del snapshot en ambos stores. La suite original cubre pertenencia, versiones, reservas atómicas, cancelación, idempotencia, ampliación bilateral, caducidad, rollback y reinicio. Usa relojes controlados y clientes HTTP locales.

`benchmark.mjs` produce un smoke de 2/10/25/50 clientes con SQLite en memoria. `soak.mjs` añade SQLite en archivo, tiempo real, peticiones duplicadas, heartbeat/status, desconexión/reconexión, reinicio del proceso HTTP/SQLite y salidas idempotentes. Mide CPU del proceso, RSS, bytes JSON y operaciones de la fila de estado. Las cohortes son secuenciales; RSS no equivale a memoria aislada de un Worker. Detalles medidos y bloqueos: [AUDIT-20261126.md](AUDIT-20261126.md).

Con workerd local y su Durable Object SQLite, dos clientes HTTP con identidades de ensayo llegaron a la misma sala activa. Para reproducir, preparar un directorio test-data vacío, ejecutar `workerd serve local-do.capnp` en esta carpeta y después `node test-local-do.mjs` desde otra terminal. La configuración escucha en loopback.

**No exponer públicamente este prototipo.** Faltan identidad real, cliente Unity, retención y presupuesto de cuota durable, transporte de eventos, RTT móvil y simulación autoritativa. El historial completo permanece sin purga en un snapshot JSON y el matcher es O(n²); el tope de 1 MiB sólo sustituye el crecimiento ilimitado por rechazo controlado. Los ticks/status sin cambios ya evitan reescribir esa fila. El gateway GET /releases/{canal}.json sigue siendo una lectura de RPC Supabase con URL/clave publicable; no hay despliegue ni cuenta configurados en este directorio.

## Retention contract v2 (experimental coordinator only)

This batch changes the prototype HTTP envelope; it does not change Unity combat
protocols or connect the prototype to the Authentication/Lobby/Relay route.
`challenge` is authenticated and takes `{}`. It returns
`{contract:'rooms-retention-2',nonce,expiresAt}` or `{contract,session}` when the
account already has a live search/match. Recover that session and its highwater;
do not create a second search. One outstanding challenge per account is reused
without extending expiry. Default lifetime is 30 seconds, maximum 100 pending
accounts. A challenge is random WebCrypto UUID, server issued and consumed by
`activate({requestId,nonce})` in the same transaction as session creation.

Every mutation after activation requires `{activationId,requestId,seq,...fields}`.
`seq` is a positive safe integer, exactly the session highwater + 1. Only a
successful committed command advances highwater. `status({activationId})` returns
`nextSequence` for recovery. Receipt signatures include the entire envelope:
identical retry returns its original response for 120 seconds; conflicting reuse
fails. A cached response may describe an earlier room state: obtain status after
recovery. A terminal leave receipt remains safe to retry after a new activation.
After its window it fails stale_activation. Other old-activation commands always
fail stale_activation. A purged receipt with old seq fails stale_sequence even
when the same activation has entered a new room: heartbeat/disconnect cannot
extend or clear the new reservation through replay.

Defaults are configurable: challengeMs=30000, operationWindowMs=120000,
historyMs=120000, maxOperations=64, maxChallenges=100. At maxOperations the server
returns 429 operation_window_full without consuming seq or evicting an unexpired
receipt. After receipts expire, the next original sequence can proceed. These
are defined retry windows, not permanent deduplication by arbitrary requestId.
Requests rejected by validation/capacity do not refresh windows. Time fields are
server derived; the client cannot submit timestamps. The host must maintain a
reliable server clock; no external time synchronization service is implemented.

Consumed activation records stay pinned while their session exists, then survive
120 seconds after retirement. Closed rooms and unreferenced tickets retain 120
seconds from closure/retirement. Active/waiting tickets, original queue ages,
active rooms and current activation highwater are preserved. Challenges expire
in 30 seconds. All history can drain once sessions end. An old activation nonce
can never create a session after its record is purged: the consumed nonce no
longer exists as an outstanding challenge. There is no permanent tombstone set
or Bloom filter. Metrics are compact aggregate counters, not event history.
The 1 MiB transactional snapshot guard is retained as last-resort admission
protection. Retention does not remove the need for auth/provider abuse quotas.

The old snapshot shape upgrades inside a successful transaction: old activation
strings and receipts without the v2 timestamp/envelope are discarded. Live
sessions/tickets are preserved; an authenticated challenge recovers the existing
session with nextSequence=1 if no legacy highwater exists. Legacy wire commands
without nonce/seq fail closed. They cannot create a session after history purges.
Take a backup before any eventual deployment and update all experimental clients
together; no hosted deployment is performed here.

RoomClient serializes mutations and status, caches the original requestId/seq
for recent retry envelopes (bounded 128 entries), and recovers nextSequence when
adopting a session. Ambiguous transport failure leaves its envelope available
for exact retry. Rejected result/unknown operations do not consume sequence;
a following leave uses the correct next sequence. Persist the exact envelope
when a retry might outlive the local cache or process: `retry(action,envelope)`
resends it unchanged. Do not reconstruct an old operation with a fresh sequence.
Reusing an arbitrary logical requestId after client-cache/server-window expiry
is a new command unless the original envelope is supplied.

Durable Object alarms continue while sessions, challenges or retained history
remain, then stop when all those maps drain. Node's existing timer performs the
same maintenance locally. Idle status/ticks with no state transition avoid SQL
UPDATE as before. Tests cover raw protocol rejection, rollback, legacy upgrade,
restarts, export/replay, challenge/sequence boundaries, 100 cycles with 24h server
clock advances, and a logical 50-client cadence. Controlled-clock tests are not
public throughput or Android measurements. Real auth, public hosting, authoritative
combat and quota verification remain separate prerequisites.
