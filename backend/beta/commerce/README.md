# Compras Google Play y mapas — preparado, sin despliegue

Node >=24, cero dependencias npm. `npm test` usa SQLite real y Google simulado;
no compra, llama cuentas Google ni despliega. Package fijo `monsters_of_eronya.moe`;
DEV queda fuera. Unity IAP conserva sus precios localizados y el servidor valida
recibos con el catálogo SaturnProducts.json existente. Productos y precios base:
40/110/240/520 Saturnkens = USD 1.49/2.49/4.49/7.99.

## Condiciones para habilitar

`purchasesEnabled = enabled === true && authoritativeSpendingReady === true &&
principal.commerceLinked === true`. Flags false por defecto. Un precio de IAP o
una cuenta de comerciante aprobada no activan el cobro. Faltan host HTTPS con disco
persistente, identidad real vinculada recuperable, credenciales Play servidor,
jobs supervisados, catálogo Console y prueba completa Android. El módulo proporciona
ahora gasto/entrega de DOS MAPAS; máquinas, estuches y recursos siguen fuera del gasto
pagado y no se habilitan por esta entrega.

`paidSaturnkens` nunca se copia, importa ni suma a FreeBalance, PlayerPrefs o al
perfil local. El saldo gratis y sus compras existentes se conservan por separado.
El teléfono recibe solamente una proyección temporal del inventario pagado.

## Host y autenticación

```js
const commerce = createCommerceModule({
  databasePath: '/private-persistent-volume/commerce.sqlite',
  encryptionKey: serverSecretBuffer32Bytes,
  authenticate: verifyIdentityAndRecoverableLink,
  accessTokenProvider: mintServerGoogleOAuth,
  enabled: false, authoritativeSpendingReady: false
});
// HTTPS router: await commerce.handle(webRequest); null = ruta ajena.
// Servidor, nunca RPC del móvil:
await commerce.service.retryFulfillment();
await commerce.service.reconcilePurchases({ after: persistedCursor });
```

`authenticate(request)` DEBE verificar firma, algoritmo, issuer, audience, expiración
y revocación; devuelve `{verified:true, issuer, subject, commerceLinked:true}`.
issuer/subject son canónicos y estables. `commerceLinked:true` se añade únicamente
tras verificar en servidor el vínculo recuperable de la misma cuenta (por ejemplo,
identidad UGS vinculada con Google Play Games). No aceptar ese booleano del móvil,
correo/publicId/nombre, claims sin verificar ni preferencia local. Una cuenta
anónima puede consultar wallet pero no comprar, gastar ni leer inventario pagado.
El chequeo GetPlayerInfoAsync/GetGooglePlayGamesId del cliente es una guarda UX;
no sustituye esta autoridad. Este módulo no incluye aún ese adaptador real.

`accessTokenProvider({scope})` proporciona OAuth servidor androidpublisher con
acceso mínimo al package. Secretos y clave AES fuera del repositorio/APK/logs.
El proveedor debe limitar su tiempo de respuesta. SQLite necesita disco durable;
no se despliega sin cambios en Workers/Durable Objects. HTTPS, timeout total,
protección distribuida por IP/cuenta y backups son responsabilidad del host.
El router limita 60 llamadas/minuto/cuenta/instancia, 1024 cuentas en memoria;
reiniciar borra ese límite. No hay CORS permisivo. No exponer ledger/service/jobs.

## HTTP v1

Todas las rutas requieren Bearer token verificable. JSON `no-store`; sin queries.
POST sólo `application/json`, límite 8192 bytes. Errores no exponen tokens/SQL/Google.

`GET /v1/commerce/wallet`:
```json
{"paidSaturnkens":40,"obfuscatedAccountId":"sha256-hex-minuscula-64","purchasesEnabled":false}
```
Binding: SHA256 UTF8 `moe.google-play.account.v1\0<issuer>\0<subject>` con bytes
NUL y sin salto final. Obtenerlo antes de Billing, pasarlo a SetObfuscatedAccountId.
Cambiar de cuenta no permite verificar el recibo de la anterior.

`POST /v1/commerce/google-play/verify`, body exacto:
```json
{"packageName":"monsters_of_eronya.moe","productId":"moe.saturn.40","purchaseToken":"token-play"}
```
Respuesta CREDITED/PENDING/CANCELED; `fulfillment` CONSUMED/RETRY_PENDING/NONE;
`purchaseId` hash SHA256 del token, `creditedSaturnkens` cero en repetición y
`paidSaturnkens` saldo actual. PENDING/CANCELED nunca premian. Servidor registra el
crédito FULL synchronous antes de consumir en Play. Unity NO consume/ConfirmPurchase
por segunda vez. RETRY_PENDING conserva estado pendiente y se reintenta sin crédito
doble. Ya consumido sin ledger da409 para revisión, nunca crédito automático.
Sólo cantidad1, sin rental/preorder; testPurchase sólo con allowTestPurchases true.

`GET /v1/commerce/inventory` requiere cuenta vinculada:
```json
{"paidSaturnkens":20,"debtSaturnkens":0,"spendingLocked":false,"entitlements":[{"id":"map:lounge","active":true}]}
```

