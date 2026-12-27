# Anuik de la referencia del usuario — 12 de septiembre de 2026

El Anuik amarillo con camiseta azul y corazón blanco reemplaza el diseño anterior en el menú y en todas sus animaciones. La imagen proporcionada por el usuario es la referencia principal y se conserva intacta dentro del proyecto.

## Entrega visual

- Retrato transparente con orejas grandes, ojos cerrados, cara sin boca y borde blanco.
- 60 poses de reposo, movimiento, lanzamiento y caída, en cinco vistas dibujadas y tres reflejadas.
- 25 poses de resurrección, con postura de cabeza y escala calibrada respecto a las demás animaciones.
- Filtrado Point, fondos transparentes y pivotes al suelo para mantener el anclaje al tablero.
- El corazón del pecho permanece en el dibujo; los proyectiles se animan desde el sistema de efectos existente.

La habilidad conserva el retorno una vez por combate con el 50 % de la vida. Esta revisión modifica el arte de Anuik y sus referencias en UnitArt; no modifica las estadísticas, el combate, el Brief ni los otros personajes. Tauris conserva su diseño anterior hasta recibir la nueva referencia anunciada por el usuario.

## Fuentes y reproducción

[Referencia, rutas de assets y prompts exactos](anuik-user-design.md). [Prompt de la resurrección](anuik-approved-revival-art.md). [Medidas de importación](anuik-user-import-report.md).

La importación exclusiva se ejecuta mediante `MonsterPouchAnuikUserArtSetup.Setup()` desde el Editor existente. La fuente principal v2 corrige las partículas que unían dos columnas de v1. El análisis de la cuadrícula confirma 12 columnas y 5 filas, 60 celdas no vacías, ningún corte sobre píxeles visibles y margen mínimo de 9 píxeles. Las fuentes se conservan separadas de sus derivados RGBA.
