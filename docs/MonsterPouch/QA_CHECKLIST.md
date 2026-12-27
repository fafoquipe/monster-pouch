# Verificación de Monsters of Eronya

Registra cada ejecución con fecha, revisión local, variante, filtro, plataforma y ruta de resultados. Cuenta una sola vez cada caso. Separa los fallos, los casos omitidos y los pendientes de ejecución. Conserva los XML y las capturas de la revisión vigente fuera de `Assets`.

## Editor y datos

- [ ] Comprueba la escena activa, los pares de archivos y `.meta`, los GUID y los recursos de carga dinámica con la [guía de mantenimiento](../Organizacion-y-mantenimiento.md).
- [ ] Abre un perfil nuevo de prueba y uno migrado. Comprueba tutorial, equipo inicial, bienvenida única y persistencia tras el reinicio. Verifica que las recompensas y los recibos no se dupliquen.
- [ ] Contrasta [fichas](CHARACTER_NAMES.md), identificadores, nombres, costes y textos en los dos idiomas. Revisa personajes bloqueados y desbloqueados.
- [ ] Ejecuta EditMode sobre rutas, ocupación, reservas, prioridades, desempates y selección de objetivos. Comprueba que coincidan los resultados al variar el orden de entrada.
- [ ] Revisa los básicos, el súper, las pasivas y los tres Tricks de cada ficha afectada. Comprueba energía, daño, duración, estados, limpieza, invocaciones y fin de ronda.
- [ ] Verifica las migraciones de copas y naciones, las recompensas del camino de trofeos, los costes de mejoras, los estuches y el regalo diario en perfiles de prueba. Usa el [entorno local de máquinas](QA_MACHINE_SANDBOX.md).

## Interfaz y partida

- [ ] En PlayMode recorre el lobby, el selector, el encabezado, el maletín, la colección, las fichas, el banco y el tablero. Comprueba entradas táctiles, navegación y vuelta al lobby.
- [ ] Prueba preparación, recolocación, combate, transiciones y desenlace. Revisa las animaciones en ocho direcciones, barras, sombras, medallones, efectos y sonido.
- [ ] Comprueba en pantalla de teléfono y de escritorio que el texto, los indicadores y los trofeos se vean completos. Guarda capturas identificadas por resolución y variante.

## Antes de distribuir

- [ ] Valida identidad, configuración y compatibilidad del protocolo entre dos clientes de prueba. Revisa emparejamiento, revelación simultánea, desconexión, reconexión y concesión única del resultado.
- [ ] Verifica en Android físico una instalación limpia y una actualización sobre un perfil de prueba. Registra tamaño del paquete, rendimiento y consumo de memoria en el dispositivo utilizado.
- [ ] Contrasta los [criterios de entrega](RELEASE_READINESS.md) y las [aprobaciones pendientes](PENDING_APPROVAL.md). Una comprobación local solo acredita la variante y los casos ejecutados.
