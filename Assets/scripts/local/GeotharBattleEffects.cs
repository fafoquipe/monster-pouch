using System.Collections;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Presentation-only extension of the existing effect component and lifetime.
    public sealed partial class DocumentedBattleEffects
    {
        readonly Dictionary<string,Sprite[]> geotharClips=new Dictionary<string,Sprite[]>();
        bool GeotharOwns(BattleUnit actor)
        {
            string id=actor?.BaseStats.DefinitionId;
            return id=="korran"||id=="golem-tectonico"||id=="la-minera"||id=="protectora-del-mausoleo";
        }
        bool GeotharHasArea(string kind)=>kind=="korran-bastion-imperial"||kind=="korran-el-hogar-resiste"||
            kind=="golem-tectonico-guardia-de-piedra"||kind=="la-minera-fractura"||kind=="la-minera-mine-planted"||kind=="la-minera-derrumbe"||kind=="protectora-del-mausoleo-sello-ancestral"||kind=="protectora-del-mausoleo-ultima-inscripcion"||kind=="protectora-del-mausoleo-escudo-roto";
        bool GeotharImpact(BattleUnit actor,BattleUnit target,int damage)
        {
            if(!GeotharOwns(actor)||target==null||damage<=0)return false;
            int start=actor.BaseStats.DefinitionId=="protectora-del-mausoleo"?4:0;
            bool heavy=actor.BaseStats.DefinitionId=="golem-tectonico";
            var follow=heavy?new ProjectileVisualTarget(target,Vector3.zero):ProjectileVisualTarget.Center(target);
            return GeotharBurst(actor.BaseStats.DefinitionId,start,follow.Sample(),ContactCells(actor,false),follow:follow);
        }
        bool GeotharArea(BattleUnit actor,string kind,BoardCell[] cells)
        {
            if(TryKorranGroundWave(actor,kind,cells))return true;
            if(!GeotharOwns(actor)||(!GeotharHasArea(kind)&&kind!="korran-bastion-imperial:rupture")||cells==null||cells.Length==0||cells[0]==null)return false;
            if(kind=="la-minera-mine-planted")
            {StartCoroutine(MineraMineMarker(actor,cells[0],actor.CombatResetVersion));return true;}
            if(kind=="la-minera-derrumbe")
            {
                // The simulation emits one event per mine, regardless of victim count.
                // Remove the planted marker now, before drawing the one explosion.
                var key=(actor,cells[0]);
                if(mineraMineMarkers.TryGetValue(key,out var marker)&&marker!=null)
                    marker.gameObject.SetActive(false);
                StartCoroutine(MineraMineExplosion(actor,cells[0],actor.CombatResetVersion));
                return true;
            }
            string id=actor.BaseStats.DefinitionId;
            int start=id=="protectora-del-mausoleo"||kind=="korran-bastion-imperial:rupture"||kind=="la-minera-derrumbe"?8:4;
            float size=kind=="protectora-del-mausoleo-ultima-inscripcion"?Mathf.Max(0,actor.BaseStats.AbilityValue(kind,"visualSize",1)):1;
            if(size<=0)return true;
            var position=match.Mapper.GetWorldPosition(cells[0])+Vector3.up*.2f;
            bool stones=(kind=="protectora-del-mausoleo-ultima-inscripcion"||kind=="protectora-del-mausoleo-escudo-roto")&&
                GeotharBurst("la-minera",8,position,ContactCells(actor,true)*size,id);
            return GeotharBurst(id,start,position,ContactCells(actor,true)*size)||stones;
        }
        readonly Dictionary<(BattleUnit,BoardCell),SpriteRenderer> mineraMineMarkers=new Dictionary<(BattleUnit,BoardCell),SpriteRenderer>();
        IEnumerator MineraMineMarker(BattleUnit source,BoardCell cell,int version)
        {
            var key=(source,cell);var simulation=match.Simulation;
            if(mineraMineMarkers.TryGetValue(key,out var previous)&&previous!=null)yield break;
            var markerObject=new GameObject("minera-planted-mine");
            markerObject.transform.SetParent(source.transform.parent,false);
            markerObject.layer=source.gameObject.layer;
            var marker=markerObject.AddComponent<SpriteRenderer>();
            mineraMineMarkers[key]=marker;
            marker.sprite=Resources.Load<Sprite>("MonsterPouch/Effects/Minra/red-mine");
            // Use the existing unlit character material: the default sprite material
            // can render this ground marker black when the battle camera has no lights.
            var material=Resources.Load<Material>("MonsterPouch/UnitSpriteMaterial");
            if(material!=null)marker.sharedMaterial=material;
            if(marker.sprite!=null)
            {
                var textureProperties=new MaterialPropertyBlock();
                textureProperties.SetTexture("_MainTex",marker.sprite.texture);
                marker.SetPropertyBlock(textureProperties);
            }
            var view=source.GetComponent<UnitPresentation>();
            if(view?.Renderer!=null)marker.sortingLayerID=view.Renderer.sortingLayerID;
            // Board surface is 18, shadows 19 and bodies >=20.
            marker.sortingOrder=19;
            try
            {
                while(marker!=null&&Current(simulation)&&!simulation.Finished&&source!=null&&
                    source.CombatResetVersion==version&&simulation.HasActiveMineraMine(source,cell))
                {
                    var ground=match.Mapper.GetWorldPosition(cell);
                    if(marker.sprite!=null)
                    {
                        var bounds=marker.sprite.bounds;
                        var scale=new Vector3(
                            Mathf.Abs(match.Mapper.CellSize.x)*.70f/bounds.size.x,
                            Mathf.Abs(match.Mapper.CellSize.y)*.50f/bounds.size.y,1);
                        marker.transform.localScale=scale;
                        marker.transform.position=ground-Vector3.Scale(bounds.center,scale);
                    }
                    yield return null;
                }
            }
            finally
            {
                if(mineraMineMarkers.TryGetValue(key,out var active)&&active==marker)mineraMineMarkers.Remove(key);
                if(markerObject!=null)Destroy(markerObject);
            }
        }
        IEnumerator MineraMineExplosion(BattleUnit source,BoardCell cell,int version)
        {
            var simulation=match.Simulation;
            var art=Resources.Load<MartioVisualAssets>("MonsterPouch/Martio/MartioVisualAssets");
            if(art==null)yield break;
            var root=EffectRoot("minra-mine-explosion");
            var wave=Box("martio-shockwave",root,Vector2.one,Color.white);
            var core=Box("martio-fiery-core",root,Vector2.one,Color.white);
            float elapsed=0;
            const float duration=.55f;
            try
            {
                while(root!=null&&Current(simulation)&&!simulation.Finished&&source!=null&&
                    source.CombatResetVersion==version&&elapsed<duration)
                {
                    var ground=match.Mapper.GetWorldPosition(cell);
                    root.anchoredPosition=Point(ground);
                    float pixels=ContactCellPixels(ground);
                    wave.enabled=art.SampleShockwave(true,true,elapsed/duration*MartioVisualAssets.ShockwaveDuration,
                        out var sprite,out float size,out float opacity);
                    wave.sprite=sprite;wave.color=new Color(1,1,1,opacity);
                    wave.rectTransform.sizeDelta=Vector2.one*pixels*size;
                    core.enabled=elapsed<.24f&&art.Mars.Impact!=null&&art.Mars.Impact.Length>0;
                    if(core.enabled)
                    {
                        core.sprite=art.Mars.Impact[Mathf.Min(art.Mars.Impact.Length-1,
                            Mathf.FloorToInt(elapsed/.24f*art.Mars.Impact.Length))];
                        core.rectTransform.sizeDelta=Vector2.one*pixels*1.7f;
                        core.rectTransform.anchoredPosition=Vector2.up*pixels*.15f;
                    }
                    elapsed+=EffectDelta;
                    yield return null;
                }
            }
            finally {ReleaseEffect(root);}
        }
        readonly HashSet<BattleUnit> mineraEntryPulses=new HashSet<BattleUnit>();
        readonly Dictionary<BattleUnit,long> mineraDustEntries=new Dictionary<BattleUnit,long>();
        readonly Dictionary<BattleUnit,RectTransform> mineraDustRoots=new Dictionary<BattleUnit,RectTransform>();
        void ResumeMineraDust()
        {
            ResumeKorranPreparation();
            if(match.Phase!=MonsterPouch.Gameplay.Match.MatchPhase.Combat||match.Simulation==null||match.Simulation.Finished)return;
            foreach(var pair in match.Actors)
            {
                var unit=pair.Value;
                if(unit!=null&&unit.BaseStats.DefinitionId=="la-minera"&&unit.IsUnderground&&unit.IsAlive&&unit.isActiveAndEnabled&&!mineraDustEntries.ContainsKey(unit))
                {mineraEntryPulses.Add(unit);mineraDustEntries[unit]=long.MinValue;StartCoroutine(MineraTunnelDust(unit,unit.CombatResetVersion,long.MinValue));}
            }
        }
        void ClearMineraDust()
        {
            korranPreparing.Clear();
            korranObservedEnergy.Clear();
            foreach(var root in mineraDustRoots.Values)if(root!=null)root.gameObject.SetActive(false);
            foreach(var marker in mineraMineMarkers.Values)if(marker!=null)Destroy(marker.gameObject);
            mineraMineMarkers.Clear();
            mineraDustEntries.Clear();mineraDustRoots.Clear();mineraEntryPulses.Clear();
        }
        void GeotharDisplaced(CombatDisplacementSnapshot value)
        {
            if(value.Unit==null||value.Unit.CombatResetVersion!=value.UnitResetVersion||
                value.Unit.BaseStats.DefinitionId!="la-minera"||value.Kind!=CombatDisplacementKind.Tunnel)return;
            if(value.Unit.BurrowEntryRemaining>0)
            {if(mineraEntryPulses.Add(value.Unit))StartCoroutine(MinraSharedBurst(value.Unit,"digIn",value.From,(value.EndTick-value.StartTick)*CombatSimulation.TickDuration));return;}
            if(value.Unit.IsUnderground)
            {
                mineraEntryPulses.Add(value.Unit);
                if(!mineraDustEntries.ContainsKey(value.Unit))
                {mineraDustEntries[value.Unit]=value.EventId;StartCoroutine(MineraTunnelDust(value.Unit,value.UnitResetVersion,value.EventId));}
            }
            else if(ReferenceEquals(value.From,value.To))
            {
                mineraDustEntries.Remove(value.Unit);mineraEntryPulses.Remove(value.Unit);
                if(value.To!=null)StartCoroutine(MinraSharedBurst(value.Unit,"digOut",value.To,(value.EndTick-value.StartTick)*CombatSimulation.TickDuration));
            }
        }
        IEnumerator MinraSharedBurst(BattleUnit unit,string clip,BoardCell cell,float duration)
        {
            if(cell==null||duration<=0)yield break;
            var simulation=match.Simulation;int version=unit.CombatResetVersion;
            var root=EffectRoot("minra-"+clip);
            var ground=match.Mapper.GetWorldPosition(cell);
            var image=Box("shared-ground-sequence",root,Vector2.one*ContactCellPixels(ground)*1.3f,Color.white);
            image.rectTransform.pivot=new Vector2(.5f,SharedCombatSequence.FootPivot);
            root.anchoredPosition=Point(ground);float start=simulation.PresentationElapsed;
            try
            {
                while(root!=null&&Current(simulation)&&!simulation.Finished&&unit!=null&&unit.IsAlive&&unit.CombatResetVersion==version)
                {
                    float age=simulation.PresentationElapsed-start;if(age>=duration)break;
                    image.sprite=SharedCombatSequence.Frame(clip,age,duration,false);SharedCombatSequence.PlaceImage(image,clip,ContactCellPixels(ground)*1.3f);yield return null;
                }
            }
            finally{ReleaseEffect(root);}
        }
        IEnumerator MineraTunnelDust(BattleUnit unit,int version,long entry)
        {
            var simulation=match.Simulation;var root=EffectRoot("minera-tunnel-dust");
            mineraDustRoots[unit]=root;
            int density=MinraEarthTrailRendering.EmitterCount(unit.BaseStats.AbilityValue("la-minera-veta-expuesta","dustCount",3));
            float size=MinraEarthTrailRendering.ParticleSize(unit.BaseStats.AbilityValue("la-minera-veta-expuesta","dustSize",1));
            float width=CharacterVfxGeometry.Width(projectileVisuals?.Get(unit.BaseStats.DefinitionId)?.Visuals?.EarthTrailWidth??1);
            var view=unit.GetComponent<UnitPresentation>();
            var mound=root.gameObject.AddComponent<MinraEarthMoundGraphic>();
            float worldCell=Mathf.Max(.001f,Mathf.Abs(match.Mapper.CellSize.x));
            bool Valid()=>root!=null&&Current(simulation)&&!simulation.Finished&&unit!=null&&unit.IsAlive&&
                unit.isActiveAndEnabled&&unit.CombatResetVersion==version;
            void Draw()
            {
                Vector3 ground=mound.Surface.Started&&(mound.Surface.Finishing||match.Paused)?mound.Surface.Head:
                    view!=null&&view.TryGetPresentationAnchors(out var anchors)?anchors.GroundWorldPosition:unit.transform.position;
                Vector2 center=Point(ground);
                var worldX=Point(ground+Vector3.right)-center;
                var worldY=Point(ground+Vector3.up)-center;
                float pixels=ContactCellPixels(ground);
                // Same projection for head and world-space history; no UI rounding or hopping.
                root.anchoredPosition=center;root.sizeDelta=Vector2.one*pixels*(8+size*width*2);
                mound.Present(ground,simulation.PresentationElapsed,worldCell,worldX,worldY,pixels,width,size,density,match.Paused);
            }
            try
            {
                while(Valid()&&unit.IsUnderground&&mineraDustEntries.TryGetValue(unit,out var current)&&current==entry)
                {Draw();yield return null;}
                // Normal emergence settles the visible earth. Reset/death/disable/round end
                // still clear immediately via the existing owner and version guards.
                if(Valid()&&!unit.IsUnderground)
                {
                    mound.BeginExit();
                    while(Valid()&&!unit.IsUnderground&&!mound.Surface.Finished&&
                        mineraDustRoots.TryGetValue(unit,out var owner)&&owner==root)
                    {Draw();yield return null;}
                }
            }
            finally
            {
                if(root!=null)root.gameObject.SetActive(false);ReleaseEffect(root);
                if(!ReferenceEquals(unit,null)&&mineraDustRoots.TryGetValue(unit,out var currentRoot)&&currentRoot==root)
                {mineraDustRoots.Remove(unit);mineraDustEntries.Remove(unit);if(unit==null||!unit.IsUnderground)mineraEntryPulses.Remove(unit);}
            }
        }
        bool GeotharBurst(string id,int first,Vector3 position,float contactCells=0,string visualOwner=null,ProjectileVisualTarget follow=null)
        {
            if(!isActiveAndEnabled||layer==null||match==null||match.Simulation==null)return false;
            string key=id+":"+first;
            if(!geotharClips.TryGetValue(key,out var frames))
            {
                frames=new Sprite[4];
                for(int i=0;i<4;i++)
                {
                    frames[i]=Resources.Load<Sprite>("MonsterPouch/Eronya/Geothar/"+id+"/vfx/frame-"+(first+i).ToString("00"));
                    if(frames[i]==null)return false;
                }
                geotharClips[key]=frames;
            }
            StartCoroutine(GeotharBurstFrames(frames,position,contactCells,visualOwner??id,follow));return true;
        }
        IEnumerator GeotharBurstFrames(Sprite[] frames,Vector3 position,float contactCells,string unitId,ProjectileVisualTarget follow=null)
        {
            var simulation=match.Simulation;var root=EffectRoot("geothar-impact");
            var image=Box("authored-effect",root,Vector2.one*(contactCells>0?ContactCellPixels(position)*contactCells:64),Color.white);
            root.anchoredPosition=Round(Point(position));float elapsed=0;
            while(root!=null&&Current(simulation)&&elapsed<.4f)
            {
                if(follow!=null){position=follow.Sample();root.anchoredPosition=Round(Point(position));}
                image.sprite=frames[Mathf.Min(3,Mathf.FloorToInt(elapsed*10))];
                image.rectTransform.sizeDelta=Vector2.one*(contactCells>0?ContactCellPixels(position)*contactCells:64);
                OwnAttackFxRuntime.ApplyBound(image,unitId,"attack","impact",Vector3.up,elapsed/.4f);
                elapsed+=EffectDelta;yield return null;
            }
            ReleaseEffect(root);
        }
    }
}
