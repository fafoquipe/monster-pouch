using System;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    [Serializable] public sealed class PreparationCommand
    {
        public string kind, unit;
        public int slot, index, x, y;
        public bool bench, sourceBench;
    }

    // The peer and the trusted server replay exactly the same finite preparation rules.
    public static class PreparationCommandRules
    {
        public static bool Apply(PouchState candidate, PreparationCommand c, BoardManager board, MatchConfig config)
        {
            if(c==null||c.unit?.Length>64)return false;
            long token=c.slot>=0&&c.slot<candidate.Offers.Count?candidate.Offers[c.slot]?.Token??0:0;
            var position=new Vector2Int(c.x,c.y);
            switch(c.kind)
            {
                case "buy":return candidate.TryBuy(c.slot,token,out _);
                case "buy-place":
                    if(!c.bench&&(board.GetCell(c.x,c.y)==null||board.GetCell(c.x,c.y).IsBlocked))return false;
                    return candidate.TryBuyAndPlace(c.slot,token,c.bench?UnitLocation.Bench:UnitLocation.Field,position,out _);
                case "reroll":return candidate.TryReroll(candidate.OfferVersion,out _);
                case "upgrade":return c.index==-1?candidate.TryUpgradeMonster(out _):
                    c.index>=0&&c.index<3&&candidate.TryUpgradeMonster(c.index,out _);
                case "choose":return candidate.TrySelectTrick(c.unit,c.index,out _);
                case "trick":return candidate.TryBuyTrick(c.unit,c.index,c.slot,token,out _);
                case "place":
                    var cell=board.GetCell(c.x,c.y);
                    var own=candidate.FindOwned(c.unit,c.sourceBench);
                    if(cell==null||cell.IsBlocked||own==null)return false;
                    var primary=candidate.FindOwned(c.unit,false);
                    if(c.sourceBench&&primary!=own&&primary?.Location==UnitLocation.Field)
                        return config.IsDeploymentLegal(candidate.Side,position)&&candidate.TrySetLocation(own,UnitLocation.Field,position,out _);
                    var other=candidate.Owned.Values.FirstOrDefault(u=>u!=own&&u.Location==UnitLocation.Field&&u.Deployment==position);
                    if(other!=null)return own.Location==UnitLocation.Field&&candidate.TryExchange(c.unit,other.Definition.Id,out _,out _);
                    return candidate.TrySetLocation(own,UnitLocation.Field,position,out _);
                case "store":return candidate.TrySetLocation(candidate.FindOwned(c.unit,c.sourceBench),c.bench?UnitLocation.Bench:UnitLocation.Brief,Vector2Int.zero,out _);
                case "sell":return candidate.TrySell(candidate.FindOwned(c.unit,c.sourceBench),out _);
                default:return false;
            }
        }
    }
}
