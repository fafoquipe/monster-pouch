using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Status;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed class UnitStatusBadges : MonoBehaviour
    {
        // Identity is structural; presentation names are made only when a badge is bound.
        readonly struct BadgeKey : IEquatable<BadgeKey>
        {
            public readonly bool Passive;
            public readonly string Id;
            public BadgeKey(bool passive, string id) { Passive = passive; Id = id ?? ""; }
            public bool Equals(BadgeKey other) => Passive == other.Passive && string.Equals(Id, other.Id, StringComparison.Ordinal);
            public override bool Equals(object other) => other is BadgeKey value && Equals(value);
            public override int GetHashCode() => unchecked(StringComparer.Ordinal.GetHashCode(Id ?? "") * 397 ^ (Passive ? 1 : 0));
            public override string ToString() => (Passive ? "passive-" : "status-") + Id;
        }
        sealed class Badge
        {
            public RectTransform Root;
            public CombatBadgeRing Ring;
            public Image Icon;
            public Text Number;
            public float Duration, PreviousRemaining;
            public int PreviousRemainingCount = int.MinValue, PreviousActivations = -1, PreviousEvery;
            public float ActivationUntil, LastClock;
            public bool ShowingActivation;
            int formattedStacks;
            string stackText;
            public string StackText(int stacks)
            {
                if (stackText == null || formattedStacks != stacks)
                {
                    formattedStacks = stacks;
                    stackText = stacks.ToString();
                }
                return stackText;
            }
        }
        readonly List<ActiveStatus> states = new List<ActiveStatus>(24);
        readonly List<ActorEffectBadge> actorEffects = new List<ActorEffectBadge>(24);
        readonly List<PassiveProgress> passives = new List<PassiveProgress>(2);
        readonly Dictionary<BadgeKey, Badge> badges = new Dictionary<BadgeKey, Badge>();
        readonly HashSet<BadgeKey> visible = new HashSet<BadgeKey>();
        readonly Stack<Badge> pool = new Stack<Badge>();
        readonly List<BadgeKey> expired = new List<BadgeKey>();
        CombatSimulation previousSimulation;
        BattleUnit previousUnit;
        int previousResetVersion = int.MinValue;
        static readonly Comparison<ActiveStatus> Compare = (a, b) =>
        { int priority = Priority(b.Id).CompareTo(Priority(a.Id)); return priority != 0 ? priority : string.CompareOrdinal(a.Id, b.Id); };
        public const float BadgeSize = 21, SymbolSize = 18, ActivationNoticeSeconds = .45f;
        public int VisibleCount => badges.Count;

        public void Refresh(CombatSimulation simulation, BattleUnit unit)
        {
            if (simulation == null || unit == null) { Clear(); return; }
            bool changed=simulation!=previousSimulation||unit!=previousUnit||previousResetVersion!=unit.CombatResetVersion;
            if(changed){Clear();previousSimulation=simulation;previousUnit=unit;previousResetVersion=unit.CombatResetVersion;}
            if(simulation.Finished||(!unit.IsAlive&&!unit.IsReviving)){Clear();return;}
            simulation.CollectActorEffectBadges(unit,actorEffects);
            simulation.CollectPassiveProgress(unit,passives);
            CombatStatusSnapshot? winds = null;
            if (unit.BaseStats.DefinitionId == "alveyr" && unit.isActiveAndEnabled && unit.CurrentCell != null &&
                simulation.TryCaptureAireolaWinds(unit, out var status) && status.UnitResetVersion == unit.CombatResetVersion)
            {
                // The reduction slot can expire or be replaced before concentrated reflection ends.
                winds = status;
                if (!actorEffects.Exists(item => item.Effect == RuleEffectId.ReflectConcentrated))
                    actorEffects.Add(new ActorEffectBadge(RuleEffectId.ReflectConcentrated, status.RemainingSeconds));
            }
            PresentActorEffects(actorEffects, passives, simulation.Elapsed, winds);
        }

        static readonly string WindsStatus = RuleEffectSymbolCatalog.StatusId(RuleEffectId.ReflectConcentrated);

        public void PresentEffects(IReadOnlyList<ActorEffectBadge> active,IReadOnlyList<PassiveProgress> progress,float clock)
            => PresentActorEffects(active, progress, clock, null);

        void PresentActorEffects(IReadOnlyList<ActorEffectBadge> active, IReadOnlyList<PassiveProgress> progress,
            float clock, CombatStatusSnapshot? winds)
        {
            states.Clear();for(int i=0;i<active.Count;i++)states.Add(new ActiveStatus(active[i].Id,active[i].RemainingSeconds));
            // Bind the cropped icon and count once, in the original effect order.
            // The sorted pass still owns placement and every timer update.
            PresentMerged(states,progress,null,clock,winds,actorEffectsFollow:true);
            for(int i=0;i<active.Count;i++)
            {
                var state=active[i];
                if(!badges.TryGetValue(new BadgeKey(false,Canonical(state.Id)),out var badge))continue;
                badge.Icon.sprite=RuleEffectHudIcons.Small(state.Effect);
                badge.Icon.enabled=badge.Icon.sprite!=null;
                badge.Number.text=state.ShowCount||state.Stacks>1?badge.StackText(state.Stacks):"";
                badge.Number.fontSize=10;badge.Number.rectTransform.anchoredPosition=new Vector2(7,-6);
            }
        }

        // Shared by live combat and the isolated editor review, without driving gameplay.
        public void Present(IReadOnlyList<ActiveStatus> active, IReadOnlyList<PassiveProgress> progress, float clock)
            => PresentMerged(active, progress, null, clock);

        public void PresentFrame(IReadOnlyList<ActiveStatus> active, IReadOnlyList<PassiveProgress> progress, CombatStatusFrame frame, float clock)
        {
            if (!frame.IsActive) { Clear(); return; }
            if (previousResetVersion != frame.UnitResetVersion) { Clear(); previousResetVersion = frame.UnitResetVersion; }
            PresentMerged(active, progress, frame.Statuses, clock);
        }

        static string Canonical(string id) => id == "guard" ? "damage-reduction" : id;

        void PresentMerged(IReadOnlyList<ActiveStatus> active, IReadOnlyList<PassiveProgress> progress,
            IReadOnlyList<CombatStatusSnapshot> snapshots, float clock, CombatStatusSnapshot? winds = null,
            bool actorEffectsFollow = false)
        {
            if (!ReferenceEquals(active, states)) { states.Clear(); for (int i = 0; i < active.Count; i++) states.Add(active[i]); }
            states.Sort(Compare); visible.Clear();
            int index = 0;
            for (int i = 0; i < progress.Count; i++)
            {
                var state = progress[i]; var key = new BadgeKey(true, state.Id);
                var badge = Get(key, state.Id, index++);
                // The simulation sequence, not a visual timer or counter reset, owns the proc.
                // A new/recycled HUD only establishes its baseline, including Every=1.
                bool baseline = badge.PreviousActivations < 0 || badge.PreviousEvery != state.Every ||
                    state.ActivationCount < badge.PreviousActivations || clock < badge.LastClock;
                if (baseline) badge.ActivationUntil = 0;
                else if (state.ActivationCount > badge.PreviousActivations)
                    badge.ActivationUntil = clock + ActivationNoticeSeconds;
                badge.PreviousActivations = state.ActivationCount; badge.PreviousEvery = state.Every; badge.LastClock = clock;
                bool activated = !baseline && clock < badge.ActivationUntil;
                if (activated)
                {
                    badge.Icon.sprite = ActivatedPassiveSymbol(state.Id);
                    activated = badge.Icon.sprite != null; // Keep the count legible if optional art is unavailable.
                }
                badge.Icon.enabled = activated && badge.Icon.sprite != null;
                int remaining = state.AttacksUntilTrigger;
                if (badge.PreviousRemainingCount != remaining || badge.ShowingActivation != activated)
                {
                    badge.PreviousRemainingCount = remaining; badge.ShowingActivation = activated;
                    badge.Number.text = activated ? "" : remaining.ToString();
                }
                badge.Number.rectTransform.anchoredPosition=Vector2.zero;
                badge.Number.fontSize = remaining > 9 ? 13 : 16;
                // The acknowledgment keeps the passive circle full: it is not a buff duration.
                badge.Ring.Set(new Color(.21f, .53f, .75f), 1, activated || state.Ready, clock, false, true);
            }
            for (int i = 0; snapshots != null && i < snapshots.Count; i++)
            {
                var state = snapshots[i];
                if (string.IsNullOrEmpty(state.Id)) continue;
                var key = new BadgeKey(false, Canonical(state.Id));
                if (visible.Contains(key)) continue;
                var badge = Get(key, state.Id, index++);
                var timing = StatusVisualTiming.FromSnapshot(state);
                badge.Duration = badge.PreviousRemaining = 0;
                badge.Icon.enabled = badge.Icon.sprite != null; badge.Number.text = "";
                badge.Ring.Set(CombatHudSymbols.Tint(state.Id), timing.HasClock ? timing.Fraction : 1,
                    false, clock);
            }
            foreach (var state in states)
            {
                var key = new BadgeKey(false, Canonical(state.Id));
                if (visible.Contains(key)) continue;
                var badge = Get(key, state.Id, index++, bindSymbol: !actorEffectsFollow);
                if (winds.HasValue && TryWindsTiming(state, winds.Value, out var timing))
                {
                    badge.Duration = badge.PreviousRemaining = 0;
                    var effect = state.Id == WindsStatus ? RuleEffectId.ReflectConcentrated : RuleEffectId.ReductionShield;
                    badge.Ring.Set(RuleEffectHudIcons.Tint(effect), timing.HasClock ? timing.Fraction : 1, false, clock);
                    continue;
                }
                if (state.Remaining > 0 && (badge.Duration <= 0 || state.Remaining > badge.PreviousRemaining + .01f)) badge.Duration = state.Remaining;
                badge.PreviousRemaining = state.Remaining;
                if (!actorEffectsFollow)
                {
                    badge.Icon.enabled = badge.Icon.sprite != null;
                    badge.Number.text = "";
                }
                badge.Ring.Set(CombatHudSymbols.Tint(state.Id), state.Remaining < 0 ? 1 : state.Remaining / Mathf.Max(.001f, badge.Duration),
                    false, clock, state.Id == "control-immunity", false, state.Id == "invulnerable");
            }
            expired.Clear();
            foreach (var pair in badges) if (!visible.Contains(pair.Key)) expired.Add(pair.Key);
            foreach (var key in expired) { var badge = badges[key]; badge.Root.gameObject.SetActive(false); pool.Push(badge); badges.Remove(key); }
        }
        bool TryWindsTiming(ActiveStatus status, CombatStatusSnapshot winds, out StatusVisualTiming timing)
        {
            if (status.Id == WindsStatus)
            {
                timing = StatusVisualTiming.FromSnapshot(winds);
                return true;
            }
            if (status.Id == winds.Id)
            {
                // Frenzy can shorten reduction. Its own receipt also survives a late HUD bind.
                var active = previousSimulation.CaptureStatusFrame(previousUnit).Statuses;
                for (int i = 0; i < active.Count; i++)
                {
                    var guard = active[i];
                    if (guard.Id != status.Id || guard.EffectId != winds.EffectId || guard.InstanceId != winds.InstanceId ||
                        !Mathf.Approximately(status.Remaining, guard.RemainingSeconds)) continue;
                    timing = StatusVisualTiming.FromSnapshot(guard);
                    return true;
                }
            }
            timing = default;
            return false;
        }
        static Sprite ActivatedPassiveSymbol(string id)
        {
            // Real outcome, not a generic damage-up symbol for every passive. The musical
            // note and block keep their dedicated ability artwork because they combine effects.
            switch (id)
            {
                case "bonus-hit": case "drayven-dominio-de-las-mareas": return RuleEffectHudIcons.Small(RuleEffectId.DamageAdd);
                case "lethal-hit": return RuleEffectHudIcons.Small(RuleEffectId.Execute);
                case "robtron-alternating-critical": return RuleEffectHudIcons.Small(RuleEffectId.DamageMultiply);
                case "trimol-boulder": case "popow-sweep": return RuleEffectHudIcons.Small(RuleEffectId.Stun);
                case "tsu-root": return RuleEffectHudIcons.Small(RuleEffectId.RootGum);
                case "akryn-draining-spin": return RuleEffectHudIcons.Small(RuleEffectId.EnergyDrain);
                case "antidota-savia-compartida": return RuleEffectHudIcons.Small(RuleEffectId.Heal);
                default: return AbilityArtwork.Get(id) ?? CombatHudSymbols.Get(id);
            }
        }
        static int Priority(string id)
        {
            switch (id)
            {
                case "stealth": return 110;
                case "stun": case "electric-stun": case "sleep": case "root": case "taunt": case "pull": return 100;
                case "attack-up": case "haste": case "rose-haste": case "rhythm": case "storm": return 90;
                case "anti-heal": case "weakness": case "burn": case "chocolate": return 80;
                default: return 70;
            }
        }
        Badge Get(BadgeKey key, string symbol, int index, bool bindSymbol = true)
        {
            if (!badges.TryGetValue(key, out var badge))
            {
                badge = pool.Count > 0 ? pool.Pop() : Create(); badges.Add(key, badge);
                badge.Duration = badge.PreviousRemaining = 0;
                badge.PreviousRemainingCount = int.MinValue; badge.PreviousActivations = -1; badge.PreviousEvery = 0;
                badge.ActivationUntil = badge.LastClock = 0; badge.ShowingActivation = false;
                badge.Root.name = key.ToString();
                badge.Icon.color = Color.white;
                badge.Root.gameObject.SetActive(true);
            }
            if (bindSymbol) badge.Icon.sprite = CombatHudSymbols.Get(symbol);
            visible.Add(key);
            // Larger symbols wrap upward in three columns, with a one-pixel gap.
            // The first row stays above HP, leaving both gauges unobscured.
            badge.Root.anchoredPosition = new Vector2(4 + index % 3 * 22, 12 + index / 3 * 23);
            badge.Icon.rectTransform.sizeDelta = new Vector2(SymbolSize, SymbolSize);
            return badge;
        }
        Badge Create()
        {
            var root = new GameObject("Combat badge", typeof(RectTransform), typeof(CombatBadgeRing));
            var rt = (RectTransform)root.transform; rt.SetParent(transform, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = Vector2.one * .5f; rt.sizeDelta = new Vector2(BadgeSize, BadgeSize);
            var iconGo = new GameObject("Symbol", typeof(RectTransform), typeof(Image)); iconGo.transform.SetParent(rt, false);
            var icon = iconGo.GetComponent<Image>(); icon.raycastTarget = false; icon.preserveAspect = true; icon.rectTransform.sizeDelta = new Vector2(SymbolSize, SymbolSize);
            var numberGo = new GameObject("Attack count", typeof(RectTransform), typeof(Text)); numberGo.transform.SetParent(rt, false);
            var number = numberGo.GetComponent<Text>(); number.font = Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold");
            if (number.font == null) { number.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); number.fontStyle = FontStyle.Bold; }
            number.fontSize = 16; number.alignment = TextAnchor.MiddleCenter; number.raycastTarget = false; number.color = Color.white;
            number.horizontalOverflow = HorizontalWrapMode.Overflow; number.verticalOverflow = VerticalWrapMode.Overflow; number.rectTransform.sizeDelta = new Vector2(24, 22);
            number.alignByGeometry = true;
            return new Badge { Root = rt, Ring = root.GetComponent<CombatBadgeRing>(), Icon = icon, Number = number };
        }
        void Clear()
        {
            foreach (var badge in badges.Values) { badge.Root.gameObject.SetActive(false); pool.Push(badge); }
            badges.Clear(); visible.Clear();
        }
        void OnDisable() { Clear(); }
    }
}
