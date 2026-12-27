using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

// Native entry point: same CharacterMotionPreview.Render/RenderContact used by the panel.
// Never changes the active scene, opens a game scene, saves assets or enters Play Mode.
public static class CharacterAnimationPanelValidation
{
    [Serializable]public sealed class Capture
    {public string id,name,action,file,sha256;public int actions,vfxElements;public bool visible;}
    [Serializable]public sealed class Report
    {public int characters,actions,projectiles,vfxChecks,timingChecks;public string output,contactSheet;public string[] failures;public Capture[] captures;}
    [MenuItem("Monster Pouch/Validation/Render all 44 character animations")]
    public static void Run()
    {
        string output=Environment.GetEnvironmentVariable("MONSTER_POUCH_ANIMATION_QA_OUTPUT");
        if(string.IsNullOrWhiteSpace(output))output=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Temp","CharacterAnimationQA");
        var result=ValidateAll44(output);Debug.Log(JsonUtility.ToJson(result,true));
        if(result.failures.Length>0)throw new InvalidOperationException("Animation panel QA failed: "+string.Join(" | ",result.failures));
    }
    public static Report ValidateAll44(string output)
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Run this probe in Edit Mode.");
        output=Path.GetFullPath(output);Directory.CreateDirectory(output);
        var all=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters").OrderBy(c=>c.Id,StringComparer.Ordinal).ToArray();
        var failures=new List<string>();var captures=new List<Capture>();var contacts=new List<Texture2D>();
        var report=new Report{characters=all.Length,output=output};var initialScene=SceneManager.GetActiveScene();
        if(all.Length!=44)failures.Add("Expected the real 44 character assets; loaded "+all.Length);
        if(all.Select(c=>c.Id).Distinct(StringComparer.Ordinal).Count()!=all.Length)failures.Add("Duplicate character IDs");
        ValidateRanges(failures);
        try
        {
            foreach(var character in all)
            {
                string before=EditorJsonUtility.ToJson(character);int dirty=EditorUtility.GetDirtyCount(character);
                try
                {
                    var slots=CharacterAnimationPanel.Slots(character,true);
                    ValidateSlots(character,slots,failures);
                    using(var preview=new CharacterMotionPreview())
                    {
                        var timing=new CharacterActionAnimation{VisualDuration=1.1f,PlaybackSpeed=2,PreparationSpeed=3,ReleaseSpeed=4,RecoverySpeed=5};
                        preview.RenderSample(character,UnitFacing.SouthEast,CharacterMotionPreview.Basic,timing,.5f);
                        if(Mathf.Abs(preview.Duration-1.1f)>.001f||Mathf.Abs(preview.Progress-.5f)>.001f)
                            failures.Add(character.Id+": visual timing controls did not reach the native preview");
                        if(Mathf.Abs(timing.Phase(.05f,timing.PreparationSpeed)-.3f)>.001f||
                            Mathf.Abs(timing.Phase(.05f,timing.ReleaseSpeed)-.4f)>.001f||Mathf.Abs(timing.Phase(.05f,timing.RecoverySpeed)-.5f)>.001f)
                            failures.Add(character.Id+": visual phase multipliers are inconsistent");
                        report.timingChecks++;
                        foreach(var slot in slots)
                        {
                            using(var playback=Playback(character,slot,failures))
                            {
                                var variant=CharacterAnimationPanel.ProjectileSlots(slot).FirstOrDefault(p=>p!=null);
                                var frame=preview.RenderContact(character,UnitFacing.SouthEast,slot.Kind,slot.Profile(character),playback,variant);
                                if(frame==null||frame.width<=0||frame.height<=0)failures.Add(character.Id+" / "+slot.Kind+": missing render");
                                report.actions++;if(playback!=null)report.projectiles++;
                                if(preview.VfxKind==CharacterVfxKind.EarthTrail)
                                {
                                    report.vfxChecks++;
                                    if(preview.CharacterVisible)failures.Add(character.Id+" / "+slot.Kind+": underground body is visible");
                                    if(preview.VisibleVfxElements<1)failures.Add(character.Id+" / "+slot.Kind+": earth trail is missing");
                                }
                                if(preview.VfxKind==CharacterVfxKind.Ray)
                                {
                                    report.vfxChecks++;
                                    if(preview.VisibleVfxElements<CharacterVfxGeometry.Segments)failures.Add(character.Id+" / "+slot.Kind+": ray is missing at contact");
                                }
                            }
                        }
                        var contact=slots.FirstOrDefault(s=>s.Property=="Main")??slots.Single(s=>s.Kind==CharacterMotionPreview.Basic);
                        using(var playback=Playback(character,contact,failures))
                        {
                            var variant=CharacterAnimationPanel.ProjectileSlots(contact).FirstOrDefault(p=>p!=null);
                            var texture=Readback(preview.RenderContact(character,UnitFacing.SouthEast,contact.Kind,contact.Profile(character),playback,variant));
                            var png=texture.EncodeToPNG();string file=character.Id+"-contact.png";File.WriteAllBytes(Path.Combine(output,file),png);contacts.Add(texture);
                            captures.Add(new Capture{id=character.Id,name=character.General.DisplayName,action=contact.Kind,file=file,sha256=Hash(png),
                                actions=slots.Length,vfxElements=preview.VisibleVfxElements,visible=preview.CharacterVisible});
                        }
                        ValidateVfxControls(character,slots,preview,output,failures,report);
                    }
                    if(before!=EditorJsonUtility.ToJson(character)||dirty!=EditorUtility.GetDirtyCount(character))failures.Add(character.Id+": preview changed the source asset");
                }
                catch(Exception e){failures.Add(character.Id+": "+e.GetType().Name+" · "+e.Message);}
            }
            if(SceneManager.GetActiveScene()!=initialScene)failures.Add("The probe changed the active scene");
            if(contacts.Count>0)
            {
                int columns=8,rows=Mathf.CeilToInt(contacts.Count/(float)columns),w=contacts[0].width,h=contacts[0].height;
                var sheet=new Texture2D(w*columns,h*rows,TextureFormat.RGBA32,false);
                try
                {
                    for(int i=0;i<contacts.Count;i++)sheet.SetPixels(i%columns*w,(rows-1-i/columns)*h,w,h,contacts[i].GetPixels());
                    sheet.Apply();report.contactSheet="all-44-contact-sheet.png";File.WriteAllBytes(Path.Combine(output,report.contactSheet),sheet.EncodeToPNG());
                }
                finally{Object.DestroyImmediate(sheet);}
            }
        }
        finally{foreach(var texture in contacts)Object.DestroyImmediate(texture);}
        report.captures=captures.ToArray();report.failures=failures.ToArray();File.WriteAllText(Path.Combine(output,"animation-panel-validation.json"),JsonUtility.ToJson(report,true));return report;
    }
    static ProjectileVisualPlayback Playback(CharacterDefinition c,CharacterAnimationPanel.Slot slot,List<string> failures)
    {
        var variant=CharacterAnimationPanel.ProjectileSlots(slot).FirstOrDefault(p=>p!=null);if(variant==null||slot.Source==null)return null;
        try{return new ProjectileVisualPlayback(c,slot.Source,variant);}
        catch(Exception e){failures.Add(c.Id+" / "+slot.Kind+": projectile preview "+e.Message);return null;}
    }
    static void ValidateSlots(CharacterDefinition c,CharacterAnimationPanel.Slot[] slots,List<string> failures)
    {
        var actual=c.CreateRuntimeDefinition();
        if(slots.Count(s=>s.Property=="Basic")!=1)failures.Add(c.Id+": basic slot must appear once");
        if(slots.Count(s=>s.Index>=0)!=(actual.Tricks?.Count(t=>t!=null&&!string.IsNullOrWhiteSpace(t.EffectId))??0))failures.Add(c.Id+": Trick count mismatch");
        var main=slots.Where(s=>s.Property=="Main").ToArray();if(main.Length>1)failures.Add(c.Id+": principal passive duplicated");
        if(c.Id=="martio"&&main.Length>0)failures.Add("Martio's orbits must stay on his basic, without a duplicate ability slot");
        bool extra=actual.BaseAbility!=null&&!string.IsNullOrWhiteSpace(actual.PassiveAbility?.EffectId)&&actual.PassiveAbility.EffectId!=actual.BaseAbility.EffectId;
        if(slots.Count(s=>s.Property=="Passive")!=(extra?1:0))failures.Add(c.Id+": additional passive mismatch");
        foreach(var slot in slots.Where(s=>s.Property!=null))if(slot.Profile(c)==null)failures.Add(c.Id+" / "+slot.Kind+": missing visual profile");
    }
    static void ValidateVfxControls(CharacterDefinition c,CharacterAnimationPanel.Slot[] slots,CharacterMotionPreview preview,string output,List<string> failures,Report report)
    {
        var selected=slots.Where(s=>CharacterAnimationPanel.VfxProperty(c.Id,s.Kind)!=null).ToArray();
        if(c.Id=="sepora"&&selected.Count(s=>CharacterVfxGeometry.Kind(c.Id,s.Kind)==CharacterVfxKind.Ray)<2)failures.Add("Selora basic and ability both need ray controls");
        if(c.Id=="stein"&&!selected.Any(s=>CharacterVfxGeometry.Kind(c.Id,s.Kind)==CharacterVfxKind.Ray))failures.Add("Stenko ability needs ray controls");
        if(c.Id=="la-minera"&&selected.Count(s=>CharacterVfxGeometry.Kind(c.Id,s.Kind)==CharacterVfxKind.EarthTrail)<2)failures.Add("Minra principal passive and Trick 1 both need earth-trail controls");
        foreach(var slot in selected)
        {
            string property=CharacterAnimationPanel.VfxProperty(c.Id,slot.Kind);var field=typeof(UnitArt).GetField(property);float original=(float)field.GetValue(c.Visuals);
            Texture2D thin=null,wide=null;
            try
            {
                field.SetValue(c.Visuals,.25f);thin=Readback(preview.RenderContact(c,UnitFacing.SouthEast,slot.Kind,slot.Profile(c)));
                field.SetValue(c.Visuals,3f);wide=Readback(preview.RenderContact(c,UnitFacing.SouthEast,slot.Kind,slot.Profile(c)));
                byte[] first=thin.EncodeToPNG(),second=wide.EncodeToPNG();
                if(Hash(first)==Hash(second))failures.Add(c.Id+" / "+slot.Kind+": visual width slider did not change the rendered effect");
                File.WriteAllBytes(Path.Combine(output,c.Id+"-"+slot.Property+"-"+slot.Index+"-vfx-contact.png"),second);report.vfxChecks++;
            }
            finally{field.SetValue(c.Visuals,original);if(thin!=null)Object.DestroyImmediate(thin);if(wide!=null)Object.DestroyImmediate(wide);}
        }
    }
    static void ValidateRanges(List<string> failures)
    {
        const string key="MonsterPouch.AnimationRange.NativeProbe";bool hadLow=EditorPrefs.HasKey(key+".low"),hadHigh=EditorPrefs.HasKey(key+".high");
        float oldLow=EditorPrefs.GetFloat(key+".low"),oldHigh=EditorPrefs.GetFloat(key+".high");
        try
        {
            EditorPrefs.SetFloat(key+".low",float.NaN);EditorPrefs.SetFloat(key+".high",float.PositiveInfinity);
            var bounds=CharacterAnimationPanel.SliderBounds(key,.1f,2,5);
            if(float.IsNaN(bounds.x)||float.IsNaN(bounds.y)||bounds.x<.1f||bounds.y>5||bounds.x>=bounds.y)failures.Add("Invalid slider bounds were not normalized");
        }
        finally
        {if(hadLow)EditorPrefs.SetFloat(key+".low",oldLow);else EditorPrefs.DeleteKey(key+".low");if(hadHigh)EditorPrefs.SetFloat(key+".high",oldHigh);else EditorPrefs.DeleteKey(key+".high");}
    }
    static Texture2D Readback(Texture texture)
    {
        var target=texture as RenderTexture;if(target==null)throw new InvalidOperationException("Expected the native preview render texture");
        var previous=RenderTexture.active;var result=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
        try{RenderTexture.active=target;result.ReadPixels(new Rect(0,0,target.width,target.height),0,0);result.Apply();return result;}
        catch{Object.DestroyImmediate(result);throw;}
        finally{RenderTexture.active=previous;}
    }
    static string Hash(byte[] data){using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
}
