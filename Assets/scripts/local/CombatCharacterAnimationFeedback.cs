using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    /// <summary>Read-only contacts; projection shake and temporary geometry never enter combat state.</summary>
    [DefaultExecutionOrder(-50)]
    public sealed class CombatCharacterAnimationFeedback:MonoBehaviour
    {
        MatchController match;Camera cameraView;CombatSimulation observedSimulation;
        Matrix4x4 baseProjection,lastProjection;bool hasOffset;
        BoardVisualProjection boardProjection;
        float receiptTime=float.MinValue;
        readonly List<Pulse> pulses=new List<Pulse>();
        readonly List<Crack> cracks=new List<Crack>();
        const string BrankoBomb="canonero-del-orvek-bomba-de-crater";
        readonly Dictionary<string,int> bombAreas=new Dictionary<string,int>(StringComparer.Ordinal);
        readonly HashSet<long> receipts=new HashSet<long>();
        readonly HashSet<string> pendingRobtronCriticals=new HashSet<string>();
        readonly Dictionary<string,CombatImpactPresentationSnapshot> robtronContacts=new Dictionary<string,CombatImpactPresentationSnapshot>();
        readonly Dictionary<string,float> lastActions=new Dictionary<string,float>(StringComparer.Ordinal);
        Material crackMaterial;
        sealed class Pulse{public float Started,Duration,Amplitude,Frequency;public string Group;public bool Kick;}
        sealed class Crack{public float Started;public GameObject Root;public LineRenderer[] Lines;public string Group;}
        public int ActivePulseCount=>pulses.Count;
        public int ActiveCrackCount=>cracks.Count;
        float Clock=>match?.Simulation?.PresentationElapsed??Time.time;
        float ContactClock=>match?.Simulation?.Elapsed??Time.time;
        bool CanReceive=>match==null||match.Phase==MatchPhase.Combat&&!match.Paused&&match.Simulation!=null;
        public void Configure(MatchController owner,Camera camera)
        {
            Unsubscribe();Clear();boardProjection=null;match=owner;cameraView=camera;observedSimulation=match?.Simulation;
            if(match!=null){match.Attacked+=Attacked;match.AbilityUsed+=Ability;match.Impacted+=Impact;match.AreaEffect+=BombArea;match.CriticalImpacted+=Critical;match.Changed+=Changed;}
        }
        CharacterDefinition Character(BattleUnit actor)=>CharacterUiArtwork.GetCharacter(actor?.BaseStats.DefinitionId);
        CharacterActionAnimation Resolve(BattleUnit actor,string effect,bool basic=false)
        {
            var character=Character(actor);return character?.Animations?.Resolve(character,effect,basic);
        }
        string ActorKey(BattleUnit actor)=>actor==null?"preview":actor.GetInstanceID()+":"+actor.CombatResetVersion;
        string Group(BattleUnit actor)=>ActorKey(actor)+":"+ContactClock.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
        void Changed()
        {
            if(match==null)return;
            if(observedSimulation!=match.Simulation||match.Phase!=MatchPhase.Combat){Clear();observedSimulation=match.Simulation;}
        }
        void BeginReceipts()
        {
            if(receiptTime==ContactClock)return;
            receiptTime=ContactClock;receipts.Clear();bombAreas.Clear();robtronContacts.Clear();pendingRobtronCriticals.Clear();
        }
        void Attacked(BattleUnit actor,BattleUnit target,bool projectile)
        {
            var emission=match?.CurrentAttackPresentation;
            Action(actor,Resolve(actor,emission?.EffectId,emission?.IsAbility!=true),emission?.EffectId??"basic");
        }
        void Ability(BattleUnit actor,string effect)
        {
            if (MonsterPouch.Gameplay.Presentation.UnitPresentation.IsPinnyStackFeedback(actor?.BaseStats.DefinitionId,effect)) return;
            // Robtron reports this after CriticalImpacted. It is a contact, never a cast.
            if(actor?.BaseStats.DefinitionId=="atong"&&(effect=="atong-critical"||effect=="robtron-alternating-critical"))return;
            Action(actor,Resolve(actor,effect),effect);
        }
        void Action(BattleUnit actor,CharacterActionAnimation profile,string effect)
        {
            if(!CanReceive||actor==null||profile?.ShakeOnAction!=true)return;
            string key=ActorKey(actor)+":"+effect;float now=ContactClock;
            if(lastActions.TryGetValue(key,out var previous)&&previous==now)return;
            if(lastActions.Count>=256)lastActions.Clear();
            lastActions[key]=now;QueueShake(profile,Group(actor));
        }
        void Impact(BattleUnit actor,BattleUnit target,int amount)
        {
            var contact=match?.Simulation?.CurrentImpactPresentation;
            if(!CanReceive||actor==null||contact==null||!contact.Applied||contact.IsPeriodic||contact.Source!=actor||contact.Target!=target)return;
            if(actor.CombatResetVersion!=contact.SourceResetVersion||target==null||target.CombatResetVersion!=contact.TargetResetVersion)return;
            BeginReceipts();if(!receipts.Add(contact.Sequence))return;
            if(contact.IsBasic&&actor.BaseStats.DefinitionId=="atong")robtronContacts[ActorKey(actor)+":"+target.GetInstanceID()]=contact;
            var character=Character(actor);
            var profile=character?.Animations?.Resolve(character,contact.EffectId,contact.IsBasic);
            Feedback(actor,profile,contact,false);
            if(contact.IsBasic&&actor.BaseStats.DefinitionId=="atong"&&pendingRobtronCriticals.Remove(ActorKey(actor)+":"+target.GetInstanceID()))
                Feedback(actor,Resolve(actor,"robtron-alternating-critical")??character?.Animations?.Main,contact,true);
            if(!contact.IsBasic&&profile!=null&&!ReferenceEquals(profile,character.Animations.Main))
                actor.GetComponent<UnitPresentation>()?.UseAbility(contact.EffectId);
        }
        void Critical(BattleUnit actor,BattleUnit target)
        {
            if(!CanReceive||actor?.BaseStats.DefinitionId!="atong"||target==null)return;
            BeginReceipts();
            string key=ActorKey(actor)+":"+target.GetInstanceID();
            if(!robtronContacts.TryGetValue(key,out var contact)){pendingRobtronCriticals.Add(key);return;}
            if(target.CombatResetVersion!=contact.TargetResetVersion)return;
            // Authoritative CriticalImpacted is the proof. Never guesses using attack parity or damage.
            var profile=Resolve(actor,"robtron-alternating-critical")??Character(actor)?.Animations?.Main;
            Feedback(actor,profile,contact,true);
        }
        void BombArea(BattleUnit actor,string effect,BoardCell[] cells)
        {
            if(!CanReceive||actor==null||actor.BaseStats.DefinitionId!="canonero-del-orvek"||cells==null||cells.Length==0)return;
            if(effect!=BrankoBomb&&effect!="edited-area:"+BrankoBomb&&effect!="edited-area:canonero-del-orvek-horno-abierto")return;
            var profile=Resolve(actor,BrankoBomb);
            if(profile==null||!profile.ImpactShake(true))return;
            // Branko resolves one area per landing, even when a previous rocket in the
            // salvo already hit every recipient. Edited geometry can publish both
            // the edited and regular area. Match their ordinals within this tick.
            BeginReceipts();
            string group=Group(actor)+":"+BrankoBomb;
            string channel=group+":"+effect;
            bombAreas.TryGetValue(channel,out int index);
            bombAreas[channel]=index+1;
            // Damage callbacks share the first group, never one shake per victim.
            QueueShake(profile,index==0?group:group+":"+index,kick:true);
        }
        void Feedback(BattleUnit actor,CharacterActionAnimation profile,CombatImpactPresentationSnapshot contact,bool critical)
        {
            if(profile==null)return;
            string id=actor.BaseStats.DefinitionId,effect=contact.EffectId;
            bool suggested=StrongImpactDefaults.SuggestedShake(id,effect,critical);
            bool kick=suggested&&(critical||id=="canonero-del-orvek"||id=="titanica");
            if(kick&&!critical&&!contact.IsAbility)return;
            string group=Group(actor)+":"+effect;
            bool small=id=="zephalontropo"&&effect=="zephalontropo-esfera-comprimida";
            if(profile.ImpactShake(suggested))QueueShake(profile,group,small?.45f:1,kick);
            if(profile.ImpactCrack(StrongImpactDefaults.Suggested(id,effect,critical)))AddCrack(contact,group);
        }
        public void StartShake(CharacterActionAnimation profile)
        {
            if(CanReceive)QueueShake(profile,"preview:"+ContactClock);
        }
        void QueueShake(CharacterActionAnimation profile,string group,float scale=1,bool kick=false)
        {
            if(cameraView==null||profile==null)return;
            float amplitude=StrongImpactDefaults.Safe(profile.ShakeAmplitude,0,0,.06f)*scale;
            if(amplitude<=0)return;
            float duration=StrongImpactDefaults.Safe(profile.ShakeDuration,.1f,.01f,.4f);
            float frequency=StrongImpactDefaults.Safe(profile.ShakeFrequency,24,1,60);
            // Repeated notifications of the same contact update a single pulse.
            var pulse=pulses.Find(p=>p.Group==group);
            if(pulse!=null){pulse.Amplitude=Mathf.Max(pulse.Amplitude,amplitude);pulse.Duration=Mathf.Max(pulse.Duration,duration);return;}
            if(pulses.Count>=24)pulses.RemoveAt(0);
            pulses.Add(new Pulse{Started=kick?Clock:ContactClock,Duration=duration,Amplitude=amplitude,Frequency=frequency,Group=group,Kick=kick});
        }
        void AddCrack(CombatImpactPresentationSnapshot contact,string group)
        {
            var mapper=match?.Mapper;
            if(mapper==null||!mapper.TryGetWorldPosition(contact.Cell,out var anchor))return;
            string key=group+":"+contact.Cell.X+":"+contact.Cell.Y;
            if(cracks.Exists(c=>c.Group==key))return;
            if(cracks.Count>=48){Remove(cracks[0].Root);cracks.RemoveAt(0);}
            if(crackMaterial==null){var shader=Shader.Find("Sprites/Default");if(shader==null)return;crackMaterial=new Material(shader){hideFlags=HideFlags.HideAndDontSave};}
            var root=new GameObject("strong-impact-cracks"){hideFlags=HideFlags.DontSave};root.transform.SetParent(transform,false);root.transform.position=anchor;
            var lines=new LineRenderer[5];Vector2 size=mapper.CellSize;
            for(int i=0;i<lines.Length;i++)
            {
                var go=new GameObject("fissure");go.transform.SetParent(root.transform,false);
                var line=go.AddComponent<LineRenderer>();lines[i]=line;line.sharedMaterial=crackMaterial;
                line.useWorldSpace=false;line.positionCount=4;line.sortingOrder=20;line.numCornerVertices=1;line.numCapVertices=1;
                line.startWidth=Mathf.Min(Mathf.Abs(size.x),Mathf.Abs(size.y))*.025f;line.endWidth=line.startWidth*.2f;
                float angle=i*Mathf.PI*2/lines.Length+.3f;
                for(int j=0;j<4;j++) {
                    float r=j*.135f,a=angle+(j%2==0?.12f:-.12f);
                    line.SetPosition(j,new Vector3(Mathf.Cos(a)*r*size.x,Mathf.Sin(a)*r*size.y,-.01f));
                }
            }
            cracks.Add(new Crack{Started=ContactClock,Root=root,Lines=lines,Group=key});
        }
        void LateUpdate()
        {
            Changed();if(match!=null&&match.Phase!=MatchPhase.Combat)return;
            float now=Clock;Vector2 offset=Vector2.zero,kick=Vector2.zero;
            for(int i=pulses.Count-1;i>=0;i--)
            {
                var pulse=pulses[i];float elapsed=now-pulse.Started;
                if(elapsed<0||elapsed>=pulse.Duration){pulses.RemoveAt(i);continue;}
                float t=elapsed/pulse.Duration,phase=elapsed*pulse.Frequency*Mathf.PI*2;
                if(pulse.Kick)
                {
                    // Immediate contact, then a short damped recoil. Overlapping bombs
                    // cannot multiply the displacement, even at a low render rate.
                    var sample=new Vector2(.85f*Mathf.Cos(phase),-.52f*Mathf.Cos(phase*.73f))*pulse.Amplitude*(1-t);
                    if(sample.sqrMagnitude>kick.sqrMagnitude)kick=sample;
                }
                else offset+=new Vector2(Mathf.Sin(phase),Mathf.Sin(phase*1.37f))*pulse.Amplitude*Mathf.Sin(Mathf.PI*t)*(1-t);
            }
            for(int i=cracks.Count-1;i>=0;i--) {
                var crack=cracks[i];float age=now-crack.Started;
                if(age<0||age>=.48f||crack.Root==null){Remove(crack.Root);cracks.RemoveAt(i);continue;}
                var color=new Color(.13f,.10f,.09f,.8f*(1-Mathf.Clamp01((age-.12f)/.36f)));
                foreach(var line in crack.Lines)if(line!=null)line.startColor=line.endColor=color;
            }
            if(cameraView==null)return;
            if(pulses.Count==0){Restore();return;}
            if (boardProjection == null) boardProjection = cameraView.GetComponent<BoardVisualProjection>();
            // A 0.015 default is about 1.2 logical pixels on the 960-high portrait
            // board. Keep the existing world-space safety cap at every zoom.
            float zoom=cameraView.orthographic?Mathf.Max(1,cameraView.orthographicSize/6f):1;
            offset=Vector2.ClampMagnitude(offset+kick*zoom,.06f);
            if (boardProjection != null && boardProjection.IsProjected)
            {
                boardProjection.SetShakeOffset(offset);
                return;
            }
            // Render projection only: camera smoothing, navigation, world positions and simulation are untouched.
            // Respect a new lens/projection from the camera owner on the next frame.
            if(!hasOffset||cameraView.projectionMatrix!=lastProjection)baseProjection=cameraView.projectionMatrix;
            float height=cameraView.orthographic?Mathf.Max(.01f,cameraView.orthographicSize):Mathf.Max(.01f,Mathf.Abs(cameraView.transform.position.z)*Mathf.Tan(cameraView.fieldOfView*Mathf.Deg2Rad*.5f));
            var shift=Matrix4x4.Translate(new Vector3(offset.x/(height*Mathf.Max(.01f,cameraView.aspect)),offset.y/height,0));
            cameraView.projectionMatrix=lastProjection=shift*baseProjection;hasOffset=true;
        }
        void Restore()
        {
            if(boardProjection!=null)boardProjection.SetShakeOffset(Vector2.zero);
            if(cameraView!=null&&hasOffset&&cameraView.projectionMatrix==lastProjection)cameraView.projectionMatrix=baseProjection;
            hasOffset=false;
        }
        static void Remove(UnityEngine.Object value){if(value==null)return;if(Application.isPlaying)Destroy(value);else DestroyImmediate(value);}
        void Clear()
        {
            Restore();pulses.Clear();foreach(var crack in cracks)Remove(crack.Root);cracks.Clear();
            receipts.Clear();bombAreas.Clear();robtronContacts.Clear();pendingRobtronCriticals.Clear();lastActions.Clear();receiptTime=float.MinValue;
            Remove(crackMaterial);crackMaterial=null;
        }
        void Unsubscribe(){if(match!=null){match.Attacked-=Attacked;match.AbilityUsed-=Ability;match.Impacted-=Impact;match.AreaEffect-=BombArea;match.CriticalImpacted-=Critical;match.Changed-=Changed;}match=null;}
        void OnDisable(){Unsubscribe();Clear();}
    }
}
