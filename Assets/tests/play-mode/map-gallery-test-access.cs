using System.Linq;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine.UI;

// Compatibility helper for tests whose real Use control now lives inside a minificha.
internal static class MapGalleryTestAccess
{
    internal static Button Choice(LocalGameUI ui,TableStyle style)=>ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Skin "+CardTableTheme.MapId(style));
    internal static Button Inspect(LocalGameUI ui,TableStyle style)
    {
        Choice(ui,style).onClick.Invoke();
        return ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="use-style-"+style);
    }
}