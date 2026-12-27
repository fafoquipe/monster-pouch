using MonsterPouch.Gameplay.Board;
using UnityEngine;

namespace MonsterPouch.Gameplay.Units
{
    [DisallowMultipleComponent]
    public abstract partial class BattleUnit : MonoBehaviour, IBoardUnit
    {
        [SerializeField] private string unitId;
        [SerializeField] private BoardSide side;
        private BoardSide roundSide;
        public BoardSide RoundSide => roundSide;
        internal void SetTemporaryCombatSide(BoardSide value){side=value;}
        internal void RestoreCombatSide(){side=roundSide;}
        [SerializeField] private UnitStats baseStats = new UnitStats();
        private BoardManager owningBoard;

        public abstract UnitCategory Category { get; }

        public string UnitId => unitId;
        public BoardSide Side => side;
        public int IQSpeed => baseStats.IQSpeed;
        public UnitStats BaseStats => baseStats;
        public int RoundBaseHealth { get; private set; }
        public int RoundBaseDamage { get; private set; }
        public float RoundBaseAttacksPerSecond { get; private set; }
        internal float AbilityAnimationDuration { get; private set; } = .65f;
        public UnitState State { get; private set; } = UnitState.Idle;
        public int CurrentHealth { get; private set; } = 1;
        private decimal preciseHealth = 1m;
        public decimal PreciseHealth => preciseHealth;
        internal int CombatTeamSlot { get; set; } = int.MaxValue;
        public bool IsAlive => PreciseHealth > 0m && State != UnitState.Dead;
        public event System.Action<BattleUnit,decimal> PreciseHealthLost;
        internal void SetPreciseCombatHealth(decimal value)
        {
            if (IsRoundFrozen || !IsAlive) return;
            decimal before=preciseHealth;
            if (!MonsterPouch.Gameplay.Match.SummonCombatRules.CanReceiveHealing(Category,IsCombatSummon) && value > before) return;
            preciseHealth = System.Math.Max(0m,System.Math.Min(baseStats.MaxHealth,value));
            CurrentHealth = MonsterPouch.Gameplay.Match.EronyaMechanics.Display(preciseHealth);
            if (preciseHealth == 0m) { State=UnitState.Dead;ClearFishShield();EndPull();EndPush();IsTaunted=false;ClearTimedSuperState(); }
            if(preciseHealth<before)PreciseHealthLost?.Invoke(this,before-preciseHealth);
        }
        public bool IsReviving { get; private set; }
        public bool IsCombatSummon { get; private set; }
        // Only explicitly created practice actors opt in; normal units retain
        // their exact behavior and combat balance.
        public bool IsPassiveTrainingTarget { get; internal set; }
        internal float TrainingEffectMultiplier { get; set; } = 1f;
        public bool IsRoundFrozen { get; internal set; }
        public float Energy { get; private set; }
        public bool IsEnergyLocked { get; internal set; }
        // Independent of timed Super state: opening recovery must also block gifts and damage energy.
        public bool IsOpeningEnergyBlocked { get; internal set; }
        public bool IsReflecting { get; internal set; }
        public bool IsProtected { get; internal set; }
        sealed class ShieldLayer
        {
            public decimal Amount; public int Capacity, Until, SourceVersion;
            public bool Fish;
            public BattleUnit Source;
        }
        readonly System.Collections.Generic.List<ShieldLayer> shields = new System.Collections.Generic.List<ShieldLayer>();
        public int FishShield => ShieldAmount(true);
        public int FishShieldCapacity { get { int total=0; foreach(var layer in shields)if(layer.Fish)total+=layer.Capacity; return total; } }
        // Read the actual winning absorption layer. An ally can cast a stronger
        // shield onto Miko, and a weaker refresh is ignored by RefreshFishShield.
        public bool HasMikoBananaShield
        {
            get
            {
                if(BaseStats.DefinitionId!="miko")return false;
                foreach(var layer in shields)
                    if(layer.Fish&&layer.Amount>0m&&ReferenceEquals(layer.Source,this)&&
                        layer.SourceVersion==CombatResetVersion)return true;
                return false;
            }
        }
        internal int EronyaShieldDisplay;
        internal int LegacyShield => ShieldAmount(false);
        internal bool HasLegacyShield => shields.Exists(layer=>layer.Amount>0m);
        public int Shield => LegacyShield + EronyaShieldDisplay;
        internal int ShieldExpiresAt => shields.Count > 0 ? shields[0].Until : 0;
        internal int FishShieldExpiresAt { get { foreach(var layer in shields)if(layer.Fish)return layer.Until; return 0; } }
        int ShieldAmount(bool fishOnly) { decimal total=0; foreach(var layer in shields)if(!fishOnly||layer.Fish)total+=layer.Amount; return MonsterPouch.Gameplay.Match.EronyaMechanics.Display(total); }
        public bool IsStunned { get; internal set; }
        public bool IsPopowStunned { get; internal set; }
        public bool IsElectrocuted { get; internal set; }
        public string SlowEffectId { get; internal set; }
        public bool IsRooted { get; internal set; }
        public bool IsInvisible { get; internal set; }
        public bool IsSleeping { get; internal set; }
        public bool IsSlowed { get; internal set; }
        public bool IsTaunted { get; internal set; }
        public bool IsFlying => FlightRemaining > 0;
        public bool IsUnderground { get; internal set; }
        // Remaining time of the current movement step, never a maximum underground lifetime.
        public float UndergroundRemaining { get; internal set; }
        public float BurrowEntryRemaining { get; internal set; }
        public float BurrowExitRemaining { get; internal set; }
        // Bound to Dagata's actual jump state; this never changes visual invisibility.
        private System.Func<bool> jumpProtection;
        public bool IsProtectedDuringJump => isActiveAndEnabled && !IsRoundFrozen && IsAlive && jumpProtection != null && jumpProtection();
        internal void BindJumpProtection(System.Func<bool> protection) => jumpProtection = protection;
        public float FlightDuration { get; private set; }
        public float FlightRemaining { get; private set; }
        internal void BeginFlight(float duration) { FlightDuration=FlightRemaining=Mathf.Max(.1f,duration); }
        internal void AdvanceFlight(float delta) { FlightRemaining=Mathf.Max(0,FlightRemaining-delta); if(FlightRemaining<.0001f)EndFlight(); }
        internal void EndFlight() { FlightRemaining=0; }
        // Forced push is targetable travel, independent from flying and voluntary movement.
        public bool IsBeingPushed => PushRemaining > 0;
        public float PushDuration { get; private set; }
        public float PushRemaining { get; private set; }
        internal void BeginPush(float duration) { PushDuration=PushRemaining=Mathf.Max(0,duration); }
        internal void AdvancePush(float delta) { PushRemaining=Mathf.Max(0,PushRemaining-Mathf.Max(0,delta)); if(PushRemaining<.0001f)EndPush(); }
        internal void EndPush() { PushDuration=PushRemaining=0; }
        public bool IsBeingPulled => PullRemaining > 0;
        public float PullDuration { get; private set; }
        public float PullRemaining { get; private set; }
        internal void BeginPull(float duration) { PullDuration=PullRemaining=Mathf.Max(.1f,duration); }
        internal void AdvancePull(float delta) { PullRemaining=Mathf.Max(0,PullRemaining-delta); if(PullRemaining<.0001f)EndPull(); }
        internal void EndPull() { PullRemaining=0; }
        public int CombatResetVersion { get; private set; }
        public int AttackResetVersion { get; private set; }
        internal int HeadbuttImpactVersion { get; set; }
        // Per-action timing, shared by simulation, sprite pose and projectile release.
        // Negative uses the configured preparation; zero resumes an already-running cycle.
        internal float AttackWindupOverride { get; set; } = -1;
        internal float AttackPhaseSpeed { get; set; } = 1;
        internal string ActionAbilityEffect { get; set; }
        internal void InterruptAttack() { ActionAbilityEffect=null; AttackWindupOverride = -1; AttackPhaseSpeed=1; unchecked { AttackResetVersion++; } }
        internal void SetAbilityAnimationDuration(float duration)
        {
            AbilityAnimationDuration = float.IsNaN(duration) || float.IsInfinity(duration) ? .65f : Mathf.Max(.1f, duration);
        }

