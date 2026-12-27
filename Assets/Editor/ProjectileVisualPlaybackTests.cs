using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed class ProjectileVisualPlaybackTests
{
    [Serializable] public class Row {public string character,source,variant,renderer,classification;public int layers,samples;public bool realArtVerified;}
    [Serializable] public class Report {public Row[] rows;public int variants;public bool passed;}
    static IEnumerable<(CharacterDefinition character,Object owner,string source,ProjectileVisualSlot slot)> Slots()
    {
        foreach(var character in Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").Characters) {
            foreach(var slot in character.Attack?.ProjectileVisuals??Array.Empty<ProjectileVisualSlot>())yield return(character,character.Attack,"basic",slot);
            foreach(var slot in character.Ability?.ProjectileVisuals??Array.Empty<ProjectileVisualSlot>())yield return(character,character.Ability,"ability",slot);
            for(int i=0;i<(character.Upgrades?.Length??0);i++)
                foreach(var slot in character.Upgrades[i]?.ProjectileVisuals??Array.Empty<ProjectileVisualSlot>())yield return(character,character.Upgrades[i],"upgrade"+(i+1),slot);
        }
    }
    [Test] public void EveryFlightRestoresOriginalArtExceptNidraIncludingSpecialRenderers()
    {
        var covered=new HashSet<string>();
        foreach(var item in Slots())
        using(var playback=new ProjectileVisualPlayback(item.character,item.owner,item.slot))
        {
            foreach(float phase in new[]{.15f,.5f,.85f})
            {
                playback.Sample(item.slot,playback.Duration*phase,phase,50);
                var image=playback.Layers[playback.Head];
                string action=item.source=="basic"?"attack":"special";
                string layer=item.slot.RendererId=="moons"?"moon":"flight";
                var current=SmoothAttackFxRuntime.Catalog(item.character.Id)?.Resolve(action,layer,out _);
                if(item.character.Id=="antidota" && item.source=="ability")
                {
                    Assert.AreEqual("nidra-healing-daisy",image.sprite.name);
                    Assert.AreEqual(FilterMode.Point,image.sprite.texture.filterMode);
                    Assert.Greater(image.rectTransform.sizeDelta.x,75);
                }
                else if(item.character.Id=="antidota")Assert.AreSame(current,image.sprite,"Nidra "+item.source);
                else
                {
                    Assert.AreNotSame(current,image.sprite,item.character.Id+"/"+item.slot.RendererId);
                    foreach(var part in playback.Layers)
                    {
                        string path=UnityEditor.AssetDatabase.GetAssetPath(part.sprite);
                        Assert.That(path,Does.Not.Contain("SmoothAttackFx"),item.character.Id+"/"+item.slot.RendererId);
                        Assert.That(path,Does.Not.Contain("OwnAttackFx"),item.character.Id+"/"+item.slot.RendererId);
                    }
                }
                if(item.slot.RendererId=="fish")Assert.AreSame(Resources.LoadAll<Sprite>("MonsterPouch/Suki/suki-fish")[0],image.sprite);
                if(item.slot.RendererId=="mars"||item.slot.RendererId=="moons")
                {
                    var celestial=Resources.Load<MartioVisualAssets>("MonsterPouch/Martio/MartioVisualAssets");
                    CollectionAssert.Contains(item.slot.RendererId=="mars"?celestial.Mars.Flight:celestial.Moon.Flight,image.sprite);
                }
            }
            covered.Add(item.character.Id+"/"+item.source+"/"+item.slot.RendererId);
        }
        Assert.That(covered,Does.Contain("martio/basic/mars"));
        Assert.That(covered,Does.Contain("martio/basic/moons"));
        Assert.That(covered.Any(x=>x.StartsWith("antidota/basic/")),Is.True);
    }
    [Test] public void UnregisteredSukiAndNidraSpecialFlightsUseTheirActualProducerSources()
    {
        // These live specials are emitted directly by FishShieldVisual and
        // HealingRoseVisual; they currently have no serialized projectile slots.
        // Exercise their actual source sprites, poses and bound-renderer contract.
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");
        var suki=config.Characters.Single(x=>x.Id=="suki");
        var nidra=config.Characters.Single(x=>x.Id=="antidota");
        Assert.IsNotNull(suki.Ability);Assert.IsNotNull(nidra.Ability);
        var fish=Resources.LoadAll<Sprite>("MonsterPouch/Suki/suki-fish").FirstOrDefault();
        var cache=new Dictionary<string,Sprite>();
        var daisy=ProjectileProceduralArt.HealingDaisy(cache);
        Assert.IsNotNull(fish);Assert.AreEqual("nidra-healing-daisy",daisy.name);
        Assert.AreSame(daisy,ProjectileProceduralArt.HealingDaisy(cache));
        Assert.AreEqual(56,daisy.texture.width);Assert.AreEqual(FilterMode.Point,daisy.texture.filterMode);
        string sukiBefore=JsonUtility.ToJson(suki.Ability),nidraBefore=JsonUtility.ToJson(nidra.Ability);
        var go=new GameObject("unregistered-special-sources",typeof(RectTransform),typeof(UnityEngine.UI.Image));
        var image=go.GetComponent<UnityEngine.UI.Image>();
        try
        {
            foreach(float phase in new[]{.15f,.5f,.85f})
            {
                go.SetActive(false);go.SetActive(true);
                image.sprite=fish;image.preserveAspect=true;
                var fishPose=ProjectileFlightRendering.Fish(fish,27);fishPose.Apply(image);
                var size=image.rectTransform.sizeDelta;var scale=image.rectTransform.localScale;var rotation=image.rectTransform.localRotation;
                Assert.IsFalse(OwnAttackFxRuntime.ApplyBound(image,"suki","special","flight",Vector3.right,phase));
                Assert.AreSame(fish,image.sprite);Assert.AreEqual(size,image.rectTransform.sizeDelta);
                Assert.AreEqual(scale,image.rectTransform.localScale);Assert.AreEqual(rotation,image.rectTransform.localRotation);
                image.sprite=daisy;image.preserveAspect=true;
                float width=AbilityBalance.Value(nidra.Ability.Definition,"width",3);
                float wave=Mathf.Sin(phase*Mathf.PI*3);
                var pose=ProjectileFlightRendering.HealingRose(image.sprite,50,width,wave,0);
                pose.Size=Vector2.one*(50*1.72f);pose.Apply(image);
                Assert.IsFalse(OwnAttackFxRuntime.ApplyBound(image,"antidota","special","flight",Vector3.right,phase));
                Assert.AreSame(daisy,image.sprite);Assert.AreEqual(Vector2.one*86,image.rectTransform.sizeDelta);
            }
        }
        finally
        {
            Object.DestroyImmediate(go);ProjectileVisualSizing.UnregisterProcedural(daisy);
            Object.DestroyImmediate(daisy.texture);Object.DestroyImmediate(daisy);
        }
        Assert.AreEqual(sukiBefore,JsonUtility.ToJson(suki.Ability));
        Assert.AreEqual(nidraBefore,JsonUtility.ToJson(nidra.Ability));
    }
    static ProjectileVisualSlot Copy(ProjectileVisualSlot source,bool enabled,float size)=>new ProjectileVisualSlot {
        VariantId=source.VariantId,RendererId=source.RendererId,Frames=source.Frames,OverrideSize=enabled,SizePercent=size
    };
    [Test] public void EveryRegisteredFlightUsesRealArtAndTwoTileScaleAcrossItsAnimation()
    {
        var rows=new List<Row>();
        foreach(var item in Slots()) {
            string before=JsonUtility.ToJson(item.owner);
            using(var playback=new ProjectileVisualPlayback(item.character,item.owner,item.slot)) {
                var row=new Row{character=item.character.Id,source=item.source,variant=item.slot.VariantId,
                    renderer=playback.RendererId,classification=playback.Classification,layers=playback.Layers.Length};
                foreach(float percent in new[]{0f,50f,100f})foreach(float phase in new[]{0f,.13f,.37f,.68f,.99f}) {
                    var slot=Copy(item.slot,true,percent);playback.Sample(slot,phase*playback.Duration,phase,50);
                    var head=playback.Layers[playback.Head];Assert.IsNotNull(head.sprite,item.character.Id+"/"+item.source+"/"+slot.VariantId);
                    Assert.IsTrue(ProjectileVisualSizing.TryVisibleRect(slot,head.sprite,out var visible),"The real flight art must be calibrated.");
                    var fit=ProjectileVisualGeometry.Fit(head.rectTransform.sizeDelta,head.sprite.rect.size,head.preserveAspect);
                    var scaled=Vector2.Scale(fit,head.rectTransform.localScale);
                    float major=Mathf.Max(Mathf.Abs(scaled.x)*visible.width,Mathf.Abs(scaled.y)*visible.height);
                    float calibratedPercent=percent*OwnAttackFxRuntime.OriginalFlightScale(item.character.Id);
                    Assert.AreEqual(calibratedPercent,major,.002f,"50 pixels per cell: keep native sizing plus the explicit Aniku 1.30 calibration for "+row.character+"/"+row.variant);
                    if(percent==0)foreach(var layer in playback.Layers)Assert.AreEqual(Vector2.zero,layer.rectTransform.sizeDelta,"Zero also hides flight satellites.");
                    row.samples++;
                }
                row.realArtVerified=true;rows.Add(row);
            }
            Assert.AreEqual(before,JsonUtility.ToJson(item.owner),"Preview may never rewrite human overrides or balance.");
        }
        Assert.GreaterOrEqual(rows.Count,23,"Audit every current slot, including ability and upgrade variants.");
        string folder="Logs/local-validation/projectile-visual-editor";Directory.CreateDirectory(folder);
        File.WriteAllText(folder+"/real-preview-matrix.json",JsonUtility.ToJson(new Report{rows=rows.ToArray(),variants=rows.Count,passed=true},true));
    }
    [Test] public void FactionPreviewsUseEditedSpeedAndPreserveRealArtworkAndOverrides()
    {
        var covered=new List<string>();
        foreach(var item in Slots().Where(i=>AireolaFlightRendering.Owns(i.slot.RendererId)||AquarionFlightRendering.Owns(i.slot.RendererId)||
             VolkanarFlightRendering.Owns(i.slot.RendererId)||i.slot.RendererId=="naturalis-catalog"))
        {
            string original=JsonUtility.ToJson(item.owner);
            var character=Object.Instantiate(item.character);
            character.Attack=Object.Instantiate(item.character.Attack);
            var ability=item.owner is CharacterAbility originalAbility?Object.Instantiate(originalAbility):null;
            if(ability!=null)
            {
                if(item.source=="ability")character.Ability=ability;
                else
                {
                    character.Upgrades=character.Upgrades.ToArray();
                    character.Upgrades[Array.IndexOf(item.character.Upgrades,item.owner)]=ability;
                }
            }
            bool abilitySpeed=ability!=null&&AbilityBalance.Resolve(ability.Definition).Any(p=>p.Key=="projectileSpeed");
            try
            {
                using(var playback=new ProjectileVisualPlayback(character,(Object)ability??character.Attack,item.slot))
                {
                    if(abilitySpeed)
                    {
                        float configured=AbilityBalance.Value(ability.Definition,"projectileSpeed",character.Attack.ProjectileSpeed);
                        character.Attack.ProjectileSpeed=19;
                        Assert.That(playback.Duration,Is.EqualTo(CombatSimulation.GetProjectileTravelTime(3,configured)).Within(.00001f),
                            "An explicit ability speed remains authoritative when basic speed changes: "+item.character.Id);
                    }
                    var speeds=new[]{5f,7f,8f};var expected=new[]{.6f,.5f,.4f};
                    for(int i=0;i<speeds.Length;i++)
                    {
                        if(abilitySpeed)
                        {
                            ability.Definition.Parameters=(ability.Definition.Parameters??Array.Empty<AbilityParameter>())
                                .Where(p=>p!=null&&p.Key!="projectileSpeed")
                                .Concat(new[]{new AbilityParameter{Key="projectileSpeed",Value=speeds[i]}}).ToArray();
                        }
                        else character.Attack.ProjectileSpeed=speeds[i];
                        Assert.That(playback.Duration,Is.EqualTo(expected[i]).Within(.00001f),item.character.Id);
                        playback.Sample(item.slot,playback.Duration*.5f,.5f,50);
                        Assert.IsNotNull(playback.Layers[playback.Head].sprite,"Use the registered real flight renderer.");
                    }
                }
                covered.Add(item.character.Id+"/"+item.source+"/"+item.slot.VariantId);
            }
            finally {Object.DestroyImmediate(ability);Object.DestroyImmediate(character.Attack);Object.DestroyImmediate(character);}
            Assert.AreEqual(original,JsonUtility.ToJson(item.owner),"Saved speed and human size override must not change.");
        }
        CollectionAssert.AreEquivalent(new[]{
            "cael/basic/flight","guarda-veterano/basic/flight","antidota/basic/flight",
            "canonero-del-orvek/basic/slag-flight","canonero-del-orvek/ability/crater-bomb-flight",
            "zephalontropo/basic/flight","zephalontropo/ability/flight","alboguera/basic/flight",
            // The detached binding-javelin asset is not assigned to Jabalinero in MatchConfig.
            "alboguera/ability/flight","jabalinero/basic/flight",
            "maestro-de-las-mareas/basic/flight"},covered,
            "Live flight registrations: "+string.Join(", ",covered));
    }
    [Test] public void ColoredGumPreviewKeepsCombatSpriteSquashOpacityAndZeroSatellites()
    {
        int variants=0;
        foreach(var item in Slots().Where(i=>i.character.Id=="tsu"&&
            (i.slot.RendererId=="speed-gum"||i.slot.RendererId=="shield-gum"||i.slot.RendererId=="damage-gum")))
        using(var playback=new ProjectileVisualPlayback(item.character,item.owner,item.slot))
        {
            string layer=item.slot.RendererId.Substring(0,item.slot.RendererId.Length-4);
            var cache=new Dictionary<string,Sprite>();
            var gumBuff=layer=="speed"?GumBuff.Speed:layer=="shield"?GumBuff.Shield:GumBuff.Damage;
            var sprite=ProjectileProceduralArt.Gum(gumBuff,false,cache);
            foreach(float percent in new[]{0f,50f,100f})foreach(float phase in new[]{0f,.13f,.37f,.68f,.99f})
            {
                var slot=Copy(item.slot,true,percent);
                playback.Sample(slot,phase*playback.Duration,phase,50);
                var head=playback.Layers[playback.Head];
                var source=(ProjectileVisualSource)((int)ProjectileVisualSource.Upgrade1+Array.IndexOf(item.character.Upgrades,item.owner));
                var resolved=ProjectileVisualSizing.CapturePlayback(item.character,source,slot);
                var pose=ProjectileFlightRendering.Gum(sprite,true,resolved.AnimationTime(phase));
                CollectionAssert.AreEqual(sprite.texture.GetPixels32(),head.sprite.texture.GetPixels32(),layer);
                Assert.That(head.rectTransform.localScale.x,Is.EqualTo(pose.Scale.x).Within(.00001f),layer);
                Assert.That(head.rectTransform.localScale.y,Is.EqualTo(pose.Scale.y).Within(.00001f),layer);
                Assert.That(head.color.a,Is.EqualTo(1),"Colored gum stays opaque until the independent contact phase.");
                Assert.That(Quaternion.Angle(head.rectTransform.localRotation,Quaternion.identity),Is.LessThan(.001f),layer);
                if(percent==0)foreach(var image in playback.Layers)Assert.AreEqual(Vector2.zero,image.rectTransform.sizeDelta,layer);
            }
            foreach(var generated in cache.Values){ProjectileVisualSizing.UnregisterProcedural(generated);Object.DestroyImmediate(generated.texture);Object.DestroyImmediate(generated);}
            variants++;
        }
        Assert.AreEqual(3,variants,"Exercise speed, shield and damage gum using the live visual registrations.");
    }
    [TestCase(false)][TestCase(true)]
    public void FactionFlightReadsCoreTimeAndCancelsBeforeRelease(bool combatReset)
    {
        var root=new GameObject("flight-time-fixture");CombatSimulation simulation=null;
        try
        {
            var board=root.AddComponent<MonsterPouch.Gameplay.Board.BoardManager>();board.BuildBoard();
            var sourceObject=new GameObject("source");sourceObject.transform.SetParent(root.transform);
            var targetObject=new GameObject("target");targetObject.transform.SetParent(root.transform);
            var source=sourceObject.AddComponent<MonsterPouch.Gameplay.Units.MonsterUnit>();
            var target=targetObject.AddComponent<MonsterPouch.Gameplay.Units.MonsterUnit>();
            source.Initialize("source",MonsterPouch.Gameplay.Board.BoardSide.Blue,new MonsterPouch.Gameplay.Units.UnitStats(100,0,3));
            target.Initialize("target",MonsterPouch.Gameplay.Board.BoardSide.Red,new MonsterPouch.Gameplay.Units.UnitStats(100,0));
            var passive=typeof(MonsterPouch.Gameplay.Units.BattleUnit).GetProperty("IsPassiveTrainingTarget");
            passive.SetValue(source,true);passive.SetValue(target,true);
            Assert.IsTrue(board.TryOccupyCell(source,1,6));Assert.IsTrue(board.TryOccupyCell(target,3,4));
            simulation=new CombatSimulation(board,19,0);simulation.Begin(new[]{source,target});
            var type=typeof(DocumentedBattleEffects).GetNestedType("FactionFlightTiming",System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(type);
            var timing=Activator.CreateInstance(type,new object[]{simulation,source,target,.3f,.6f,false});
            Func<string,object> read=name=>type.GetProperty(name).GetValue(timing);
            Assert.IsTrue((bool)read("Waiting"));Assert.IsTrue((bool)read("CanLaunch"));
            simulation.Step(.2f);Assert.IsTrue((bool)read("Waiting"));
            float pausedAt=simulation.Elapsed;
            for(int i=0;i<10;i++)Assert.AreEqual(0f,(float)read("Elapsed"));
            Assert.AreEqual(pausedAt,simulation.Elapsed,"Rendering and a paused clock cannot advance gameplay.");
            simulation.Step(.1f);Assert.IsFalse((bool)read("Waiting"));Assert.That((float)read("Elapsed"),Is.EqualTo(0).Within(.00001));
            simulation.Step(.2f);Assert.That((float)read("Elapsed"),Is.EqualTo(.2f).Within(.00001));
            timing=Activator.CreateInstance(type,new object[]{simulation,source,target,.3f,.6f,false});
            Assert.IsTrue((bool)read("Waiting"));Assert.IsTrue((bool)read("CanLaunch"));
            if(combatReset)source.ResetForCombat();
            else typeof(MonsterPouch.Gameplay.Units.BattleUnit).GetMethod("InterruptAttack",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic).Invoke(source,null);
            Assert.IsFalse((bool)read("CanLaunch"),"A cancelled queued attack cannot create a flight.");
            Assert.AreEqual(100,target.CurrentHealth,"The presentation timing view never applies damage.");
        }
        finally {simulation?.Stop();Object.DestroyImmediate(root);}
    }
    [Test] public void OriginalAppearanceIgnoresDormantSizeAndNeverCreatesCombatObjects()
    {
        int simulations=Object.FindObjectsByType<MatchController>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length;
        foreach(var item in Slots())using(var playback=new ProjectileVisualPlayback(item.character,item.owner,item.slot)) {
            playback.Sample(Copy(item.slot,false,0),.2f,.4f,50);
            var sizes=playback.Layers.Select(i=>i.rectTransform.sizeDelta).ToArray();var sprites=playback.Layers.Select(i=>i.sprite).ToArray();
            playback.Sample(Copy(item.slot,false,100),.2f,.4f,50);
            CollectionAssert.AreEqual(sizes,playback.Layers.Select(i=>i.rectTransform.sizeDelta).ToArray());
            CollectionAssert.AreEqual(sprites,playback.Layers.Select(i=>i.sprite).ToArray());
        }
        Assert.AreEqual(simulations,Object.FindObjectsByType<MatchController>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length);
    }
    [Test] public void RendererRegistrationRetainsUserOverrideFramesAndUndo()
    {
        var source=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").Characters.First(c=>c.Attack.ProjectileVisuals.Length>0).Attack;
        var clone=Object.Instantiate(source);
        try {
            clone.ProjectileVisuals[0].OverrideSize=true;clone.ProjectileVisuals[0].SizePercent=52;
            string variant=clone.ProjectileVisuals[0].VariantId,previous=clone.ProjectileVisuals[0].RendererId;
            var sprites=clone.ProjectileVisuals[0].Frames.Select(f=>f.Sprite).ToArray();
            UnityEditor.Undo.IncrementCurrentGroup();
            MonsterPouchProjectileVisualRegistration.RegisterRenderer(clone,variant,"catalog-wave");
            Assert.IsTrue(clone.ProjectileVisuals[0].OverrideSize);Assert.AreEqual(52,clone.ProjectileVisuals[0].SizePercent);
            CollectionAssert.AreEqual(sprites,clone.ProjectileVisuals[0].Frames.Select(f=>f.Sprite).ToArray());
            UnityEditor.Undo.PerformUndo();Assert.AreEqual(previous,clone.ProjectileVisuals[0].RendererId);
            Assert.IsTrue(clone.ProjectileVisuals[0].OverrideSize);Assert.AreEqual(52,clone.ProjectileVisuals[0].SizePercent);
        } finally {Object.DestroyImmediate(clone);}
    }
    [Test] public void UnknownProducerNeverFallsBackToABoxOrAnUnrelatedSprite()
    {
        var item=Slots().First();var slot=Copy(item.slot,true,50);slot.RendererId="unregistered-test-producer";
        Assert.Throws<InvalidOperationException>(()=>{using(var playback=new ProjectileVisualPlayback(item.character,item.owner,slot)){};});
    }
}
