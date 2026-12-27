using System.Collections;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class CombatStatusEffects
    {
        // Reuse the status the HUD already reconciled. An invulnerable flower has no
        // absorption points, and the fish layer can disappear before a second shield does.
        bool DrawPersonalGuard(Effect fx)
        {
            bool flower=fx.Kind=="invulnerable" && fx.Actor.IsCombatSummon && fx.Actor.BaseStats.DefinitionId=="flower";
            bool fish=(fx.Kind=="shield" || fx.Kind=="shared-shell") && fx.Actor.FishShieldCapacity>0;
            bool banana=fish&&fx.Actor.HasMikoBananaShield;
            // A generic shield can predate or outlast the fish layer. Use only
            // this layer for the formation clock and impact, even on a shared frame.
            float now=simulation.PresentationElapsed;
            if(fish)
            {
                int points=fx.Actor.FishShield;
                if(fx.LastFishPoints<0||(fx.Guard!=null&&(fx.Guard.Motif==BattleAccentGraphic.Style.Banana)!=banana))
                {
                    fx.FishStartedAt=now;
                    fx.FishImpactAt=now-1f;
                }
                else if(points<fx.LastFishPoints)fx.FishImpactAt=now;
                fx.LastFishPoints=points;
                fx.LastShield=fx.Actor.Shield;
            }
            else fx.LastFishPoints=-1;
            if(!flower && !fish)
            {
                if(fx.Guard!=null && fx.Guard.enabled)fx.Guard.enabled=false;
                return false;
            }

            fx.Dome.enabled=fx.Floor.enabled=false;
            fx.Caption.text="";
            foreach(var spark in fx.Sparks)spark.enabled=false;
            var view=fx.Actor.GetComponent<UnitPresentation>();
            if(view!=null && view.IsFullyHidden)
            {
                if(fx.Guard!=null)fx.Guard.enabled=false;
                return true;
            }

            Bounds body;
            if(!flower && view!=null && view.TryGetPresentationAnchors(out var anchors) &&
                anchors.UnitResetVersion==fx.ResetVersion && anchors.HasCalibratedBodyReference)
            {
                var size=anchors.ReferenceBodyWorldSize;
                body=new Bounds(anchors.FootPivotWorldPosition+Vector3.up*size.y*.5f,new Vector3(size.x,size.y,0));
            }
            else body=fx.Body!=null ? (flower ? BubbleBodyBounds(fx.Body) : fx.Body.bounds) :
                new Bounds(fx.Anchor+Vector3.up*.45f,new Vector3(.65f,.9f,0));
            var center=ContactPoint(body.center);
            var corner=ContactPoint(body.max);
            float cell=Mathf.Max(1,Vector2.Distance(center,ContactPoint(body.center+Vector3.right*Mathf.Abs(match.Mapper.CellSize.x))));
            float width=Mathf.Clamp(2*Mathf.Abs(corner.x-center.x),cell*.48f,cell*1.05f);
            float height=Mathf.Clamp(2*Mathf.Abs(corner.y-center.y),cell*.50f,cell*1.42f);
            fx.Root.anchoredPosition=center;
            if(fx.Guard==null)
            {
                var go=new GameObject("personal-guard",typeof(RectTransform),typeof(CanvasRenderer),typeof(BattleAccentGraphic));
                go.transform.SetParent(fx.Root,false);
                fx.Guard=go.GetComponent<BattleAccentGraphic>();
            }
            var guard=fx.Guard;
            guard.enabled=true;
            float age=Mathf.Max(0,now-(fish?fx.FishStartedAt:fx.AppliedAt));
            float impact=fish?1-Mathf.Clamp01((now-fx.FishImpactAt)/.18f):0;
            guard.rectTransform.sizeDelta=flower
                ? new Vector2(Mathf.Max(width*1.34f,height*.96f),height*1.32f)
                : new Vector2(Mathf.Clamp(width*1.37f,cell*.93f,cell*1.24f),Mathf.Max(height,width*.88f));
            if(banana)guard.rectTransform.sizeDelta=new Vector2(Mathf.Clamp(width*1.36f,cell*1.04f,cell*1.36f),height);
            guard.Sample(flower ? BattleAccentGraphic.Style.Daisy : banana ? BattleAccentGraphic.Style.Banana : BattleAccentGraphic.Style.Fish,age,impact);
            return true;
        }
    }

    public sealed partial class DocumentedBattleEffects
    {
        void BarrelBurst(BoardCell cell,bool wide)
        {
            if(cell==null || layer==null || !isActiveAndEnabled || match.Phase!=MatchPhase.Combat)return;
            StartCoroutine(ShowBarrelBurst(cell,wide));
        }

        IEnumerator ShowBarrelBurst(BoardCell cell,bool wide)
        {
            var simulation=match.Simulation;
            var root=EffectRoot("jazzy-barrel-burst");
            var burst=root.gameObject.AddComponent<BattleAccentGraphic>();
            var world=match.Mapper.GetWorldPosition(cell);
            float diameter=CellPixels(cell)*(wide ? 2.65f : 2.10f);
            root.sizeDelta=Vector2.one*diameter;
            // Keep the original floor cells as the exact damage footprint. Only the
            // splash rises above the board. It can finish across the final lethal hit.
            float age=0;
            while(root!=null && match!=null && match.Simulation==simulation && isActiveAndEnabled &&
                (match.Phase==MatchPhase.Combat || match.Phase==MatchPhase.RoundResult) &&
                age<BattleAccentGraphic.BurstSeconds)
            {
                root.anchoredPosition=Point(world)+Vector2.up*(diameter*.08f);
                burst.Sample(BattleAccentGraphic.Style.Barrel,age);
                yield return null;
                age+=EffectDelta;
            }
            ReleaseEffect(root);
        }
    }
}