        public BoardCell CurrentCell { get; private set; }
        public BoardCell ReservedCell { get; private set; }

        public void Initialize(string id, BoardSide newSide, UnitStats stats, bool isCombatSummon = false)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new System.ArgumentException("A battle unit requires a unique ID.", nameof(id));
            unitId = id;
            side = roundSide = newSide;
            baseStats = stats ?? new UnitStats();
            IsCombatSummon = isCombatSummon;
            ResetForCombat();
        }

        public void ResetForCombat()
        {
            RestoreCombatSide();
            unchecked { CombatResetVersion++; }
            jumpProtection = null;
            UndergroundRemaining = BurrowEntryRemaining = BurrowExitRemaining = 0;
            IsUnderground = false;
            AttackPhaseSpeed = 1;
            InterruptAttack();
            RoundBaseHealth = baseStats.MaxHealth;
            RoundBaseDamage = baseStats.Attack;
            RoundBaseAttacksPerSecond = baseStats.AttackSpeed;
            CurrentHealth = baseStats.MaxHealth;
            preciseHealth = baseStats.MaxHealth;
            State = UnitState.Idle;
            IsReviving = false;
            IsRoundFrozen = false;
            Energy = 0; shields.Clear(); EronyaShieldDisplay=0; IsEnergyLocked = IsOpeningEnergyBlocked = false;
            EndFlight();
            EndPull();EndPush();
            IsReflecting = IsProtected = false;
            IsStunned = IsRooted = IsInvisible = IsSleeping = IsSlowed = IsTaunted = false;
            IsPopowStunned=IsElectrocuted=false;SlowEffectId=null;
        }

