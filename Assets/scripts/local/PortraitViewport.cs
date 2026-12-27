using UnityEngine;

namespace MonsterPouch.Local
{
    public static class PortraitViewport
    {
        public const float Width=540, Height=960;
        const float MaxArenaAspect = 3f / 4f;

        // Keep the painted surroundings on phones and portrait tablets. Wider displays
        // get the same tablet composition, aligned horizontally with the safe controls.
        public static Rect ArenaPixels(Vector2 screen, Rect safeArea)
        {
            screen = new Vector2(Mathf.Max(1, screen.x), Mathf.Max(1, screen.y));
            if (screen.x <= screen.y * MaxArenaAspect) return new Rect(Vector2.zero, screen);
            var safe = NormalizeSafeArea(screen, safeArea);
            float width = Mathf.Min(safe.width, safe.height * MaxArenaAspect);
            float left = Mathf.Floor(safe.center.x - width * .5f);
            float right = Mathf.Ceil(safe.center.x + width * .5f);
            return Rect.MinMaxRect(left, 0, right, screen.y);
        }
        public static Rect Fit(Vector2 screen, Rect safeArea, out float scale)
        {
            safeArea=NormalizeSafeArea(screen,safeArea);
            scale=Mathf.Max(.001f,Mathf.Min(safeArea.width/Width,safeArea.height/Height));
            var size=new Vector2(Width,Height)*scale;
            return new Rect(safeArea.center-size*.5f,size);
        }
        public static Rect NormalizeSafeArea(Vector2 screen, Rect safeArea)
        {
            screen=new Vector2(Mathf.Max(1,screen.x),Mathf.Max(1,screen.y));
            if(float.IsNaN(safeArea.x)||float.IsNaN(safeArea.y)||float.IsNaN(safeArea.width)||float.IsNaN(safeArea.height)||
               float.IsInfinity(safeArea.x)||float.IsInfinity(safeArea.y)||float.IsInfinity(safeArea.width)||float.IsInfinity(safeArea.height))
                safeArea=new Rect(Vector2.zero,screen);
            float left=Mathf.Clamp(safeArea.xMin,0,screen.x),right=Mathf.Clamp(safeArea.xMax,0,screen.x);
            float bottom=Mathf.Clamp(safeArea.yMin,0,screen.y),top=Mathf.Clamp(safeArea.yMax,0,screen.y);
            if(right<=left||top<=bottom)safeArea=new Rect(Vector2.zero,screen);
            else safeArea=Rect.MinMaxRect(left,bottom,right,top);
            return safeArea;
        }
    }
}
