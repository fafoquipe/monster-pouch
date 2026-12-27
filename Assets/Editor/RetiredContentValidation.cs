using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Exact historical files, kept in Editor only: obsolete resources must not return to player builds.
public sealed class RetiredContentValidation : IPreprocessBuildWithReport
{
    const string Manifest="Assets/Editor/RetiredContent20261117.json";
    [Serializable] sealed class Row {public string path,guid;}
    [Serializable] sealed class Plan {public Row[] files;}
    [Serializable] sealed class Result {public int removedAssets,characters,directions,currentMenuFigures;public string[] failures;}
    public int callbackOrder=>-990;
    public void OnPreprocessBuild(BuildReport report)=>AssertRemoved();
    static Plan Read()=>JsonUtility.FromJson<Plan>(File.ReadAllText(Manifest));
    static void AssertRemoved()
    {
        foreach(var row in Read().files)
            if(File.Exists(row.path)||File.Exists(row.path+".meta"))
                throw new BuildFailedException("Retired content reintroduced: "+row.path+". Use the current art/catalog instead.");
    }
    public static string CheckCurrentAssets()
    {
        AssertRemoved();var plan=Read();var removed=new HashSet<string>(plan.files.Select(r=>r.path));
        var result=new Result{removedAssets=plan.files.Length};var errors=new List<string>();
        var characters=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters");result.characters=characters.Length;
        if(characters.Length!=44)errors.Add("Expected 44 current characters; found "+characters.Length);
        foreach(var c in characters)
        {
            if(c.Visuals==null||!c.Visuals.PreferDirectionalClips){errors.Add(c.Id+": current directional art missing");continue;}
            if(PlayableMenuIdle.FigureSprite(c.Id,c.Visuals)==null)errors.Add(c.Id+": missing menu figure");else result.currentMenuFigures++;
            for(int d=0;d<8;d++)
            {
                var facing=(UnitFacing)d;var clip=c.Visuals.Animation(facing);
                if(clip==null){errors.Add(c.Id+": missing direction "+d);continue;}
                var attack=c.Animations?.Basic?.Frames(facing);if(attack==null||attack.Length==0)attack=clip.Attack;
                foreach(var frames in new[]{clip.Idle,attack,clip.Death})
                    if(frames==null||frames.Length==0||frames.Any(s=>s==null))errors.Add(c.Id+": missing required frame in direction "+d);
                result.directions++;
            }
            foreach(var dependency in AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(c),true))
                if(removed.Contains(dependency))errors.Add(c.Id+": reference to retired "+dependency);
        }
        foreach(string id in new[]{"rage-far","rage-near","immovable-aplicacion","mirror-aplicacion"})
            if(SharedCombatSequence.Frames(id).Length!=32)errors.Add("Current effect missing: "+id);
        result.failures=errors.ToArray();string json=JsonUtility.ToJson(result,true);
        Directory.CreateDirectory("Logs/local-validation");File.WriteAllText("Logs/local-validation/resource-cleanup.json",json);
        if(errors.Count>0)throw new InvalidOperationException(json);
        return json;
    }
}
