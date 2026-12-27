using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        AttackRangeGraphic attackRangePreview;
        OwnedUnit rangeDragUnit, rangeShownUnit;
        BoardCell rangeDragCell, rangeShownCell;
        bool rangePreviewDirty = true;
        Vector2Int? rangeTargetCell;
        int rangeShownRadius;
        Vector2 rangeCornerA,rangeCornerB;
        BattleUnit selectedCombatActor;

        bool IsUndergroundCombatUnit(OwnedUnit owned)
            => Match.Phase == MatchPhase.Combat && owned != null && Match.Actors.TryGetValue(owned, out var actor)
                && actor != null && actor.IsUnderground;

        bool TrySelectCombatUnit(OwnedUnit owned)
        {
            if(Match.Phase!=MatchPhase.Combat||owned==null||!Match.Actors.TryGetValue(owned,out var actor)||
                actor==null||!actor.IsAlive||actor.IsReviving||actor.IsUnderground)return false;
            selectedCombatActor=actor;
            selectedOfferSlot=-1;
            CloseBankContents();
            PlaySound(owned.Definition.IsMonster ? "UI_heroe_seleccionar" : "UI_mini_seleccionar");
            rangePreviewDirty=true;
            return true;
        }

        void PreviewAttackRange(OwnedUnit owned, Vector2 screen)
        {
            bool offerCopy = !Match.Player.Owns(owned) && Match.Player.Owned.ContainsKey(owned.Definition.Id);
            if (offerCopy) owned = Match.Player.Owned[owned.Definition.Id];
            rangeDragUnit = owned;
            rangeDragCell = null;
            if (Contains(briefDrop,screen) || Contains(benchDrop,screen)) return;
            var world = BoardVisualProjection.ScreenToWorldPlane(GameCamera, screen);
            if (!InBoardViewport(screen) || !Match.Mapper.TryGetCell(world,out var cell)) return;
            // BuyAndPlace treats any managed board cell as a drop for a shop upgrade.
            if (offerCopy)
            {
                if (owned.Location==UnitLocation.Field)
                    rangeDragCell=Match.Board.GetCell(owned.Deployment.x,owned.Deployment.y);
                return;
            }
            if (!Match.Config.IsDeploymentLegal(Match.LocalSide,cell.Coordinates) || cell.IsBlocked) return;
            var primary=Match.Player.FindOwned(owned.Definition.Id,false);
            if(owned.Location==UnitLocation.Bench&&primary!=owned&&primary?.Location==UnitLocation.Field)
            {
                // Fusion upgrades the existing figure without moving it or creating another attacker.
                rangeDragUnit=primary;
                if(!cell.IsBlocked)rangeDragCell=Match.Board.GetCell(primary.Deployment.x,primary.Deployment.y);
                return;
            }
            if (owned.IsPositionLocked(Match.Round) && cell.Coordinates != owned.Deployment) return;
            Match.Actors.TryGetValue(owned,out var actor);
            if (cell.ReservedBy != null && !ReferenceEquals(cell.ReservedBy, actor)) return;
            int fieldCount=0;
            OwnedUnit occupant=null;
            foreach(var other in Match.Player.Owned.Values)
            {
                if(other.Location!=UnitLocation.Field)continue;
                if(!other.Definition.IsMonster)fieldCount++;
                if(other!=owned&&other.Deployment==cell.Coordinates)occupant=other;
            }
            if(!owned.Definition.IsMonster&&owned.Location!=UnitLocation.Field&&fieldCount>=MatchConfig.MaxFieldWhelps)return;
            if (occupant != null && (owned.Location != UnitLocation.Field || occupant.IsPositionLocked(Match.Round))) return;
            rangeDragCell = cell;
        }

        void UpdateAttackRangePreview()
        {
            OwnedUnit owned = null;
            BoardCell cell = null;
            BattleUnit liveActor = null,liveTarget = null;
            if(Match.Phase!=MatchPhase.Combat || (selectedCombatActor!=null && selectedCombatActor.IsUnderground))selectedCombatActor=null;
            if (Match.Phase == MatchPhase.Preparation && !Match.Paused && modal == null && !MapTransitionActive)
            {
                if (rangeDragUnit != null) { owned = rangeDragUnit; cell = rangeDragCell; }
                else if (SelectedOwned is OwnedUnit selected && selected.Location == UnitLocation.Field)
                { owned=selected;cell = Match.Board.GetCell(owned.Deployment.x,owned.Deployment.y); }
            }
            else if(Match.Phase==MatchPhase.Combat&&!Match.Paused&&modal==null&&!MapTransitionActive&&
                selectedCombatActor!=null&&selectedCombatActor.IsAlive&&!selectedCombatActor.IsReviving)
            {
                liveActor=selectedCombatActor;
                cell=liveActor.CurrentCell;
                liveTarget=Match.Simulation?.CurrentTarget(liveActor);
                if(liveTarget!=null && liveTarget.IsUnderground)liveTarget=null;
            }
            if ((owned == null && liveActor == null) || cell == null)
            {
                if (attackRangePreview != null) attackRangePreview.gameObject.SetActive(false);
                rangeShownUnit = null;
                return;
            }
            if (attackRangePreview == null)
            {
                var root = Panel(CanvasRoot,"Attack range preview",new Rect(0,0,540,960),Color.clear,false);
                // Board decoration stays below the Brief, HUD and inspection sheets.
                root.SetSiblingIndex(page.GetSiblingIndex());
                attackRangePreview = root.gameObject.AddComponent<AttackRangeGraphic>();
                attackRangePreview.raycastTarget = false;
            }
            if(!attackRangePreview.gameObject.activeSelf)attackRangePreview.gameObject.SetActive(true);
            bool selectionChanged = rangeShownUnit != owned || rangeShownCell != cell;
            bool refreshGeometry=liveActor!=null||rangePreviewDirty||selectionChanged;
            if(liveActor!=null)
            {
                rangeShownRadius=liveActor.BaseStats.AttackRange;
                rangeTargetCell=liveTarget?.CurrentCell?.Coordinates;
            }
            else if (rangePreviewDirty || selectionChanged)
            {
                if(rangePreviewDirty || rangeShownUnit!=owned || rangeStats==null)
                    rangeStats=UnitStats.FromDefinition(owned,Match.Round);
                rangeShownUnit = owned;
                rangeShownCell = cell;
                rangePreviewDirty = false;
                rangeShownRadius = rangeStats.AttackRange;
                rangeTargetCell = PredictVisibleAttackTarget(owned,cell.Coordinates);
            }
            int x0 = Mathf.Max(0,cell.X-rangeShownRadius), x1 = Mathf.Min(BoardManager.Width-1,cell.X+rangeShownRadius);
            int y0 = Mathf.Max(0,cell.Y-rangeShownRadius), y1 = Mathf.Min(BoardManager.Height-1,cell.Y+rangeShownRadius);
            Vector3 a = Match.Mapper.GetWorldPosition(Match.Board.GetCell(x0,y0));
            Vector3 b = Match.Mapper.GetWorldPosition(Match.Board.GetCell(x1,y1));
            var half = new Vector3(Mathf.Abs(Match.Mapper.CellSize.x),Mathf.Abs(Match.Mapper.CellSize.y))*.5f;
            var cornerA = WorldToPortrait(Vector3.Min(a,b)-half);
            Vector2 cornerB = WorldToPortrait(Vector3.Max(a,b)+half);
            // The graphic advances its own dashed path. Stationary geometry
            // needs no new polygons, mesh upload or stat construction.
            if(!refreshGeometry && cornerA==rangeCornerA && cornerB==rangeCornerB)return;
            rangeCornerA=cornerA;rangeCornerB=cornerB;
            Vector2 source = WorldToPortrait(liveActor!=null?liveActor.transform.position:Match.Mapper.GetWorldPosition(cell));
            Vector2? target = liveTarget!=null?WorldToPortrait(liveTarget.transform.position):rangeTargetCell.HasValue
                ? RangeTargetPortraitPoint(rangeTargetCell.Value)
                : (Vector2?)null;
            var rangeShape=liveActor!=null?liveActor.BaseStats.BasicRangeArea:rangeStats.BasicRangeArea;
            Rect[] shaped=null;
            Vector2[][] shapedPolygons=null;
            if(rangeShape?.IsEdited==true) {
                var cells=AbilityAreaResolver.Resolve(rangeShape,cell.X,cell.Y,BoardManager.Width,BoardManager.Height);var boxes=new List<Rect>();var polygons=new List<Vector2[]>();
                foreach(var at in cells)if(at.X!=cell.X||at.Y!=cell.Y) {
                    var center=Match.Mapper.GetWorldPosition(Match.Board.GetCell(at.X,at.Y));var lo=WorldToPortrait(center-half);var hi=WorldToPortrait(center+half);
                    polygons.Add(ProjectedRangeCorners(new Rect((Vector2)(center-half),(Vector2)(half*2))));
                    boxes.Add(Rect.MinMaxRect(Mathf.Min(lo.x,hi.x),Mathf.Min(lo.y,hi.y),Mathf.Max(lo.x,hi.x),Mathf.Max(lo.y,hi.y)));
                }
                shaped=boxes.ToArray();shapedPolygons=polygons.ToArray();
            }
            attackRangePreview.SetRangeCells(shaped);
            Vector3 minimum=Vector3.Min(a,b)-half, maximum=Vector3.Max(a,b)+half;
            var projected=ProjectedRangeCorners(new Rect((Vector2)minimum,(Vector2)(maximum-minimum)));
            Vector2 loCorner=projected[0],hiCorner=projected[0];
            for(int i=1;i<projected.Length;i++)
            {loCorner=Vector2.Min(loCorner,projected[i]);hiCorner=Vector2.Max(hiCorner,projected[i]);}
            var bounds=Rect.MinMaxRect(loCorner.x,loCorner.y,hiCorner.x,hiCorner.y);
            attackRangePreview.SetProjectedGeometry(projected,shapedPolygons);
            attackRangePreview.SetPreview(bounds,source,target,cell.Coordinates,rangeTargetCell,selectionChanged,liveActor!=null);
        }

        Vector2[] ProjectedRangeCorners(Rect world) => new[] {
            WorldToPortrait(new Vector3(world.xMin,world.yMax)),
            WorldToPortrait(new Vector3(world.xMax,world.yMax)),
            WorldToPortrait(new Vector3(world.xMax,world.yMin)),
            WorldToPortrait(new Vector3(world.xMin,world.yMin)) };

        Vector2 RangeTargetPortraitPoint(Vector2Int cell) =>
            WorldToPortrait(Match.Mapper.GetWorldPosition(Match.Board.GetCell(cell.x,cell.y)));

        // A private scratch board. Only occupy it synchronously while querying
        // the real selector. No hidden preparation data or live actors enter it.
        BoardManager forecastBoard;
        readonly List<BattleUnit> forecastActors=new List<BattleUnit>(16);
        readonly List<BattleUnit> forecastMonsters=new List<BattleUnit>(4);
        readonly List<BattleUnit> forecastWhelps=new List<BattleUnit>(16);
        readonly List<PreparationShadowPosition> forecastShadows=new List<PreparationShadowPosition>(8);
        UnitStats anonymousStats,rangeStats;
        int usedMonsters,usedWhelps;
        void DisposeRangeForecast()
        {
            if(forecastBoard!=null)Destroy(forecastBoard.gameObject);
            forecastBoard=null;forecastActors.Clear();forecastMonsters.Clear();forecastWhelps.Clear();
            forecastShadows.Clear();rangeStats=null;rangePreviewDirty=true;
        }

        BattleUnit PlaceForecast(bool monster,string id,UnitStats stats,BoardSide side,Vector2Int at)
        {
            var pool=monster?forecastMonsters:forecastWhelps;
            int index=monster?usedMonsters++:usedWhelps++;
            if(index==pool.Count)
            {
                var go=new GameObject("Range actor"){hideFlags=HideFlags.HideAndDontSave};
                go.transform.SetParent(forecastBoard.transform,false);
                pool.Add(monster?(BattleUnit)go.AddComponent<MonsterUnit>():go.AddComponent<WhelpUnit>());
            }
            var actor=pool[index];
            actor.Initialize(id,side,stats);
            if(!forecastBoard.TryOccupyCell(actor,at.x,at.y))return null;
            forecastActors.Add(actor);
            return actor;
        }

        Vector2Int? PredictVisibleAttackTarget(OwnedUnit selected, Vector2Int destination)
        {
            Match.CollectPreparationShadows(Match.RivalSide,forecastShadows);
            if(forecastShadows.Count==0)return null;
            if(forecastBoard==null)
            {
                var root=new GameObject("Range prediction"){hideFlags=HideFlags.HideAndDontSave};
                forecastBoard=root.AddComponent<BoardManager>();
                var anonymous=new UnitDefinition{Id="anonymous-position",MaxHealth=1,Damage=0,AttackRange=1,AttackInterval=1000,MoveInterval=1000};
                anonymousStats=UnitStats.FromDefinition(new OwnedUnit(anonymous),Match.Round);
            }
            usedMonsters=usedWhelps=0;
            try
            {
                forecastBoard.gameObject.SetActive(true);
                var source=PlaceForecast(selected.Definition.IsMonster,Match.LocalSide+"-"+selected.Definition.Id,
                    rangeStats,Match.LocalSide,destination);
                foreach(var ally in Match.Player.Owned.Values)
                {
                    if(ally==selected||ally.Location!=UnitLocation.Field)continue;
                    var at=ally.Deployment==destination?selected.Deployment:ally.Deployment;
                    PlaceForecast(ally.Definition.IsMonster,Match.LocalSide+"-"+ally.Definition.Id,
                        UnitStats.FromDefinition(ally,Match.Round),Match.LocalSide,at);
                }
                foreach(var position in forecastShadows)
                    PlaceForecast(false,Match.RivalSide+"-anonymous-position-"+position.Token,anonymousStats,Match.RivalSide,position.Cell);
                return CombatTargetSelector.SelectTarget(forecastBoard,source,forecastActors).Target?.CurrentCell?.Coordinates;
            }
            finally
            {
                foreach(var actor in forecastActors)forecastBoard.ReleaseUnit(actor);
                forecastActors.Clear();
                forecastBoard.gameObject.SetActive(false);
            }
        }
    }
}
