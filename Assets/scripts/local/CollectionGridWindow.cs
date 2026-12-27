using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Reuses the existing MenuCollectionScroll gesture routing. Only visible cards
    // have figures; recycled shells release their old figure before being rebound.
    public sealed class CollectionGridWindow : MonoBehaviour
    {
        sealed class Cell { public int Index = -1; public RectTransform Root; }
        readonly List<Cell> cells = new List<Cell>();
        readonly List<int> visibleIndices = new List<int>();
        ScrollRect scroll;
        string[] ids;
        Rect[] itemRects;
        int columns;
        float viewportHeight;
        float columnStride=124, rowStride=136, cellWidth=112, cellHeight=124;
        Func<Transform, RectTransform> create;
        Action<RectTransform, int> bind;
        Action<RectTransform> release;
        Action<float> remember;
        bool subscribed;
        public int ItemCount => ids?.Length ?? 0;
        public int PooledCellCount => cells.Count;
        public int ActiveCellCount => cells.Count(c => c.Index >= 0);
        public IEnumerable<string> ItemIds => ids ?? Array.Empty<string>();
        public bool HasCustomLayout=>itemRects!=null;
        public Rect ItemBounds(int index)=>itemRects!=null?itemRects[index]:new Rect(index%columns*columnStride,index/columns*rowStride,cellWidth,cellHeight);

        public void Configure(ScrollRect target, string[] itemIds, int columnCount, float initialOffset,
            Func<Transform, RectTransform> factory, Action<RectTransform, int> binder,
            Action<RectTransform> releaser, Action<float> saveOffset,
            float columnStride=124, float rowStride=136, float cellWidth=112, float cellHeight=124,Rect[] itemRects=null)
        {
            if (target==null || columnCount<=0 || !Positive(columnStride) || !Positive(rowStride) || !Positive(cellWidth) || !Positive(cellHeight))
                throw new ArgumentOutOfRangeException(nameof(columnCount),"A positive finite grid layout is required.");
            this.columnStride=columnStride;this.rowStride=rowStride;this.cellWidth=cellWidth;this.cellHeight=cellHeight;
            if(itemRects!=null&&(itemRects.Length!=(itemIds?.Length??0)||itemRects.Any(r=>!Positive(r.width)||!Positive(r.height)||r.x<0||r.y<0||float.IsNaN(r.x)||float.IsNaN(r.y)||float.IsInfinity(r.x)||float.IsInfinity(r.y))))
                throw new ArgumentOutOfRangeException(nameof(itemRects),"Each item needs a finite positive rectangle.");
            this.itemRects=itemRects?.ToArray();
            scroll = target; ids = itemIds; columns = columnCount;
            create = factory; bind = binder; release = releaser; remember = saveOffset;
            scroll.content.anchoredPosition = new Vector2(0, ClampOffset(initialOffset));
            Subscribe(); RefreshVisible();
        }
        static bool Positive(float value)=>value>0&&!float.IsNaN(value)&&!float.IsInfinity(value);
        float ClampOffset(float value) => Mathf.Clamp(value, 0, Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height));
        void Subscribe() { if (!subscribed) { scroll.onValueChanged.AddListener(OnScroll); subscribed = true; } }
        void OnScroll(Vector2 value) => RefreshVisible();
        void OnEnable() { if (scroll != null) { Subscribe(); RefreshVisible(); } }
        void LateUpdate() { if (scroll != null && viewportHeight != scroll.viewport.rect.height) RefreshVisible(); }

        // Details/destination screens return to the same filtered list. Do not reset
        // a filter or pick a substitute when the requested character is absent.
        public bool EnsureVisible(string id)
        {
            int index = Array.IndexOf(ids ?? Array.Empty<string>(), id);
            if (index < 0) return false;
            var bounds=ItemBounds(index);float top=bounds.y,offset=scroll.content.anchoredPosition.y;
            if (top < offset) offset = top;
            else if (top + bounds.height > offset + scroll.viewport.rect.height) offset = top + bounds.height - scroll.viewport.rect.height;
            scroll.StopMovement(); scroll.content.anchoredPosition = new Vector2(0, ClampOffset(offset));
            RefreshVisible(); return true;
        }

        void RefreshVisible()
        {
            if (!isActiveAndEnabled || scroll == null) return;
            viewportHeight = scroll.viewport.rect.height;
            float offset = ClampOffset(scroll.content.anchoredPosition.y);
            remember?.Invoke(offset);
            // ScrollRect can refresh every frame while dragging or decelerating.
            // Keep the existing index order without allocating a set, sort or closures.
            visibleIndices.Clear();
            if(itemRects==null)
                visibleIndices.AddRange(BriefCollectionFilter.VisibleIndices(ItemCount, columns, offset, viewportHeight, rowStride, cellHeight));
            else
                for(int index=0;index<itemRects.Length;index++)
                    if(itemRects[index].yMax>offset&&itemRects[index].yMin<offset+viewportHeight)visibleIndices.Add(index);
            foreach (var cell in cells)
                if (cell.Index >= 0 && !visibleIndices.Contains(cell.Index))
                { cell.Root.gameObject.SetActive(false); release(cell.Root); cell.Index = -1; cell.Root.name = "Recycled collection card"; }
            foreach (int index in visibleIndices)
            {
                if (CellAt(index) != null) continue;
                var cell = CellAt(-1);
                if (cell == null) { cell = new Cell { Root = create(scroll.content) }; cells.Add(cell); }
                cell.Index = index;
                LocalGameUI.SetRect(cell.Root,ItemBounds(index));
                bind(cell.Root, index); cell.Root.gameObject.SetActive(true);
            }
        }
        Cell CellAt(int index)
        {
            foreach(var cell in cells)if(cell.Index==index)return cell;
            return null;
        }
        void OnDisable()
        {
            if (scroll != null && subscribed) scroll.onValueChanged.RemoveListener(OnScroll);
            subscribed = false;
        }
    }
}