        internal void BeginReviving()
        {
            EndPull();EndPush();
            IsTaunted = false;
            ClearTimedSuperState();
            CurrentHealth = 0; preciseHealth=0m;
            State = UnitState.Dead;
            IsReviving = true;
        }

        internal void CompleteRevival(float healthFraction = -1)
        {
            CurrentHealth = Mathf.Clamp(Mathf.CeilToInt(baseStats.MaxHealth * (healthFraction > 0 ? healthFraction : baseStats.ReviveHealthFraction)), 1, baseStats.MaxHealth);
            preciseHealth=CurrentHealth;
            State = UnitState.Idle;
            IsReviving = false;
        }

        internal void CancelRevival() { IsReviving = false; }

        public float AddEnergy(float amount)
        {
            if (IsRoundFrozen) return 0;
            if (amount > 0 && (IsEnergyLocked || IsOpeningEnergyBlocked || !IsAlive)) return 0;
            float before = Energy;
            Energy = Mathf.Clamp(Energy + amount, 0, Mathf.Max(0, baseStats.EnergyMax));
            return Energy - before;
        }
        internal void ClearEnergy() { Energy = 0; }
        internal void ClearTimedSuperState()
        {
            if (IsEnergyLocked) ClearEnergy();
            IsEnergyLocked = IsReflecting = IsProtected = false;
        }
        internal void AddShield(int amount, int until = int.MaxValue)
        {
            if(IsAlive && amount>0)shields.Add(new ShieldLayer { Amount=amount, Capacity=amount, Until=until });
        }
        internal void RefreshFishShield(int amount, BattleUnit source = null, int until = int.MaxValue)
        {
            if(!IsAlive || amount<=0)return;
            // The current Suka kit refreshes one absorption shield rather than stacking casts.
            if(source!=null&&(source.BaseStats.HasEffect("suka-absorption-shield")||source.BaseStats.HasEffect("miko-victory-shell"))) {
                var existing=shields.Find(layer=>layer.Fish);
                if(existing!=null&&(existing.Amount>amount||existing.Amount==amount&&existing.Until>until))return;
                shields.RemoveAll(layer=>layer.Fish);
            }
            // Unrelated legacy layers retain their FIFO order.
            shields.Add(new ShieldLayer { Amount=amount, Capacity=amount, Until=until, Fish=true,
                Source=source, SourceVersion=source == null ? 0 : source.CombatResetVersion });
        }
        internal void ClearFishShield() => shields.RemoveAll(layer=>layer.Fish);
        internal void RetimeShields(System.Func<int, int> expiry, decimal factor)
        {
            foreach (var layer in shields)
            {
                layer.Until = expiry(layer.Until);
                layer.Amount *= factor;
                layer.Capacity = MonsterPouch.Gameplay.Match.EronyaMechanics.Display(layer.Capacity * factor);
            }
        }

