#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class HymalWidthEditorTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    CharacterDefinition Clone()=>Object.Instantiate(AssetDatabase.LoadAssetAtPath<CharacterDefinition>(
        "Assets/resources/MonsterPouch/Characters/hymay/Character.asset"));
    static void Set(object target,string key,object value)=>target.GetType().GetField(key,Hidden).SetValue(target,value);
    static void Property(object target,string key,object value)=>target.GetType().GetProperty(key).SetValue(target,value);

    [Test] public void WidthControlIsNamedInBothLanguagesAndOnlyMapsToTheBasic()
    {
        bool language=BalanceText.Spanish;
        try
        {
            EditorPrefs.SetBool("MonsterPouch.Balance.Spanish",true);
            StringAssert.Contains("Anchura visual",CharacterAnimationPanel.WhipWidthLabel);
            StringAssert.Contains("casillas",CharacterAnimationPanel.WhipWidthLabel);
            EditorPrefs.SetBool("MonsterPouch.Balance.Spanish",false);
            StringAssert.Contains("visual width (tiles)",CharacterAnimationPanel.WhipWidthLabel);
            Assert.AreEqual("BasicWhipWidth",CharacterAnimationPanel.VfxProperty("hymay","basic"));
            Assert.IsNull(CharacterAnimationPanel.VfxProperty("hymay",HymalReworkDefinition.Main));
            Assert.AreEqual("BasicRayWidth",CharacterAnimationPanel.VfxProperty("sepora","basic"));
        }
        finally {EditorPrefs.SetBool("MonsterPouch.Balance.Spanish",language);}
    }
    [Test] public void SerializedEditSurvivesSavingUnloadingAndReopeningWithoutChangingCombatStats()
    {
        string path="Assets/__HymalWidthQA-"+Guid.NewGuid().ToString("N")+".asset";
        var c=Clone();var before=c.CreateRuntimeDefinition();
        try
        {
            AssetDatabase.CreateAsset(c,path);
            var owner=new SerializedObject(c);owner.FindProperty("Visuals.BasicWhipWidth").floatValue=.23f;
            Assert.IsTrue(owner.ApplyModifiedProperties());AssetDatabase.SaveAssetIfDirty(c);
            Resources.UnloadAsset(c);c=null;
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceUpdate);
            var reopened=AssetDatabase.LoadAssetAtPath<CharacterDefinition>(path);
            Assert.AreEqual(.23f,reopened.Visuals.BasicWhipWidth,.00001f);
            var after=reopened.CreateRuntimeDefinition();
            Assert.AreEqual(before.Damage,after.Damage);Assert.AreEqual(3,after.Damage);
            Assert.AreEqual(6,after.AttackRange);Assert.AreEqual(before.TargetPolicy,after.TargetPolicy);
            Assert.AreEqual(before.AttackInterval,after.AttackInterval);Assert.AreEqual(before.AttackWindup,after.AttackWindup);
            Assert.AreEqual(JsonUtility.ToJson(before.BasicImpactArea),JsonUtility.ToJson(after.BasicImpactArea));
        }
        finally {AssetDatabase.DeleteAsset(path);if(c!=null&&!AssetDatabase.Contains(c))Object.DestroyImmediate(c);}
    }
    [Test] public void PreviewRendersAWhipWithTheSavedThicknessAndTheSharedCurve()
    {
        var c=Clone();
        try
        {
            using(var preview=new CharacterMotionPreview())
            {
                float previous=0;
                foreach(float width in new[]{.05f,.25f})
                {
                    c.Visuals.BasicWhipWidth=width;
                    Assert.NotNull(preview.RenderContact(c,UnitFacing.East,"basic",c.Animations.Basic));
                    Assert.AreEqual(CharacterVfxKind.Whip,preview.VfxKind);Assert.AreEqual(34,preview.VisibleVfxElements);
                    var lines=preview.Presentation.transform.parent.GetComponentsInChildren<LineRenderer>().Where(r=>r.enabled).OrderByDescending(r=>r.startWidth).ToArray();
                    Assert.AreEqual(2,lines.Length);Assert.AreEqual(17,lines[0].positionCount);
                    Assert.AreEqual(width*UnitPresentation.ReferenceTileWidth,lines[0].startWidth,.00001f);
                    Assert.AreEqual(lines[0].startWidth*.4f,lines[1].startWidth,.00001f);
                    Assert.Greater(lines[0].GetPosition(16).x,lines[0].GetPosition(0).x);
                    Assert.AreNotEqual(lines[0].GetPosition(4).y,lines[0].GetPosition(0).y,"The whip is curved, not a straight projectile.");
                    if(previous>0)Assert.AreEqual(5,lines[0].startWidth/previous,.0001f);
                    previous=lines[0].startWidth;
                }
            }
        }
        finally {Object.DestroyImmediate(c);}
    }
    [TestCase(.05f,false)] [TestCase(.25f,false)] [TestCase(.25f,true)]
    public void ActualCombatWhipCoroutineUsesTheAuthoredBasicWidth(float width,bool super)
    {
        var c=Clone();c.Visuals.BasicWhipWidth=width;
        var root=new GameObject("Hymal width isolated fixture");CombatSimulation sim=null;
        try
        {
            var board=root.AddComponent<BoardManager>();board.BuildBoard();
            var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,null,new Vector2(1,1),Vector2.zero);
            var match=root.AddComponent<MatchController>();match.enabled=false;match.Configure(null,board,mapper);
            BattleUnit Unit(string name,BoardSide side,int x,int y,UnitStats stats)
            {
                var go=new GameObject(name);go.transform.SetParent(root.transform);
                var u=go.AddComponent<WhelpUnit>();u.Initialize(name,side,stats);Property(u,"IsPassiveTrainingTarget",true);
                Assert.IsTrue(board.TryOccupyCell(u,x,y));go.transform.position=mapper.GetWorldPosition(u.CurrentCell);return u;
            }
            var source=Unit("hymal",BoardSide.Blue,2,5,UnitStats.FromDefinition(c.CreateRuntimeDefinition()));
            var target=Unit("target",BoardSide.Red,2,3,new UnitStats(100,0));
            sim=new CombatSimulation(board,12,0);sim.Begin(new[]{source,target});
            Property(match,"Simulation",sim);Property(match,"Phase",MatchPhase.Combat);
            var camGo=new GameObject("fixture camera");camGo.transform.SetParent(root.transform);
            var camera=camGo.AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.transform.position=new Vector3(0,0,-10);
            var layerGo=new GameObject("fixture canvas",typeof(RectTransform),typeof(Canvas));layerGo.transform.SetParent(root.transform);
            var layer=layerGo.GetComponent<RectTransform>();layerGo.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var effects=root.AddComponent<DocumentedBattleEffects>();
            Set(effects,"match",match);Set(effects,"layer",layer);Set(effects,"worldCamera",camera);
            Set(effects,"projectileVisuals",new ProjectileVisualRegistry(new[]{c}));
            var castType=typeof(DocumentedBattleEffects).GetNestedType("WhipCast",BindingFlags.NonPublic);
            var cast=Activator.CreateInstance(castType,true);
            castType.GetField("Actor").SetValue(cast,source);castType.GetField("Target").SetValue(cast,target);
            castType.GetField("Super").SetValue(cast,super);castType.GetField("ResetVersion").SetValue(cast,source.AttackResetVersion);
            var whip=(IEnumerator)typeof(DocumentedBattleEffects).GetMethod("Whip",Hidden).Invoke(effects,new[]{cast});
            Assert.IsTrue(whip.MoveNext());
            // Advance the presentation iterator past its windup without changing Unity time or a live match.
            var elapsed=whip.GetType().GetFields(Hidden).Single(f=>f.Name.Contains("elapsed")&&f.FieldType==typeof(float));
            elapsed.SetValue(whip,CombatSimulation.GetAttackWindup(source)+.01f);
            Assert.IsTrue(whip.MoveNext());
            float pixels=(float)typeof(DocumentedBattleEffects).GetMethod("CellPixels",Hidden).Invoke(effects,new object[]{source.CurrentCell});
            var images=layer.GetComponentsInChildren<Image>();
            var outer=images.Where(i=>i.name=="whip-outline").ToArray();Assert.AreEqual(16,outer.Length);
            Assert.AreEqual(super?7:CharacterVfxGeometry.WhipThickness(0,width,pixels),outer[0].rectTransform.sizeDelta.y,.00001f);
            var inner=images.First(i=>i.name=="whip-strand");
            Assert.AreEqual(super?3:outer[0].rectTransform.sizeDelta.y*.4f,inner.rectTransform.sizeDelta.y,.00001f);
            Assert.AreEqual(100,target.CurrentHealth,"Presentation must never resolve damage itself.");
        }
        finally {sim?.Stop();Object.DestroyImmediate(root);Object.DestroyImmediate(c);}
    }
    [TestCase(.05f)] [TestCase(.75f)] public void WiderVisualStillDealsThreeToOneTargetOnTheFirstActualBasic(float width)
    {
        var c=Clone();c.Visuals.BasicWhipWidth=width;
        var root=new GameObject("Hymal basic single target fixture");CombatSimulation sim=null;
        try
        {
            var board=root.AddComponent<BoardManager>();board.BuildBoard();
            BattleUnit Unit(string id,BoardSide side,int x,int y,UnitStats stats,bool passive)
            {
                var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();
                u.Initialize(id,side,stats);Property(u,"IsPassiveTrainingTarget",passive);Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;
            }
            var source=Unit("hymal",BoardSide.Blue,2,5,UnitStats.FromDefinition(c.CreateRuntimeDefinition()),false);
            var target=Unit("target",BoardSide.Red,2,4,new UnitStats(100,0),true);
            var other=Unit("bystander",BoardSide.Red,3,3,new UnitStats(100,0),true);
            sim=new CombatSimulation(board,12,0);sim.Begin(new[]{source,target,other});
            for(int i=0;i<40&&target.CurrentHealth==100;i++)sim.Step(.1f);
            Assert.AreEqual(97,target.CurrentHealth);Assert.AreEqual(100,other.CurrentHealth);
            Assert.AreEqual(6,source.BaseStats.AttackRange);
        }
        finally {sim?.Stop();Object.DestroyImmediate(root);Object.DestroyImmediate(c);}
    }
}
#endif
