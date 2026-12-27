using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        Vector3 lastSelectionCorner,lastSelectionEnd,lastSelectionScale;
        BoardSide lastSelectionSide;
        Sprite boardSelectionSurfaceSprite;
        SpriteRenderer rivalSelectionSurface;
        OwnedUnit boardFeedbackUnit;
        BoardSide boardFeedbackSide;
        bool boardFeedbackFlipped;

        OwnedUnit BoardSelectionFeedbackUnit()
        {
            if (!UnitHoldAllowed || Match.Phase != MatchPhase.Preparation ||
                Match.OnlineReady || Match.PreparationLocked || Match.Player == null) return null;
            // This filter belongs to the active grab, not the persisted tap selection.
            // Every drag source clears rangeDragUnit on release/cancel/modal/phase exit.
            return rangeDragUnit;
        }

        void UpdateBoardSelectionFeedback()
        {
            var unit = BoardSelectionFeedbackUnit();
            if (unit != boardFeedbackUnit || (unit != null &&
                (boardFeedbackSide != Match.LocalSide || boardFeedbackFlipped != Match.Mapper.Flipped)))
            {
                boardFeedbackUnit = unit;
                if (unit != null) { boardFeedbackSide = Match.LocalSide; boardFeedbackFlipped = Match.Mapper.Flipped; }
                RefreshHighlights();
            }
            if (unit == null)
            {
                if (rivalSelectionSurface != null) rivalSelectionSurface.gameObject.SetActive(false);
                return;
            }
            if (boardSelectionSurfaceSprite == null)
                boardSelectionSurfaceSprite = Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,1,1),new Vector2(.5f,.5f),1);
            if (rivalSelectionSurface == null)
                rivalSelectionSurface = CreateBoardSelectionSurface("Rival placement surface",new Color(.96f,.10f,.14f,.62f));
            var corner=Match.Mapper.GetWorldPosition(Match.Board.GetCell(0,0));
            var end=Match.Mapper.GetWorldPosition(Match.Board.GetCell(BoardManager.Width-1,BoardManager.Height-1));
            if(!rivalSelectionSurface.gameObject.activeSelf || corner!=lastSelectionCorner ||
                end!=lastSelectionEnd || lastSelectionScale!=transform.lossyScale || lastSelectionSide!=Match.RivalSide)
            {
                FitBoardSelectionSurface(rivalSelectionSurface,Match.RivalSide);
                lastSelectionCorner=corner;lastSelectionEnd=end;
                lastSelectionScale=transform.lossyScale;lastSelectionSide=Match.RivalSide;
            }
        }

        SpriteRenderer CreateBoardSelectionSurface(string name,Color tint)
        {
            var root = new GameObject(name);
            root.transform.SetParent(transform,false);
            var renderer = root.AddComponent<SpriteRenderer>();
            renderer.sprite = boardSelectionSurfaceSprite;
            renderer.sharedMaterial = Resources.Load<Material>("MonsterPouch/UnitSpriteMaterial");
            renderer.color = tint;
            // Shared across every map, above board art and below placement/character visuals.
            renderer.sortingOrder = 29;
            return renderer;
        }

        void FitBoardSelectionSurface(SpriteRenderer surface,BoardSide side)
        {
            Vector3 min = new Vector3(float.PositiveInfinity,float.PositiveInfinity,0);
            Vector3 max = new Vector3(float.NegativeInfinity,float.NegativeInfinity,0);
            for(int y=0;y<BoardManager.Height;++y)
            for(int x=0;x<BoardManager.Width;++x)
            {
                var cell=Match.Board.GetCell(x,y);
                if (cell.Side != side) continue;
                Vector3 point = Match.Mapper.GetWorldPosition(cell);
                min = Vector3.Min(min,point); max = Vector3.Max(max,point);
            }
            var size = new Vector3(Mathf.Abs(Match.Mapper.CellSize.x),Mathf.Abs(Match.Mapper.CellSize.y),0);
            Vector3 center = (min+max)*.5f;
            center.z = Match.Mapper.GetWorldPosition(Match.Board.GetCell(0,0)).z-.04f;
            surface.transform.position = center;
            Vector3 parentScale = transform.lossyScale;
            surface.transform.localScale = new Vector3((max.x-min.x+size.x)/Mathf.Abs(parentScale.x),
                (max.y-min.y+size.y)/Mathf.Abs(parentScale.y),1);
            surface.gameObject.SetActive(true);
        }

        void HideBoardSelectionFeedback()
        {
            boardFeedbackUnit = null;
            if (rivalSelectionSurface != null) rivalSelectionSurface.gameObject.SetActive(false);
            foreach (var line in highlights) if (line != null) line.SetActive(false);
        }

        void DisposeBoardSelectionFeedback()
        {
            HideBoardSelectionFeedback();
            if (boardSelectionSurfaceSprite != null) Destroy(boardSelectionSurfaceSprite);
        }
    }
}
