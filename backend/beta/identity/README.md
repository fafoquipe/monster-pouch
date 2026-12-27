# Beta public ID — local module, not deployed

A stable public handle such as `JL29LYYQ` identifies an account for display and
authorized exact resolution. It is **not a password, access token or login**.
Nothing in this module links a Google account, changes a Unity profile, or
connects Authentication/Lobby/Relay. No public endpoint is included.

The eight characters use `ABCDEFGHJKLMNPQRSTUVWXYZ23456789`: 32 symbols,
40 random bits, generated with WebCrypto. `0/O/1/I` are excluded; `L` is valid.
Input may be trimmed and converted from ASCII lowercase. Prefixes, Unicode
lookalikes and other lengths are rejected. Random collisions remain possible:
the database unique constraint and up to 16 fresh candidates resolve them.
At 50 assigned accounts, birthday collision probability before retries is about
`50*49/(2*2^40) = 1.11e-9`; this is not an authorization guarantee.

## Server contract

`PublicIdentityService` requires a store, `authenticate(request)` and
`trustedContext(request, principal)`. Authentication must verify the provider's
real token and derive a canonical namespaced key, e.g. `ugs:<verified subject>`.
Never return a key, trophy claim or context copied from unverified client fields.
The provider/account linking and recovery contract belongs to the identity host.

- `self(request)` authenticates and returns only `{publicId}`. The same internal
  account always retains the winning ID. There is no rotate/reassign endpoint.
- `publicView(request, exactId)` returns only `{publicId}` when the authenticated
  viewer has a current grant to that target in the server-derived context.
- `resolveForServer(...)` returns `{internalKey,publicId}` **for internal server
  code only**. Never serialize that return value to a client or log it publicly.
- Unknown ID, invalid ID, absent/expired/revoked grant and denied context produce
  identical `IdentityFault(404,'not_found')`. Authentication failure is 401.
- There is no list, prefix search or public account lookup API. The module does
  not promise identical response timing or protection from all side channels.

The trusted host creates grants only after verifying both participants and the
relationship (for example an actual room or accepted friendship), then calls
`store.grant(viewerKey,targetKey,contextId,expiresAt)`. Grants are directional,
last at most 24 hours, and do not prove identity by themselves. End/leave/revoke
of the verified relationship must call `revokeContext`; invoke `purgeExpired`
as part of the host's retention job. The handle remains stable after revocation.
Do not expose grant/revoke, candidate generation or raw store access to clients.

## Stores and migration

`SQLiteIdentityStore` uses Node >=24 `node:sqlite`, WAL, a 5 second busy timeout,
`BEGIN IMMEDIATE`, parameterized statements, unique constraints and immutable
mapping triggers. IDs persist across reopening the database; concurrent writers
serialize. The candidate injection argument is for deterministic collision tests
only. Snapshot/backup, grant retention scheduling and distributed quota enforcement
remain host responsibilities; mappings intentionally are not deleted by this API.

`migration.sql` is an **unapplied PostgreSQL proposal**, run once by an authorized
database owner after reviewing the chosen backend. It expects existing `anon`,
`authenticated` and `service_role` roles. `eronya_identity` is a private schema:
never add it to exposed PostgREST schemas or place its functions in `public`.
Anonymous/authenticated clients get no schema/table/function permissions. Both
tables enable RLS with no client policies. The application `service_role` gets
only schema usage and the selected private functions; no direct table grants.
`SECURITY DEFINER` functions have an empty search path and fully qualified names.
The owner of those functions/tables is trusted; keep that role and service
credentials exclusively on the server. Administrative DDL bypass is out of scope.

Private SQL functions: `ensure_public_id`, `grant_context`, `lookup_granted`,
`revoke_context`, `purge_expired_grants`. The SQL allocator takes a server CSPRNG
candidate and returns the existing ID for the same account. A unique public-ID
collision raises SQLSTATE `23505`; the server adapter must retry at most 16 times
with new CSPRNG candidates. There is no production PostgreSQL connection adapter
in this batch; SQL functions and their permissions were tested locally only.
Service store methods may return values or promises. An adapter must preserve
transactionality and the same error/authorization contract.

## Local verification

Run `npm test` with Node >=24 and the pinned development-only PGlite 0.5.15
available. Tests do not access a network or deploy a database. For offline review,
set `ERONYA_PGLITE_MODULE` to an existing absolute `@electric-sql/pglite/dist/index.js`
path, then run `node --test test.mjs permissions.test.mjs`. No package download is
performed by the tests. PGlite is not imported by the runtime module.

Tests cover actual worker-thread SQLite races through two database connections,
same/different accounts, deterministic collision exhaustion/retry, restart,
mapping immutability, namespaces, injection, impersonation, exact-only resolution,
unknown/denied 404, grants, expiry/revocation, rate limits and bounded limiter memory.
PGlite executes the real migration and checks SQL permissions, RLS even after an
accidental table grant, immutable mapping, private resolution and expiry/revoke.

Limits: 60 authenticated service calls per account per instance window
of 60 seconds, maximum 1024 tracked accounts per instance, 16 allocation attempts,
128 ASCII characters per context, 193 maximum internal-key characters, 24-hour
maximum grant. The limiter is an in-memory fixed window starting at the first
call; process restart clears it. Authentication happens before that limiter:
the host still needs pre-auth abuse controls and durable/provider quotas.
No daily quota/cost, public throughput, multi-region coordinator, Android or Unity
behavior was measured. Local constraints do not certify a beta of 50 public users.
