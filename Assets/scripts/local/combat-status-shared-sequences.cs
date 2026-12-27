using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Status;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class CombatStatusEffects
    {
        readonly Dictionary<BattleUnit,HashSet<string>> sharedStates = new Dictionary<BattleUnit,HashSet<string>>();
        sealed class SharedObservation{public int Version,Health,Stacks,Range;}
        readonly Dictionary<BattleUnit,SharedObservation> sharedObservations=new Dictionary<BattleUnit,SharedObservation>();
        readonly List<string> supplementalScratch=new List<string>();
        readonly List<ActorEffectBadge> badgeScratch=new List<ActorEffectBadge>();
        readonly List<ActiveStatus> sharedScratch = new List<ActiveStatus>();
        static readonly string[] SharedStates = {"disarm","haste","move-haste","attack-up","invulnerable","weakness","outgoing-weakness","confuse","immovable","mirror","focus-target","shared-shell","shared-stun","fire-imbue"};
        void ReadSharedStates()
        {
            foreach(var value in sharedStates.Values)value.Clear();
            foreach(var pair in match.Actors)
            {
                var unit=pair.Value;
                if(unit==null||!unit.IsAlive||unit.IsReviving)continue;
                if(!sharedStates.TryGetValue(unit,out var states))sharedStates[unit]=states=new HashSet<string>();
                if(unit.IsStunned&&!unit.IsElectrocuted&&!unit.IsPopowStunned&&!unit.IsSleeping)states.Add("shared-stun");
                simulation.CollectStatuses(unit,sharedScratch);
                foreach(var state in sharedScratch)
                    if(state.Id=="disarm"||state.Id=="attack-up"||state.Id=="invulnerable"||state.Id=="weakness")states.Add(state.Id);
                if(canonicalVisualFrames.TryGetValue(unit,out var visualFrame))
                    foreach(var status in visualFrame.Statuses)
                        if(status.Id=="shield"&&status.EffectId!="protectora-del-mausoleo-sello-ancestral")states.Add("shared-shell");
                simulation.CollectSupplementalVisualStates(unit,supplementalScratch);
                foreach(var id in supplementalScratch)states.Add(id);
                if(simulation.HasSeryaSharedFlame(unit))states.Add("fire-imbue");
                if(CanonicalVisualIsCurrent(unit,"damage-suppressed"))states.Remove("outgoing-weakness");
                simulation.CollectActorEffectBadges(unit,badgeScratch);
                int stacks=0;
                foreach(var badge in badgeScratch)
                {
                    if(badge.Effect==RuleEffectId.Escalator)stacks=badge.Stacks;
                    if(badge.Effect==RuleEffectId.ReflectMirror)states.Add("mirror");
                }
                if(!sharedObservations.TryGetValue(unit,out var observation)||observation.Version!=unit.CombatResetVersion)
                    sharedObservations[unit]=observation=new SharedObservation{Version=unit.CombatResetVersion,Health=unit.BaseStats.MaxHealth,Range=unit.BaseStats.CombatOwner?.Definition.AttackRange??unit.BaseStats.AttackRange};
                if(stacks>observation.Stacks)Spawn("shared-scale",unit,unit.transform.position,.72f);
                if(unit.BaseStats.MaxHealth>observation.Health)Spawn("shared-maxhp",unit,unit.transform.position,1.6f);
                if(unit.BaseStats.AttackRange>observation.Range)Spawn("notice:rangeup",unit,unit.transform.position,.42f);
                observation.Range=unit.BaseStats.AttackRange;observation.Stacks=stacks;observation.Health=unit.BaseStats.MaxHealth;
                simulation.CaptureVisualSpeedBonuses(unit,out bool attack,out bool movement);
                if(attack)states.Add("haste");
                if(movement)states.Add("move-haste");
                // Attack floor orbit and movement wind/tint are independent visual channels.
            }
        }
        bool HasSpecificGuardVisual(BattleUnit unit)
        {
            if(simulation.PokrakBubbleReduction(unit)>0)return true;
            if(canonicalVisualFrames.TryGetValue(unit,out var frame))
                foreach(var status in frame.Statuses)
                    if(status.Id=="damage-reduction"&&(status.EffectId?.StartsWith("alveyr-",System.StringComparison.Ordinal)==true||status.EffectId?.StartsWith("protectora-del-mausoleo-",System.StringComparison.Ordinal)==true))return true;
            return false;
        }
        bool HasSharedState(BattleUnit unit,string kind) => unit!=null&&sharedStates.TryGetValue(unit,out var states)&&states.Contains(kind);
        bool DrawSharedSequence(Effect fx)
        {
            if(fx.Kind=="totem-arrival"){DrawTotemArrival(fx);return true;}
            if(fx.Kind=="fire-imbue"){DrawSupportFlame(fx);return true;}
            if(fx.Kind=="notice:spread"){DrawPropagationHand(fx);return true;}
            if(fx.Kind=="haste"||fx.Kind=="immovable"||fx.Kind=="mirror"){DrawWorldStatus(fx);return true;}
            string clip;float duration;float opacity=1;
            switch(fx.Kind)
            {
                case "moonken-flash":clip="moonkenFlash";duration=.36f;break;
                case "disarm":clip="disarm";duration=.50f;break;
                case "move-haste":
                    clip="moveUp";duration=.64f;
                    opacity=fx.Actor.State==UnitState.Moving||fx.Actor.GetComponent<UnitPresentation>()?.IsMoving==true?1:.65f;break;
                case "attack-up":clip="damage";duration=.80f;opacity=.65f;break;
                case "shared-stun":clip="stun";duration=.80f;break;
                case "burn":clip="burn";duration=.72f;break;
                case "damage-reduction":clip="guard";duration=.96f;break;
                case "shared-shell":clip="shell";duration=.96f;break;
                case "slow":clip="slow";duration=.80f;break;
                case "poison":clip="poison";duration=.80f;break;
                // Anti-heal is an application pulse, never a persistent body aura.
                case "damage-suppressed":case "outgoing-weakness":clip="weak";duration=.80f;break;
                case "weakness":clip="vulnerable";duration=.80f;break;
                case "confuse":clip="confuse";duration=.80f;break;
                case "focus-target":clip="focus";duration=.80f;break;
                case "shared-scale":clip="scale";duration=.72f;break;
                case "shared-maxhp":clip="maxhp";duration=1.6f;break;
                case "shared-triumph":clip="triumph";duration=1.24f;break;
                case "shared-execute":clip="execute";duration=.36f;break;
                case "invulnerable":clip="invuln";duration=.80f;break;
                case "stealth":clip="invisible";duration=.80f;break;
                case "heal":clip="heal";duration=.80f;break;
                case "critical":clip="crit";duration=.32f;break;
                case "teleport-origin":case "teleport-arrival":clip="teleport";duration=.36f;break;
                default:
                    if(!fx.Kind.StartsWith("notice:",System.StringComparison.Ordinal))return false;
                    clip=fx.Kind.Substring(7);duration=fx.Duration;break; // Authored owners remain independent.
            }
            var sprite=SharedCombatSequence.Frame(clip,fx.Age,duration,fx.Persistent);
            if(sprite==null)return false;
            var view=fx.Actor!=null?fx.Actor.GetComponent<UnitPresentation>():null;
            if(fx.Kind=="move-haste")view?.SetSharedEnrage(true);
            if(fx.Kind=="shared-scale")view?.SetSharedEscalation(Mathf.Sin(Mathf.Clamp01(fx.Age/.72f)*Mathf.PI));
            Vector3 foot=fx.Anchor;float height=Mathf.Abs(match.Mapper.CellSize.y);
            if(fx.Kind!="moonken-flash"&&view!=null&&view.TryGetPresentationAnchors(out var a)&&a.UnitResetVersion==fx.ResetVersion)
            {
                foot=a.FootPivotWorldPosition;
                if(a.HasCalibratedBodyReference)height=a.ReferenceBodyWorldSize.y;
            }
            Vector2 point=ContactPoint(foot);
            float bodyPixels=Mathf.Abs(ContactPoint(foot+Vector3.up*height).y-point.y);
            fx.Root.anchoredPosition=point;fx.Dome.enabled=false;fx.Caption.text="";
            fx.Floor.enabled=false;
            for(int i=0;i<fx.Sparks.Length;i++)fx.Sparks[i].enabled=i==0;
            var image=fx.Sparks[0];image.sprite=sprite;image.preserveAspect=true;
            SharedCombatSequence.PlaceImage(image,clip,SharedCombatSequence.CanvasSize(bodyPixels)*(fx.Kind=="moonken-flash"?fx.Size:1),fx.Kind=="moonken-flash");
            image.rectTransform.localScale=Vector3.one;image.rectTransform.localRotation=Quaternion.identity;
            image.color=new Color(1,1,1,opacity);
            return true;
        }
        void SharedNotification(BattleUnit unit,string clip)
        {
            if(clip=="mirror"||clip=="immovable")return; // Their applied state owns the one-shot, including during reflected hits.
            float duration=clip=="spread"?PropagationHandDuration:clip=="heal"||clip=="antiheal"?.80f:clip=="maxhp"?1.6f:clip=="regen"||clip=="cleanse"?.42f:clip=="breaker"?.24f:clip=="imbue"?.80f:clip=="taunt"?.50f:.40f;
            if(unit!=null)Spawn(clip=="maxhp"?"shared-maxhp":"notice:"+clip,unit,unit.transform.position,duration);
        }
        void SharedLethal(BattleUnit source,BattleUnit target)
        {if(target!=null)Spawn("shared-execute",null,target.transform.position,.36f);}
        void SharedRevived(BattleUnit unit)
        {if(unit!=null)Spawn("totem-arrival",unit,unit.transform.position,TotemRevivalGraphic.Duration);}
        void SharedTeleported(BattleUnit unit,BoardCell from,BoardCell to)
        {
            if(from!=null)Spawn("teleport-origin",null,match.Mapper.GetWorldPosition(from),.36f);
            if(to!=null)Spawn("teleport-arrival",unit,match.Mapper.GetWorldPosition(to),.36f);
        }

        // Same hand, logical crop and timing as the approved board gallery.
        const float PropagationHandDuration = 1.1f;
        void RetireInvalidPropagationHands()
        {
            for(int i=active.Count-1;i>=0;i--)
            {
                var fx=active[i];
                if(fx.Kind=="notice:spread"&&(fx.Actor==null||!fx.Actor.isActiveAndEnabled||!fx.Actor.IsAlive||
                    fx.Actor.IsReviving||fx.Actor.CombatResetVersion!=fx.ResetVersion))Release(i);
            }
        }
        void DrawPropagationHand(Effect fx)
        {
            fx.Floor.enabled=fx.Dome.enabled=false;
            fx.Caption.text="";
            foreach(var image in fx.Sparks)image.enabled=false;
            var view=fx.Actor!=null?fx.Actor.GetComponent<UnitPresentation>():null;
            if(view==null||view.FigureDepth==null||view.IsFullyHidden||!fx.Actor.IsAlive||fx.Actor.IsReviving||
                !view.TryGetPresentationAnchors(out var anchors)||anchors.UnitResetVersion!=fx.ResetVersion)
            {HideWorldStatus(fx);return;}
            if(fx.WorldBack!=null)fx.WorldBack.enabled=false;
            float height=anchors.HasCalibratedBodyReference?anchors.ReferenceBodyWorldSize.y:Mathf.Abs(match.Mapper.CellSize.y);
            // The recipient's sorting group keeps the hand over its body but behind nearer units.
            DrawMetalFrame(ref fx.WorldFront,view,"spread",fx.Age,PropagationHandDuration,false,
                anchors.FootPivotWorldPosition,height,anchors.BodySortingOrder+3);
        }

        const float OrbitPeriod = .64f;
        const float MetalArrivalDuration = 1.25f; // Frames 6 through 23 hold the full size for 0.703 s.

        static void HideWorldStatus(Effect fx)
        {
            if(fx.WorldBack!=null)fx.WorldBack.enabled=false;
            if(fx.WorldFront!=null)fx.WorldFront.enabled=false;
        }

        static void ParkWorldSprite(SpriteRenderer sprite, Transform poolRoot)
        {
            if(sprite==null)return;
            sprite.enabled=false;
            sprite.sprite=null;
            sprite.transform.SetParent(poolRoot,false);
        }

        static void WorldFrame(ref SpriteRenderer renderer, UnitPresentation view, Sprite sprite,
            Vector3 center, Vector2 size, int order, string name)
        {
            if(sprite==null){if(renderer!=null)renderer.enabled=false;return;}
            var parent=view.FigureDepth;
            if(renderer==null)renderer=UnitPresentation.CreateSpriteRenderer(name,parent);
            if(renderer.transform.parent!=parent)renderer.transform.SetParent(parent,false);
            renderer.name=name;
            renderer.sprite=sprite;
            renderer.sortingLayerID=view.Renderer.sortingLayerID;
            renderer.sortingOrder=order;
            renderer.transform.SetPositionAndRotation(center,Quaternion.identity);
            var scale=parent.lossyScale;
            renderer.transform.localScale=new Vector3(
                size.x*sprite.pixelsPerUnit/(sprite.rect.width*Mathf.Max(.0001f,Mathf.Abs(scale.x))),
                size.y*sprite.pixelsPerUnit/(sprite.rect.height*Mathf.Max(.0001f,Mathf.Abs(scale.y))),1);
            renderer.enabled=true;
        }

        void DrawWorldStatus(Effect fx)
        {
            fx.Floor.enabled=fx.Dome.enabled=false;
            fx.Caption.text="";
            foreach(var image in fx.Sparks)image.enabled=false;
            var view=fx.Actor!=null?fx.Actor.GetComponent<UnitPresentation>():null;
            if(view==null||view.FigureDepth==null||view.IsFullyHidden||
                !view.TryGetPresentationAnchors(out var anchors)||anchors.UnitResetVersion!=fx.ResetVersion)
            {HideWorldStatus(fx);return;}
            float age=Mathf.Max(0,simulation.PresentationElapsed-fx.AppliedAt);
            if(fx.Kind=="haste")
            {
                var shadow=view.ContactShadowRenderer;
                if(shadow==null||!shadow.enabled||shadow.forceRenderingOff){HideWorldStatus(fx);return;}
                var bounds=shadow.bounds;
                // Same projection as the gallery: head radii 128 x 26 in a 352 x 144 frame.
                var size=new Vector2(bounds.extents.x*1.38f*352f/128f,bounds.extents.y*1.38f*144f/26f);
                WorldFrame(ref fx.WorldBack,view,SharedCombatSequence.Frame("rage-far",age,OrbitPeriod,true),
                    bounds.center,size,anchors.BodySortingOrder-2,"furia-lejana");
                WorldFrame(ref fx.WorldFront,view,SharedCombatSequence.Frame("rage-near",age,OrbitPeriod,true),
                    bounds.center,size,anchors.BodySortingOrder+2,"furia-cercana");
                return;
            }
            bool gold=fx.Kind=="immovable";
            if(gold)view.SetSharedImmovable(true);else view.SetSharedMirror(true);
            float height=anchors.HasCalibratedBodyReference?anchors.ReferenceBodyWorldSize.y:Mathf.Abs(match.Mapper.CellSize.y);
            var foot=anchors.FootPivotWorldPosition;
            string arrival=gold?"immovable-aplicacion":"mirror-aplicacion";
            if(age<MetalArrivalDuration)
                DrawMetalFrame(ref fx.WorldBack,view,arrival,age,MetalArrivalDuration,false,foot,height,anchors.BodySortingOrder+2);
            else if(fx.WorldBack!=null)fx.WorldBack.enabled=false;
            DrawMetalFrame(ref fx.WorldFront,view,fx.Kind,age,1.75f,true,foot,height,anchors.BodySortingOrder+3);
        }

        static void DrawMetalFrame(ref SpriteRenderer renderer, UnitPresentation view, string clip,
            float age,float duration,bool loop,Vector3 foot,float height,int order)
        {
            var box=SharedCombatSequence.Layout(clip);
            float scale=height/(4*SharedCombatSequence.ReferenceBodyPixels);
            var center=foot+new Vector3(box.left+box.width*.5f-192,300-box.top-box.height*.5f,0)*scale;
            WorldFrame(ref renderer,view,SharedCombatSequence.Frame(clip,age,duration,loop),
                center,new Vector2(box.width,box.height)*scale,order,clip);
        }

    }
}