`POST /v1/commerce/spend` requiere cuenta vinculada y ambos flags:
```json
{"requestId":"32-characters-random-guid","offerId":"map.lounge"}
```
Únicas ofertas: `map.lounge` y `map.casino-night`, 20 Saturnkens cada una, conforme
GuestPremiumMaps.Price. El precio, tipo de entrega y entitlement se deciden sólo en
servidor. No se aceptan precio/cantidad/saldo/jugador ni regalos arbitrarios.
requestId: 16–100 caracteres `[a-zA-Z0-9_-]`; reutilizarlo para el mismo intento.
```json
{"status":"COMMITTED","requestId":"32-characters-random-guid","offerId":"map.lounge","debitedSaturnkens":20,"entitlementId":"map:lounge","paidSaturnkens":20,"debtSaturnkens":0,"spendingLocked":false,"entitlements":[{"id":"map:lounge","active":true}]}
```
Status COMMITTED, ALREADY_APPLIED (mismo requestId) o ALREADY_OWNED (mapa ya comprado).
ALREADY_APPLIED devuelve el importe ORIGINAL del recibo para poder recuperarlo;
NO implica un segundo débito. ALREADY_OWNED registra recibo de importe0. Cada mapa
es único por cuenta y cada requestId está aislado por cuenta. Misma ID/oferta
repite; misma ID/otra oferta409spend_conflict. Perder respuesta, reinstalar o
reiniciar no duplica mapas ni gastos aunque se pierda el requestId local.

Errores nuevos:400invalid_spend,403linked_account_required,
409spend_conflict/insufficient_funds/wallet_debt. Conserva400invalid_receipt,
401unauthorized,405invalid_method,409receipt_conflict/already_consumed_without_ledger,
413receipt_too_large,415json_required,422errores de Play,429rate_limited,
503purchases_disabled/play_unavailable/commerce_unavailable/busy. No convertir
409/422 en éxito. Reintentar fallos transitorios con backoff y el mismo requestId.

## Durabilidad y reembolsos

SQLite WAL, synchronous FULL, BEGIN IMMEDIATE, parámetros, restricciones únicas.
La migración añade `wallets.debt`, `spend_orders` y `entitlements`; conserva wallets,
entries y purchases existentes. Débito+recibo+entitlement se escriben en UN commit.
Error durante entrega revierte todo; dos escritores compitiendo por el último
saldo no pueden sobregastarlo. Se registra oferta/importe histórico en spend_orders.
No borres ni restaures una DB antigua que pierda recibos/deduplicación/deuda.

Reconciliación oficial CANCELLED o refundableQuantity0 revierte crédito una vez.
Si ya se gastó, el saldo permanece no negativo y el déficit se guarda como deuda.
Mientras haya deuda: nuevos gastos bloqueados y TODOS los mapas pagados de esa
cuenta se proyectan inactive. Nuevos créditos pagan primero la deuda; al cubrirla,
los mapas vuelven a estar activos. No se toca propiedad gratis local; no se borran
recibos ni se acepta un reembolso enviado por móvil. Esta compensación es explícita
para mapas, no suficiente todavía para consumibles o personajes.

Tokens cifrados AES256GCM, IV aleatorio, hash como AAD. Conservar clave servidor y
backups DB/WAL/SHM protegidos; perder clave impide reintentos/reconciliación. No
rotar sin migración y prueba de descifrado. Jobs retryFulfillment (lease30s) al
arrancar y al menos cada30s; reconciliar todas las páginas, cursor persistido sólo
tras éxito. Alertar antes del plazo de reconocimiento Play. Implementar y probar
Voided Purchases paginado y/o RTDN con emisor Pub/Sub verificado antes de publicar.
Estos jobs no han sido desplegados ni medidos.

## Cliente y límites de esta entrega

GooglePlayShopService exige vínculo Google y vinculación del recibo; usa identidad
UGS actual y rechaza resultados si cambió la cuenta. Inventory sólo vive en memoria,
ligado a cuenta, expira60s; ningún claim local aumenta saldo pagado. Galería conserva un solo botón de precio20: usa primero el saldo ganado
si alcanza; en otro caso puede pagar únicamente con saldo pagado suficiente vía
spend servidor. No combina ambos saldos. Un fallo ambiguo conserva el mismo requestId y borra vista de saldo
pagado hasta actualizar. Cambio de cuenta limpia la proyección. No hay mapas pagados
sin conexión tras expirar la vista ni una migración de compras locales a pagadas.

La propiedad remota puede mostrarse hasta60s tras reembolso antes del siguiente
refresh; son cosméticos. El cliente renderiza y puede ser modificado: el servidor
online debe comprobar pertenencia del mapa seleccionado al aceptar una partida
antes de considerar esa selección autoritativa. No se incluye aquí ese contrato
online. El vínculo real, callback nativo de Billing, calidad visual del botón,
cuenta Play distinta y compra/reembolso Android siguen pendientes de QA real.

## Fuentes primarias del contrato heredado

- https://developers.google.com/android-publisher/api-ref/rest/v3/purchases.productsv2/getproductpurchasev2
- https://developers.google.com/android-publisher/api-ref/rest/v3/purchases.productsv2
- https://developers.google.com/android-publisher/api-ref/rest/v3/purchases.products/consume
- https://developer.android.com/google/play/billing/security
- https://developers.google.com/android-publisher/api-ref/rest/v3/purchases.voidedpurchases/list
- https://nodejs.org/api/sqlite.html
