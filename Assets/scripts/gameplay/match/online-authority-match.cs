using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Board;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class PouchState
    {
        // The candidate is disposable and never replaces the confirmed seat.
        // It uses the same legal cells and prices, with a private draw history.
        internal PouchState PreviewPlacement(PreparationCommand command, BoardManager board)
        {
            if (!IsPreparation || command == null || command.bench ||
                (command.kind != "place" && command.kind != "buy-place" && command.kind != "trick" && command.kind != "buy" && command.kind != "upgrade"))
                return null;
            var next = new PouchState(this, new Dictionary<OwnedUnit,OwnedUnit>());
            return PreparationCommandRules.Apply(next,command,board,Config) ? next : null;
        }

        // Only consume an independent projection of this same seat and round.
        // The replay keeps its own collections and RNG. UI references remain valid.
        internal bool SameDraftSeat(PouchState next) =>
            next!=null && !ReferenceEquals(this,next) && IsPreparation && next.IsPreparation &&
            Side==next.Side && Round==next.Round && randomSeed==next.randomSeed &&
            Config==next.Config && Monster.Definition.Id==next.Monster.Definition.Id &&
            SelectedWhelpIds.SequenceEqual(next.SelectedWhelpIds) && offers.Length==next.offers.Length;

        internal void AdoptDraftSeat(PouchState next)
        {
            void UpdateRoster(Dictionary<string,OwnedUnit> current,Dictionary<string,OwnedUnit> incoming)
            {
                // Preserve the order chosen by the server for bank occupants.
                var old=new Dictionary<string,OwnedUnit>(current,StringComparer.Ordinal);
                current.Clear();
                foreach(var pair in incoming)
                {
                    if(!old.TryGetValue(pair.Key,out var unit))unit=new OwnedUnit(pair.Value.Definition,pair.Value.AbilityAccess);
                    CopyOwnedState(pair.Value,unit);
                    current.Add(pair.Key,unit);
                }
            }
            UpdateRoster(owned,next.owned);
            UpdateRoster(bankReserves,next.bankReserves);
            bool changed=Rerolls!=next.Rerolls;
            for(int i=0;i<offers.Length;i++)
            {
                var replacement=next.offers[i];
                if(Rerolls==next.Rerolls&&offers[i]?.UnitId==replacement?.UnitId)continue;
                offers[i]=replacement;changed=true;
            }
            if(changed)OfferVersion=next.OfferVersion;
            Coins=next.Coins;Rerolls=next.Rerolls;
            available.Clear();available.AddRange(next.available);
            if(!randomDrawBounds.SequenceEqual(next.randomDrawBounds))
            {
                random=new System.Random(randomSeed);
                randomDrawBounds.Clear();randomDrawBounds.AddRange(next.randomDrawBounds);
                foreach(int upper in randomDrawBounds)random.Next(upper);
            }
        }
    }

    public sealed partial class MatchController
    {
        // Only the private in-round draft takes this path. First load, round
        // transitions, final reveal and reconnect to another match still install
        // a complete snapshot. No intermediate frame or event exposes half a swap.
        public bool RefreshAuthorityDraft(Bo5PreparationView view,BoardSide side,string id,int matchSeed)
        {
            if(!AuthorityControlled||!IsOnline||Phase!=MatchPhase.Preparation||Simulation!=null||
                view==null||view.Round!=Round||side!=LocalSide||SessionId!=id||seed!=matchSeed||
                RoundTransitionPending||Player==null||Bot==null)return false;
            var local=side==BoardSide.Blue?view.Blue:view.Red;
            var other=side==BoardSide.Blue?view.Red:view.Blue;
            if(!Player.SameDraftSeat(local)||!Bot.SameDraftSeat(other))return false;
            // Remove only departed actors. Keep the same body through upgrades. Reserve all moving cells
            // together so either half of an exchange can arrive first.
            var moving=new List<OwnedUnit>();
            foreach(var pair in actors.ToArray())
            {
                var owned=pair.Key;var actor=pair.Value;
                if(brolPreparationDecoys.ContainsValue(owned))continue;
                if(actor==null||actor.Side!=side||!local.Owned.TryGetValue(owned.Definition.Id,out var target)||
                    target.Location!=UnitLocation.Field)
                {RemoveActor(owned,actor);continue;}
                if(owned.Copies!=target.Copies||owned.UpgradePurchasedRound!=target.UpgradePurchasedRound||
                    !owned.Tricks.SequenceEqual(target.Tricks))
                    actor.Initialize(actor.UnitId,actor.Side,MonsterPouch.Gameplay.Units.UnitStats.FromDefinition(target.Definition,target,false));
                if(owned.Deployment==target.Deployment)continue;
                Board.ReleaseUnit(actor);moving.Add(owned);
            }
            bool spentReroll=local.Rerolls<Player.Rerolls;
            Player.AdoptDraftSeat(local);Bot.AdoptDraftSeat(other);
            foreach(var unit in Player.Owned.Values)
                if(unit.Location==UnitLocation.Field)ReleaseBrolDecoyAt(Board.GetCell(unit.Deployment.x,unit.Deployment.y));
            foreach(var unit in moving)
            {
                var actor=actors[unit];
                if(!Board.TryOccupyCell(actor,unit.Deployment.x,unit.Deployment.y))return false;
                actor.transform.position=Mapper.GetWorldPosition(actor.CurrentCell);
            }
            SyncActors();
            OnlinePhaseTicks=view.Ticks;AuthorityPreparationTargetTicks=view.Ticks;
            Remaining=Math.Max(0,4000-view.Ticks)*Bo5MatchReplay.StepSeconds;
            void ReconcileDeliveries()
            {
                var prior=new List<MoonkenDelivery>(moonkenDeliveries);
                moonkenDeliveries.Clear();
                foreach(var pending in view.Deliveries)
                {
                    var recipient=pending.Side==side?Player:Bot;
                    var existing=prior.Find(x=>x.Recipient==recipient&&x.Amount==pending.Amount&&x.ShineDuration==pending.Shine);
                    if(existing!=null)prior.Remove(existing);
                    else existing=new MoonkenDelivery{Recipient=recipient,Amount=pending.Amount,ShineDuration=pending.Shine,TravelDuration=.58f};
                    existing.Elapsed=pending.Elapsed;moonkenDeliveries.Add(existing);
                }
                foreach(var stale in prior)stale.Canceled=true;
            }
            if(moonkenDeliveries.Count!=0||view.Deliveries.Length!=0)ReconcileDeliveries();
            if(spentReroll)Sound?.Invoke("UI_reroll");
            return true;
        }
    }

    public sealed partial class MatchController
    {
        public bool AuthorityControlled {get;private set;}
        public bool AuthorityFrozen {get;private set;}
        public int AuthorityPreparationTargetTicks {get;private set;}
        public bool AuthorityPreparationOpen {get;private set;}
        public event Action<PreparationCommand> AuthorityCommandProposed;
        bool authorityCommandPending;
        public bool AuthorityCommandPending => AuthorityControlled && authorityCommandPending;
        PouchState placementPreview;
        public PouchState AuthorityPlacementPreview =>
            authorityCommandPending && AuthorityControlled && IsOnline && Phase==MatchPhase.Preparation &&
            placementPreview?.Round==Round ? placementPreview : null;
        // No speculative purchase/reroll/move is committed. UI methods return that
        // the proposal was queued; only the received server draft replaces the view.
        bool ProposeAuthority(PreparationCommand command,out bool queued)
        {
            queued=false;
            if(!AuthorityControlled)return false;
            if(!CanPrepare()||authorityCommandPending||AuthorityCommandProposed==null)return true;
            placementPreview=Player.PreviewPlacement(command,Board);
            authorityCommandPending=true;queued=true;PreparationLocked=true;
            AuthorityCommandProposed.Invoke(command);Changed?.Invoke();return true;
        }
        public void SetAuthorityAvailability(bool frozen,bool preparationOpen,int preparationTicks)
        {
            if(!AuthorityControlled)return;
            AuthorityFrozen=frozen;AuthorityPreparationOpen=preparationOpen;
            AuthorityPreparationTargetTicks=Math.Max(OnlinePhaseTicks,Math.Min(12000,Math.Max(0,preparationTicks)));
            if(Phase==MatchPhase.Preparation)PreparationLocked=authorityCommandPending||!preparationOpen||OnlineReady;
        }
        public void SetAuthorityCommandPending(bool pending)
        {
            if(!pending)placementPreview=null;
            authorityCommandPending=pending;
            if(AuthorityControlled&&Phase==MatchPhase.Preparation)PreparationLocked=pending||OnlineReady||!AuthorityPreparationOpen;
            Changed?.Invoke();
        }
        public void SetAuthorityJournalSealed(bool sealedJournal)
        {if(AuthorityControlled&&Phase==MatchPhase.Preparation){OnlineReady=sealedJournal;PreparationLocked=sealedJournal||authorityCommandPending||!AuthorityPreparationOpen;Changed?.Invoke();}}
        public bool AuthorityPresentationComplete=>AuthorityControlled&&
            (Phase==MatchPhase.RoundResult||Phase==MatchPhase.MatchResult)&&
            OnlinePhaseTicks>=Bo5MatchReplay.TransitionTicks(RoundTransitionDuration);

        // Adopts an independent canonical projection, never a peer snapshot. A
        // fresh projection replaces all speculative/UI references and delivery debt.
        public bool InstallAuthorityPreparation(Bo5PreparationView view,int blueWins,int redWins,int matchSeed,
            BoardSide localSide,string matchId,string blueMap,string redMap,bool loading=false)
        {
            if(view==null||view.Blue.Side!=BoardSide.Blue||view.Red.Side!=BoardSide.Red||matchSeed==0||
                !ValidOnlineMap(blueMap)||!ValidOnlineMap(redMap)||blueWins<0||redWins<0||blueWins>=3||redWins>=3)return false;
            CancelRoundTransition();Simulation?.Stop();Simulation=null;CancelMoonkenDeliveries();ClearActors();Board.BuildBoard();
            placementPreview=null;AuthorityControlled=true;AuthorityFrozen=true;authorityCommandPending=false;AuthorityPreparationOpen=false;
            onlinePrepared=loading;onlinePreparing=false;IsOnline=!loading;ResetTrainingState();Paused=false;Time.timeScale=1;
            Player=localSide==BoardSide.Blue?view.Blue:view.Red;Bot=localSide==BoardSide.Blue?view.Red:view.Blue;
            seed=matchSeed;SessionId=matchId;Round=view.Round;PlayerWins=localSide==BoardSide.Blue?blueWins:redWins;BotWins=localSide==BoardSide.Blue?redWins:blueWins;
            Mapper.Flipped=localSide==BoardSide.Red;HostMap=blueMap;GuestMap=redMap;
            ResetOnlinePreparation();Phase=MatchPhase.Preparation;LastRoundWinner=null;RoundResultElapsed=0;
            ResetOnlineClock();OnlinePhaseTicks=view.Ticks;AuthorityPreparationTargetTicks=view.Ticks;
            Remaining=Math.Max(0,4000-view.Ticks)*Bo5MatchReplay.StepSeconds;Notice="";PreparationLocked=true;
            foreach(var pending in view.Deliveries)
                moonkenDeliveries.Add(new MoonkenDelivery {Recipient=pending.Side==localSide?Player:Bot,Amount=pending.Amount,
                    Elapsed=pending.Elapsed,ShineDuration=pending.Shine,TravelDuration=.58f});
            if(Round==1){previousOpponent.Clear();InitialOpponent=new OpponentEcho(Bot.Monster,0);DecisiveMusicSide=null;ResetWonRoundPresentation();}
            else DecisiveMusicSide=NextDecisiveMusicSide;
            SyncActors();Changed?.Invoke();return true;
        }
        // The curtain owns the replacement between rounds, just as in local play.
        // Cancellation/stale callbacks cannot resurrect a discarded match.
        public async Task<bool> TransitionAuthorityPreparationAsync(Bo5PreparationView view,int blueWins,int redWins,int matchSeed,
            BoardSide localSide,string matchId,string blueMap,string redMap,CancellationToken cancel=default)
        {
            cancel.ThrowIfCancellationRequested();
            if(!AuthorityControlled||!IsOnline||view==null||view.Round<=Round||Phase!=MatchPhase.RoundResult)
                return InstallAuthorityPreparation(view,blueWins,redWins,matchSeed,localSide,matchId,blueMap,redMap);
            if(!AuthorityPresentationComplete||roundTransitionPending)return false;
            if(RoundTransitionRequested==null)return InstallAuthorityPreparation(view,blueWins,redWins,matchSeed,localSide,matchId,blueMap,redMap);
            var done=new TaskCompletionSource<bool>();
            roundTransitionPending=true;int version=++roundTransitionVersion,previousRound=Round;
            var player=Player;var bot=Bot;
            using(cancel.Register(()=>done.TrySetCanceled()))
            {
                RoundTransitionRequested.Invoke(()=>{
                    if(done.Task.IsCompleted)return;
                    if(!roundTransitionPending||version!=roundTransitionVersion||!isActiveAndEnabled||!AuthorityControlled||!IsOnline||
                        Phase!=MatchPhase.RoundResult||Round!=previousRound||Player!=player||Bot!=bot)
                    {done.TrySetResult(false);return;}
                    done.TrySetResult(InstallAuthorityPreparation(view,blueWins,redWins,matchSeed,localSide,matchId,blueMap,redMap));
                });
                return await done.Task;
            }
        }
        public bool StartAuthorityCombat(int expectedRound)
        {
            if(!AuthorityControlled||!IsOnline||Phase!=MatchPhase.Preparation||Round!=expectedRound)return false;
            placementPreview=null;AuthorityFrozen=false;AuthorityPreparationOpen=false;authorityCommandPending=false;
            PreparationLocked=true;OnlineReady=OpponentReady=remoteRevealed=true;BeginCombat();ResetOnlineClock();return true;
        }
        void ResetAuthorityControl()
        {
            placementPreview=null;AuthorityControlled=AuthorityFrozen=AuthorityPreparationOpen=authorityCommandPending=false;AuthorityPreparationTargetTicks=0;
        }
    }
}