        internal void ExpireShields(int now) => shields.RemoveAll(layer=>layer.Until<=now);
        internal int AbsorbShield(int damage, System.Action<BattleUnit,int,int> fishAbsorbed = null)
        {
            return MonsterPouch.Gameplay.Match.EronyaMechanics.Display(AbsorbPreciseLegacyShield(damage,(source,version,amount)=>fishAbsorbed?.Invoke(source,version,MonsterPouch.Gameplay.Match.EronyaMechanics.Display(amount))));
        }
        internal decimal AbsorbPreciseLegacyShield(decimal damage,System.Action<BattleUnit,int,decimal> fishAbsorbed=null) =>
            AbsorbPreciseLegacyShieldWithConsumption(damage,fishAbsorbed,null);
        internal decimal AbsorbPreciseLegacyShieldWithConsumption(decimal damage,System.Action<BattleUnit,int,decimal> fishAbsorbed,System.Action<BattleUnit,int> fishConsumed)
        {
            decimal remaining=System.Math.Max(0m,damage);
            while(remaining>0 && shields.Count>0)
            {
                var layer=shields[0];
                decimal absorbed=System.Math.Min(layer.Amount,remaining);
                layer.Amount-=absorbed; remaining-=absorbed;
                if(layer.Fish && absorbed>0)fishAbsorbed?.Invoke(layer.Source,layer.SourceVersion,absorbed);
                if(layer.Amount==0){shields.RemoveAt(0);if(layer.Fish)fishConsumed?.Invoke(layer.Source,layer.SourceVersion);}
            }
            return remaining;
        }

        public int ApplyDamage(int amount)
        {
            if(IsRoundFrozen || IsFlying || IsProtectedDuringJump)return 0;
            decimal taken=System.Math.Min(PreciseHealth,System.Math.Max(0,amount));
            SetPreciseCombatHealth(PreciseHealth-taken);
            return MonsterPouch.Gameplay.Match.EronyaMechanics.Display(taken);
        }

        public int Heal(int amount)
        {
            if (IsRoundFrozen || !IsAlive || !MonsterPouch.Gameplay.Match.SummonCombatRules.CanReceiveHealing(Category,IsCombatSummon)) return 0;
            decimal restored=System.Math.Min(baseStats.MaxHealth-PreciseHealth,System.Math.Max(0,amount));
            SetPreciseCombatHealth(PreciseHealth+restored);
            return MonsterPouch.Gameplay.Match.EronyaMechanics.Display(restored);
        }

        internal void BindBoard(BoardManager board) { owningBoard = board; }

        private void OnDestroy()
        {
            if (owningBoard != null) owningBoard.ReleaseUnit(this);
        }

        public void ConfigureSide(BoardSide newSide)
        {
            side = roundSide = newSide;
        }

        public void SetCurrentCell(BoardCell cell)
        {
            CurrentCell = cell;
            FollowMikoRiders(cell);
        }

        public void SetReservedCell(BoardCell cell)
        {
            ReservedCell = cell;
        }

        public void ClearReservedCell()
        {
            ReservedCell = null;
        }

        public void ClearBoardState()
        {
            ClearMikoAttachment();
            CurrentCell = null;
            ReservedCell = null;
        }

        public void SetState(UnitState state)
        {
            State = state;
        }
    }
}
