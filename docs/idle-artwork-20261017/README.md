# Idles de pantallas — 17/10/2026

Se incorporaron poses de reposo propias de Suki, Rosie y Pokrak para Brief, colección y las miniaturas del equipo. Mantienen la escala de píxel de los otros Whelps: 64 píxeles de altura visible, margen transparente y filtro Point.

Los cinco Monsters (Anuik, Bugaloo, Popow, Sepora y Tauris) tienen ilustraciones con píxeles más finos exclusivamente en la pantalla principal con el botón BATALLA. Las cinco referencias nuevas del usuario se adaptaron a las identidades actuales: Anuik amarillo con corazón y alas blancas; Bugaloo azul y sonriente con luna; Popow boxeador rojo compacto; Sepora magenta con ojos amarillos; Tauris azul claro con brazos cruzados.

El Brief y las fichas de los Monsters conservan sus sprites anteriores. El arte de combate permanece separado. La pausa global de animaciones de lobby sigue vigente: este cambio añade dibujos de reposo sin reactivar animaciones.

## Archivos guardados

- [Whelps: sprites nativos](../../Assets/resources/MonsterPouch/UI/NewWhelpIdles/): `suki.png`, `rosie.png`, `pokrak.png`.
- [Originales y referencias](../../ArtArchive/IdleArtwork-20261017/): fuentes de los tres Whelps y las cinco referencias proporcionadas por el usuario.
- [Prompts finales](prompts.json): generación con la herramienta integrada **ImageGen**, sin CLI.
- `Assets/Editor/MonsterPouchIdleArtwork.cs`: importación reproducible con `Apply`. Los instaladores de los tres Whelps preservan su idle de interfaz al volver a importar el combate.

`LobbyArtworkContext.BattleHome` se pasa explícitamente desde `RenderHomeRoom`. El gráfico usa un catálogo independiente, sin modificar la caché ni las referencias del Brief. Los idles detallados no activan secuencias antiguas de menor resolución.

## Revisión

Comprueba el reposo en el lobby, la navegación al maletín y la separación entre las texturas de cada pantalla. Revisa los recursos en el [catálogo actual](../MonsterPouch/CHARACTER_NAMES.md).
