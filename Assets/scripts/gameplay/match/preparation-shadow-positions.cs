using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match
{
    // Presentation only: an opaque token, a previously revealed cell and art template.
    // Never send instance IDs, names, stats, loadouts or purchased Tricks.
    [Serializable] public sealed class PreparationShadowPosition
    {
        public int Token,X,Y;
        public string FigureId;
        public Vector2Int Cell=>new Vector2Int(X,Y);
        public PreparationShadowPosition Copy()=>new PreparationShadowPosition{Token=Token,X=X,Y=Y,FigureId=FigureId};
    }
    public sealed partial class MatchController
    {
        readonly Dictionary<object,int> shadowTokens=new Dictionary<object,int>();
        readonly HashSet<Vector2Int> shadowCells=new HashSet<Vector2Int>();
        int shadowTokenSequence;
        void ResetPreparationShadows(){shadowTokens.Clear();shadowTokenSequence=0;}
        int ShadowToken(object identity)
        {if(!shadowTokens.TryGetValue(identity,out int token))shadowTokens[identity]=token=++shadowTokenSequence;return token;}
        bool ValidPreparationFigure(string id)=>string.IsNullOrEmpty(id)||id.Length<=64&&
            (Config.Get(id)!=null||id=="dummy"||id=="flower"||id=="toxic-barrel"||id==BrolReworkDefinition.Tree);
        string PreparationFigure(BattleUnit actor,string fallback=null)
        {
            // Clones inherit the original definition ID; runtime UnitId includes private instance suffixes.
            string id=actor?.BaseStats?.DefinitionId;
            if(!string.IsNullOrEmpty(id)&&ValidPreparationFigure(id))return id;
            return !string.IsNullOrEmpty(fallback)&&ValidPreparationFigure(fallback)?fallback:null;
        }
        // The UI owns this buffer and updates it every frame. Transport snapshots
        // still use CollectPreparationShadows, which returns independent objects.
        public void RefreshRivalShadowBuffer(List<PreparationShadowPosition> buffer)
        {
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            int count = 0;
            if (Phase == MatchPhase.Preparation && !IsTraining && Player != null && Bot != null)
            {
                // Never read the rival's live roster, submitted moves or purchases here.
                if (Round == 1 && InitialOpponent != null)
                    WriteShadow(buffer, count++, InitialOpponent);
                else if (Round > 1)
                    foreach (var echo in previousOpponent)
                        if (echo.Round == Round - 1) WriteShadow(buffer, count++, echo);
            }
            if (buffer.Count > count) buffer.RemoveRange(count, buffer.Count - count);
        }

        void WriteShadow(List<PreparationShadowPosition> buffer, int index, OpponentEcho echo)
        {
            if (index == buffer.Count) buffer.Add(new PreparationShadowPosition());
            var position = buffer[index] ??= new PreparationShadowPosition();
            position.Token = ShadowToken(echo);
            position.X = echo.Position.x;
            position.Y = echo.Position.y;
            position.FigureId = echo.UnitId;
        }

        public void CollectPreparationShadows(BoardSide owner,List<PreparationShadowPosition> output)
        {
            if(output==null)throw new ArgumentNullException(nameof(output));output.Clear();
            if(Phase!=MatchPhase.Preparation||IsTraining||Player==null||Bot==null)return;
            if(owner==RivalSide)
            {
                RefreshRivalShadowBuffer(output);
                return;
            }
            var pouch=owner==LocalSide?Player:Bot;shadowCells.Clear();
            void Add(object identity,Vector2Int cell,string figureId)
            {
                if(Board.GetCell(cell.x,cell.y)==null||!shadowCells.Add(cell))return;
                output.Add(new PreparationShadowPosition{Token=ShadowToken(identity),X=cell.x,Y=cell.y,FigureId=figureId});
            }
            foreach(var owned in pouch.Owned.Values)
            {
                if(owned.Location!=UnitLocation.Field)continue;
                actors.TryGetValue(owned,out var actor);
                if(actor!=null&&(!actor.isActiveAndEnabled||!actor.IsAlive&&!actor.IsReviving))continue;
                Add(owned,actor?.CurrentCell?.Coordinates??owned.Deployment,PreparationFigure(actor,owned.Definition.Id));
            }
            foreach(var owned in pouch.Owned.Values)
                if(WantsBrolDecoy(pouch,owned,out var decoy))Add("brol-decoy-"+owner,decoy.Coordinates,BrolReworkDefinition.Tree);
            // Add already reserves a single shadow per cell, including summons in both lists.
            void AddSummon(BattleUnit actor)
            {
                if (actor != null && actor.IsCombatSummon && actor.Side == owner && actor.isActiveAndEnabled &&
                    (actor.IsAlive || actor.IsReviving) && actor.CurrentCell != null)
                    Add(actor, actor.CurrentCell.Coordinates, PreparationFigure(actor));
            }
            foreach (var actor in actors.Values) AddSummon(actor);
            var summons = Simulation?.CombatOnlyUnits;
            if (summons != null)
                for (int i = 0; i < summons.Count; i++) AddSummon(summons[i]);
            output.Sort((a,b)=>a.Token.CompareTo(b.Token));
        }
        public bool ApplyOpponentPreparationShadows(int round,int revision,PreparationShadowPosition[] positions)
        {
            // Legacy packets may still arrive from older peers. Current preparation positions
            // are private; even valid, newer packets must never replace the local history.
            return false;
        }
    }
}
