using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    [Serializable] public sealed class Bo5Loadout
    {
        public string Monster;
        // Preserve selection order: PouchState keeps a separate sorted public selection.
        public string[] Whelps;
        public AbilityAccessSnapshot Access;
    }
    [Serializable] public sealed class Bo5CommandAt
    {
        public int Tick;
        public PreparationCommand Command;
    }
    [Serializable] public sealed class Bo5RoundInput
    {
        public string InputId;
        public int Round;
        public int PreparationTicks;
        public int PreviousResultTicks;
        public Bo5CommandAt[] Blue = Array.Empty<Bo5CommandAt>();
        public Bo5CommandAt[] Red = Array.Empty<Bo5CommandAt>();
    }
    public sealed class Bo5RoundReceipt
    {
        public readonly int Round, BlueWins, RedWins, CombatSteps, ResultTicks, BlueCoins, RedCoins, Summons, Deaths;
        public readonly string InputHash, InputId, MatchId, Protocol, Winner, RoundWinner, Reason, ReasonCode, State, ReceiptHash;
        public readonly int Schema=1;
        public readonly string Epoch;
        public readonly bool Complete;
        internal Bo5RoundReceipt(int round,int blue,int red,int steps,int bc,int rc,int summons,int deaths,string hash,CombatSimulation sim,string state,string inputId,string matchId,string epoch,string protocol,int resultTicks)
        {Round=round;BlueWins=blue;RedWins=red;CombatSteps=steps;ResultTicks=resultTicks;BlueCoins=bc;RedCoins=rc;Summons=summons;Deaths=deaths;InputHash=hash;InputId=inputId;MatchId=matchId;Epoch=epoch;Protocol=protocol;RoundWinner=sim.Winner?.ToString()??"draw";Reason=sim.Reason;ReasonCode=sim.EronyaRoundTimedOut||sim.TimeoutResult!=null?"combat_timeout":"combat_elimination";State=state;Complete=blue>=3||red>=3;Winner=Complete?(blue>=3?"Blue":"Red"):null;ReceiptHash=Bo5MatchReplay.Hash(hash+"|"+steps+"|"+resultTicks+"|"+Round+"|"+blue+"|"+red+"|"+RoundWinner+"|"+Reason+"|"+state);}
    }
    public sealed partial class PouchState
    {
        internal PouchState CopyForAuthorityView()=>new PouchState(this,new Dictionary<OwnedUnit,OwnedUnit>());
        // Reuse the existing private clone/commit implementation across round boundaries.
        // Temporary marker is scoped synchronously; failed validation restores source exactly.
        internal bool TryApplyBo5Journal(Func<PouchState,bool> apply)
        {
            bool was=IsPreparation, committed=false;IsPreparation=true;
            try{return committed=TryApplyPreparationJournal(candidate=>{candidate.IsPreparation=was;return apply(candidate);});}
            finally{if(!committed)IsPreparation=was;}
        }
    }
    // In-process trusted replay. NOT an authentication boundary, reward ledger or network DTO parser.
    // The caller freezes/pins catalogue, statuses, versions, seed, loadouts and clock before construction.
    public sealed class Bo5DeliveryView
    {
        public readonly string SourceId; public readonly BoardSide Side; public readonly int Amount; public readonly float Elapsed,Shine;
        internal Bo5DeliveryView(string id,BoardSide side,int amount,float elapsed,float shine)
        {SourceId=id;Side=side;Amount=amount;Elapsed=elapsed;Shine=shine;}
    }
    public sealed class Bo5PreparationView
    {
        public readonly PouchState Blue,Red; public readonly int Round,Ticks; public readonly Bo5DeliveryView[] Deliveries;
        internal Bo5PreparationView(PouchState b,PouchState r,int round,int ticks,Bo5DeliveryView[] deliveries)
        {Blue=b;Red=r;Round=round;Ticks=ticks;Deliveries=deliveries;}
    }
    public sealed class Bo5MatchReplay : IDisposable
    {
        public const string ClockVersion="bo5-clock-10ms-v1";
        public const float StepSeconds=.01f;
        // Presentation expressions round explicitly; ceil consumes their binary32 quotient.
        public static int TransitionTicks(float seconds)
        {
            if(float.IsNaN(seconds)||float.IsInfinity(seconds)||seconds<0||seconds>600)
                throw new ArgumentOutOfRangeException(nameof(seconds));
            return Mathf.CeilToInt(seconds/StepSeconds);
        }
        readonly MatchConfig config;
        readonly string identity;
        readonly int seed;
        readonly string matchId,protocol;
        readonly string epoch;
        public int PreviousResultTicks {get;private set;}
        readonly GameObject boardObject;
        readonly List<GameObject> objects=new List<GameObject>();
        readonly Dictionary<OwnedUnit,BattleUnit> actors=new Dictionary<OwnedUnit,BattleUnit>();
        readonly List<Delivery> deliveries=new List<Delivery>();
        readonly Dictionary<int,Bo5RoundReceipt> receipts=new Dictionary<int,Bo5RoundReceipt>();
        public BoardManager Board {get;}
        public PouchState Blue {get;}
        public PouchState Red {get;}
        public CombatSimulation Simulation {get;private set;}
        public int Round {get;private set;}=1;
        public int BlueWins {get;private set;}
        public int RedWins {get;private set;}
        public bool Complete=>BlueWins>=3||RedWins>=3;
        public int PendingDeliveries=>deliveries.Count;
        public int PendingMoonkensAmount=>deliveries.Sum(d=>d.Amount);
        public IReadOnlyCollection<BattleUnit> Actors=>actors.Values.ToArray();
        public int TotalMoonkensProduced {get;private set;}
        public int TotalCoinsStolen {get;private set;}
        public int TotalPersistentHealth {get;private set;}
        public int TotalPermanentDamage {get;private set;}
        public int TotalBrolDecoys {get;private set;}
        bool disposed, faulted;
        sealed class Delivery {public string SourceId;public BoardSide Side; public int Amount; public float Elapsed,Shine; public Delivery Copy()=>new Delivery{SourceId=SourceId,Side=Side,Amount=Amount,Elapsed=Elapsed,Shine=Shine};}
        // Existing local diagnostic callers may use positive numeric epochs; the
        // actual coordinator contract is an opaque string, never a numeric conversion.
        public Bo5MatchReplay(MatchConfig config,int seed,Bo5Loadout blue,Bo5Loadout red,string matchId,string mechanics,string abilitySignature,string catalogueHash,string protocol,long epoch)
            :this(config,seed,blue,red,matchId,mechanics,abilitySignature,catalogueHash,protocol,epoch>0?epoch.ToString(CultureInfo.InvariantCulture):throw new ArgumentOutOfRangeException(nameof(epoch))){}
        public static bool ValidEpoch(string value)=>value!=null&&value.Length>=1&&value.Length<=96&&value.All(c=>c>='a'&&c<='z'||c>='A'&&c<='Z'||c>='0'&&c<='9'||c=='_'||c=='-');
        public Bo5MatchReplay(MatchConfig config,int seed,Bo5Loadout blue,Bo5Loadout red,string matchId,string mechanics,string abilitySignature,string catalogueHash,string protocol,string epoch)
        {
            if(config==null||seed==0||string.IsNullOrWhiteSpace(matchId)||string.IsNullOrWhiteSpace(catalogueHash)||string.IsNullOrWhiteSpace(protocol)||!ValidEpoch(epoch)||mechanics!=EronyaMechanics.Version||abilitySignature!=EronyaAbilityParameters.Signature)
                throw new ArgumentException("Missing or incompatible trusted match metadata.");
            if(blue?.Access==null||red?.Access==null||blue.Whelps==null||red.Whelps==null)throw new ArgumentException("Explicit trusted loadouts/access required.");
            if((config.RoundUI?.WinsToWin??3)!=3)throw new ArgumentException("This contract requires first to three.");
            this.config=config;this.seed=seed;this.matchId=matchId;this.protocol=protocol;this.epoch=epoch;
            Blue=new PouchState(config,seed,blue.Monster,BoardSide.Blue,blue.Whelps,blue.Access);
            Red=new PouchState(config,seed^0x45fa1,red.Monster,BoardSide.Red,red.Whelps,red.Access);
            identity=matchId+"|"+epoch+"|"+protocol+"|"+seed+"|"+mechanics+"|"+abilitySignature+"|"+catalogueHash+"|"+ClockVersion+"|"+LoadoutKey(blue)+"|"+LoadoutKey(red);
            boardObject=new GameObject("bo5-board");Board=boardObject.AddComponent<BoardManager>();
            BeginPreparation();
        }
        static string LoadoutKey(Bo5Loadout l)=>l.Monster+":"+string.Join(",",l.Whelps)+":"+l.Access.Canonical;
        void BeginPreparation()
        {
            Simulation?.Stop();Simulation=null;ClearActors();Board.BuildBoard();
            if(!Blue.BeginPreparation(Round)||!Red.BeginPreparation(Round))throw new InvalidOperationException("Non-sequential preparation.");
            EnsureMonster(Blue);EnsureMonster(Red);
        }
        void EnsureMonster(PouchState p)
        {
            var u=p.Monster;
            if(u.Location==UnitLocation.Field&&config.IsDeploymentLegal(p.Side,u.Deployment))return;
            foreach(var pos in config.FormationCells(u.Definition,p.Side))
            {
                var cell=Board.GetCell(pos.x,pos.y);
                if(cell!=null&&cell.OccupiedBy==null&&!p.Owned.Values.Any(o=>o!=u&&o.Location==UnitLocation.Field&&o.Deployment==pos))
                {p.TrySetLocation(u.Definition.Id,UnitLocation.Field,pos,out _);return;}
            }
        }
        // Validates the entire pair privately. An illegal tail cannot pay deliveries,
        // consume randomness, modify either pouch or advance the round.
        bool TryPreparation(Bo5RoundInput input,out List<Delivery> resulting,Action<PouchState,Bo5CommandAt,int,int> visit=null,bool commit=true,CancellationToken cancellation=default,Action<PouchState,PouchState> prepared=null)
        {
            var pending=deliveries.Select(d=>d.Copy()).ToList();bool preparedReady=false;
            bool ok=Blue.TryApplyBo5Journal(b=>Red.TryApplyBo5Journal(r=>
            {
                AdvanceDeliveries(pending,input.PreviousResultTicks,b,r,cancellation);
                if(input.Round>1)
                {
                    if(!b.BeginPreparation(input.Round)||!r.BeginPreparation(input.Round))return false;
                    EnsureCandidateMonster(b);EnsureCandidateMonster(r);
                }
                int elapsed=0,bi=0,ri=0;
                while(bi<input.Blue.Length||ri<input.Red.Length)
                {
                    int bt=bi<input.Blue.Length?input.Blue[bi].Tick:int.MaxValue;
                    int rt=ri<input.Red.Length?input.Red[ri].Tick:int.MaxValue;
                    cancellation.ThrowIfCancellationRequested();
                    int next=Math.Min(bt,rt);AdvanceDeliveries(pending,next-elapsed,b,r,cancellation);elapsed=next;
                    if(bt==next){int index=bi++;if(visit!=null)visit(b,input.Blue[index],0,index);else if(!PreparationCommandRules.Apply(b,input.Blue[index].Command,Board,config))return false;}
                    else {int index=ri++;if(visit!=null)visit(r,input.Red[index],1,index);else if(!PreparationCommandRules.Apply(r,input.Red[index].Command,Board,config))return false;}
                }
                AdvanceDeliveries(pending,input.PreparationTicks-elapsed,b,r,cancellation);prepared?.Invoke(b,r);preparedReady=true;return commit;
            }));
            resulting=(ok||!commit&&preparedReady)?pending:null;return commit?ok:preparedReady;
        }
        void EnsureCandidateMonster(PouchState p)=>EnsureMonster(p);
        // Authority-only preflight: rejected proposals are no-ops. Validation uses the
        // same ordered clock/delivery/bootstrap path, and rolls both pouches back.
        // Each proposal gets its own transaction so a failed operation cannot spend.
        public Bo5RoundInput FilterRoundCommands(Bo5RoundInput input,out int[] acceptedBlue,out int[] acceptedRed,CancellationToken cancellation=default)
        {
            cancellation.ThrowIfCancellationRequested();Validate(input);
            if(disposed||faulted||Complete||input.Round!=Round||input.PreviousResultTicks!=PreviousResultTicks)throw new InvalidOperationException("Unexpected authority preparation.");
            var blue=new List<int>();var red=new List<int>();
            bool ready=TryPreparation(input,out _,(p,command,side,index)=>
            {
                if(p.TryApplyBo5Journal(candidate=>PreparationCommandRules.Apply(candidate,command.Command,Board,config)))
                    (side==0?blue:red).Add(index);
            },false,cancellation);
            if(!ready)throw new InvalidOperationException("Authority preparation unavailable.");
            acceptedBlue=blue.ToArray();acceptedRed=red.ToArray();
            return new Bo5RoundInput{InputId=input.InputId,Round=input.Round,PreparationTicks=input.PreparationTicks,PreviousResultTicks=input.PreviousResultTicks,
                Blue=blue.Select(i=>input.Blue[i]).ToArray(),Red=red.Select(i=>input.Red[i]).ToArray()};
        }
        public Bo5RoundReceipt RunRound(Bo5RoundInput input,CancellationToken cancellation=default)
            =>RunRoundBatches(input,cancellation).Last();

        // Drain synchronously for authority callers. Unity may pause at a null checkpoint
        // between complete steps. Only the final non-null value is a committed receipt.
        public IEnumerable<Bo5RoundReceipt> RunRoundBatches(Bo5RoundInput input,CancellationToken cancellation=default)
        {
            if(disposed||faulted)throw new InvalidOperationException("Replay unavailable; rebuild from sealed prefix.");
            cancellation.ThrowIfCancellationRequested();Validate(input);string hash=InputHash(input);
            if(receipts.TryGetValue(input.Round,out var previous))
            {if(previous.InputHash!=hash)throw new InvalidOperationException("Conflicting retry.");yield return previous;yield break;}
            if(Complete||input.Round!=Round||input.PreviousResultTicks!=PreviousResultTicks)throw new InvalidOperationException("Unexpected round or completed match.");
            if(!TryPreparation(input,out var pending,cancellation:cancellation))throw new ArgumentException("Illegal preparation journal.");
            // From here the pouches are mutated. Reject re-entry and leave a cancelled,
            // failed or abandoned iterator unusable until rebuilt from the sealed prefix.
            faulted=true;
            deliveries.Clear();deliveries.AddRange(pending);
            if(input.Round>1){Simulation?.Stop();Simulation=null;ClearActors();Board.BuildBoard();}
            Blue.EndPreparation();Red.EndPreparation();
            {
                CreateActors(Blue);CreateBrolDecoys(Blue);CreateActors(Red);CreateBrolDecoys(Red);
                int summons=0,deaths=0,combatRound=Round;
                Simulation=new CombatSimulation(Board,seed^Round,config.OpeningAbilityWindowSeconds,config.Frenzy);
                Simulation.ConfigureRuleEffects(config);Simulation.EronyaTiebreakSide=(BoardSide)EronyaRoundRules.TokenSide(seed,Round);
                Simulation.PermanentDamageEarned+=(actor,n)=>{TotalPermanentDamage+=n;var u=Find(actor);if(u!=null){u.PersistentDamageBonus+=n;if(u.Definition.IsMonster)u.ActiveTrickDamageBonus+=n;}};
                Simulation.PersistentHealthAwarded+=(actor,n,own)=>{TotalPersistentHealth+=n;var u=Find(actor);if(u!=null){u.PersistentHealthBonus+=n;if(own&&u.Definition.IsMonster)u.ActiveTrickHealthBonus+=n;}};
                Simulation.PositionMarked+=actor=>{var u=Find(actor);if(u!=null)u.MarkedPositionRound=combatRound;};
                Simulation.CurrencyStolen+=(side,n)=>{var recipient=side==BoardSide.Blue?Blue:Red;var victim=side==BoardSide.Blue?Red:Blue;int stolen=-victim.AddCombatCoins(-n);recipient.AddCombatCoins(stolen);TotalCoinsStolen+=stolen;};
                Simulation.MoonkensProduced+=(actor,n)=>
                {
                    TotalMoonkensProduced+=n;
                    float shine=AbilityTiming.Duration(actor.BaseStats,actor.BaseStats.HasEffect("blotun-moonken-generation")?"blotun-moonken-generation":"blotan-income",.72f);
                    deliveries.Add(new Delivery{SourceId=actor.UnitId,Side=actor.Side,Amount=n,Shine=shine>0?shine:.72f});
                };
                Simulation.Died+=actor=>deaths++;
                Simulation.Summoned+=(actor,definition)=>
                {summons++;objects.Add(actor.gameObject);actors.Add(new OwnedUnit(definition){Location=UnitLocation.Field,Deployment=actor.CurrentCell.Coordinates},actor);};
                foreach(var pair in actors)pair.Value.CombatTeamSlot=(pair.Value.Side==BoardSide.Blue?Blue:Red).CombatTeamSlot(pair.Key.Definition.Id);
                Simulation.Begin(actors.Values.ToList(),actors.Where(p=>!p.Value.IsCombatSummon).ToDictionary(p=>p.Value,p=>p.Key));
                int steps=0;
                while(!Simulation.Finished&&steps<10000)
                {
#if UNITY_5_3_OR_NEWER
                    if(steps%10==0)
                    {
                        yield return null;
                        if(disposed)throw new ObjectDisposedException(nameof(Bo5MatchReplay));
                    }
#endif
                    cancellation.ThrowIfCancellationRequested();
                    AdvanceDeliveries(deliveries,1,Blue,Red,cancellation);Simulation.Step(StepSeconds);steps++;
                }
                cancellation.ThrowIfCancellationRequested();
                if(!Simulation.Finished)throw new InvalidOperationException("Combat safety budget exceeded; no result committed.");
                if(Simulation.Winner==BoardSide.Blue)BlueWins++;if(Simulation.Winner==BoardSide.Red)RedWins++;
                bool health=Simulation.EronyaRoundCompared||(Simulation.TimeoutResult!=null&&Simulation.HealthSummary.BlueTotal>0&&Simulation.HealthSummary.RedTotal>0);
                float transition=config.RoundUI?.TransitionDurationFor(health,Simulation.HealthSummary?.Contributions.Count??0)??1.74f;
                PreviousResultTicks=TransitionTicks(transition);
                var receipt=new Bo5RoundReceipt(Round,BlueWins,RedWins,steps,Blue.Coins,Red.Coins,summons,deaths,hash,Simulation,CaptureState(),input.InputId,matchId,epoch,protocol,PreviousResultTicks);
                receipts.Add(Round,receipt);Round++;faulted=false;
                yield return receipt;
            }
        }
        // Independent disposable client projection. Source replay, RNG and receipts stay unchanged.
        // Use a filtered input. The same preparation transaction pays deliveries, begins
        // the round and applies commands in exactly the authority order before cloning.
        public Bo5PreparationView CreatePreparationView(Bo5RoundInput filtered,CancellationToken cancellation=default)
        {
            Validate(filtered);
            if(disposed||faulted||Complete||filtered.Round!=Round||filtered.PreviousResultTicks!=PreviousResultTicks)
                throw new InvalidOperationException("Unexpected authority view.");
            PouchState blue=null,red=null;
            if(!TryPreparation(filtered,out var pending,commit:false,cancellation:cancellation,
                prepared:(b,r)=>{blue=b.CopyForAuthorityView();red=r.CopyForAuthorityView();}))
                throw new InvalidOperationException("Illegal authority view.");
            return new Bo5PreparationView(blue,red,filtered.Round,filtered.PreparationTicks,
                pending.Select(d=>new Bo5DeliveryView(d.SourceId,d.Side,d.Amount,d.Elapsed,d.Shine)).ToArray());
        }
        OwnedUnit Find(BattleUnit actor)=>actors.FirstOrDefault(p=>p.Value==actor).Key;
        void CreateActors(PouchState p)
        {
            foreach(var own in p.Owned.Values)
            {
                if(own.Location!=UnitLocation.Field)continue;
                var go=new GameObject(p.Side+"-"+own.Definition.Id);objects.Add(go);
                BattleUnit actor=own.Definition.IsMonster?(BattleUnit)go.AddComponent<MonsterUnit>():go.AddComponent<WhelpUnit>();
                actor.Initialize(go.name,p.Side,UnitStats.FromDefinition(own.Definition,own,false));
                if(!Board.TryOccupyCell(actor,own.Deployment.x,own.Deployment.y))throw new InvalidOperationException("Invalid authoritative deployment.");
                actors.Add(own,actor);
            }
        }
        void CreateBrolDecoys(PouchState p)
        {
            foreach(var own in p.Owned.Values)
            {
                if(own.Definition.BaseAbility?.EffectId!=BrolReworkDefinition.Main||own.Location!=UnitLocation.Field||own.PreviousDeploymentRound!=Round-1||Round<=1||own.Deployment==own.PreviousDeployment||p.Owned.Values.Any(u=>u.Location==UnitLocation.Field&&u.Deployment==own.PreviousDeployment))continue;
                var cell=Board.GetCell(own.PreviousDeployment.x,own.PreviousDeployment.y);
                if(cell==null||cell.IsBlocked||cell.ReservedBy!=null||cell.OccupiedBy!=null)continue;
                int hp=Mathf.Max(1,Mathf.RoundToInt(AbilityBalance.Resolve(own.Definition.PassiveAbility).First(v=>v.Key=="health").Value));
                var def=BrolReworkDefinition.TreeDefinition(hp);var view=new OwnedUnit(def){Location=UnitLocation.Field,Deployment=cell.Coordinates};
                var go=new GameObject(p.Side+"-arboreo/brol-tree-decoy");objects.Add(go);var actor=go.AddComponent<WhelpUnit>();actor.Initialize(go.name,p.Side,UnitStats.FromDefinition(def),true);
                if(Board.TryOccupyCell(actor,cell)){actors.Add(view,actor);TotalBrolDecoys++;}
            }
        }
        static void AdvanceDeliveries(List<Delivery> pending,int ticks,PouchState b,PouchState r,CancellationToken cancellation=default)
        {
            for(int tick=0;tick<ticks;tick++){if((tick&63)==0)cancellation.ThrowIfCancellationRequested();for(int i=pending.Count-1;i>=0;i--)
            {var d=pending[i];d.Elapsed+=StepSeconds;if(d.Elapsed+.00001f<d.Shine+.58f)continue;(d.Side==BoardSide.Blue?b:r).AddCombatCoins(d.Amount);pending.RemoveAt(i);}}
        }
        static void Validate(Bo5RoundInput i)
        {
            if(i==null||string.IsNullOrWhiteSpace(i.InputId)||i.InputId.Length>128||i.Round<1||i.Round>100||i.PreparationTicks<0||i.PreparationTicks>12000||i.PreviousResultTicks<0||i.PreviousResultTicks>60000||(i.Round==1&&i.PreviousResultTicks!=0))throw new ArgumentException("Invalid round clock.");
            foreach(var journal in new[]{i.Blue,i.Red})
            {if(journal==null||journal.Length>256)throw new ArgumentException("Invalid journal size.");int last=0;foreach(var at in journal){if(at?.Command==null||at.Tick<last||at.Tick>i.PreparationTicks||at.Tick>=4000)throw new ArgumentException("Invalid command clock.");last=at.Tick;}}
        }
        string InputHash(Bo5RoundInput i)
        {
            var parent=i.Round==1?"origin":receipts.TryGetValue(i.Round-1,out var p)?p.ReceiptHash:"missing-prefix";
            var s=new StringBuilder(identity).Append('|').Append(parent).Append('|').Append(i.InputId.Length).Append(':').Append(i.InputId).Append('|').Append(i.Round).Append('|').Append(i.PreparationTicks).Append('|').Append(i.PreviousResultTicks);
            foreach(var journal in new[]{i.Blue,i.Red}){s.Append('|');foreach(var at in journal){var c=at.Command;s.Append(at.Tick).Append(':').Append(c.kind?.Length??-1).Append(':').Append(c.kind).Append(':').Append(c.unit?.Length??-1).Append(':').Append(c.unit).Append(':').Append(c.slot).Append(':').Append(c.index).Append(':').Append(c.x).Append(':').Append(c.y).Append(':').Append(c.bench).Append(':').Append(c.sourceBench).Append(';');}}
            return Hash(s.ToString());
        }
        public static string Hash(string s){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-","");}
        public string CaptureDeliveryState()=>string.Join("|",deliveries.Select(d=>d.SourceId+":"+d.Side+":"+d.Amount+":"+FloatBits(d.Elapsed)+":"+FloatBits(d.Shine)+":"+FloatBits(.58f)));
        static string FloatBits(float value)=>BitConverter.ToInt32(BitConverter.GetBytes(value),0).ToString("X8",CultureInfo.InvariantCulture);
        public string CaptureState()
        {
            var s=new StringBuilder();
            foreach(var p in new[]{Blue,Red})
            {
                s.Append(p.Side).Append(':').Append(p.Coins).Append(':').Append(p.PoolCount).Append(':').Append(p.Rerolls).Append('|');
                // UI stale-command generations are process-local, never receipt input.
                // Preserve the actual ordered finite offers instead.
                s.Append("offers[");foreach(var offer in p.Offers)s.Append(offer?.UnitId??"null").Append(';');s.Append("]|");
                foreach(var u in p.AllOwned.OrderBy(u=>u.Definition.Id,StringComparer.Ordinal).ThenBy(u=>(int)u.Location))
                {s.Append(u.Definition.Id).Append(':').Append(u.Copies).Append(':').Append(u.Paid).Append(':').Append(u.BankRefunded).Append(':').Append(u.BankReservedCost).Append(':').Append(u.Location).Append(':').Append(u.Deployment.x).Append(',').Append(u.Deployment.y).Append(':').Append(u.PersistentDamageBonus).Append(':').Append(u.PersistentHealthBonus).Append(':').Append(u.ActiveTrickDamageBonus).Append(':').Append(u.ActiveTrickHealthBonus).Append(':').Append(u.MarkedPositionRound).Append(':').Append(u.PreviousDeploymentRound).Append(':').Append(u.PreviousDeployment.x).Append(',').Append(u.PreviousDeployment.y).Append(':').Append(p.CombatTeamSlot(u.Definition.Id));foreach(var t in u.Tricks)s.Append(t?'1':'0');s.Append('|');}
            }
            foreach(var a in actors.Values.OrderBy(a=>a.UnitId,StringComparer.Ordinal))s.Append(a.UnitId).Append(':').Append(a.PreciseHealth.ToString(CultureInfo.InvariantCulture)).Append(':').Append(a.CurrentCell?.X).Append(',').Append(a.CurrentCell?.Y).Append(':').Append(a.CombatTeamSlot).Append('|');
            foreach(var d in deliveries)s.Append("delivery:").Append(d.SourceId).Append('/').Append(d.Side).Append(':').Append(d.Amount).Append(':').Append(d.Elapsed.ToString("R",CultureInfo.InvariantCulture)).Append(':').Append(d.Shine.ToString("R",CultureInfo.InvariantCulture)).Append('|');
            return s.ToString();
        }
        void ClearActors(){foreach(var go in objects)UnityEngine.Object.DestroyImmediate(go);objects.Clear();actors.Clear();}
        public void Dispose(){if(disposed)return;disposed=true;Simulation?.Stop();ClearActors();UnityEngine.Object.DestroyImmediate(boardObject);}
    }
}
