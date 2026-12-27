using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        sealed class GroveClock
        {
            public RectTransform Root, Hand;
            public CombatBadgeRing Dial;
            public Text Seconds;
            public int LastSecond = -1;

            public void Hide()
            {
                if (Root != null && Root.gameObject.activeSelf) Root.gameObject.SetActive(false);
            }

            public void Show(float remaining, float interval)
            {
                if (!Root.gameObject.activeSelf) Root.gameObject.SetActive(true);
                float fraction = interval > 0 ? Mathf.Clamp01(remaining / interval) : 0;
                Dial.Set(new Color32(87, 189, 131, 255), fraction, counterStyle: true);
                Hand.localRotation = Quaternion.Euler(0, 0, -360 * (1 - fraction));
                int seconds = Mathf.CeilToInt(remaining - .00001f);
                if (seconds == LastSecond) return;
                Seconds.text = seconds.ToString();
                LastSecond = seconds;
            }
        }

        sealed class GroveReadout
        {
            public GroveClock Clock;
            public CombatSimulation Simulation;
            public BattleUnit Actor;
            public int Version;
            public float TickTime, Remaining, Interval;
            public bool Visible;

            public void Clear()
            {
                Clock?.Hide();
                Simulation = null;
                Actor = null;
            }

            public void Sample(CombatSimulation sim, BattleUnit actor)
            {
                if (Simulation == sim && Actor == actor && Version == actor.CombatResetVersion && TickTime == sim.Elapsed)
                    return;
                Simulation = sim;
                Actor = actor;
                Version = actor.CombatResetVersion;
                TickTime = sim.Elapsed;
                Remaining = Interval = 0;
                Visible = sim.DidBrolGroveGrowThisTick(actor) ||
                    sim.TryGetBrolGrowthCountdown(actor, out Remaining, out Interval);
            }
        }

        readonly GroveReadout localGrove = new GroveReadout(), rivalGrove = new GroveReadout();
        GroveClock inspectedGroveClock;
        OwnedUnit inspectedGroveOwner;

        GroveClock CreateGroveClock(RectTransform parent, Rect bounds, TrickDefinition trick = null)
        {
            var plate = HudPlate(parent, "Brol grove ability clock", bounds, new Color32(22, 47, 47, 244), 9);
            float x = trick == null ? 2 : 35;
            if (trick != null) AbilityIllustration(plate, trick, "arboreo", new Rect(1, 1, 33, 33));
            float y = (bounds.height - 19) / 2;
            var dial = Panel(plate, "Clock face", new Rect(x, y, 19, 19), Color.clear, false);
            var ring = dial.gameObject.AddComponent<CombatBadgeRing>();
            ring.raycastTarget = false;
            HudPlate(dial, "Hour hand", new Rect(5, 9, 5, 1.8f), Color.white, 1);
            var hand = HudPlate(dial, "Minute hand", new Rect(9, 3, 1.8f, 7), Color.white, 1);
            hand.pivot = new Vector2(.5f, 0);
            hand.anchoredPosition = new Vector2(9.5f, -9.5f);
            var seconds = Label(plate, "", new Rect(x + 20, 0, bounds.width - x - 20, bounds.height),
                17, Color.white, FontStyle.Bold);
            seconds.name = "Seconds";
            seconds.raycastTarget = false;
            seconds.resizeTextForBestFit = true;
            seconds.resizeTextMinSize = 10;
            seconds.resizeTextMaxSize = 17;
            plate.gameObject.SetActive(false);
            return new GroveClock { Root = plate, Dial = ring, Hand = hand, Seconds = seconds };
        }

        void BindBrolInspectionClock(OwnedUnit owned, RectTransform tile)
        {
            inspectedGroveOwner = owned;
            // The badge occupies the earned-check area. The ability illustration stays visible.
            inspectedGroveClock = CreateGroveClock(tile, new Rect(184, 26, 47, 24));
        }

        void UpdateBrolGroveClocks()
        {
            var sim = Match.Phase == MatchPhase.Combat ? Match.Simulation : null;
            if (inspectedGroveClock != null && inspectedGroveClock.Root == null)
            {
                inspectedGroveClock = null;
                inspectedGroveOwner = null;
            }
            // Preparation only exposes the local loadout. The public combat rosters
            // supply the two Brol owners even after their board silhouettes disappear.
            if (sim == null || sim.Finished)
            {
                localGrove.Clear();
                rivalGrove.Clear();
                inspectedGroveClock?.Hide();
                return;
            }

            if (localGrove.Simulation != null && localGrove.Simulation != sim) localGrove.Clear();
            if (rivalGrove.Simulation != null && rivalGrove.Simulation != sim) rivalGrove.Clear();

            RefreshBrolSide(Match.Player, playerRoundHud, sim, localGrove);
            RefreshBrolSide(Match.Bot, enemyRoundHud, sim, rivalGrove);
        }

        void RefreshBrolSide(PouchState side, RectTransform anchor, CombatSimulation sim, GroveReadout readout)
        {
            OwnedUnit owner = null;
            bool visible = false;
            if (side != null && side.Owned.TryGetValue("arboreo", out owner) &&
                Match.Actors.TryGetValue(owner, out BattleUnit actor) && actor != null && !actor.IsAlive && !actor.IsCombatSummon)
            {
                // Zero belongs exclusively to a committed periodic planting.
                readout.Sample(sim, actor);
                visible = readout.Visible;
            }

            bool sheet = owner != null && inspected == owner && inspectedGroveOwner == owner &&
                modal != null && inspectedGroveClock?.Root != null && inspectedGroveClock.Root.IsChildOf(modal);
            if (sheet)
            {
                if (visible) inspectedGroveClock.Show(readout.Remaining, readout.Interval);
                else inspectedGroveClock.Hide();
            }
            if (!visible || sheet || anchor == null)
            {
                readout.Clock?.Hide();
                return;
            }

            if (readout.Clock?.Root != null && readout.Clock.Root.parent != anchor)
            {
                readout.Clock.Hide();
                Destroy(readout.Clock.Root.gameObject);
                readout.Clock = null;
            }
            if (readout.Clock == null || readout.Clock.Root == null)
                readout.Clock = CreateGroveClock(anchor, new Rect(204, 15, 79, 35), owner.Definition.Tricks[2]);
            readout.Clock.Show(readout.Remaining, readout.Interval);
        }
    }
}
