using Workerd = import "/workerd/workerd.capnp";
const config :Workerd.Config = (
  services = [
    (name = "queue", worker = (
      compatibilityDate = "2025-10-01",
      modules = [(name = "cloudflare-worker.mjs", esModule = embed "cloudflare-worker.mjs"),
                 (name = "release-gateway.mjs", esModule = embed "release-gateway.mjs"),
                 (name = "http-guards.mjs", esModule = embed "http-guards.mjs"),
                 (name = "coordinator.mjs", esModule = embed "coordinator.mjs")],
      durableObjectNamespaces = [(className = "RegionCoordinator", uniqueKey = "erenya-local-qa", enableSql = true)],
      durableObjectStorage = (localDisk = "sqlite"),
      bindings = [(name = "ROOMS", durableObjectNamespace = (className = "RegionCoordinator")),
                  (name = "AUTH_SERVICE", service = "fixture-auth")]
    )),
    (name = "sqlite", disk = (path = "test-data", writable = true)),
    (name = "fixture-auth", worker = (
      compatibilityDate = "2025-10-01",
      modules = [(name = "auth", esModule = embed "local-do-auth.mjs")]
    ))
  ],
  sockets = [(name = "local", address = "127.0.0.1:18762", http = (), service = "queue")]
);
