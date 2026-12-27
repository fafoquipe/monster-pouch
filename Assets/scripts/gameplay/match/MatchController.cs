using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public enum MatchPhase { Menu, Preparation, Combat, RoundResult, MatchResult }

    public sealed partial class MatchController : MonoBehaviour
    {
        public MatchConfig Config { get; private set; }
        public BoardManager Board { get; private set; }
        public BoardWorldMapper Mapper { get; private set; }
        public PouchState Player { get; private set; }
        public PouchState Bot { get; private set; }
        public MatchPhase Phase { get; private set; }
        public string SessionId { get; private set; }
        public CombatSimulation Simulation { get; private set; }
        public int Round { get; private set; }
        public int PlayerWins { get; private set; }
        public int BotWins { get; private set; }
        public BoardSide? LastRoundWinner { get; private set; }
        public BoardSide? DecisiveMusicSide { get; private set; }
        public BoardSide? NextDecisiveMusicSide
        {
            get
            {
                if (DecisiveMusicSide.HasValue) return DecisiveMusicSide;
                if (PlayerWins >= 2 && BotWins >= 2) return EronyaTiebreakSide;
                if (PlayerWins >= 2) return LocalSide;
                if (BotWins >= 2) return RivalSide;
                return null;
            }
        }
        public float RoundResultElapsed { get; private set; }
        // A frozen health snapshot also exists after elimination. Only an actual
        // timeout with standing characters on BOTH teams gets the health sequence.
        public bool UsesHealthTiebreaker => Simulation?.EronyaRoundCompared == true || (Simulation?.TimeoutResult != null
            && Simulation.HealthSummary.BlueTotal > 0 && Simulation.HealthSummary.RedTotal > 0);
        public float RoundHealthStartTime => UsesHealthTiebreaker ? Config.RoundUI.TimeoutBannerDuration : 0;
        public int RoundPresentationSeed => unchecked(seed+Round*7919);
        int RoundHealthContributors=>Simulation?.HealthSummary?.Contributions.Count??0;
        public float RoundHealthDuration => Config?.RoundUI?.HealthDurationFor(RoundHealthContributors)??3.2f;
        public float RoundCardsStartTime => Config?.RoundUI?.CardsStartTime(UsesHealthTiebreaker,RoundHealthContributors)??.2f;
        public float RoundStampStartTime => Config?.RoundUI?.StampStartTimeFor(UsesHealthTiebreaker,RoundHealthContributors)??.42f;
        public float RoundTransitionDuration => Config?.RoundUI?.TransitionDurationFor(UsesHealthTiebreaker,RoundHealthContributors)??1.74f;
        public int WinsToWin => Config?.RoundUI?.WinsToWin ?? 3;
        public bool Paused { get; private set; }
        public float Remaining { get; private set; }
        public string Result { get; private set; }
        public string Notice { get; private set; }
        public IReadOnlyDictionary<OwnedUnit, BattleUnit> Actors => actors;
        // Independent values captured at lock-in; never references to the live bot roster.
        public sealed class OpponentEcho
        {
            public string UnitId { get; }
            public Vector2Int Position { get; }
            public int Round { get; }
            readonly OwnedUnit inspection;
            public OwnedUnit Inspection => inspection==null?null:CopyInspection(inspection);
            public OpponentEcho(string id, Vector2Int position, int round)
            { UnitId=id; Position=position; Round=round; }
            public OpponentEcho(OwnedUnit unit,int round)
            {
                UnitId=unit.Definition.Id;Position=unit.Deployment;Round=round;
                inspection=CopyInspection(unit);
            }
            static OwnedUnit CopyInspection(OwnedUnit unit)
            {
                // Definitions and nested effects are mutable balance data too. Neither a
                // later purchase nor an inspection caller may rewrite the revealed past.
                var definition=JsonUtility.FromJson<UnitDefinition>(JsonUtility.ToJson(unit.Definition));
                var copy=new OwnedUnit(definition,unit.AbilityAccess){Location=UnitLocation.Field,Deployment=unit.Deployment,
                    Copies=unit.Copies,UpgradePurchasedRound=unit.UpgradePurchasedRound,PersistentDamageBonus=unit.PersistentDamageBonus,
                    PersistentHealthBonus=unit.PersistentHealthBonus,MarkedPositionRound=unit.MarkedPositionRound};
                Array.Copy(unit.Tricks,copy.Tricks,unit.Tricks.Length);
                copy.CopyTrickPurchaseHistoryFrom(unit);
                copy.CopyPersistentRuleEffectsFrom(unit);
                copy.CopyHeroTrickHistoryFrom(unit);
                return copy;
            }
        }
        readonly List<OpponentEcho> previousOpponent = new List<OpponentEcho>();
        public IReadOnlyList<OpponentEcho> PreviousOpponent => previousOpponent.AsReadOnly();
        public OpponentEcho InitialOpponent { get; private set; }
        public OwnedUnit InspectOpponent(string id)
        {
            if(Phase!=MatchPhase.Preparation||IsTraining)return null;
            // Preparation exposes only the previous round's deployment and loadout.
            // Bot and online use the same history, including the private reveal barrier.
            var visible=Round==1?InitialOpponent:previousOpponent.FirstOrDefault(e=>e.Round==Round-1&&e.UnitId==id);
            return visible!=null&&visible.UnitId==id?visible.Inspection:null;
        }
        public event Action Changed;
        public event Action<Action> RoundTransitionRequested;
        int roundTransitionVersion;
        bool roundTransitionPending;
        public bool RoundTransitionPending => roundTransitionPending;
        string introductionSession;
        int introductionRound;
        public bool RoundIntroductionPending => Phase==MatchPhase.Preparation &&
            introductionSession==SessionId && introductionRound==Round;
        public event Action RoundIntroductionRequested;
        // A cold recovery has no previous result/iris callback to enqueue ROUND.
        // Hold synchronously so the online loop cannot acknowledge it first.
        public void EnsureRoundIntroduction()
        {
            if(Phase!=MatchPhase.Preparation||Round<2||RoundIntroductionPending)return;
            HoldRoundIntroduction();RoundIntroductionRequested?.Invoke();
        }
        public void HoldRoundIntroduction()
        {
            if(Phase!=MatchPhase.Preparation||Round<2)return;
            introductionSession=SessionId;introductionRound=Round;
        }
        public void ReleaseRoundIntroduction(string session,int round)
        {
            if(introductionSession!=session||introductionRound!=round)return;
            introductionSession=null;introductionRound=0;
        }
        void CancelRoundTransition(){roundTransitionVersion++;roundTransitionPending=false;}
        public event Action<string> ActionRejected;
        public event Action<PlacementExchange> PlacementExchanged;
        public event Action<BattleUnit, OwnedUnit> ActorCreated;
        public event Action<BattleUnit, BoardCell, BoardCell> Moved;
        public event Action<BattleUnit, float> MovementTimingChanged;
        public event Action<CombatDisplacementSnapshot> Displaced;
        public CombatAttackPresentationSnapshot CurrentAttackPresentation => Simulation?.CurrentAttackPresentation;
        public BoardSide EronyaTiebreakSide => (BoardSide)EronyaRoundRules.TokenSide(seed,Round);
        public event Action<BattleUnit, BoardCell, BoardCell> Teleported;
        public event Action<BattleUnit, BattleUnit, bool> Attacked;
        public event Action<BattleUnit, BattleUnit, BattleUnit, float> ProjectileBounced;
        public event Action<BattleUnit, BattleUnit, float> ReflectedMoonLaunched;
        public event Action<BattleUnit, BattleUnit, float> KazuruRingLaunched;
        public event Action<BattleUnit, BattleUnit, int> Impacted;
        public event Action<BattleUnit, int> Healed;
        public event Action<BattleUnit, BattleUnit> CriticalImpacted;
        public event Action<BattleUnit> AttackReset;
        public event Action<BoardCell> HealingArea;
        public event Action<BattleUnit> Died;
        public event Action<BattleUnit, float> Reviving;
        public event Action<BattleUnit> Revived;
        public event Action<BattleUnit, BattleUnit> LethalImpacted;
        public event Action<BattleUnit, string> AbilityUsed;
        public event Action<BattleUnit, string, BoardCell[]> AreaEffect;
        public event Action<BoardCell, bool> JazzyBarrelDetonated;
        public event Action<BattleUnit, BoardCell, BoardCell, float> BoulderRolled;
        public event Action<CombatSimulation.FishShieldFlight> FishShieldLaunched;
        public event Action<CombatSimulation.HealingRoseFlight> HealingRoseLaunched;
        public event Action<CombatSimulation.AlvoraNoteFlight> AlvoraNoteLaunched;
        public event Action<BattleUnit, BoardCell, BoardCell, BoardCell, float, float> DashStarted;
        public event Action<BattleUnit, BoardCell, float> FlowerCastStarted;
        public event Action<BattleUnit, BoardCell, BoardCell[], float> ConesLaunched;
        public event Action<BattleUnit, BattleUnit, GumBuff, float> ColoredGumLaunched;
        public event Action<string> Sound;
        readonly Dictionary<OwnedUnit, BattleUnit> actors = new Dictionary<OwnedUnit, BattleUnit>();
        int seed = 20260911;
        string chosenMonster = "bugaloo";
        string[] chosenWhelpIds;
        AbilityAccessSnapshot localAbilityAccess = AbilityAccessSnapshot.Unrestricted;
        public bool SetLocalAbilityAccess(AbilityAccessSnapshot snapshot)
        {
            if (snapshot == null || IsOnline || (Phase != MatchPhase.Menu && Phase != MatchPhase.MatchResult)) return false;
            try { snapshot.ValidateFor(Config); } catch (ArgumentException) { return false; }
            localAbilityAccess = snapshot; return true;
        }

        public void Configure(MatchConfig config, BoardManager board, BoardWorldMapper mapper)
        {
            if(ownsRuntimeConfig&&Config!=null&&Config!=config)Destroy(Config);
            CancelRoundTransition();
            Config = config!=null&&config.Characters!=null&&config.Characters.Length>0?config.CreateRuntimeConfig():config; ownsRuntimeConfig=Config!=config; Board = board; Mapper = mapper; Phase = MatchPhase.Menu;
            if (Config != null && Config.RoundUI == null) Config.RoundUI = new RoundPresentationSettings();
            LastRoundWinner = null; RoundResultElapsed = 0; ResetTrainingState(); ResetWonRoundPresentation();
        }
        public void StartMatch(string monsterId, int matchSeed = 0)
        {
            StartMatch(monsterId, null, matchSeed);
        }
        public Func<string> SelectedLocalMap { private get; set; }
        public bool StartMatch(string monsterId, IEnumerable<string> whelpIds, int matchSeed = 0,
            string localMap = null, string rivalMap = "classic")
        {
            if (IsOnline||OnlineAdmissionPrepared) return Reject("Sal de la sala antes de iniciar otra partida.");
            CancelRoundTransition();
            localMap ??= SelectedLocalMap?.Invoke() ?? "classic";
            if(!ValidOnlineMap(localMap)||!ValidOnlineMap(rivalMap))return Reject("Elige un mapa válido.");
            Mapper.Flipped=false;
            if (Config == null) return Reject("No se cargó la configuración de la partida.");
            if (!Config.TryResolveWhelpSelection(whelpIds, out string[] selection, out string reason)) return Reject(reason);
            UnitDefinition selectedMonster = Config.Get(monsterId);
            if (selectedMonster == null || !selectedMonster.IsMonster) return Reject("Elige un Monster válido.");
            int resolvedSeed = matchSeed != 0 ? matchSeed : CreateRuntimeSeed(seed);
            PouchState nextPlayer, nextBot;
            long arenaTrophies = Math.Max(0,CurrentLocalTrophies?.Invoke() ?? 0);
            var nextBotSettings = (LocalBotSettings ?? new BotPreparationSettings()).Snapshot();
            try
            {
                nextPlayer = new PouchState(Config, resolvedSeed, monsterId, BoardSide.Blue, selection, localAbilityAccess);
                int botSeed = resolvedSeed ^ 0x45fa1;
                BotPouchSelection rival = BotPouchGenerator.CreateForTrophies(Config, botSeed, arenaTrophies, monsterId, nextBotSettings);
                nextBot = new PouchState(Config, botSeed ^ 0x6d2b79f5, rival.MonsterId, BoardSide.Red, rival.WhelpIds);
#if !ERONYA_BOT_BETA
                nextPlayer.UseSoloBalance();
                nextBot.UseSoloBalance();
#endif
            }
            catch (ArgumentException error) { return Reject(error.Message); }
            CancelMoonkenDeliveries();Simulation?.Stop(); Simulation=null;
            previousOpponent.Clear(); InitialOpponent=null;
            ClearActors(); Board.BuildBoard(); Paused = false; Time.timeScale = 1;
            seed = resolvedSeed; chosenMonster = monsterId; Round = 0; PlayerWins = BotWins = 0;
            LastRoundWinner = null; RoundResultElapsed = 0;
            chosenWhelpIds = nextPlayer.SelectedWhelpIds.ToArray();
            ResetTrainingState();
            Player = nextPlayer;
            Bot = nextBot; BotArenaTrophies = arenaTrophies; activeBotSettings = nextBotSettings;
            HostMap=localMap;GuestMap=rivalMap;
            BeginRound();
            return true;
        }
        public void Rematch() { if(IsOnline){Menu();return;} if(IsTraining){RestartTraining();return;} StartMatch(chosenMonster, chosenWhelpIds, CreateRuntimeSeed(seed), HostMap, GuestMap); }

        private static int CreateRuntimeSeed(int previous)
        {
            int value;
            do value = Guid.NewGuid().GetHashCode(); while (value == 0 || value == previous);
            return value;
        }
        public void Menu()
        {
            CancelRoundTransition();
            CancelMoonkenDeliveries();
            bool wasOnline=IsOnline&&!OnlineAdmissionPrepared;ResetAuthorityControl();IsOnline=false;onlinePrepared=onlinePreparing=false;ResetTrainingState();Mapper.Flipped=false;ResetOnlinePreparation();
            if(wasOnline)OnlineExited?.Invoke();
            Simulation?.Stop();
            Paused = false; Time.timeScale = 1; ClearActors(); Board.BuildBoard();
            previousOpponent.Clear(); InitialOpponent=null;
            Player = Bot = null; Simulation = null; Round = PlayerWins = BotWins = 0;
            LastRoundWinner = null; RoundResultElapsed = 0;
            DecisiveMusicSide = null; ResetWonRoundPresentation();
            Phase = MatchPhase.Menu; Notice = ""; Changed?.Invoke();
        }
        void BeginRound()
        {
            if(roundTransitionPending)return;
            if(Round>0&&Phase==MatchPhase.RoundResult&&RoundTransitionRequested!=null)
            {
                roundTransitionPending=true;int version=++roundTransitionVersion,previousRound=Round;
                var player=Player;var bot=Bot;bool wasOnline=IsOnline;
                RoundTransitionRequested.Invoke(()=>{
                    if(!roundTransitionPending||version!=roundTransitionVersion||!isActiveAndEnabled||IsOnline!=wasOnline||
                        Phase!=MatchPhase.RoundResult||Round!=previousRound||Player!=player||Bot!=bot)return;
                    roundTransitionPending=false;roundTransitionVersion++;BeginRoundNow();
                });
                return;
            }
            BeginRoundNow();
        }
        void BeginRoundNow()
        {
            if (Round == 0) { DecisiveMusicSide = null; ResetWonRoundPresentation(); }
            else if (!IsOnline) DecisiveMusicSide = NextDecisiveMusicSide;
            ResetOnlinePreparation();
            Simulation?.Stop();
            Simulation = null; ClearActors(); Board.BuildBoard(); Round++;
            if(Round==1)SessionId=Guid.NewGuid().ToString("N");
            LastRoundWinner = null; RoundResultElapsed = 0;
            Player.BeginPreparation(Round); Bot.BeginPreparation(Round);
            Phase = MatchPhase.Preparation; Remaining = 40; Notice = "";
            EnsureMonsterPosition(Player); EnsureMonsterPosition(Bot);
            // Each hero keeps its own role's default. FormationCells already rotates
            // that default for the rival side; it must not depend on our hero's role.
            // The rival hero's default is public; purchases and preparation moves are not.
            if(Round==1&&!IsTraining)InitialOpponent=new OpponentEcho(Bot.Monster,0);
            SyncActors(); if(!IsOnline)RunBot(Bot); SyncActors(); Changed?.Invoke();
        }
        void EnsureMonsterPosition(PouchState owner)
        {
            OwnedUnit unit = owner.Monster;
            if (unit.Location == UnitLocation.Field && Config.IsDeploymentLegal(owner.Side, unit.Deployment)) return;
            var cell = FormationCell(owner, unit);
            if (cell != null) owner.TrySetLocation(unit.Definition.Id, UnitLocation.Field, new Vector2Int(cell.X, cell.Y), out _);
        }
        BoardCell FormationCell(PouchState owner, OwnedUnit unit)
        {
            return Config.FormationCells(unit.Definition, owner.Side).Select(p => Board.GetCell(p.x,p.y)).Where(c =>
                (c.OccupiedBy == null || (actors.TryGetValue(unit, out var a) && ReferenceEquals(c.OccupiedBy, a))) &&
                !owner.Owned.Values.Any(o => o != unit && o.Location == UnitLocation.Field && o.Deployment == new Vector2Int(c.X,c.Y)))
                .FirstOrDefault();
        }
        void SyncActors()
        {
            if (Player == null || Bot == null) return;
            var all = Player.AllOwned.Concat(Bot.AllOwned).Concat(trainingTargets).Concat(brolPreparationDecoys.Values).ToList();
            foreach (var pair in actors.ToList())
                if (!all.Contains(pair.Key) || pair.Key.Location != UnitLocation.Field) RemoveActor(pair.Key, pair.Value);
            foreach (var owner in Phase == MatchPhase.Preparation ? new[] { Player } : new[] { Player, Bot })
                foreach (var owned in owner.Owned.Values)
                {
                    if (owned.Location != UnitLocation.Field || actors.ContainsKey(owned)) continue;
                    GameObject go = new GameObject(owner.Side + "-" + owned.Definition.Id);
                    go.transform.SetParent(transform, false);
                    BattleUnit actor = owned.Definition.IsMonster ? (BattleUnit)go.AddComponent<MonsterUnit>() : go.AddComponent<WhelpUnit>();
                    actor.Initialize(owner.Side + "-" + owned.Definition.Id, owner.Side, UnitStats.FromDefinition(owned.Definition, owned, false));
                    if(IsTraining&&owner==Bot&&CurrentTrainingLesson==TrainingLesson.SimpleCombat)
                    {actor.TrainingEffectMultiplier=trainingCombatOptions.StatMultiplier;TrainingTarget=actor;}
                    if (!Board.TryOccupyCell(actor, owned.Deployment.x, owned.Deployment.y)) { Dispose(go); continue; }
                    go.transform.position = Mapper.GetWorldPosition(actor.CurrentCell);
                    actors.Add(owned, actor); ActorCreated?.Invoke(actor, owned);
                }
            ReconcileBrolPreparationDecoys();
        }
        void RemoveActor(OwnedUnit owned, BattleUnit actor)
        {
            if (actor != null) { Board.ReleaseUnit(actor); actor.gameObject.SetActive(false); Dispose(actor.gameObject); }
            actors.Remove(owned);
        }
        void ClearActors()
        {
            foreach (var pair in actors.ToList()) RemoveActor(pair.Key, pair.Value);
            actors.Clear();brolPreparationDecoys.Clear();
        }
        static void Dispose(GameObject go) { if(Application.isPlaying) Destroy(go);else DestroyImmediate(go); }
        public bool Buy(int slot, long token)
        {
            if(AuthorityControlled&&(slot<0||slot>=Player.Offers.Count||Player.Offers[slot]?.Token!=token))return false;
            if(ProposeAuthority(new PreparationCommand{kind="buy",slot=slot},out var queued))return queued;
            if ((IsTraining && !TrainingEconomyAllowed) || !CanPrepare()) return false;
            bool upgrading = slot >= 0 && slot < Player.Offers.Count && Player.Offers[slot] != null && Player.Owned.ContainsKey(Player.Offers[slot].UnitId);
            bool ok = Player.TryBuy(slot, token, out string reason);
            if (ok) { SyncActors(); Notice = ""; Sound?.Invoke(upgrading ? "UI_mini_mejorar" : "UI_mini_comprar"); }
            else Reject(reason);
            if(ok)RecordOnline(new PreparationCommand{kind="buy",slot=slot}); Changed?.Invoke(); return ok;
        }
        public bool BuyAndPlace(int slot, long token, BoardCell cell, bool bench = false)
        {
            if(AuthorityControlled&&(slot<0||slot>=Player.Offers.Count||Player.Offers[slot]?.Token!=token||!bench&&(cell==null||!Board.IsManagedCell(cell))))return false;
            if(ProposeAuthority(new PreparationCommand{kind="buy-place",slot=slot,x=cell?.X??0,y=cell?.Y??0,bench=bench},out var queued))return queued;
            if ((IsTraining && !TrainingEconomyAllowed) || !CanPrepare()) return false;
            Vector2Int position = Vector2Int.zero;
            if (!bench)
            {
                if (cell == null || !Board.IsManagedCell(cell)) return Reject("La casilla no está disponible.");
                ReleaseBrolDecoyAt(cell);
                // An owned copy buys its pending Trick in place, just like tapping its offer.
                // The drop cell identifies the board; its occupant is never the upgrade target.
                if (slot >= 0 && slot < Player.Offers.Count && Player.Offers[slot] != null &&
                    Player.Owned.ContainsKey(Player.Offers[slot].UnitId)) return Buy(slot, token);
                if (cell.IsBlocked || cell.ReservedBy != null || cell.OccupiedBy != null)
                    return Reject("La casilla no está disponible.");
                position = cell.Coordinates;
            }
            bool ok = Player.TryBuyAndPlace(slot, token, bench ? UnitLocation.Bench : UnitLocation.Field, position,
                out string reason);
            if (ok)
            {
                SyncActors(); Notice = ""; Sound?.Invoke(bench ? "UI_mini_colocar" : "UI_mini_comprar");
            }
            else Reject(reason);
            if(ok)RecordOnline(new PreparationCommand{kind="buy-place",slot=slot,x=position.x,y=position.y,bench=bench}); Changed?.Invoke(); return ok;
        }
        public bool Reroll(int version)
        {
            if(AuthorityControlled&&version!=Player.OfferVersion)return false;
            if(ProposeAuthority(new PreparationCommand{kind="reroll"},out var queued))return queued;
            if ((IsTraining && !TrainingEconomyAllowed) || !CanPrepare()) return false;
            bool ok = Player.TryReroll(version, out string reason);
            if (ok) { Notice = "Nuevas ofertas"; Sound?.Invoke("UI_reroll"); } else Reject(reason);
            if(ok)RecordOnline(new PreparationCommand{kind="reroll"}); Changed?.Invoke(); return ok;
        }
        public bool UpgradeMonster()
        {
            if(ProposeAuthority(new PreparationCommand{kind="upgrade",index=-1},out var queued))return queued;
            if ((IsTraining && !TrainingEconomyAllowed) || !CanPrepare()) return false;
            bool ok = Player.TryUpgradeMonster(out string reason);
            if (ok) { Notice = "Mejora activa en el próximo combate; posición fija desde la siguiente ronda."; Sound?.Invoke("UI_mini_mejorar"); } else Reject(reason);
            if(ok)RecordOnline(new PreparationCommand{kind="upgrade",index=-1}); Changed?.Invoke(); return ok;
        }
        public bool UpgradeMonster(int index)
        {
            if(ProposeAuthority(new PreparationCommand{kind="upgrade",index=index},out var queued))return queued;
            if ((IsTraining && !TrainingEconomyAllowed) || !CanPrepare()) return false;
            bool replacing = Player.Monster.TrickCount > 0;
            if (!Player.TryUpgradeMonster(index, out string reason)) return Reject(reason);
            if (actors.TryGetValue(Player.Monster, out var hero))
                hero.Initialize(hero.UnitId, hero.Side, UnitStats.FromDefinition(Player.Monster, Round));
            RecordOnline(new PreparationCommand{kind="upgrade",index=index});
            Notice = replacing ? "Trick sustituido. +1 movimiento en esta preparación." : "Habilidad activada para el próximo combate.";
            Sound?.Invoke("UI_mini_mejorar"); Changed?.Invoke(); return true;
        }
        public bool ChooseTrick(string id, int index)
        {
            if(ProposeAuthority(new PreparationCommand{kind="choose",unit=id,index=index},out var queued))return queued;
            if ((IsTraining && !TrainingEconomyAllowed) || !CanPrepare()) return false;
            bool ok = Player.TrySelectTrick(id, index, out string reason);
            if (ok) { Notice = "Trick elegido para la próxima copia."; Sound?.Invoke("UI_seleccionar"); } else Reject(reason);
            if(ok)RecordOnline(new PreparationCommand{kind="choose",unit=id,index=index}); Changed?.Invoke(); return ok;
        }
        public bool BuyTrick(string id, int index, int slot, long token)
        {
            if(AuthorityControlled&&(slot<0||slot>=Player.Offers.Count||Player.Offers[slot]?.Token!=token))return false;
            if(ProposeAuthority(new PreparationCommand{kind="trick",unit=id,index=index,slot=slot},out var queued))return queued;
            if ((IsTraining && !TrainingEconomyAllowed) || !CanPrepare()) return false;
            bool ok = Player.TryBuyTrick(id, index, slot, token, out string reason);
            if (ok) { SyncActors(); Notice = "Mejora comprada."; Sound?.Invoke("UI_mini_mejorar"); }
            else Reject(reason);
            if(ok)RecordOnline(new PreparationCommand{kind="trick",unit=id,index=index,slot=slot}); Changed?.Invoke(); return ok;
        }
        public bool Place(string id, BoardCell cell)
            => Place(Player?.FindOwned(id,false),cell);
        public bool Place(OwnedUnit owned, BoardCell cell)
        {
            if(AuthorityControlled&&(owned==null||!Player.Owns(owned)||cell==null||!Board.IsManagedCell(cell)))return false;
            if(ProposeAuthority(new PreparationCommand{kind="place",unit=owned?.Definition.Id,x=cell?.X??0,y=cell?.Y??0,sourceBench=owned?.Location==UnitLocation.Bench},out var queued))return queued;
            if (!CanPrepare() || cell == null || !Player.Owns(owned)) return false;
            ReleaseBrolDecoyAt(cell);
            string id=owned.Definition.Id;bool sourceBench=owned.Location==UnitLocation.Bench;
            var primary=Player.FindOwned(id,false);
            if(sourceBench&&primary!=owned&&primary?.Location==UnitLocation.Field)
            {
                if(!Board.IsManagedCell(cell)||cell.IsBlocked||!Config.IsDeploymentLegal(LocalSide,cell.Coordinates))
                    return Reject("La casilla no está disponible.");
                if(!Player.TrySetLocation(owned,UnitLocation.Field,cell.Coordinates,out string mergeReason))return Reject(mergeReason);
                RecordOnline(new PreparationCommand{kind="place",unit=id,x=cell.X,y=cell.Y,sourceBench=true});
                SyncActors();Notice="";Sound?.Invoke("UI_mini_mejorar");Changed?.Invoke();return true;
            }
            actors.TryGetValue(owned, out var actor);
            if (!Board.IsManagedCell(cell) || cell.IsBlocked || (cell.ReservedBy != null && !ReferenceEquals(cell.ReservedBy, actor)))
                return Reject("La casilla no está disponible.");
            if (cell.OccupiedBy != null && !ReferenceEquals(cell.OccupiedBy, actor))
            {
                if (owned.Location != UnitLocation.Field) return Reject("La casilla está ocupada.");
                var other = Player.Owned.Values.FirstOrDefault(u => u != owned && u.Location == UnitLocation.Field && u.Deployment == cell.Coordinates);
                bool exchanged=other != null ? ExchangePlacement(owned, other) : Reject("Solo puedes intercambiar personajes propios.");
                if(exchanged)RecordOnline(new PreparationCommand{kind="place",unit=id,x=cell.X,y=cell.Y});
                return exchanged;
            }
            var pos = new Vector2Int(cell.X, cell.Y);
            Vector2Int previousCell=owned.Deployment;
            int previousMoves=owned.ReplacementMoves;
            if (!Player.TrySetLocation(owned, UnitLocation.Field, pos, out string reason)) return Reject(reason);
            if (actor != null)
            {
                if(!Board.TryRepositionUnit(actor, cell))
                {
                    // A deployed actor stayed on its original board cell.
                    owned.Deployment=previousCell;
                    owned.ReplacementMoves=previousMoves;
                    return Reject("No se puede ocupar esa casilla.");
                }
                actor.transform.position = Mapper.GetWorldPosition(cell);
            }
            RecordOnline(new PreparationCommand{kind="place",unit=id,x=cell.X,y=cell.Y,sourceBench=sourceBench});
            SyncActors(); Notice = owned.Definition.DisplayName + " colocado"; Sound?.Invoke("UI_mini_colocar"); Changed?.Invoke(); return true;
        }
        public bool Store(string id, bool bench)
            => Store(Player?.FindOwned(id,false),bench);
        public bool Store(OwnedUnit owned, bool bench)
        {
            if(AuthorityControlled&&(owned==null||!Player.Owns(owned)))return false;
            if(ProposeAuthority(new PreparationCommand{kind="store",unit=owned?.Definition.Id,bench=bench,sourceBench=owned?.Location==UnitLocation.Bench},out var queued))return queued;
            if ((IsTraining && !TrainingEconomyAllowed) || !CanPrepare() || !Player.Owns(owned)) return false;
            string id=owned.Definition.Id;bool sourceBench=owned.Location==UnitLocation.Bench;
            bool ok = Player.TrySetLocation(owned, bench ? UnitLocation.Bench : UnitLocation.Brief, Vector2Int.zero, out string reason);
            if (!ok) return Reject(reason);
            RecordOnline(new PreparationCommand{kind="store",unit=id,bench=bench,sourceBench=sourceBench});
            SyncActors(); Notice = bench ? "Whelp en el bench" : "Whelp en el Brief"; Sound?.Invoke("UI_mini_retirar"); Changed?.Invoke(); return true;
        }

        bool ValidPlacementActor(OwnedUnit unit)
        {
            if (unit.Location != UnitLocation.Field) return false;
            var cell = Board.GetCell(unit.Deployment.x, unit.Deployment.y);
            return cell != null && !cell.IsBlocked && cell.ReservedBy == null &&
                actors.TryGetValue(unit, out var actor) && actor != null && actor.ReservedCell == null &&
                ReferenceEquals(actor.CurrentCell, cell) && ReferenceEquals(cell.OccupiedBy, actor);
        }

        bool ExchangePlacement(OwnedUnit first, OwnedUnit second)
        {
            if (!ValidPlacementActor(first) || !ValidPlacementActor(second)) return Reject("La casilla no está disponible.");
            var firstActor = actors[first]; var secondActor = actors[second];
            if (!Board.CanExchangeUnits(firstActor, secondActor)) return Reject("No se pueden intercambiar esas casillas.");
            if (!Player.TryExchange(first.Definition.Id, second.Definition.Id, out var exchange, out string reason)) return Reject(reason);
            // Both model and board endpoints have been checked; no callbacks run
            // until the two actors occupy their final cells.
            Board.TryExchangeUnits(firstActor, secondActor);
            firstActor.transform.position = Mapper.GetWorldPosition(firstActor.CurrentCell);
            secondActor.transform.position = Mapper.GetWorldPosition(secondActor.CurrentCell);
            SyncActors(); Notice = "Posiciones intercambiadas"; Sound?.Invoke("UI_mini_colocar");
            PlacementExchanged?.Invoke(exchange); Changed?.Invoke(); return true;
        }
        public bool Sell(string id)
            => Sell(Player?.FindOwned(id,false));
        public bool Sell(OwnedUnit owned)
        {
            if(AuthorityControlled&&(owned==null||!Player.Owns(owned)))return false;
            if(ProposeAuthority(new PreparationCommand{kind="sell",unit=owned?.Definition.Id,sourceBench=owned?.Location==UnitLocation.Bench},out var queued))return queued;
            if ((IsTraining && !TrainingEconomyAllowed) || !CanPrepare() || !Player.Owns(owned)) return false;
            string id=owned.Definition.Id;bool sourceBench=owned.Location==UnitLocation.Bench;
            if (!Player.TrySell(owned, out string reason)) return Reject(reason);
            RecordOnline(new PreparationCommand{kind="sell",unit=id,sourceBench=sourceBench});
            SyncActors(); Notice = "Venta completada."; Sound?.Invoke("UI_mini_retirar"); Changed?.Invoke(); return true;
        }
        bool CanPrepare() => !RoundIntroductionPending && !OnlineAdmissionPrepared && (!AuthorityControlled||!AuthorityFrozen&&AuthorityPreparationOpen&&OnlinePhaseTicks<4000) && Phase == MatchPhase.Preparation && !Paused && !OnlineReady && !PreparationLocked && (!IsOnline || onlineCommands.Count<MaxPreparationCommands);
        public bool Reject(string text) { if(Phase==MatchPhase.Preparation)ReconcileBrolPreparationDecoys(); Notice = text; ActionRejected?.Invoke(text); Sound?.Invoke("reject"); Changed?.Invoke(); return false; }
        public void Ready()
        {
            if (RoundIntroductionPending || OnlineAdmissionPrepared || IsTraining || Phase != MatchPhase.Preparation || Paused || IsOnline && OnlineReady) return;
            if(IsOnline){SetReady(true);return;}
            BeginCombat();
        }
        void BeginCombat()
        {
            if (IsTraining && !trainingCombatStarting) return;
            Player.EndPreparation(); Bot.EndPreparation(); Phase = MatchPhase.Combat; Remaining = IsTraining ? 0 : CombatSimulation.TimeoutTicks * CombatSimulation.TickDuration;
            SyncActors();
            knockedOutForAudio.Clear(); blueKnockoutsForAudio = redKnockoutsForAudio = 0;
            knockoutAudioRandom = new System.Random(RoundPresentationSeed);
            previousOpponent.Clear(); InitialOpponent=null;
            foreach (var owned in Bot.Owned.Values)
                if (owned.Location == UnitLocation.Field)
                    previousOpponent.Add(new OpponentEcho(owned,Round));
            Simulation = new CombatSimulation(Board, seed ^ Round, Config.OpeningAbilityWindowSeconds, Config.Frenzy);
            Simulation.ConfigureRuleEffects(Config);
            Simulation.EronyaTiebreakSide=EronyaTiebreakSide;
            if(IsTraining&&CurrentTrainingLesson==TrainingLesson.AttacksHealth)
                Simulation.TimeoutTickLimit=TrainingEnergyCycleTickBudget();
            Simulation.CombatSound += (actor,cue) => CombatSound?.Invoke(actor,cue);
            Simulation.Displaced += snapshot => Displaced?.Invoke(snapshot);
            Simulation.Moved += (actor, from, to) => Moved?.Invoke(actor, from, to);
            Simulation.MovementTimingChanged += (actor, seconds) => MovementTimingChanged?.Invoke(actor, seconds);
            Simulation.Attacked += (actor, target, projectile) => { if(IsTraining&&actor.Side==LocalSide)TrainingAttackCount++;Attacked?.Invoke(actor,target,projectile); };
            Simulation.ProjectileBounced += (actor, origin, target, duration) => ProjectileBounced?.Invoke(actor, origin, target, duration);
            Simulation.ReflectedMoonLaunched += (actor, target, duration) => ReflectedMoonLaunched?.Invoke(actor, target, duration);
            Simulation.KazuruRingLaunched += (actor, target, duration) => KazuruRingLaunched?.Invoke(actor, target, duration);
            Simulation.MoonkensProduced += QueueMoonkenDelivery;
            Simulation.Impacted += (actor, target, damage) => { if(IsTraining&&actor.Side==LocalSide&&target.Side==RivalSide)TrainingDamageDealt+=Mathf.Max(0,damage);Impacted?.Invoke(actor,target,damage);  };
            Simulation.Healed += (actor,amount)=>Healed?.Invoke(actor,amount);
            Simulation.CriticalImpacted += (actor,target)=>CriticalImpacted?.Invoke(actor,target);
            Simulation.AttackReset += actor=>AttackReset?.Invoke(actor);
            Simulation.HealingArea += cell=>HealingArea?.Invoke(cell);
            Simulation.Died += actor => { PlayKnockoutSound(actor); Died?.Invoke(actor); };
            Simulation.Reviving += (actor, duration) => Reviving?.Invoke(actor, duration);
            Simulation.Revived += actor => { Revived?.Invoke(actor); Sound?.Invoke("revive"); };
            Simulation.LethalImpacted += (actor, target) => LethalImpacted?.Invoke(actor, target);
            Simulation.Teleported += (actor, from, to) => Teleported?.Invoke(actor, from, to);
            Simulation.AbilityUsed += (actor, effect) => {if(IsTraining&&actor.Side==LocalSide)TrainingAbilityCount++;AbilityUsed?.Invoke(actor, effect);};
            Simulation.AreaEffect += (actor, effect, cells) => AreaEffect?.Invoke(actor, effect, cells);
            Simulation.JazzyBarrelDetonated += (cell, wide) => JazzyBarrelDetonated?.Invoke(cell, wide);
            Simulation.FishShieldLaunched += flight => FishShieldLaunched?.Invoke(flight);
            Simulation.HealingRoseLaunched += flight => HealingRoseLaunched?.Invoke(flight);
            Simulation.AlvoraNoteLaunched += flight => AlvoraNoteLaunched?.Invoke(flight);
            Simulation.BoulderRolled += (actor, from, to, duration) => BoulderRolled?.Invoke(actor, from, to, duration);
            Simulation.DashStarted += (actor, from, throughTarget, to, width, duration) => DashStarted?.Invoke(actor, from, throughTarget, to, width, duration);
            Simulation.ConesLaunched += (actor,origin,cells,duration)=>ConesLaunched?.Invoke(actor,origin,cells,duration);
            Simulation.ColoredGumLaunched += (actor,target,buff,duration)=>ColoredGumLaunched?.Invoke(actor,target,buff,duration);
            Simulation.FlowerCastStarted += (actor, destination, duration) => FlowerCastStarted?.Invoke(actor, destination, duration);
            Simulation.PermanentDamageEarned += (actor, amount) =>
            {
                foreach (var pair in actors) if (pair.Value == actor)
                {
                    pair.Key.PersistentDamageBonus += amount;
                    // PermanentDamageEarned is awarded by Sepora's kill-power Trick.
                    if (pair.Key.Definition.IsMonster) pair.Key.ActiveTrickDamageBonus += amount;
                    break;
                }
            };
            Simulation.PersistentHealthAwarded += (actor, amount, fromOwnTrick) =>
            {
                foreach (var pair in actors) if (pair.Value == actor)
                {
                    pair.Key.PersistentHealthBonus += amount;
                    if (fromOwnTrick && pair.Key.Definition.IsMonster) pair.Key.ActiveTrickHealthBonus += amount;
                    break;
                }
            };
            Simulation.PositionMarked += actor =>
            {
                foreach (var pair in actors) if (pair.Value == actor) { pair.Key.MarkedPositionRound = Round; break; }
            };
            // Blotan's earned currency is paid by the delivery clock when its Moonken reaches the HUD.
            Simulation.CurrencyStolen += (side, amount) =>
            {
                PouchState recipient = side == LocalSide ? Player : Bot;
                PouchState victim = side == LocalSide ? Bot : Player;
                recipient.AddCombatCoins(-victim.AddCombatCoins(-amount));
            };
            Simulation.Summoned += (actor, definition) =>
            {
                // This view record belongs only to the combat. It never enters a player's pouch or copy pool.
                var view = new OwnedUnit(definition) { Location = UnitLocation.Field, Deployment = actor.CurrentCell.Coordinates };
                actor.transform.SetParent(transform, false);
                actor.transform.position = Mapper.GetWorldPosition(actor.CurrentCell);
                actors.Add(view, actor);
                ActorCreated?.Invoke(actor, view);
            };
            foreach (var pair in actors)
            {
                var owner = pair.Value.Side == Player.Side ? Player : Bot;
                pair.Value.CombatTeamSlot = owner.CombatTeamSlot(pair.Key.Definition.Id);
            }
            Simulation.Begin(actors.Values.ToList(), actors.Where(p=>!p.Value.IsCombatSummon&&!trainingTargets.Contains(p.Key)).ToDictionary(p => p.Value, p => p.Key));
            if(!IsTraining)Remaining=Simulation.TimeUntilTimeout;
            Notice = ""; Changed?.Invoke();
        }
        readonly HashSet<BattleUnit> knockedOutForAudio = new HashSet<BattleUnit>();
        int blueKnockoutsForAudio, redKnockoutsForAudio;
        System.Random knockoutAudioRandom;
        void PlayKnockoutSound(BattleUnit actor)
        {
            // Died is terminal; revival preparation has its own event. Finish also
            // emits Died for canceled revivals, which must never become a KO.
            if (actor == null || actor.IsAlive || actor.IsReviving ||
                Simulation == null || Simulation.Finished || actor.IsRoundFrozen ||
                !actors.Any(pair => ReferenceEquals(pair.Value, actor) &&
                    !trainingTargets.Contains(pair.Key) && (actor.IsCombatSummon || Player.Owns(pair.Key) || Bot.Owns(pair.Key))) ||
                !knockedOutForAudio.Add(actor)) return;
            int count = actor.RoundSide == BoardSide.Blue ? ++blueKnockoutsForAudio : ++redKnockoutsForAudio;
            int variant = count <= 5 ? count : knockoutAudioRandom.Next(3, 6);
            Sound?.Invoke(actor.RoundSide == LocalSide ? "KO_ally" : "KO_" + variant.ToString("00"));
        }
        void Update() { Advance(Time.unscaledDeltaTime); }
        public void Advance(float dt)
        {
            if (RoundIntroductionPending || OnlineAdmissionPrepared || AuthorityControlled&&AuthorityFrozen || Paused || dt <= 0 || float.IsNaN(dt) || float.IsInfinity(dt)) return;
            if(IsTraining){AdvanceTraining(dt);return;}
            if(IsOnline){AdvanceOnlineClock(dt);return;}
            AdvanceCore(dt);
        }
        void AdvanceCore(float dt)
        {
            AdvanceMoonkenDeliveries(dt);
            if (Phase == MatchPhase.Preparation) { Remaining = Mathf.Max(0, Remaining - dt); if (Remaining <= 0) Ready(); else if(!IsOnline&&OnlineReady){readyCountdown-=dt;if(readyCountdown<=0)BeginCombat();} }
            else if (Phase == MatchPhase.Combat)
            {
                // CombatSimulation owns the only accumulator. Its ticks stay fixed at 100 ms;
                // the fractional remainder also reaches its read-only presentation clock.
                Simulation.Step(dt);
                Remaining = Simulation.TimeUntilTimeout;
                if (Simulation.Finished) EndRound();
            }
            else if (Phase == MatchPhase.RoundResult || Phase == MatchPhase.MatchResult)
            {
                RoundResultElapsed += dt;
                float transitionDuration = RoundTransitionDuration;
                if (!IsOnline && Phase == MatchPhase.RoundResult && RoundResultElapsed >= transitionDuration) BeginRound();
            }
        }
        void EndRound()
        {
            // Re-entry cannot commit the same simulation result a second time.
            if (Phase != MatchPhase.Combat || Simulation == null || !Simulation.Finished) return;
            LastRoundWinner = Simulation.Winner;
            RoundResultElapsed = 0;
            if (LastRoundWinner == LocalSide) PlayerWins++;
            if (LastRoundWinner == RivalSide) BotWins++;
            string reason=Simulation.Reason;
            if(Simulation.Winner==RivalSide && reason=="El equipo rival perdió todas sus unidades")reason="Tu equipo perdió todas sus unidades";
            Result = (Simulation.Winner == null ? "Empate" : Simulation.Winner == LocalSide ? "¡Ronda ganada!" : "Ronda del rival") + "\n" + reason;
            Phase = PlayerWins >= WinsToWin || BotWins >= WinsToWin ? MatchPhase.MatchResult : MatchPhase.RoundResult;
            RecordWonRoundPresentation();
            Notice = ""; Sound?.Invoke("result"); Changed?.Invoke();
            if(IsOnline)OnlineRoundFinished?.Invoke();
        }
        public void NextRound() { if (!IsOnline && Phase == MatchPhase.RoundResult && !Paused) BeginRound(); }
        public void Pause(bool paused) { if(IsOnline||OnlineAdmissionPrepared)return; Paused = paused; Time.timeScale = paused ? 0 : 1; Changed?.Invoke(); }
        bool ownsRuntimeConfig;
        void OnDisable(){CancelRoundTransition();}
        void OnDestroy() { CancelRoundTransition(); Time.timeScale = 1; ResetTrainingState();if(ownsRuntimeConfig&&Config!=null)Destroy(Config); }
    }
}
