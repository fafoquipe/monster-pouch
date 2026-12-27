# Publicación de contenido de la beta

La herramienta recibe el manifiesto del proceso autorizado de publicación, el inventario privado de hashes y tamaños del Build Layout de Unity y los ficheros de la revisión. La autenticación del manifiesto activo en el cliente depende de HTTPS y del control del publicador. El cliente verifica el SHA-256 del catálogo.

El adaptador proporciona tres operaciones. createIfAbsent crea cada objeto de forma inmutable. readPublic lee los bytes en la ruta visible para Unity. activate llama a eronya_activate_release con la revisión previa que observó el publicador. Un fallo en cualquier fase deja vigente la revisión anterior. El estado original de Addressables y los informes privados permanecen fuera del bucket.

La migración requiere los roles anon y authenticated y la tabla storage.objects de Supabase. El propietario de base aplica la migración una vez y concede el rol eronya_release_publisher exclusivamente a la identidad de publicación. Los clientes leen el manifiesto activo mediante eronya_current_release. La beta aloja objetos en eronya-content, con acceso público de lectura y escritura exclusiva del proceso servidor. Antes del despliegue, hay que probar la configuración del bucket y el rol real. El adaptador de ensayo permite probar la activación y su recuperación sin acceder a ninguna cuenta.

Con Node y las dependencias instaladas con npm ci, ejecutar npm test desde esta carpeta. Las pruebas crean su propia base de PostgreSQL temporal en PGlite.
