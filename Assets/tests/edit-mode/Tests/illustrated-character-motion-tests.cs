using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed class IllustratedCharacterMotionTests
{
    const BindingFlags StaticPrivate=BindingFlags.Static|BindingFlags.NonPublic;
    [Test]public void ThreeQuarterDrawingsNeverReplaceBackOrFrontOrientations()
    {
        foreach(var facing in new[]{UnitFacing.North,UnitFacing.NorthEast,UnitFacing.South,UnitFacing.NorthWest})Assert.IsFalse(CharacterMotionCatalog.SupportsLegacy(facing));
        foreach(var facing in new[]{UnitFacing.East,UnitFacing.SouthEast,UnitFacing.SouthWest,UnitFacing.West})Assert.IsTrue(CharacterMotionCatalog.SupportsLegacy(facing));
        foreach(UnitFacing facing in Enum.GetValues(typeof(UnitFacing)))Assert.IsTrue(CharacterMotionCatalog.Supports(facing));
    }
    [Test]public void IllustratedBasicAndPowerKeepTheirOwnPreparationAndContactPoses()
    {
        Assert.AreEqual("basic-windup",CharacterMotionCatalog.Pose(CharacterMotionAction.Basic,.2f,0));
        Assert.AreEqual("basic-hit",CharacterMotionCatalog.Pose(CharacterMotionAction.Basic,.5f,0));
        Assert.AreEqual("main-windup",CharacterMotionCatalog.Pose(CharacterMotionAction.Main,.2f,0));
        Assert.AreEqual("main-hit",CharacterMotionCatalog.Pose(CharacterMotionAction.Main,.5f,0));
        Assert.AreEqual("hop",CharacterMotionCatalog.Pose(CharacterMotionAction.Hop,.4f,0));
        Assert.AreEqual("idle",CharacterMotionCatalog.Pose(CharacterMotionAction.Hop,.9f,0));
        Assert.AreEqual("down",CharacterMotionCatalog.Pose(CharacterMotionAction.Down,.5f,0));
        Assert.AreEqual("breath",CharacterMotionCatalog.Pose(CharacterMotionAction.Idle,0,1.6f));
    }
    [Test]public void EveryActualCharacterHasSourcesForItsSelectedPresentationMode()
    {
        CharacterMotionCatalog.Clear();var characters=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters");Assert.AreEqual(45,characters.Length);
        foreach(var c in characters)
        {
            Assert.IsTrue(c.Visuals.PreferDirectionalClips,c.Id+": retired motion must not be selected");
            Assert.IsNull(CharacterMotionCatalog.Load(c.Id),c.Id+": retired motion must not be packaged");
            if(c.Visuals.PreferDirectionalClips)
            {
                for(int d=0;d<8;d++)
                {
                    var clip=c.Visuals.Animation((UnitFacing)d);Assert.NotNull(clip,c.Id+" / "+d);
                    var frames=c.Animations?.Basic?.Frames((UnitFacing)d);if(frames==null||frames.Length==0)frames=clip.Attack;
                    Assert.That(clip.Idle,Is.Not.Empty,c.Id);Assert.That(frames,Is.Not.Empty,c.Id);Assert.That(clip.Death,Is.Not.Empty,c.Id);
                    Assert.True(clip.Idle.All(s=>s!=null)&&frames.All(s=>s!=null)&&clip.Death.All(s=>s!=null),c.Id+": null directional frame");
                }
                Assert.AreNotSame(c.Visuals.Idle(UnitFacing.SouthEast),c.Visuals.Idle(UnitFacing.SouthWest),c.Id+": real left idle required");
                Assert.AreNotSame(c.Visuals.Idle(UnitFacing.South),c.Visuals.Idle(UnitFacing.North),c.Id+": real north idle required");
                continue;
            }
            var clips=CharacterMotionCatalog.Load(c.Id);Assert.IsNotNull(clips,c.Id+": missing legacy motion");Assert.IsTrue(clips.Complete,c.Id+": expected eight legacy poses");
            var sprites=CharacterMotionCatalog.PoseNames.Select(clips.Sprite).ToArray();Assert.AreEqual(8,sprites.Distinct().Count(),c.Id+": legacy poses need distinct sprite assets");
            Assert.IsTrue(clips.Sample(UnitFacing.SouthWest,CharacterMotionAction.Basic,.5f,0,null,out var left,out bool mirror,out _));
            Assert.AreEqual(left==clips.Sprite("basic-hit"),mirror);Assert.AreSame(clips.Sprite("basic-hit",UnitFacing.SouthWest),left);
            Assert.AreEqual(clips.Sprite("basic-hit",UnitFacing.North)!=null,clips.Sample(UnitFacing.North,CharacterMotionAction.Basic,.5f,0,null,out _,out _,out _));
        }
    }
    static Type EditorType(string name)
    {
        var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType(name,false)).FirstOrDefault(t=>t!=null);
        Assert.NotNull(type,"Expected editor entry point "+name);return type;
    }
    static CharacterDefinition DirectionalFixture()
    {
        var source=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters").OrderBy(c=>c.Id,StringComparer.Ordinal).FirstOrDefault(c=>c.Visuals?.PreferDirectionalClips==true);
        if(source==null)Assert.Ignore("No directional sheets have been integrated yet.");
        return Object.Instantiate(source);
    }
    static object ValidateOne(CharacterDefinition c,List<string> failures)
    {
        string parent=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"EronyaIllustratedValidationTests"));
        string output=Path.Combine(parent,Guid.NewGuid().ToString("N"));
        try
        {
            var method=EditorType("CharacterIllustratedMotionValidation").GetMethod("ValidateCharacter",BindingFlags.Public|BindingFlags.Static,null,
                new[]{typeof(CharacterDefinition),typeof(string),typeof(List<string>)},null);
            Assert.NotNull(method);return method.Invoke(null,new object[]{c,output,failures});
        }
        finally
        {
            // Only this test's GUID-named output, never assets or another run's evidence.
            if(Directory.Exists(output)&&Path.GetDirectoryName(Path.GetFullPath(output))==parent)Directory.Delete(output,true);
        }
    }
    [Test]public void PublicSingleCharacterValidationAcceptsAuthenticLeftNorthAndReturnToIdle()
    {
        var c=DirectionalFixture();string before=JsonUtility.ToJson(c);
        try
        {
            var failures=new List<string>();var result=ValidateOne(c,failures);
            Assert.That(failures,Is.Empty,string.Join(" | ",failures));
            Assert.AreEqual("directional",result.GetType().GetField("mode").GetValue(result));
            Assert.AreEqual(8,result.GetType().GetField("clipDirections").GetValue(result));
            Assert.AreEqual(3,result.GetType().GetField("directionChecks").GetValue(result));
            Assert.AreEqual(3,result.GetType().GetField("idleReturnChecks").GetValue(result));
            Assert.AreEqual(before,JsonUtility.ToJson(c),"Validation must not edit the character.");
        }
        finally{Object.DestroyImmediate(c);}
    }
    [TestCase(UnitFacing.SouthWest,UnitFacing.SouthEast)][TestCase(UnitFacing.North,UnitFacing.South)]
    public void PublicDirectionalValidationRejectsAnOppositeViewBorrowed(UnitFacing wrong,UnitFacing original)
    {
        var c=DirectionalFixture();
        try
        {
            c.Visuals.Animation(wrong).Attack=(Sprite[])c.Visuals.Animation(original).Attack.Clone();
            var p=c.Animations.Basic;var right=p.Frames(original);
            if(right?.Length>0)p.DirectionalClips[(int)wrong]=new CharacterActionClip{Frames=(Sprite[])right.Clone()};
            var failures=new List<string>();ValidateOne(c,failures);
            Assert.True(failures.Any(f=>f.Contains(wrong.ToString())&&f.Contains("shared opposite-view sprite")),string.Join(" | ",failures));
        }
        finally{Object.DestroyImmediate(c);}
    }
    [Test]public void PublicSingleCharacterValidationRejectsRetiredLegacyMode()
    {
        var c=DirectionalFixture();c.Visuals.PreferDirectionalClips=false;c.Animations=new CharacterAnimationSet();
        try
        {
            var failures=new List<string>();ValidateOne(c,failures);
            Assert.IsNotEmpty(failures,"Selecting retired motion must fail validation instead of silently loading old art.");
        }
        finally{Object.DestroyImmediate(c);}
    }
    [TestCase("import-json")][TestCase("delete-texture")][TestCase("move-in")][TestCase("move-out")][TestCase("reimport-texture")]
    public void ImportCallbacksRefreshHeldCatalogSetsAndGeometryWithoutTouchingAssets(string operation)
    {
        const string id="__nonexistent_validation_fixture__";
        CharacterMotionCatalog.Clear();
        var held=(CharacterMotionSet)Activator.CreateInstance(typeof(CharacterMotionSet),BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{id},null);
        var idle=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters").First().Visuals.Idle(UnitFacing.South);
        var breath=held.Sprite("breath");Assert.IsNull(breath);
        var poses=(Sprite[])typeof(CharacterMotionSet).GetField("poses",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(held);
        int index=Array.IndexOf(CharacterMotionCatalog.PoseNames,"breath");poses[index]=idle;
        Assert.AreSame(idle,held.Sprite("breath"),"Create an intentionally stale managed cache entry.");
        UnitVisibleGeometry.TryBounds(id,idle,UnitFacing.SouthEast,out _);
        var rows=typeof(UnitVisibleGeometry).GetField("rows",StaticPrivate);Assert.NotNull(rows.GetValue(null));
        string root="Assets/resources/MonsterPouch/CharacterMotion/__nonexistent_validation_fixture__/";
        string[] imported=Array.Empty<string>(),deleted=Array.Empty<string>(),moved=Array.Empty<string>(),from=Array.Empty<string>();
        if(operation=="import-json")imported=new[]{root+"visible-geometry.json"};
        if(operation=="delete-texture")deleted=new[]{root+"idle.png"};
        if(operation=="move-in"){moved=new[]{root+"atlas.png"};from=new[]{"Assets/__nonexistent_validation_fixture__/atlas.png"};}
        if(operation=="move-out"){moved=new[]{"Assets/__nonexistent_validation_fixture__/atlas.png"};from=new[]{root+"atlas.png"};}
        if(operation=="reimport-texture")imported=new[]{root+"atlas.png"};
        try
        {
            EditorType("CharacterMotionImporter").GetMethod("OnPostprocessAllAssets",StaticPrivate).Invoke(null,new object[]{imported,deleted,moved,from});
            Assert.IsNull(rows.GetValue(null),"The baked geometry index must be invalidated too.");
            Assert.AreSame(breath,held.Sprite("breath"),"An already-held set must reload after every invalidation.");
            Assert.AreNotSame(held,CharacterMotionCatalog.Load(id),"Dictionary entries must refresh as well.");
        }
        finally{CharacterMotionCatalog.Clear();UnitVisibleGeometry.Clear();}
    }
    [Test]public void CachePathScopeIncludesBothAtlasRootsAndDirectoryMoves()
    {
        var method=EditorType("CharacterMotionImporter").GetMethod("AffectsPresentationCaches");
        bool Affects(params string[] paths)=>(bool)method.Invoke(null,new object[]{paths});
        Assert.True(Affects("Assets/resources/MonsterPouch/CharacterMotion"));
        Assert.True(Affects("ASSETS\\RESOURCES\\MONSTERPOUCH\\CHARACTERMOTION\\hero\\visible-geometry.json"));
        Assert.True(Affects("Assets/art/units/hero/hero-atlas.png"));
        Assert.False(Affects("Assets/resources/MonsterPouch/CharacterMotionOther/idle.png"));
        Assert.False(Affects("Assets/resources/MonsterPouch/UI/LobbyFrames/clips.json"));
        Assert.False(Affects());
    }
}
