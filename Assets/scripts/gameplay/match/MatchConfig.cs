using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public enum FormationPreference
    {
        [InspectorName("1 · Front")] Front = 0,
        [InspectorName("3 · Middle")] Middle = 1,
        [InspectorName("5 · Back")] Back = 2,
        [InspectorName("2 · Front-middle")] FrontMiddle = 3,
        [InspectorName("4 · Back-middle")] BackMiddle = 4
    }
    public enum TargetPolicy { NearestReachable, LowestHealth, FarthestReachable, MostMissingHealth }
    public enum AttackKind { Melee, Ranged }
    public enum AbilityTrigger { Passive, Energy, EveryAttacks }

    [Serializable]
    public sealed class AbilityParameter
    {
        public string Key;
        [Min(0)] public float Value;
    }

    [Serializable]
    public sealed class TrickDefinition
    {
#if !ERONYA_BOT_BETA
        internal TrickDefinition WithResolvedParameters(AbilityParameter[] parameters)
        {
            var copy = (TrickDefinition)MemberwiseClone();
            copy.Parameters = parameters;
            return copy;
        }
#endif
        // Stable behavior key. Description is presentation only and never parsed by combat.
        public string EffectId;
        public AbilityTrigger Trigger;
        [Min(0)] public int EveryAttacks;
        public string Id;
        public string Name;
        // Optional authored translations. Legacy Name and stable IDs remain intact.
        public string NameEs,NameEn;
        [HideInInspector] public string AutoNameEs,AutoNameEn;
        [TextArea] public string Description;
        public AbilityParameter[] Parameters = Array.Empty<AbilityParameter>();
        // Target acquisition and effect footprints are independent. Original preserves range parameters.
        public AbilityAreaDefinition RangeArea = new AbilityAreaDefinition();
        public AbilityAreaDefinition Area = new AbilityAreaDefinition();
        [Min(0)] public int Cost;
        [Min(0)] public int HealthBonus;
        [Min(0)] public int DamageBonus;
        [Min(0.1f)] public float AttackIntervalMultiplier = 1f;
        [Min(0)] public int RangeBonus;
        [HideInInspector] public int Armor; // Save compatibility; no gameplay effect.
        [Min(0)] public int HealOnHit;
        [Min(0)] public int BonusEveryHits;
        [Min(0)] public int BonusDamage;
    }

    [Serializable]
    public sealed class UnitDefinition
    {
#if !ERONYA_BOT_BETA
        // Both modes apply the same landing bonus. Only solo uses the faster first cadence.
        public UnitDefinition ForSoloBalance() => WithPinnyBalance(true);
        internal UnitDefinition WithPinnyBalance(bool solo)
        {
            if (Id != "bugui" || !UsesDocumentedRules || BaseAbility?.EffectId != "pinny-landed-escalation")
                return this;

            const float previousInterval = 2.8f, revisedInterval = 2.1f;
            var parameters = AbilityBalance.Resolve(BaseAbility);
            var initial = Array.Find(parameters, p => p.Key == "initialInterval");
            if (initial == null) return this;
            // Preserve a custom attack interval, or a legacy ability-only edit.
            // Always supply the same interval to the sheet and the precision clock.
            float interval = AttackInterval;
            if (solo && Mathf.Approximately(interval, previousInterval))
                interval = initial.Value > 0 && !Mathf.Approximately(initial.Value, previousInterval)
                    ? initial.Value : revisedInterval;
            var escalation = Effects?.Escalator;
            var speed = Array.Find(parameters, p => p.Key == "speedPercent");
            int row = escalation == null ? -1 : Array.FindIndex(escalation, e => e != null && e.Enabled &&
                e.RequiredTrick < 0 && e.Trigger == EffectTrigger.BasicHits && e.Payloads != null);
            int slot = row < 0 ? -1 : Array.FindIndex(escalation[row].Payloads, e => e != null &&
                e.Effect == RuleEffectId.Enrage && e.Target == EffectTarget.Self && e.Stacking == EffectStacking.Accumulate);
            bool buff = slot >= 0 && speed != null && Mathf.Approximately(escalation[row].Payloads[slot].Amount,15f);
            if (!buff && Mathf.Approximately(AttackInterval, interval) && Mathf.Approximately(initial.Value, interval))
                return this;
            var copy = (UnitDefinition)MemberwiseClone();
            copy.AttackInterval = initial.Value = interval;
            // Copy only the edited path. The signed catalogue and other teams may share
            // every original object. No work is done per attack or per simulation tick.
            if (buff)
            {
                speed.Value = 25f;
                copy.Effects = Effects.WithEscalationAmount(row, slot, speed.Value);
            }
            copy.BaseAbility = BaseAbility.WithResolvedParameters(parameters);
            return copy;
        }
#endif
        public CombatRuleset Ruleset;
        public CombatDamageType BasicDamageType;
        [HideInInspector] public int BaseArmor; // Save compatibility; no gameplay effect.
        public TrickDefinition PassiveAbility;
        public bool UsesDocumentedRules;
        public CharacterEffectProfiles Effects = new CharacterEffectProfiles();
        [Range(0,100)] public float BasicSlowPercent;
        [Min(0)] public float BasicSlowDuration;
        [Min(0)] public float BasicBurnDamage,BasicBurnDuration;
        [Min(0)] public float BasicStunDuration;
        public bool BasicEffectsAuthored;
        public BasicEffectAssignment[] BasicEffects=Array.Empty<BasicEffectAssignment>();
        public bool BasicPiercing;
        [Min(0)] public float BasicAllyHeal,BasicProjectileRange,BasicProjectileWidth;
        [Min(0)] public float BasicEnergyDrain,BasicDisarmDuration;
        public AbilityAreaDefinition BasicRangeArea=new AbilityAreaDefinition();
        public AbilityAreaDefinition BasicImpactArea=new AbilityAreaDefinition();
        public bool BasicImpactAtCaster;
        public AttackKind AttackKind;
        public string BasicAttackName;
        public string BasicAttackNameEs,BasicAttackNameEn;
        [TextArea] public string BasicAttackDescription;
        [HideInInspector] public int MechanicsRevision;
        public string SourceDocument;
        public string SourcePages;
        [Tooltip("Base stats, costs and energy rates are provisional where the source omits them.")]
        public bool HasProvisionalBalance;
        [Min(0)] public float EnergyMax;
        [Min(0)] public float EnergyPerAttack;
        [Min(0)] public float EnergyOnDamage;
        [Min(0)] public float EnergyPerSecond;
        public string Id;
        public string DisplayName;
        public bool IsMonster;
        [Min(1)] public int MaxHealth = 30;
        [Min(1)] public int Damage = 4;
        [Min(0.1f)] public float AttackInterval = 1f;
        [Min(0.1f)] public float AttackWindup = 0.2f;
        [Tooltip("Segundos manteniendo la pose de golpe. -1 hereda el ajuste del personaje; 0 elimina la fase.")]
        public float AttackHold = -1f;
        [Tooltip("Segundos para retraer el golpe. -1 hereda el ajuste del personaje; 0 elimina la fase.")]
        public float AttackRecovery = -1f;
        [Min(.1f), Tooltip("Casillas por segundo. Los rayos instantáneos no tienen tiempo de viaje.")]
        public float ProjectileSpeed = 10f;
        [Min(1)] public int AttackRange = 1;
        [Min(0.1f)] public float MoveInterval = 0.5f;
        [Min(1), Tooltip("Prioridad al disputar casillas y reacción al perder un objetivo: IQ 1 = 1 s, IQ 5 = 0.6 s, IQ 10 o más = 0.1 s. La animación se cancela inmediatamente.")]
        public int IQSpeed = 1;
        [Min(0)] public int BaseCost = 2;
        public TargetPolicy TargetPolicy = TargetPolicy.NearestReachable;
        public FormationPreference Formation = FormationPreference.Front;
        public TrickDefinition BaseAbility = new TrickDefinition();
        public TrickDefinition[] Tricks = new TrickDefinition[3];

        // Purchases, animation profiles and artwork keep their original slot keys.
        static readonly Dictionary<string, string[]> trickSheetOrder = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "anuik", new[] { "anuik-second-revive", "anuik-bounce", "anuik-revive-impact" } },
            { "gochan", new[] { "gochan-burn", "gochar-expanded-leaf", "gochan-anti-heal" } },
            { "jazar", new[] { "jazzy-potent-slow", "jazzy-wide-barrels", "jazzy-extra-barrels" } },
            { "kayon", new[] { "wudo-extra-dolls", "wudo-reinforced-dolls", "wudo-doll-legacy" } }
        };

        public List<int> TrickDisplayOrder()
        {
            int count = Math.Min(3, Tricks?.Length ?? 0);
            var slots = new List<int>(count);
            if (Id != null && trickSheetOrder.TryGetValue(Id, out var effects))
            {
                foreach (string effect in effects)
                {
                    int index = Array.FindIndex(Tricks ?? Array.Empty<TrickDefinition>(), 0, count,
                        trick => (trick?.EffectId ?? trick?.Id) == effect);
                    if (index >= 0) slots.Add(index);
                }
            }
            // Include custom or legacy abilities that are absent from the character sheet.
            for (int index = 0; index < count; index++)
                if (!slots.Contains(index)) slots.Add(index);
            return slots;
        }

        public TrickDefinition MonsterUpgrade;
        [Min(0)] public int RevivesPerCombat;
        [Range(.01f, 1f)] public float ReviveHealthFraction = .5f;
        [Min(.1f)] public float ReviveDelay = .8f;
        [Min(0), Tooltip("Every N landed impacts kill their target regardless of armor; zero disables it.")]
        public int LethalEveryHits;
        [Min(0)] public float SummonInterval;
        [Min(0)] public int MaxLivingSummons;
        [Min(1)] public int SummonHealth = 14;
        [Min(0)] public int SummonDamage = 2;
        [Min(.1f)] public float SummonAttackInterval = 1.4f;
        [Min(.1f)] public float SummonMoveInterval = .7f;
    }

    /// <summary>Editable provisional balance. These values describe types, never a live match.</summary>
    [CreateAssetMenu(menuName = "Monster Pouch/Match Config", fileName = "match-config")]
    public sealed class MatchConfig : ScriptableObject
    {
        public GlobalEffectRules GlobalEffects = new GlobalEffectRules();
        [InspectorName("Frenesí final")] public FrenzySettings Frenzy = new FrenzySettings();
        public const int CopiesPerWhelp = 4;
        public const int OfferSlots = 3;
        public const int FreeRerollsPerRound = 4;
        public const int MaxFieldWhelps = 5;
        public const int MaxBenchUnits = 3;
        public const int MaxWhelpTypes = 7;

        [Tooltip("Victorias necesarias y presentación entre rondas. Los tiempos no dependen de la interfaz.")]
        public RoundPresentationSettings RoundUI = new RoundPresentationSettings();
        [Min(0), Tooltip("Ventana al inicio de cada ronda para habilidades iniciales, antes de acciones normales.")]
        public float OpeningAbilityWindowSeconds = 1.5f;

        [Tooltip("Balance inicial provisional: 6, 4, 3, 2 y 1. Se repite el último valor.")]
        public int[] RoundIncome = { 6, 4, 3, 2, 1 };
        [Tooltip("Regla provisional: al vender, las copias compradas vuelven al conjunto disponible.")]
        public bool ReturnSoldCopies = true;
        [Range(1, MaxWhelpTypes), Tooltip("Máximo de tipos de Whelp elegidos para una partida; el catálogo puede ser mayor.")]
        public int TeamWhelpLimit = MaxWhelpTypes;
        public int SelectionLimit => Mathf.Clamp(TeamWhelpLimit, 1, MaxWhelpTypes);
        [Tooltip("Fuentes de balance individuales. Units conserva el formato anterior para migración y compatibilidad.")]
        public MonsterPouch.Gameplay.Characters.CharacterDefinition[] Characters = Array.Empty<MonsterPouch.Gameplay.Characters.CharacterDefinition>();
        public UnitDefinition[] Units = DefaultUnits();
        public MatchConfig CreateRuntimeConfig()
        {
            // Do not pass the live roster back through Unity's native object cloner.
            // Serializing a running config can materialize null managed fields on the source.
            // The opponent needs its own balance, without touching the signed online catalogue.
#if ERONYA_BOT_BETA
            var copy=Instantiate(this);
#else
            var copy=Characters!=null && Characters.Length>0 ? Instantiate(this) : CreateInstance<MatchConfig>();
            copy.OpeningAbilityWindowSeconds=OpeningAbilityWindowSeconds;
            copy.ReturnSoldCopies=ReturnSoldCopies;
            copy.TeamWhelpLimit=TeamWhelpLimit;
#endif
            copy.GlobalEffects=JsonUtility.FromJson<GlobalEffectRules>(JsonUtility.ToJson(GlobalEffects??new GlobalEffectRules()));
            copy.Frenzy=(Frenzy??new FrenzySettings()).Snapshot();
            copy.RoundUI=JsonUtility.FromJson<RoundPresentationSettings>(JsonUtility.ToJson(RoundUI??new RoundPresentationSettings()));
            if(Characters!=null&&Characters.Length>0)
            {
                copy.Units=new UnitDefinition[Characters.Length];
                var ids=new HashSet<string>(StringComparer.Ordinal);
                for(int i=0;i<Characters.Length;i++)
                {
                    if(Characters[i]==null||!ids.Add(Characters[i].Id))throw new InvalidOperationException("Catálogo con ID repetido o personaje vacío.");
                    copy.Units[i]=Characters[i].CreateRuntimeDefinition();
                }
            }
            else
            {
                copy.Units=new UnitDefinition[Units.Length];
                for(int i=0;i<Units.Length;i++)copy.Units[i]=Units[i]==null?null:JsonUtility.FromJson<UnitDefinition>(JsonUtility.ToJson(Units[i]));
            }
#if ERONYA_BOT_BETA
            // The stand-alone preview has its own roster and no Miko progression.
            copy.Units=Array.FindAll(copy.Units,u=>u==null||u.Id!="miko");
#endif
#if !ERONYA_BOT_BETA
            for(int i=0;i<copy.Units.Length;i++)
                if(copy.Units[i]?.Id=="bugui")copy.Units[i]=copy.Units[i].WithPinnyBalance(false);
#endif
            foreach(var definition in copy.Units)SeloraSheetDefinition.Apply(definition);
            // Only plain gameplay values belong to a running match and its network fingerprint.
            copy.Characters=Array.Empty<MonsterPouch.Gameplay.Characters.CharacterDefinition>();
            copy.RoundIncome=RoundIncome==null?Array.Empty<int>():(int[])RoundIncome.Clone();
            copy.BlueDeployment=BlueDeployment==null?Array.Empty<Vector2Int>():(Vector2Int[])BlueDeployment.Clone();
            copy.RedDeployment=RedDeployment==null?Array.Empty<Vector2Int>():(Vector2Int[])RedDeployment.Clone();
            return copy;
        }
        [Tooltip("Máscara editable de despliegue: 6 columnas × 5 filas por lado. Y visual invertida.")]
        public Vector2Int[] BlueDeployment = CreateRows(5, 9);
        public Vector2Int[] RedDeployment = CreateRows(0, 4);

        public UnitDefinition Get(string id)
        {
            if (Units == null || id == null) return null;
            foreach (UnitDefinition definition in Units)
                if (definition != null && string.Equals(definition.Id, id, StringComparison.Ordinal))
                    return definition;
            return null;
        }

        /// <summary>Returns a detached, deduplicated team in catalog order. Null selects the default team.</summary>
        public bool TryResolveWhelpSelection(IEnumerable<string> requested, out string[] ids, out string reason)
        {
            ids = Array.Empty<string>();
            reason = string.Empty;
            var catalogIds = new HashSet<string>(StringComparer.Ordinal);
            var whelps = new List<string>();
            if (Units == null) { reason = "El catálogo está vacío."; return false; }
            foreach (UnitDefinition definition in Units)
            {
                if (definition == null || string.IsNullOrWhiteSpace(definition.Id) || !catalogIds.Add(definition.Id))
                { reason = "El catálogo contiene una definición vacía o un ID repetido."; return false; }
                if (!definition.IsMonster) whelps.Add(definition.Id);
            }
            var selected = new HashSet<string>(StringComparer.Ordinal);
            if (requested == null)
            {
                foreach (string id in whelps)
                {
                    if (selected.Count == SelectionLimit) break;
                    selected.Add(id);
                }
            }
            else
            {
                foreach (string id in requested)
                {
                    UnitDefinition definition = Get(id);
                    if (definition == null || definition.IsMonster)
                    { reason = "Selecciona únicamente Whelps disponibles en la colección."; return false; }
                    selected.Add(id);
                    if (selected.Count > SelectionLimit)
                    { reason = "El equipo admite hasta " + SelectionLimit + " tipos de Whelp."; return false; }
                }
            }
            if (selected.Count == 0) { reason = "Elige al menos un Whelp para tu equipo."; return false; }
            var resolved = new List<string>();
            foreach (string id in whelps) if (selected.Contains(id)) resolved.Add(id);
            ids = resolved.ToArray();
            return true;
        }

        public int IncomeForRound(int round)
        {
            if (round < 1 || RoundIncome == null || RoundIncome.Length == 0) return 0;
            return Mathf.Max(0, RoundIncome[Mathf.Min(round - 1, RoundIncome.Length - 1)]);
        }

        public bool IsDeploymentLegal(BoardSide side, Vector2Int cell)
        {
            if (cell.x < 0 || cell.x > 5 || cell.y < 0 || cell.y > 9) return false;
            Vector2Int[] cells = side == BoardSide.Blue ? BlueDeployment : RedDeployment;
            if (cells == null) return false;
            foreach (Vector2Int allowed in cells)
                if (allowed == cell) return true;
            return false;
        }

        /// <summary>One formation policy for initial placement and the bot; manual placement uses the mask.</summary>
        public List<Vector2Int> FormationCells(UnitDefinition definition, BoardSide side)
        {
            var result = new List<Vector2Int>();
            Vector2Int[] cells = side == BoardSide.Blue ? BlueDeployment : RedDeployment;
            if (cells == null) return result;
            foreach (Vector2Int cell in cells)
                if (IsDeploymentLegal(side, cell) && !result.Contains(cell)) result.Add(cell);
            if (result.Count == 0) return result;
            int front = side == BoardSide.Blue ? 9 : 0;
            int back = side == BoardSide.Blue ? 0 : 9;
            foreach (Vector2Int cell in result)
            {
                front = side == BoardSide.Blue ? Mathf.Min(front, cell.y) : Mathf.Max(front, cell.y);
                back = side == BoardSide.Blue ? Mathf.Max(back, cell.y) : Mathf.Min(back, cell.y);
            }
            FormationPreference preference = definition != null ? definition.Formation : FormationPreference.Middle;
            float depthFraction = .5f;
            switch (preference)
            {
                case FormationPreference.Front: depthFraction = 0f; break;
                case FormationPreference.FrontMiddle: depthFraction = .25f; break;
                case FormationPreference.BackMiddle: depthFraction = .75f; break;
                case FormationPreference.Back: depthFraction = 1f; break;
            }
            float preferredY = Mathf.Lerp(front, back, depthFraction);
            result.Sort((a, b) =>
            {
                int depth = Mathf.Abs(a.y - preferredY).CompareTo(Mathf.Abs(b.y - preferredY));
                if (depth != 0) return depth;
                int center = Mathf.Abs(a.x - 2.5f).CompareTo(Mathf.Abs(b.x - 2.5f));
                if (center != 0) return center;
                // Resolve equal-depth/center choices in the owner's perspective.
                // Rotating the board 180 degrees must preserve the complete order,
                // including which of its two middle columns is chosen first.
                int y = side == BoardSide.Blue ? a.y.CompareTo(b.y) : b.y.CompareTo(a.y);
                return y != 0 ? y : side == BoardSide.Blue ? a.x.CompareTo(b.x) : b.x.CompareTo(a.x);
            });
            return result;
        }

        public static MatchConfig CreateDefault() => CreateInstance<MatchConfig>();

        /// <summary>The September PDFs' selectable roster: five Monsters and fourteen Whelps.</summary>
        public static MatchConfig CreateDocumented()
        {
            MatchConfig result = CreateInstance<MatchConfig>();
            result.Units = DocumentedRoster.CreateAll();
            return result;
        }

        private static Vector2Int[] CreateRows(int first, int last)
        {
            var cells = new List<Vector2Int>();
            for (int y = first; y <= last; y++)
                for (int x = 0; x < 6; x++) cells.Add(new Vector2Int(x, y));
            return cells.ToArray();
        }

        private static UnitDefinition[] DefaultUnits()
        {
            return new[]
            {
                new UnitDefinition
                {
                    Id = "bugaloo", DisplayName = "Bugaloo", IsMonster = true,
                    MaxHealth = 110, Damage = 10, AttackInterval = 1.2f, AttackWindup = 0.3f, AttackRange = 1,
                    MoveInterval = 0.6f, IQSpeed = 4, BaseCost = 0, Formation = FormationPreference.Front,
                    BaseAbility = new TrickDefinition { Id = "belly", Name = "Panzazo", Description = "Cada tercer impacto inflige 3 de daño adicional.", BonusEveryHits = 3, BonusDamage = 3 },
                    MonsterUpgrade = new TrickDefinition { Id = "big-belly", Name = "Panza de acero", Description = "+30 de vida y +2 de daño. Bloquea la posición desde la próxima ronda.", Cost = 4, HealthBonus = 30, DamageBonus = 2 }
                },
                new UnitDefinition
                {
                    Id = "popow", DisplayName = "Popow", IsMonster = true,
                    MaxHealth = 90, Damage = 8, AttackInterval = 0.85f, AttackRange = 1,
                    MoveInterval = 0.4f, IQSpeed = 6, BaseCost = 0, Formation = FormationPreference.Front,
                    BaseAbility = new TrickDefinition { Id = "right-hook", Name = "Derechazo", Description = "El golpe de la mano derecha suma 1 de daño a cada impacto.", DamageBonus = 1 },
                    MonsterUpgrade = new TrickDefinition { Id = "quick-fists", Name = "Puños veloces", Description = "Intervalo de ataque ×0,7 y +1 de daño. Bloquea la posición desde la próxima ronda.", Cost = 4, DamageBonus = 1, AttackIntervalMultiplier = 0.7f }
                },
                new UnitDefinition
                {
                    Id = "dummy", DisplayName = "Dummy", MaxHealth = 45, Damage = 5,
                    AttackInterval = 1.1f, AttackRange = 1, MoveInterval = 0.6f, IQSpeed = 3,
                    BaseCost = 2, Formation = FormationPreference.Front,
                    BaseAbility = new TrickDefinition { Id = "padding", Name = "Acolchado", Description = "Reduce cada impacto recibido en 1, con un mínimo de 1 de daño.", Armor = 1 },
                    Tricks = new[]
                    {
                        new TrickDefinition { Id = "sturdy", Name = "Resistente", Description = "+18 de vida máxima al comenzar el combate.", Cost = 2, HealthBonus = 18 },
                        new TrickDefinition { Id = "reinforced", Name = "Refuerzo", Description = "Suma 1 de armadura al Acolchado. El daño mínimo sigue siendo 1.", Cost = 2, Armor = 1 },
                        new TrickDefinition { Id = "patch-up", Name = "Remiendo", Description = "Recupera 2 de vida por impacto acertado, hasta su vida máxima.", Cost = 3, HealOnHit = 2 }
                    }
                },
                new UnitDefinition
                {
                    Id = "bugui", DisplayName = "Bugui", MaxHealth = 28, Damage = 4,
                    AttackInterval = 0.9f, AttackRange = 3, MoveInterval = 0.5f, IQSpeed = 5,
                    BaseCost = 3, Formation = FormationPreference.Back,
                    BaseAbility = new TrickDefinition { Id = "spark", Name = "Chispa", Description = "Cada tercer impacto inflige 3 de daño adicional.", BonusEveryHits = 3, BonusDamage = 3 },
                    Tricks = new[]
                    {
                        new TrickDefinition { Id = "bright", Name = "Brillo", Description = "+2 de daño en cada impacto.", Cost = 2, DamageBonus = 2 },
                        new TrickDefinition { Id = "flicker", Name = "Destello", Description = "Multiplica el intervalo entre ataques por 0,75.", Cost = 3, AttackIntervalMultiplier = 0.75f },
                        new TrickDefinition { Id = "long-spark", Name = "Chispa larga", Description = "+1 casilla de alcance para sus proyectiles.", Cost = 2, RangeBonus = 1 }
                    }
                }
            };
        }
    }
}
