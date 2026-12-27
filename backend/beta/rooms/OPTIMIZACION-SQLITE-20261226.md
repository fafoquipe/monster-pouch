# Reutilización de SQL preparado en SQLite local

Fecha: 2026-12-26. Base viva: `feature/rework-personajes-areas`.
`backend/beta/` ya estaba sin seguimiento al comenzar; se conservó su contenido.

## Cambio

`persistent-match-sqlite.mjs` reutiliza hasta 128 sentencias preparadas por
conexión. La clave es el texto SQL, con expulsión de la más antigua al alcanzar
el límite. Cada ejecución recibe parámetros nuevos y obtiene filas nuevas;
no se almacenan respuestas, identidades ni datos de partidas en esta caché.
Continúan las mismas consultas, transacciones `BEGIN IMMEDIATE`, políticas de
presupuesto, persistencia y rollback. El adaptador Durable Object no cambia.

`sqlite-statement-cache.test.mjs` añade cuatro pruebas y una comparación local
con el driver previo sin caché. `package.json` incorpora la regresión a `npm test`.

## Evidencia ejecutada

Node v24.16.0. Comando desde esta carpeta:

```powershell
node --test --test-concurrency=1 sqlite-statement-cache.test.mjs persistent-match.test.mjs round-introduction.test.mjs persistent-match-store-efficiency.test.mjs
```

Resultado: **84/84 correctas**, cero fallos, 10.068 segundos. Ejecución
secuencial sin servidor ni conexiones de red; las pruebas HTTP/WSS ejecutan
handlers con objetos Request y dobles locales.

Cobertura: parámetros y JSON actualizados, consultas ausentes, rollback,
reutilización tras error SQLite, cambios visibles desde otra conexión,
cierre/reapertura, expulsión de sentencias y límite de caché. Las regresiones
existentes cubrieron migración, reconexión, idempotencia, reservas simultáneas,
premios únicos, límites de escritura, autenticación/pertenencia y rondas.

Comparación de 2.000 iteraciones sobre SQLite en memoria, mismas consultas y
estado final, después de preparar el caso habitual:

| Medida | Driver anterior | Con caché |
| --- | ---: | ---: |
| Preparaciones SQL durante el bucle | 8.062 | 0 |
| Filas modificadas, incluido presupuesto | 2.031 | 2.031 |
| Tiempo local | 447,258 ms | 159,486 ms |
| CPU del proceso | 469 ms | 172 ms |

Los tiempos son una observación local con otros trabajos en el equipo, no una
garantía de rendimiento. La reducción de compilaciones no reduce solicitudes,
lecturas ni escrituras SQL facturables; evita trabajo de preparación en Node.
No se midió memoria aislada, Android ni capacidad pública.

## Copias y límites

Copias previas de ambos archivos existentes en
`W/optimizacion-20261226/antes/backend/beta/rooms/`:

- `persistent-match-sqlite.mjs`: SHA256 `3158BAFCBB0943DD3A4F50690B3561FAC7EF7840AA57A491FE3A915FC5046F50`.
- `package.json`: SHA256 `F5FBFAD54893441BA9CBA7E0413BB02E5DD1A9B3062F580691E674928726FE50`.

Los hashes de origen y copia coincidieron antes de editar. Prueba y documento
son archivos nuevos. No se ejecutó `npm test` completo porque incluye
servidores locales y el ticket excluye servidores/red. No hubo despliegue,
cambio de dependencias, Unity ni modificación de protocolos o esquemas.

Riesgo residual: cada conexión retiene hasta 128 objetos de sentencia; se
liberan con la conexión y la recolección de objetos. El diseño síncrono usa
`all`/`run`, sin iteradores abiertos compartidos. Una futura extensión con
iteración o ejecución reentrante debe revisar la reutilización de sentencias.
