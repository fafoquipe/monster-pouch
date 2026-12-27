using System.Linq;
using MonsterPouch.Local;
using UnityEngine;

// Editor-only visual fixture; never changes the player's collection or scene assets.
public static class MonsterPouchBriefCaseReview
{
    public static string Preparation()
    {
        var ui = Object.FindFirstObjectByType<LocalGameUI>();
        if (ui == null || !Application.isPlaying) return "Enter Play Mode first.";
        ui.CloseModal();
        ui.Match.enabled = false;
        ui.Match.Menu();
        ui.Match.StartMatch("bugaloo", new[] { "stein", "atori", "dagata" }, 1905);
        ui.RenderPage();
        return "Visual fixture; offers=" + string.Join(",", ui.Match.Player.Offers.Select(o => o?.UnitId ?? "empty"));
    }
}
