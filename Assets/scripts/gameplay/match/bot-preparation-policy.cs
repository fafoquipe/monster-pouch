using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    [Serializable]
    public sealed class BotPreparationSettings
    {
        [Range(0,100), Tooltip("Probabilidad de líder de Eronya si también hay Monsters elegibles.")]
        public int EronyaHeroPercent = 90;
        [Range(0,100), Tooltip("Preferencia por piezas Erony cuando también hay Whelps elegibles.")]
        public int EronyaPiecePercent = 90;
        [Range(0,4)] public int MaximumRerolls = 3;
        [Range(0,100)] public int ReplacementPercent = 25;
        [Range(0,100)] public int ExchangePercent = 25;
        public BotPreparationSettings Snapshot() => (BotPreparationSettings)MemberwiseClone();
    }

    /// <summary>Local bot decisions. Only the supplied pouch and legal cell availability are visible.</summary>
    public static class BotPreparationPolicy
    {
        sealed class Decision
        {
            public string Id;
            public int Weight;
            public Func<bool> Apply;
        }

        public static void Prepare(PouchState owner, int seed, BotPreparationSettings settings = null,
            Func<OwnedUnit, Vector2Int, bool> cellAvailable = null)
        {
            if (owner == null || !owner.IsPreparation) return;
            settings = settings ?? new BotPreparationSettings();
            var random = new System.Random(unchecked(seed ^ owner.Round * 7919 ^ (int)owner.Side * 104729));
            // Never consume the offer RNG or Unity's global random stream.
            Reposition(owner, random, cellAvailable);
            if (owner.Round > 1 && random.Next(100) < Percent(settings.ExchangePercent))
                Exchange(owner, random, cellAvailable);
            bool replaced = false, heroPurchased = false;
            bool mayReplace = owner.Round > 1 && random.Next(100) < Percent(settings.ReplacementPercent);
            var acquired = new HashSet<string>(StringComparer.Ordinal);
            int rerolls = 0;
            // A finite action budget also covers zero-cost authored units and Tricks.
            for (int step = 0; step < 32; step++)
            {
                var pieces = new List<Decision>();
                int fieldCount = owner.Owned.Values.Count(u => !u.Definition.IsMonster && u.Location == UnitLocation.Field);
                foreach (var unit in owner.AllOwned.OrderBy(u => u.Definition.Id, StringComparer.Ordinal).ToArray())
                {
                    if (unit.Definition.IsMonster || unit.Location == UnitLocation.Field || unit.IsPositionLocked(owner.Round)) continue;
                    int cost = owner.GetDeploymentCost(unit);
                    if (cost < 0 || cost > owner.Coins) continue;
                    // A separate bank copy may legally fuse with its deployed copy.
                    var primary = owner.FindOwned(unit.Definition.Id, false);
                    if (primary != unit && primary?.Location == UnitLocation.Field)
                        pieces.Add(new Decision { Id=unit.Definition.Id, Weight=2,
                            Apply=()=>owner.TrySetLocation(unit,UnitLocation.Field,primary.Deployment,out _) });
                    else if (fieldCount < MatchConfig.MaxFieldWhelps &&
                        TryChooseCell(owner,unit,random,cellAvailable,out var cell))
                        pieces.Add(new Decision { Id=unit.Definition.Id, Weight=6,
                            Apply=()=>owner.TrySetLocation(unit,UnitLocation.Field,cell,out _) });
                }
                for (int slot = 0; slot < owner.Offers.Count; slot++)
                {
                    var offer = owner.Offers[slot];
                    if (offer == null) continue;
                    int index = slot;
                    var definition = owner.Config.Get(offer.UnitId);
                    if (definition == null || definition.IsMonster) continue;
                    var existing = owner.FindOwned(offer.UnitId, false);
                    if (existing != null)
                    {
                        // Banked pieces are paid on deployment; don't buy an invisible extra investment.
                        if (existing.Location == UnitLocation.Bench) continue;
                        var tricks = Enumerable.Range(0,3).Where(t=>owner.CanBuyTrick(offer.UnitId,t,index,offer.Token,out _)).ToArray();
                        if (tricks.Length == 0) continue;
                        int trick = tricks[random.Next(tricks.Length)];
                        pieces.Add(new Decision { Id=offer.UnitId, Weight=2,
                            Apply=()=>owner.TryBuyTrick(offer.UnitId,trick,index,offer.Token,out _) });
                        continue;
                    }
                    int price = owner.GetOfferCost(index);
                    if (price < 0) continue;
                    var incoming = new OwnedUnit(definition, owner.AbilityAccess);
                    if (fieldCount < MatchConfig.MaxFieldWhelps && price <= owner.Coins &&
                        TryChooseCell(owner,incoming,random,cellAvailable,out var destination))
                    {
                        pieces.Add(new Decision { Id=offer.UnitId, Weight=6, Apply=()=> {
                            bool ok=owner.TryBuyAndPlace(index,offer.Token,UnitLocation.Field,destination,out _);
                            if(ok)acquired.Add(offer.UnitId); return ok;
                        }});
                    }
                    else if (mayReplace && !replaced && fieldCount == MatchConfig.MaxFieldWhelps)
                    {
                        foreach(var outgoing in owner.Owned.Values.OrderBy(u=>u.Definition.Id,StringComparer.Ordinal))
                        {
                            if(outgoing.Definition.IsMonster || outgoing.Location!=UnitLocation.Field ||
                                outgoing.IsPositionLocked(owner.Round) || acquired.Contains(outgoing.Definition.Id) ||
                                (long)owner.Coins+outgoing.SaleRefund<price ||
                                !Available(cellAvailable,outgoing,outgoing.Deployment)) continue;
                            var target=outgoing.Deployment;
                            // Selling plus buying is atomic. Failure preserves offers, coins, units and RNG.
                            pieces.Add(new Decision { Id=offer.UnitId, Weight=1, Apply=()=> {
                                bool ok=owner.TryApplyPreparationJournal(copy=>
                                    copy.TrySell(outgoing.Definition.Id,out _) &&
                                    copy.TryBuyAndPlace(index,offer.Token,UnitLocation.Field,target,out _));
                                if(ok){replaced=true;acquired.Add(offer.UnitId);} return ok;
                            }});
                        }
                    }
                }
                var heroTricks = heroPurchased ? Array.Empty<int>() : Enumerable.Range(0,3).Where(owner.CanUpgradeMonster).ToArray();
                if (heroTricks.Length > 0 && (pieces.Count == 0 || random.Next(100) < 20))
                {
                    heroPurchased = owner.TryUpgradeMonster(heroTricks[random.Next(heroTricks.Length)],out _);
                    if(heroPurchased)continue;
                }
                if (pieces.Count > 0)
                {
                    var eronys=pieces.Where(d=>EronyaRoster.IsId(d.Id)).ToList();
                    var whelps=pieces.Where(d=>!EronyaRoster.IsId(d.Id)).ToList();
                    var pool=eronys.Count==0?whelps:whelps.Count==0?eronys:
                        random.Next(100)<Percent(settings.EronyaPiecePercent)?eronys:whelps;
                    int roll=random.Next(pool.Sum(d=>d.Weight));
                    var chosen=pool[pool.Count-1];
                    foreach(var decision in pool){roll-=decision.Weight;if(roll<0){chosen=decision;break;}}
                    if(chosen.Apply())continue;
                    break; // No busy retry on an unexpected rejection.
                }
                if (rerolls >= Math.Max(0,Math.Min(4,settings.MaximumRerolls)) ||
                    owner.Rerolls <= 0 || !owner.TryReroll(owner.OfferVersion,out _)) break;
                rerolls++;
            }
        }

        static bool Available(Func<OwnedUnit,Vector2Int,bool> available,OwnedUnit unit,Vector2Int cell)
            => available == null || available(unit,cell);
        static int Percent(int value) => Math.Max(0,Math.Min(100,value));

        // The authored formation identifies tanks; ranged pieces stay behind the melee line.
        public static double PreferredDepth(UnitDefinition definition)
        {
            if (definition.AttackKind == AttackKind.Ranged || definition.AttackRange >= 4) return .85;
            if (definition.Formation == FormationPreference.Front || definition.MaxHealth >= 85) return .1;
            if (definition.Formation == FormationPreference.FrontMiddle) return .35;
            return .5;
        }

        public static bool TryChooseCell(PouchState owner, OwnedUnit unit, System.Random random,
            Func<OwnedUnit,Vector2Int,bool> available, out Vector2Int result)
        {
            result=unit.Deployment;
            var cells=owner.Config.FormationCells(unit.Definition,owner.Side);
            if(cells.Count==0)return false;
            int minimum=cells.Min(c=>c.y),maximum=cells.Max(c=>c.y);
            var eligible=cells.Where(c=>Available(available,unit,c) &&
                !owner.Owned.Values.Any(other=>other!=unit && other.Location==UnitLocation.Field && other.Deployment==c))
                .OrderBy(c=>c.y).ThenBy(c=>c.x).ToList();
            if(eligible.Count==0)return false;
            // Keep every legal depth possible. Role bands are preferences, never hard placement masks.
            int Weight(Vector2Int cell)
            {
                double depth=maximum==minimum?.5:(owner.Side==BoardSide.Red?maximum-cell.y:cell.y-minimum)/(double)(maximum-minimum);
                double distance=Math.Abs(depth-PreferredDepth(unit.Definition));
                return distance<=.2?16:distance<=.45?6:1;
            }
            int roll=random.Next(eligible.Sum(Weight));
            foreach(var cell in eligible){roll-=Weight(cell);if(roll<0){result=cell;return true;}}
            return false;
        }

        static void Reposition(PouchState owner,System.Random random,Func<OwnedUnit,Vector2Int,bool> available)
        {
            var units=owner.Owned.Values.Where(u=>u.Location==UnitLocation.Field && !u.IsPositionLocked(owner.Round) &&
                !(owner.Round==1 && u.Definition.IsMonster)).OrderBy(u=>u.Definition.Id,StringComparer.Ordinal).ToList();
            BotPouchGenerator.Shuffle(units,random);
            foreach(var unit in units)
                if(TryChooseCell(owner,unit,random,available,out var cell))owner.TrySetLocation(unit,UnitLocation.Field,cell,out _);
        }

        static void Exchange(PouchState owner,System.Random random,Func<OwnedUnit,Vector2Int,bool> available)
        {
            var units=owner.Owned.Values.Where(u=>u.Location==UnitLocation.Field && !u.IsPositionLocked(owner.Round))
                .OrderBy(u=>u.Definition.Id,StringComparer.Ordinal).ToList();
            BotPouchGenerator.Shuffle(units,random);
            for(int i=0;i<units.Count;i++)for(int j=i+1;j<units.Count;j++)
            {
                var first=units[i];var second=units[j];
                // Similar roles can trade lanes without inverting the tank/ranged preference.
                if(Math.Abs(PreferredDepth(first.Definition)-PreferredDepth(second.Definition))>.25 ||
                    !Available(available,first,second.Deployment) || !Available(available,second,first.Deployment))continue;
                if(owner.TryExchange(first.Definition.Id,second.Definition.Id,out _,out _))return;
            }
        }
    }
}
