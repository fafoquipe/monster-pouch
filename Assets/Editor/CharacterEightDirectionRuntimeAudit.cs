using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using Object=UnityEngine.Object;

// Same measured criteria and native preview for both artistic batches. Never saves a source asset.
public static class CharacterEightDirectionRuntimeAudit
{
    [Serializable]public sealed class Sample
    {
        public string direction,action,sprite,path,guid,sourceIdentity,illustratedPose;
        public long fileId;
        public bool mirror,visible,visibleBoundsMeasured,usesIllustratedMotion;
        public Vector3 ground,rootOffset,rootScale,bodyOffset,bodyScale;
        public Bounds poseBounds,worldBounds;
    }
    [Serializable]public sealed class CharacterRow
    {
        public string id,name,travel,strip,basicName,mainName;
        public float pause,gestureDuration,neutralShare,travelDuration,basicDuration,basicContactTime,hopPrepare,hopAir,hopHeight;
        public bool pausePassed,preferDirectionalClips,visualReviewed;
        public List<string> findings=new List<string>();
        public List<Sample> samples=new List<Sample>();
    }
    [Serializable]public sealed class TextureRow
    {public string path,name;public int width,height;public bool readable;public long nativeBytes,rgbaBaseBytes;}
    [Serializable]public sealed class Report
    {
        public string startedUtc,finishedUtc,status="measured; visual review pending";
        public string order="N, NE, E, SE, S, SW, W, NW";
        public string criteria="Same scale and foot anchor in neutral/travel/contact; real neutral pause; continuous root motion; distinct views or explicitly reviewed symmetry. Missing alpha bounds are unmeasured, never a pass. Sprite repetitions are findings, never silently exempted.";
        public int characters,directions,samples;
        public long uniqueTextureNativeBytes,uniqueTextureRgbaBaseBytes,warmSampleManagedBytes;
        public List<string> failures=new List<string>();
        public List<CharacterRow> entries=new List<CharacterRow>();
        public List<TextureRow> textures=new List<TextureRow>();
    }
    [MenuItem("Monster Pouch/Validation/Audit 44 x 8 runtime cadence")]
    public static void Run()
    {
        string output=Environment.GetEnvironmentVariable("MONSTER_POUCH_EIGHT_RUNTIME_OUTPUT");
        if(string.IsNullOrWhiteSpace(output))output=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs/local-validation/animation-eight-runtime");
        var report=ValidateAll44(output);
        Debug.Log("44 x 8 runtime cadence: "+report.status+"; "+report.failures.Count+" failures. "+Path.GetFullPath(output));
        if(report.failures.Count>0)throw new InvalidOperationException(string.Join(" | ",report.failures));
    }
    public static Report ValidateAll44(string output)
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Run in Edit Mode with the single editor operator.");
        Directory.CreateDirectory(output);CharacterMotionCatalog.Clear();
        var report=new Report{startedUtc=DateTime.UtcNow.ToString("o")};
        var all=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters").OrderBy(c=>c.Id,StringComparer.Ordinal).ToArray();
        if(all.Length!=44)report.failures.Add("Expected 44 real character assets, got "+all.Length);
        if(all.Select(c=>c.Id).Distinct(StringComparer.Ordinal).Count()!=all.Length)report.failures.Add("Duplicate stable IDs");
        const int w=240,h=115;
        var small=new RenderTexture(w,h,0,RenderTextureFormat.ARGB32){hideFlags=HideFlags.HideAndDontSave};small.Create();
        var readback=new Texture2D(w,h,TextureFormat.RGBA32,false){hideFlags=HideFlags.HideAndDontSave};
        var sheet=new Texture2D(w*8,h*6,TextureFormat.RGBA32,false){hideFlags=HideFlags.HideAndDontSave};
        var pixels=new Color32[w*h];var usedTextures=new HashSet<Texture>();
        try
        {
            foreach(var character in all)
            {
                string before=EditorJsonUtility.ToJson(character);int dirty=EditorUtility.GetDirtyCount(character);
                var row=new CharacterRow{id=character.Id,name=character.General.DisplayName,travel=character.Visuals?.TravelMotion.ToString(),preferDirectionalClips=character.Visuals?.PreferDirectionalClips??false};
                report.entries.Add(row);report.characters++;
                if(character.Visuals==null){report.failures.Add(character.Id+": no visuals");continue;}
                var hop=TileHopProfile.For(character.Id);row.hopPrepare=hop.Prepare;row.hopAir=hop.Air;row.hopHeight=hop.Height;
                var identities=new Dictionary<string,string>(StringComparer.Ordinal);
                try
                {
                    using(var preview=new CharacterMotionPreview())
                    {
                        for(int d=0;d<8;d++)
                        {
                            var facing=(UnitFacing)d;
                            CheckSerializedClips(character,facing,row);
                            preview.Advance(character,facing,CharacterMotionPreview.Idle,null,0,true);
                            var view=preview.Presentation;var cadence=view.IdlePose;
                            row.pause=cadence.Pause;row.gestureDuration=cadence.Duration;row.neutralShare=cadence.Pause/(cadence.Pause+cadence.Duration);
                            var neutral=Capture(view,"neutral",row,report,usedTextures);CheckFacing(neutral,facing,report,row);
                            Copy(preview.Render(character,facing,CharacterMotionPreview.Idle,null,0,false),d,0);
                            float elapsed=0;
                            AdvanceIdle(cadence.Pause*.5f);var a=Capture(view,"pause",row,report,usedTextures);
                            if(a.rootScale!=neutral.rootScale||a.rootOffset!=neutral.rootOffset||a.sourceIdentity!=neutral.sourceIdentity)
                                report.failures.Add(character.Id+" / "+facing+": neutral pose changes inside the real pause");
                            AdvanceIdle(cadence.Pause+cadence.Duration*.5f-elapsed);
                            Copy(preview.Render(character,facing,CharacterMotionPreview.Idle,null,0,false),d,1);
                            Capture(view,"gesture-mid",row,report,usedTextures);
                            var sprite=view.Renderer.sprite;var root=view.VisualRoot.localPosition;var scale=view.VisualRoot.localScale;
                            for(int n=0;n<3;n++)preview.Advance(character,facing,CharacterMotionPreview.Idle,null,0,false);
                            bool paused=sprite==view.Renderer.sprite&&root==view.VisualRoot.localPosition&&scale==view.VisualRoot.localScale;
                            row.pausePassed=d==0?paused:row.pausePassed&&paused;
                            if(!paused)report.failures.Add(character.Id+" / "+facing+": delta zero changes visual state");
                            AdvanceIdle(cadence.Pause+cadence.Duration-.0001f-elapsed);Capture(view,"gesture-exit",row,report,usedTextures);
                            AdvanceIdle(.001f);var settled=Capture(view,"settled",row,report,usedTextures);
                            if(settled.sourceIdentity!=neutral.sourceIdentity)row.findings.Add(facing+": gesture does not return to neutral drawing");
                            var move=preview.RenderSample(character,facing,CharacterMotionPreview.Move,null,.5f);Copy(move,d,2);
                            row.travelDuration=preview.Duration;
                            var travel=Capture(view,"travel-mid",row,report,usedTextures);CheckAnchorAndScale(neutral,travel,row);
                            var basic=preview.RenderContact(character,facing,CharacterMotionPreview.Basic,character.Animations?.Basic);Copy(basic,d,3);
                            row.basicDuration=preview.Duration;row.basicContactTime=preview.Duration*preview.ContactProgress;
                            var contact=Capture(view,"basic-contact",row,report,usedTextures);CheckAnchorAndScale(neutral,contact,row);
                            var slots=CharacterAnimationPanel.Slots(character,true);
                            var principal=slots.FirstOrDefault(s=>s.Property=="Main");
                            row.basicName=slots.First(s=>s.Kind==CharacterMotionPreview.Basic).Title;row.mainName=principal?.Title;
                            if(principal!=null)
                            {
                                Copy(preview.RenderContact(character,facing,principal.Kind,principal.Profile(character)),d,4);
                                Capture(view,"main-contact",row,report,usedTextures);
                                if(CharacterVfxGeometry.Kind(character.Id,principal.Kind)==CharacterVfxKind.EarthTrail)
                                    row.findings.Add(facing+": tunnel intentionally hides body; inspect emergence and ground trail separately");
                            }
                            else
                            {
                                Copy(preview.Render(character,facing,CharacterMotionPreview.Idle,null,0,true),d,4);
                                row.findings.Add(facing+": no separate principal body action; this cell shows neutral");
                            }
                            Copy(preview.RenderSample(character,facing,CharacterMotionPreview.Defeat,null,.5f),d,5);
                            Capture(view,"defeat",row,report,usedTextures);
                            foreach(var sample in row.samples.Where(s=>s.direction==facing.ToString()&&(s.action=="neutral"||s.action=="travel-mid"||s.action=="basic-contact")))
                            {
                                string key=sample.action+"/"+sample.sourceIdentity+"/"+sample.mirror;
                                if(identities.TryGetValue(key,out var earlier))row.findings.Add(sample.action+": same source and mirror in "+earlier+" and "+facing+"; verify view/symmetry");
                                else identities[key]=facing.ToString();
                            }
                            report.directions++;
                            void AdvanceIdle(float seconds)
                            {
                                float remain=Mathf.Max(0,seconds);
                                while(remain>.000001f){float dt=Mathf.Min(.1f,remain);preview.Advance(character,facing,CharacterMotionPreview.Idle,null,dt,false);elapsed+=dt;remain-=dt;}
                            }
                        }
                    }
                    sheet.Apply(false,false);row.strip=character.Id+"-8-directions.png";File.WriteAllBytes(Path.Combine(output,row.strip),sheet.EncodeToPNG());
                }
                catch(Exception error){report.failures.Add(character.Id+": "+error);}
                if(before!=EditorJsonUtility.ToJson(character)||dirty!=EditorUtility.GetDirtyCount(character))report.failures.Add(character.Id+": source asset changed by audit");
            }
            // Warm sampler-only allocation measurement, deliberately excludes editor rendering/readbacks.
            var art=new UnitArt();float checksum=0;for(int i=0;i<1000;i++)checksum+=CharacterIdleCadence.Sample(art,i*.017f,42).Envelope;
            long begin=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<100000;i++)checksum+=CharacterIdleCadence.Sample(art,i*.017f,42).Envelope;
            report.warmSampleManagedBytes=GC.GetAllocatedBytesForCurrentThread()-begin;GC.KeepAlive(checksum);
        }
        finally{small.Release();Object.DestroyImmediate(small);Object.DestroyImmediate(readback);Object.DestroyImmediate(sheet);}
        report.finishedUtc=DateTime.UtcNow.ToString("o");
        File.WriteAllText(Path.Combine(output,"eight-runtime-audit.json"),JsonUtility.ToJson(report,true));return report;

        void Copy(Texture source,int column,int row)
        {
            var old=RenderTexture.active;
            try
            {
                Graphics.Blit(source,small);RenderTexture.active=small;readback.ReadPixels(new Rect(0,0,w,h),0,0,false);readback.Apply(false,false);
                readback.GetPixelData<Color32>(0).CopyTo(pixels);
                sheet.SetPixels32(column*w,(5-row)*h,w,h,pixels);
            }
            finally{RenderTexture.active=old;}
        }
    }
    static Sample Capture(UnitPresentation view,string action,CharacterRow row,Report report,HashSet<Texture> textures)
    {
        var sr=view.Renderer;var sprite=sr.sprite;
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite,out string guid,out long fileId);
        var sample=new Sample{direction=view.Facing.ToString(),action=action,sprite=sprite?.name,path=AssetDatabase.GetAssetPath(sprite),guid=guid,fileId=fileId,
            sourceIdentity=guid+":"+fileId,mirror=sr.flipX,visible=sr.enabled&&!sr.forceRenderingOff&&sprite!=null,ground=view.transform.position,
            rootOffset=view.VisualRoot.localPosition,rootScale=view.VisualRoot.localScale,bodyOffset=sr.transform.localPosition,bodyScale=sr.transform.localScale,
            usesIllustratedMotion=view.UsesIllustratedMotion,illustratedPose=view.IllustratedMotionPose};
        sample.visibleBoundsMeasured=view.TryVisiblePoseBounds(out sample.poseBounds)&&view.TryVisibleWorldBounds(out sample.worldBounds);
        row.samples.Add(sample);report.samples++;
        if(sprite!=null&&textures.Add(sprite.texture))
        {
            var t=sprite.texture;long bytes=Profiler.GetRuntimeMemorySizeLong(t),rgba=(long)t.width*t.height*4;
            report.textures.Add(new TextureRow{path=AssetDatabase.GetAssetPath(t),name=t.name,width=t.width,height=t.height,readable=t.isReadable,nativeBytes=bytes,rgbaBaseBytes=rgba});
            report.uniqueTextureNativeBytes+=bytes;report.uniqueTextureRgbaBaseBytes+=rgba;
        }
        if(!sample.visibleBoundsMeasured)row.findings.Add(sample.direction+"/"+action+": alpha bounds unmeasured; inspect foot and scale visually");
        return sample;
    }
    static void CheckFacing(Sample sample,UnitFacing expected,Report report,CharacterRow row)
    {if(sample.direction!=expected.ToString())report.failures.Add(row.id+": facing order mismatch at "+expected);if(!sample.visible)report.failures.Add(row.id+" / "+expected+": invisible neutral");}
    static void CheckAnchorAndScale(Sample idle,Sample action,CharacterRow row)
    {
        if(!idle.visibleBoundsMeasured||!action.visibleBoundsMeasured)return;
        float height=Mathf.Max(.001f,idle.poseBounds.size.y),ratio=action.poseBounds.size.y/height;
        float foot=(action.poseBounds.min.y-idle.poseBounds.min.y)/height;
        if(Mathf.Abs(foot)>.08f)row.findings.Add(action.direction+"/"+action.action+": foot shift exceeds 8% neutral height ("+foot.ToString("0.000")+"); verify authored lift/pivot");
        if(ratio<.8f||ratio>1.2f)row.findings.Add(action.direction+"/"+action.action+": pose height ratio outside 0.8..1.2 ("+ratio.ToString("0.000")+"); verify intentional squash");
    }
    static void CheckSerializedClips(CharacterDefinition character,UnitFacing facing,CharacterRow row)
    {
        var clip=character.Visuals.Animation(facing);
        if(clip==null){row.findings.Add(facing+": no serialized directional clip; inspect runtime fallback");return;}
        Check("Idle",clip.Idle);Check("Attack",clip.Attack);Check("Special",clip.Special);Check("Death",clip.Death);
        var hop=character.Visuals.TravelMotion==UnitTravelMotion.AlternatingHop?clip.HopLeft:character.Visuals.WholeBodyHopUsesPoses?clip.HopLeft:clip.Move;
        Check("Travel",hop);
        if(character.Visuals.TravelMotion==UnitTravelMotion.AlternatingHop)Check("HopRight",clip.HopRight);
        void Check(string action,Sprite[] frames)
        {
            if(frames==null||frames.Length==0){row.findings.Add(facing+"/"+action+": empty clip; inspect fallback/intentional exception");return;}
            if(frames.Any(f=>f==null))row.findings.Add(facing+"/"+action+": null frames");
            if(frames.Length>1&&frames.Distinct().Count()==1)row.findings.Add(facing+"/"+action+": every frame repeats one source; inspect intentional hold");
        }
    }
}
