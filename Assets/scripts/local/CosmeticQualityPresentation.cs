#if !ERONYA_BOT_BETA
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Display-only taxonomy. This never creates inventory, entitlements or prices.
    public enum CosmeticQuality { Common, Rare, Special, Collector }

    public static class CosmeticQualityPresentation
    {
        public static CosmeticQuality? ForSkin(string id)
        {
            switch(id)
            {
                case "bugrum-santa-claus":
                case "floru-christmas-tree":
                case "brol-decorated": return CosmeticQuality.Special;
                case "wudo-nutcracker":
                case "pombu-dragon": return CosmeticQuality.Collector;
                default: return null; // Original appearance and unknown IDs have no badge.
            }
        }

        public static string Name(CosmeticQuality quality,bool spanish)
        {
            switch(quality)
            {
                case CosmeticQuality.Common:return spanish?"Común":"Common";
                case CosmeticQuality.Rare:return spanish?"Rara":"Rare";
                case CosmeticQuality.Special:return spanish?"Especial":"Special";
                case CosmeticQuality.Collector:return spanish?"Coleccionista":"Collector";
                default:return "";
            }
        }

        public static Color32 Accent(CosmeticQuality quality)
        {
            switch(quality)
            {
                case CosmeticQuality.Common:return new Color32(45,131,76,255);
                case CosmeticQuality.Rare:return new Color32(43,108,192,255);
                case CosmeticQuality.Special:return new Color32(137,67,182,255);
                case CosmeticQuality.Collector:return new Color32(181,131,25,255);
                default:return new Color32(66,78,80,255);
            }
        }
    }

    public sealed partial class LocalGameUI
    {
        // A dedicated line below the name; no overlap with artwork, locks or equipped state.
        void DrawCosmeticQualityBadge(Transform parent,CosmeticQuality quality,Rect bounds,bool spanish)
        {
            Color accent=CosmeticQualityPresentation.Accent(quality);
            var badge=Panel(parent,"Cosmetic quality badge",bounds,Color.Lerp(Color.white,accent,.14f),false);
            Panel(badge,"Quality accent",new Rect(0,3,3,bounds.height-6),accent,false);
            var text=Label(badge,CosmeticQualityPresentation.Name(quality,spanish),
                new Rect(7,0,bounds.width-12,bounds.height),18,Color.Lerp(accent,Color.black,.46f),FontStyle.Bold,TextAnchor.MiddleCenter);
            text.name="Cosmetic quality label";
            text.resizeTextForBestFit=true;text.resizeTextMinSize=11;text.resizeTextMaxSize=18;
            text.fontStyle=FontStyle.Bold;
            text.horizontalOverflow=HorizontalWrapMode.Wrap;text.verticalOverflow=VerticalWrapMode.Truncate;
            text.supportRichText=false;text.raycastTarget=false;
        }
    }
}
#endif
