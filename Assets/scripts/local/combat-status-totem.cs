using MonsterPouch.Gameplay.Presentation;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class CombatStatusEffects
    {
        Sprite revivalIdol;
        void RetireInvalidTotemArrivals()
        {
            for(int i=active.Count-1;i>=0;i--)
            {
                var fx=active[i];if(fx.Kind!="totem-arrival")continue;
                if(fx.Actor==null||!fx.Actor.isActiveAndEnabled||!fx.Actor.IsAlive||fx.Actor.IsReviving||
                    fx.Actor.CombatResetVersion!=fx.ResetVersion)Release(i);
            }
        }
        void DrawTotemArrival(Effect fx)
        {
            fx.Floor.enabled=false;fx.Caption.text="";
            foreach(var spark in fx.Sparks)spark.enabled=false;
            var view=fx.Actor!=null?fx.Actor.GetComponent<UnitPresentation>():null;
            Vector3 foot=fx.Anchor;float height=Mathf.Abs(match.Mapper.CellSize.y);
            if(view!=null&&view.TryGetPresentationAnchors(out var a)&&a.UnitResetVersion==fx.ResetVersion)
            {foot=a.FootPivotWorldPosition;if(a.HasCalibratedBodyReference)height=a.ReferenceBodyWorldSize.y;}
            float pixels=Mathf.Max(12,Vector2.Distance(ContactPoint(foot+Vector3.up*height),ContactPoint(foot)));
            fx.Root.anchoredPosition=ContactPoint(foot)+Vector2.up*(pixels*.46f);
            if(fx.TotemBurst==null)
            {
                var go=new GameObject("totem-revival-particles",typeof(RectTransform),typeof(CanvasRenderer),typeof(TotemRevivalGraphic));
                go.transform.SetParent(fx.Root,false);go.transform.SetAsFirstSibling();
                fx.TotemBurst=go.GetComponent<TotemRevivalGraphic>();fx.TotemBurst.raycastTarget=false;
            }
            fx.TotemBurst.gameObject.SetActive(true);fx.TotemBurst.Show(fx.Age,pixels);
            if(revivalIdol==null)revivalIdol=Resources.Load<Sprite>("MonsterPouch/Effects/totem-revival");
            var image=fx.Dome;image.enabled=revivalIdol!=null;image.sprite=revivalIdol;image.preserveAspect=true;
            var sample=TotemRevivalGraphic.Idol(fx.Age);
            image.rectTransform.anchoredPosition=Vector2.up*(sample.Rise*pixels);
            // Particles and flash originate at the idol, in the same parent space.
            fx.TotemBurst.rectTransform.anchoredPosition=image.rectTransform.anchoredPosition;
            image.rectTransform.sizeDelta=Vector2.one*(pixels*sample.Scale);
            image.rectTransform.localScale=Vector3.one;
            image.rectTransform.localRotation=Quaternion.Euler(0,0,sample.Tilt);
            image.color=new Color(1,1,1,sample.Alpha);
        }
    }
}
