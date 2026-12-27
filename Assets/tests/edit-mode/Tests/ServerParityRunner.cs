// Shared verbatim between the .NET probe and Unity EditMode. No combat rules live here.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Status;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.ServerParity
{
    [Serializable] public sealed class ConfigData
    {
        public GlobalEffectRules GlobalEffects;
        public FrenzySettings Frenzy;
        public RoundPresentationSettings RoundUI;
        public float OpeningAbilityWindowSeconds;
        public int[] RoundIncome;
        public bool ReturnSoldCopies;
        public int TeamWhelpLimit;
        public UnitDefinition[] Units;
        public Vector2Int[] BlueDeployment, RedDeployment;
        public static ConfigData Export(MatchConfig config)
        {
            VerifySchema();
            var data = new ConfigData();
            foreach (var f in typeof(ConfigData).GetFields()) f.SetValue(data, typeof(MatchConfig).GetField(f.Name).GetValue(config));
            return data;
        }
        public MatchConfig Load()
        {
            VerifySchema();
            var config = ScriptableObject.CreateInstance<MatchConfig>();
            foreach (var f in typeof(ConfigData).GetFields()) typeof(MatchConfig).GetField(f.Name).SetValue(config, f.GetValue(this));
            config.Characters = Array.Empty<MonsterPouch.Gameplay.Characters.CharacterDefinition>();
            return config;
        }
        static void VerifySchema()
        {
            var actual = typeof(MatchConfig).GetFields(BindingFlags.Public|BindingFlags.Instance).Where(f=>f.DeclaringType==typeof(MatchConfig)&&f.Name!="Characters").Select(f=>f.Name).OrderBy(x=>x,StringComparer.Ordinal);
            var dto = typeof(ConfigData).GetFields(BindingFlags.Public|BindingFlags.Instance).Select(f=>f.Name).OrderBy(x=>x,StringComparer.Ordinal);
            if (!actual.SequenceEqual(dto)) throw new InvalidOperationException("MatchConfig export schema changed; explicit review required.");
        }
    }
    [Serializable] public sealed class StatusData
    {
        public string Id, DisplayName, ShortLabel;
        public float DefaultDuration, DefaultIntensity;
        public StatusStacking Stacking;
        public StatusEnd Ends;
        public int Priority;
        public bool ShowBadge;
        public Color Color;
        public static StatusData Export(StatusEffectDefinition source)
        {
            var data=new StatusData();
            foreach(var f in typeof(StatusData).GetFields())f.SetValue(data,typeof(StatusEffectDefinition).GetField(f.Name).GetValue(source));
            return data;
        }
        public StatusEffectDefinition Load()
        {
            var d=ScriptableObject.CreateInstance<StatusEffectDefinition>();
            foreach(var f in typeof(StatusData).GetFields())typeof(StatusEffectDefinition).GetField(f.Name).SetValue(d,f.GetValue(this));
            return d;
        }
    }
    [Serializable] public sealed class ParityBundle
    {
        public int Schema=1;
        public string Provenance;
        public ConfigData Config;
        public StatusData[] Statuses;
        public BattleInput[] Cases;
    }
    [Serializable] public sealed class SpawnInput { public string Id, Definition; public int Side, X, Y, TrickMask; }
    [Serializable] public sealed class BattleInput
    {
        public string Id;
        public int Seed;
        public bool Barrier;
        public SpawnInput[] Units;
    }
    [Serializable] public sealed class CaseResult
    {
        public string Id, InputHash, EventHash, StateHash, FinalGraphHash, ResultHash, Winner, Reason;
        public int Steps, Events, Summons, MaxUnits, FrenzySamples, SubTickEvents;
        public bool Finished, TimedOut;
        public double WallMilliseconds, CpuMilliseconds;
        public string[] Checkpoints;
    }
    [Serializable] public sealed class ParityReport
    {
        public int Schema=2;
        public string Provenance, ConfigHash, StatusHash, RandomVector;
        public CaseResult[] Cases;
        public long PeakWorkingSetBytes, ManagedBytes, AssemblyBytes;
        public double WallMilliseconds, CpuMilliseconds;
    }

    public static class ServerParityRunner
    {
        static readonly PropertyInfo[] unitStateProperties=typeof(BattleUnit).GetProperties(BindingFlags.Public|BindingFlags.Instance)
            .Where(p=>p.DeclaringType==typeof(BattleUnit)&&p.GetIndexParameters().Length==0&&(p.PropertyType.IsPrimitive||p.PropertyType.IsEnum||p.PropertyType==typeof(decimal)||p.PropertyType==typeof(string)))
            .OrderBy(p=>p.Name,StringComparer.Ordinal).ToArray();
        public static BattleInput[] CreateCases(MatchConfig config)
        {
            var all=config.Units.OrderBy(d=>d.Id,StringComparer.Ordinal).ToArray();
            if(all.Length!=45||all.Select(d=>d.Id).Distinct().Count()!=45)throw new InvalidOperationException("Expected 45 unique real catalogue entries.");
            var heroes=all.Where(d=>d.IsMonster).ToArray();var pieces=all.Where(d=>!d.IsMonster).ToArray();
            var cases=new List<BattleInput>();
            for(int i=0;i<all.Length;i++)for(int variant=0;variant<4;variant++)
            {
                var focus=all[i];var spawn=new List<SpawnInput>();
                for(int side=0;side<2;side++)
                {
                    var team=new List<UnitDefinition>{side==0&&focus.IsMonster?focus:heroes[(i+side*3)%heroes.Length]};
                    if(side==0&&!focus.IsMonster)team.Add(focus);
                    for(int k=0;team.Count<6;k++){var d=pieces[(i*3+side*7+k)%pieces.Length];if(!team.Contains(d))team.Add(d);}
                    for(int slot=0;slot<6;slot++)spawn.Add(new SpawnInput{Id=(side==0?"blue-":"red-")+slot,Definition=team[slot].Id,Side=side,X=side==0?slot:5-slot,Y=side==0?5+(slot%2):4-(slot%2),TrickMask=variant==0?0:1<<(variant-1)});
                }
                cases.Add(new BattleInput{Id="catalogue/"+focus.Id+"/"+(variant==0?"base":"trick"+variant),Seed=20261203+i*31+variant,Units=spawn.ToArray()});
            }
            // A sealed mid-board produces a real timeout/frenzy without changing any stats or deadlines.
            var barrier=Clone(cases[0]);barrier.Id="stress/blocked-timeout-frenzy";barrier.Barrier=true;cases.Add(barrier);
            var mixed=Clone(cases.First(c=>c.Id.Contains("bugui/trick2")));mixed.Id="stress/pinny-summons-mixed";
            var candidates=new[]{"kayon","arboreo","floru","anuik","bugui"};
            for(int side=0;side<2;side++)for(int slot=1;slot<6;slot++)
            {
                var d=config.Get(candidates[slot-1]);
                if(d!=null&&!d.IsMonster){mixed.Units[side*6+slot].Definition=d.Id;mixed.Units[side*6+slot].TrickMask=7;}
            }
            cases.Add(mixed);return cases.ToArray();
        }
        static BattleInput Clone(BattleInput input)=>JsonUtility.FromJson<BattleInput>(JsonUtility.ToJson(input));
        public static string Hash(string value)
        {using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","").ToLowerInvariant();}
        public static string RandomVector()
        {var r=new System.Random(20261203);return string.Join(",",Enumerable.Range(0,32).Select(_=>r.Next().ToString(CultureInfo.InvariantCulture)));}
        public static ParityReport Run(ParityBundle bundle, Action<CaseResult> progress=null, string traceDirectory=null)
        {
            if(bundle.Schema!=1||bundle.Config==null||bundle.Cases==null||bundle.Statuses==null)throw new InvalidDataException("Incomplete parity bundle.");
            var watch=Stopwatch.StartNew();var process=Process.GetCurrentProcess();var cpu=process.TotalProcessorTime;
            var config=bundle.Config.Load();
            try
            {
                var report=new ParityReport{Provenance=bundle.Provenance,ConfigHash=CanonicalGraph.Digest(bundle.Config),StatusHash=CanonicalGraph.Digest(bundle.Statuses),RandomVector=RandomVector()};
                var results=new List<CaseResult>();
                if(traceDirectory!=null)Directory.CreateDirectory(traceDirectory);
                foreach(var input in bundle.Cases){var result=RunCase(config,input,traceDirectory);results.Add(result);progress?.Invoke(result);}
                report.Cases=results.ToArray();report.WallMilliseconds=watch.Elapsed.TotalMilliseconds;report.CpuMilliseconds=(process.TotalProcessorTime-cpu).TotalMilliseconds;
                process.Refresh();report.PeakWorkingSetBytes=process.PeakWorkingSet64;report.ManagedBytes=GC.GetTotalMemory(false);
                report.AssemblyBytes=new FileInfo(typeof(CombatSimulation).Assembly.Location).Length;
                return report;
            }
            finally{UnityEngine.Object.DestroyImmediate(config);}
        }
        static CaseResult RunCase(MatchConfig config,BattleInput input,string traceDirectory)
        {
            var watch=Stopwatch.StartNew();var process=Process.GetCurrentProcess();var cpu=process.TotalProcessorTime;
            var objects=new List<GameObject>();CombatSimulation sim=null;
            string tracePrefix=traceDirectory==null?null:Path.Combine(traceDirectory,input.Id.Replace('/','_').Replace('\\','_').Replace(':','_'));
            using(var events=new DigestStream())using(var states=new DigestStream())
            using(var eventTrace=tracePrefix==null?null:new StreamWriter(tracePrefix+".events.jsonl",false,new UTF8Encoding(false)))
            try
            {
                var result=new CaseResult{Id=input.Id,InputHash=CanonicalGraph.Digest(input)};
                var boardGo=new GameObject("parity-board");objects.Add(boardGo);var board=boardGo.AddComponent<BoardManager>();board.BuildBoard();
                if(input.Barrier)for(int x=0;x<6;x++){board.TrySetCellBlocked(x,4,true);board.TrySetCellBlocked(x,5,true);}
                var units=new List<BattleUnit>();var loadouts=new Dictionary<BattleUnit,OwnedUnit>();
                foreach(var spawn in input.Units)
                {
                    var d=config.Get(spawn.Definition)??throw new InvalidDataException("Missing definition "+spawn.Definition);
                    var own=new OwnedUnit(d);for(int t=0;t<3;t++)own.Tricks[t]=(spawn.TrickMask&(1<<t))!=0;
                    var go=new GameObject(spawn.Id);objects.Add(go);
                    BattleUnit unit=d.IsMonster?(BattleUnit)go.AddComponent<MonsterUnit>():go.AddComponent<WhelpUnit>();
                    unit.Initialize(spawn.Id,(BoardSide)spawn.Side,UnitStats.FromDefinition(d,own));
                    int y=input.Barrier?(spawn.Side==0?7:2):spawn.Y;
                    if(!board.TryOccupyCell(unit,spawn.X,y))throw new InvalidOperationException("Bad spawn "+spawn.Id);
                    units.Add(unit);loadouts.Add(unit,own);
                }
                sim=new CombatSimulation(board,input.Seed,config.OpeningAbilityWindowSeconds,config.Frenzy);sim.ConfigureRuleEffects(config);
                var observer=new EventObserver(sim,(name,args)=>
                {
                    result.Events++;if(name=="Summoned")result.Summons++;
                    if(result.Steps%10!=0)result.SubTickEvents++;
                    string raw=CanonicalGraph.Capture(args,true);
                    events.Add(result.Steps.ToString(CultureInfo.InvariantCulture));events.Add(name);events.Add(Hash(raw));
                    eventTrace?.WriteLine(result.Steps.ToString(CultureInfo.InvariantCulture)+"|"+name+"|"+ParityWire.Write(raw));
                });
                var checkpoints=new List<string>();sim.Begin(units,loadouts);
                while(!sim.Finished&&result.Steps<10000)
                {
                    result.Steps++;sim.Step(.01f);
                    result.MaxUnits=Math.Max(result.MaxUnits,units.Count+sim.CombatOnlyUnits.Count);
                    if(result.Steps%10==0||sim.Finished)
                    {
                        if(sim.Frenzy.IsActive)result.FrenzySamples++;
                        var checkpoint=PublicState(sim,board,units);states.Add(checkpoint);
                        if(tracePrefix!=null&&checkpoints.Count==0)File.WriteAllText(tracePrefix+".first-state.txt",checkpoint);
                        checkpoints.Add(Hash(checkpoint));
                    }
                }
                result.Finished=sim.Finished;if(!result.Finished)throw new InvalidOperationException("Simulation exceeded 100 s fixture safety limit.");
                result.Winner=sim.Winner.HasValue?sim.Winner.ToString():"none";result.Reason=sim.Reason;result.TimedOut=sim.EronyaRoundTimedOut||sim.TimeoutResult!=null;
                result.EventHash=events.Finish();result.StateHash=states.Finish();result.Checkpoints=checkpoints.ToArray();
                string finalGraph=CanonicalGraph.Capture(sim);result.FinalGraphHash=Hash(finalGraph);
                // Optional compressed raw evidence for full-suite compiler-label verification.
                // Hashes, simulation, events and numeric comparisons remain unchanged.
                string graphDirectory=Environment.GetEnvironmentVariable("MOE_PARITY_GRAPH_GZIP");
                if(!string.IsNullOrEmpty(graphDirectory))
                {
                    Directory.CreateDirectory(graphDirectory);
                    string graphName=input.Id.Replace('/','_').Replace('\\','_').Replace(':','_')+".final-graph.txt.gz";
                    using(var file=File.Create(Path.Combine(graphDirectory,graphName)))
                    using(var gzip=new System.IO.Compression.GZipStream(file,System.IO.Compression.CompressionLevel.Optimal))
                    using(var writer=new StreamWriter(gzip,new UTF8Encoding(false)))writer.Write(finalGraph);
                }
                if(tracePrefix!=null)File.WriteAllText(tracePrefix+".final-graph.txt",finalGraph);
                result.ResultHash=CanonicalGraph.Digest(new object[]{sim.Finished,sim.Winner,sim.Reason,sim.Elapsed,sim.PrecisionElapsed,sim.TimeoutResult,sim.HealthSummary,sim.EronyaRoundCompared,sim.EronyaRoundTimedOut,sim.EronyaRoundCriterion,sim.EronyaBlueScore,sim.EronyaRedScore});
                result.WallMilliseconds=watch.Elapsed.TotalMilliseconds;result.CpuMilliseconds=(process.TotalProcessorTime-cpu).TotalMilliseconds;
                observer.Detach();return result;
            }
            finally
            {
                sim?.Stop();foreach(var go in objects)UnityEngine.Object.DestroyImmediate(go);
            }
        }
        static string PublicState(CombatSimulation sim,BoardManager board,List<BattleUnit> units)
        {
            var text=new StringBuilder();
            text.Append(FloatBits(sim.Elapsed)).Append('|').Append(FloatBits(sim.PrecisionElapsed)).Append('|').Append(sim.PendingImpactCount).Append('|').Append(sim.Frenzy.IsActive).Append('|').Append(sim.Finished).Append('|').Append(sim.Winner);
            foreach(var unit in units.Concat(sim.CombatOnlyUnits).OrderBy(u=>u.UnitId,StringComparer.Ordinal))
            {
                foreach(var p in unitStateProperties){var value=p.GetValue(unit);text.Append('|').Append(p.Name).Append('=').Append(value is float f?FloatBits(f):Convert.ToString(value,CultureInfo.InvariantCulture));}
                text.Append('|').Append(unit.isActiveAndEnabled).Append('|').Append(unit.CurrentCell?.X).Append(',').Append(unit.CurrentCell?.Y).Append('/').Append(unit.ReservedCell?.X).Append(',').Append(unit.ReservedCell?.Y);
            }
            foreach(var cell in board.GetAllCells())text.Append('|').Append(cell.X).Append(',').Append(cell.Y).Append(':').Append(cell.OccupiedBy?.UnitId).Append('/').Append(cell.ReservedBy?.UnitId).Append('/').Append(cell.IsBlocked);
            return text.ToString();
        }
        static string FloatBits(float value)=>BitConverter.ToInt32(BitConverter.GetBytes(value),0).ToString("X8",CultureInfo.InvariantCulture);
        public static void AssertEqual(ParityReport expected,ParityReport actual)
        {
            if(expected.Schema!=actual.Schema||expected.ConfigHash!=actual.ConfigHash||expected.StatusHash!=actual.StatusHash||expected.RandomVector!=actual.RandomVector||expected.Cases.Length!=actual.Cases.Length)throw new InvalidDataException("Parity metadata/catalogue/status/RNG/case count mismatch.");
            for(int i=0;i<expected.Cases.Length;i++)
            {
                var a=expected.Cases[i];var b=actual.Cases[i];
                if(a.Id!=b.Id||a.InputHash!=b.InputHash||a.EventHash!=b.EventHash||a.StateHash!=b.StateHash||a.FinalGraphHash!=b.FinalGraphHash||a.ResultHash!=b.ResultHash||!a.Checkpoints.SequenceEqual(b.Checkpoints))
                {int index=Enumerable.Range(0,Math.Min(a.Checkpoints.Length,b.Checkpoints.Length)).FirstOrDefault(k=>a.Checkpoints[k]!=b.Checkpoints[k]);throw new InvalidDataException("Parity divergence: "+a.Id+" checkpoint "+index+"; event="+(a.EventHash==b.EventHash)+" state="+(a.StateHash==b.StateHash)+" graph="+(a.FinalGraphHash==b.FinalGraphHash)+" result="+(a.ResultHash==b.ResultHash));}
            }
        }
    }
    sealed class DigestStream:IDisposable
    {
        readonly SHA256 sha=SHA256.Create();
        public void Add(string text){var bytes=Encoding.UTF8.GetBytes(text.Length.ToString(CultureInfo.InvariantCulture)+":"+text);sha.TransformBlock(bytes,0,bytes.Length,bytes,0);}
        public string Finish(){sha.TransformFinalBlock(Array.Empty<byte>(),0,0);return BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();}
        public void Dispose()=>sha.Dispose();
    }
    // Subscribes to EVERY simulation event, including internal events. Missing new events cannot silently bypass capture.
    sealed class EventObserver
    {
        readonly CombatSimulation simulation;readonly List<KeyValuePair<EventInfo,Delegate>> subscriptions=new List<KeyValuePair<EventInfo,Delegate>>();
        public EventObserver(CombatSimulation sim,Action<string,object[]> record)
        {
            simulation=sim;
            foreach(var e in typeof(CombatSimulation).GetEvents(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).OrderBy(e=>e.Name,StringComparer.Ordinal))
            {
                var pars=e.EventHandlerType.GetMethod("Invoke").GetParameters().Select(p=>Expression.Parameter(p.ParameterType,p.Name)).ToArray();
                var array=Expression.NewArrayInit(typeof(object),pars.Select(p=>Expression.Convert(p,typeof(object))));
                var body=Expression.Invoke(Expression.Constant(record),Expression.Constant(e.Name),array);
                var handler=Expression.Lambda(e.EventHandlerType,body,pars).Compile();e.GetAddMethod(true).Invoke(sim,new object[]{handler});subscriptions.Add(new KeyValuePair<EventInfo,Delegate>(e,handler));
            }
        }
        public void Detach(){foreach(var pair in subscriptions)pair.Key.GetRemoveMethod(true).Invoke(simulation,new object[]{pair.Value});}
    }
    // Field-based canonical diagnostic graph, NOT a save/config encoding and NOT used to execute combat.
    // Reads private gameplay fields without assuming their names. Runtime/Unity native internals and RNG internals are deliberately opaque.
    public sealed class CanonicalGraph
    {
        sealed class RefComparer:IEqualityComparer<object>{public new bool Equals(object a,object b)=>ReferenceEquals(a,b);public int GetHashCode(object o)=>RuntimeHelpers.GetHashCode(o);}
        readonly Dictionary<object,int> seen=new Dictionary<object,int>(new RefComparer());
        readonly StringBuilder text=new StringBuilder();
        static readonly Dictionary<Type,FieldInfo[]> cache=new Dictionary<Type,FieldInfo[]>();
        readonly bool eventMode;
        static string TypeKey(Type type)=>type.IsGenericType?type.GetGenericTypeDefinition().FullName+"<"+string.Join(",",type.GetGenericArguments().Select(TypeKey))+">":type.FullName;
        CanonicalGraph(bool events=false){eventMode=events;}
        public static string Capture(object value,bool events=false){var graph=new CanonicalGraph(events);graph.Write(value);return graph.text.ToString();}
        public static string Digest(object value)=>ServerParityRunner.Hash(Capture(value));
        public static string EventDigest(object value)=>ServerParityRunner.Hash(Capture(value,true));
        void Token(string token){text.Append(token.Length).Append(':').Append(token);}
        static FieldInfo[] Fields(Type type)
        {
            if(cache.TryGetValue(type,out var result))return result;
            var fields=new List<FieldInfo>();
            for(var t=type;t!=null&&t.Namespace!="UnityEngine";t=t.BaseType)
            {
                var events=new HashSet<string>(t.GetEvents(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly).Select(e=>e.Name));
                fields.AddRange(t.GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly).Where(f=>!f.IsStatic&&!events.Contains(f.Name)));
            }
            result=fields.OrderBy(f=>TypeKey(f.DeclaringType)+"."+f.Name,StringComparer.Ordinal).ToArray();cache.Add(type,result);return result;
        }
        static string Key(object value)
        {
            if(value==null)return "null";if(value is BattleUnit u)return "unit/"+u.UnitId;if(value is BoardCell c)return "cell/"+c.X+"/"+c.Y;
            if(value is string s)return "string/"+s;if(value.GetType().IsEnum||value is IConvertible)return value.GetType().FullName+"/"+Convert.ToString(value,CultureInfo.InvariantCulture);
            var unit=Fields(value.GetType()).FirstOrDefault(f=>f.FieldType==typeof(BattleUnit));
            if(unit!=null)return value.GetType().FullName+"/"+((BattleUnit)unit.GetValue(value))?.UnitId;
            return Digest(value);
        }
        void Write(object value)
        {
            if(value==null){Token("null");return;}
            var type=value.GetType();
            if(value is string str){Token("s");Token(str);return;}
            if(type.IsEnum){Token(type.FullName);Token(Convert.ToInt64(value).ToString(CultureInfo.InvariantCulture));return;}
            if(value is float f){Token("f32");Token(BitConverter.ToInt32(BitConverter.GetBytes(f),0).ToString("X8",CultureInfo.InvariantCulture));return;}
            if(value is double d){Token("f64");Token(BitConverter.DoubleToInt64Bits(d).ToString("X16",CultureInfo.InvariantCulture));return;}
            if(type.IsPrimitive||value is decimal){Token(type.FullName);Token(Convert.ToString(value,CultureInfo.InvariantCulture));return;}
            if(value is BattleUnit eu&&eventMode){Token("unit");Token(eu.UnitId);Token(eu.PreciseHealth.ToString(CultureInfo.InvariantCulture));Write(eu.Energy);return;}
            if(value is BoardCell ec&&eventMode){Token("cell");Token(ec.X+","+ec.Y);return;}
            // Arrays are encoded by value in the public-field wire format; aliasing of arrays is not a rules input.
            if(!type.IsArray){if(seen.TryGetValue(value,out int id)){Token("ref"+id);return;}seen.Add(value,seen.Count);}
            if(value is System.Random){Token("System.Random/opaque; see seeded vector");return;}
            if(value is UnityEngine.GameObject||value is Transform||value is Sprite||value is AudioClip){Token(type.FullName+"/presentation-opaque");return;}
            if(value is Delegate callback)
            {
                Token("delegate");foreach(var call in callback.GetInvocationList()){Token(call.Method.DeclaringType.FullName+"."+call.Method.Name);Write(call.Target);}return;
            }
            if(type.IsGenericType&&type.GetGenericTypeDefinition()==typeof(KeyValuePair<,>))
            {Token("keyvaluepair");Write(type.GetProperty("Key").GetValue(value));Write(type.GetProperty("Value").GetValue(value));return;}
            if(value is IDictionary dictionary)
            {
                Token("dictionary");var entries=new List<DictionaryEntry>();foreach(DictionaryEntry entry in dictionary)entries.Add(entry);
                foreach(var entry in entries.OrderBy(e=>Key(e.Key),StringComparer.Ordinal)){Write(entry.Key);Write(entry.Value);}Token("end");return;
            }
            if(value is IEnumerable enumerable)
            {
                Token("sequence");var items=new List<object>();foreach(var item in enumerable)items.Add(item);
                if(type.IsGenericType&&type.GetGenericTypeDefinition()==typeof(HashSet<>))items=items.OrderBy(Key,StringComparer.Ordinal).ToList();
                // ConditionalWeakTable is a lookup map, not an ordered gameplay sequence.
                // Preserve every key/value and graph reference, sort by the stable actor key.
                if(type.IsGenericType&&type.GetGenericTypeDefinition()==typeof(ConditionalWeakTable<,>))
                    items=items.OrderBy(item=> {
                        object key=item.GetType().GetProperty("Key").GetValue(item);
                        // Existing graph IDs preserve actual key identity, including two
                        // actors that happen to share the same target or field values.
                        if(!seen.TryGetValue(key,out int graphId))
                            throw new NotSupportedException("Weak-table key must be captured before its lookup table.");
                        return graphId;
                    }).ToList();
                foreach(var item in items)Write(item);Token("end");return;
            }
            Token(TypeKey(type));
            if(value is Vector2Int vector2Int){Token("x");Write(vector2Int.x);Token("y");Write(vector2Int.y);return;}
            if(value is Vector2 vector2){Token("x");Write(vector2.x);Token("y");Write(vector2.y);return;}
            if(value is Vector3 vector3){Token("x");Write(vector3.x);Token("y");Write(vector3.y);Token("z");Write(vector3.z);return;}
            if(value is Color color){Token("a");Write(color.a);Token("b");Write(color.b);Token("g");Write(color.g);Token("r");Write(color.r);return;}
            if(type.Namespace=="UnityEngine")
            {foreach(var field in type.GetFields(BindingFlags.Public|BindingFlags.Instance).OrderBy(f=>f.Name,StringComparer.Ordinal)){Token(field.Name);Write(field.GetValue(value));}return;}
            if(type.Namespace!=null&&type.Namespace.StartsWith("System",StringComparison.Ordinal)&&!type.FullName.StartsWith("System.ValueTuple",StringComparison.Ordinal))throw new NotSupportedException("Unreviewed runtime object in graph: "+type.FullName);
            foreach(var field in Fields(type)){Token(TypeKey(field.DeclaringType)+"."+field.Name);Write(field.GetValue(value));}Token("end");
        }
    }
}
