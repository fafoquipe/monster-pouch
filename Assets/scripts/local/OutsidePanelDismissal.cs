using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        OutsidePanelDismissal outsidePanel;

        void DismissOnOutside(RectTransform panel, Action dismiss, RectTransform passThrough=null)
        {
            if (outsidePanel == null)
            {
                var surface = HitArea(fullCanvas, "Dismiss outside panel", new Rect());
                surface.anchorMin = Vector2.zero;
                surface.anchorMax = Vector2.one;
                surface.offsetMin = surface.offsetMax = Vector2.zero;
                outsidePanel = surface.gameObject.AddComponent<OutsidePanelDismissal>();
            }
            outsidePanel.Watch(panel, ()=>{if(!TutorialRestricted)ClickWithSound(dismiss,"UI_panel_cerrar");}, passThrough);
        }
    }

    // One touch dismisses only the foremost open panel. The input module keeps
    // the press on this surface through release, even if another panel opens.
    public sealed class OutsidePanelDismissal : MonoBehaviour, ICanvasRaycastFilter, IPointerDownHandler
    {
        readonly List<(RectTransform Panel, Action Close, RectTransform PassThrough)> panels = new List<(RectTransform, Action, RectTransform)>();

        internal void Watch(RectTransform panel, Action close, RectTransform passThrough=null)
        {
            Prune();
            panels.Add((panel, close, passThrough));
            transform.SetAsLastSibling();
        }

        void Prune()
        {
            for (int i = panels.Count - 1; i >= 0; --i)
                if (panels[i].Panel == null || !panels[i].Panel.gameObject.activeInHierarchy)
                    panels.RemoveAt(i);
        }

        public bool IsRaycastLocationValid(Vector2 position, Camera camera)
        {
            Prune();
            if (panels.Count == 0) return false;
            var watch=panels[panels.Count-1];
            if(InsideVisibleRect(watch.Panel,position,camera))return false;
            // A collection's own cards and ScrollRect receive their native
            // pointer sequence; only this watch opts in to passing them through.
            return watch.PassThrough==null||!InsideVisibleRect(watch.PassThrough,position,camera);
        }
        static bool InsideVisibleRect(RectTransform panel,Vector2 position,Camera camera)
        {
            if(panel==null||!panel.gameObject.activeInHierarchy||!RectTransformUtility.RectangleContainsScreenPoint(panel,position,camera))return false;
            for(var ancestor=panel.parent;ancestor!=null;ancestor=ancestor.parent)
                if(ancestor.TryGetComponent<RectMask2D>(out var mask)&&mask.isActiveAndEnabled&&!mask.IsRaycastLocationValid(position,camera))return false;
            return true;
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left ||
                !IsRaycastLocationValid(data.position, data.pressEventCamera)) return;
            var close = panels[panels.Count - 1].Close;
            data.Use();
            close();
        }
    }
    // On a card, Button handles the click first. On headers/gaps/empty viewport,
    // this parent receives it. ScrollRect still owns drag and cancels clicks.
    public sealed class CollectionActionBackdrop : MonoBehaviour, IPointerClickHandler
    {
        Action close;
        public void Configure(Action dismiss)=>close=dismiss;
        public void OnPointerClick(PointerEventData data)
        {
            if(data.button!=PointerEventData.InputButton.Left)return;
            close?.Invoke();data.Use();
        }
    }

}
