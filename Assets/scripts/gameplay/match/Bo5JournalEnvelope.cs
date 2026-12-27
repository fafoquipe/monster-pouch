using System;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MonsterPouch.Gameplay.Match
{
    // Exact sealed journal shape from persistent-match-coordinator. Trusted transport only.
    [Serializable] public sealed class Bo5JournalEnvelope
    {
        public int schema;
        public string matchId,clockPolicy;
        public string epoch;
        public int round,side,preparationTicks;
        public PreparationCommand[] commands;
        public int[] commandTicks;
        static Bo5JournalEnvelope Parse(string json)
        {
            if(json==null||Encoding.UTF8.GetByteCount(json)>32768)throw new ArgumentException("Journal exceeds 32 KiB.");
            var root=JObject.Parse(json,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
            foreach(string name in new[]{"schema","round","side","preparationTicks"})
                if(root[name]?.Type!=JTokenType.Integer)throw new ArgumentException("Journal requires integral "+name);
            foreach(string name in new[]{"matchId","clockPolicy","epoch"})
                if(root[name]?.Type!=JTokenType.String)throw new ArgumentException("Journal requires string "+name);
            if(!(root["commands"] is JArray commandArray)||!(root["commandTicks"] is JArray ticksArray))throw new ArgumentException("Journal requires command arrays.");
            foreach(var tick in ticksArray)if(tick.Type!=JTokenType.Integer)throw new ArgumentException("Fractional command tick.");
            foreach(var token in commandArray)
            {
                if(!(token is JObject command))throw new ArgumentException("Command must be an object.");
                foreach(string name in new[]{"slot","index","x","y"})if(command[name]!=null&&command[name].Type!=JTokenType.Integer)throw new ArgumentException("Command requires integral "+name);
                foreach(string name in new[]{"bench","sourceBench"})if(command[name]!=null&&command[name].Type!=JTokenType.Boolean)throw new ArgumentException("Command requires boolean "+name);
                if(command["kind"]?.Type!=JTokenType.String||command["unit"]!=null&&(command["unit"].Type!=JTokenType.String&&command["unit"].Type!=JTokenType.Null))throw new ArgumentException("Invalid command identity.");
            }
            var v=JsonConvert.DeserializeObject<Bo5JournalEnvelope>(json,new JsonSerializerSettings{MissingMemberHandling=MissingMemberHandling.Error,TypeNameHandling=TypeNameHandling.None,MaxDepth=16});
            if(v==null||v.schema!=1||string.IsNullOrWhiteSpace(v.matchId)||v.matchId.Length>128||v.clockPolicy!=Bo5MatchReplay.ClockVersion||!Bo5MatchReplay.ValidEpoch(v.epoch)||v.round<1||v.commands==null||v.commandTicks==null||v.commands.Length>256||v.commands.Length!=v.commandTicks.Length||v.preparationTicks<0||v.preparationTicks>12000)throw new ArgumentException("Invalid sealed journal envelope.");
            int previous=0;
            for(int i=0;i<v.commands.Length;i++)
            {
                var c=v.commands[i];int tick=v.commandTicks[i];
                if(c==null||c.kind==null||c.kind.Length>32||c.unit?.Length>64||tick<previous||tick>v.preparationTicks||tick>=4000)throw new ArgumentException("Invalid sealed command.");
                previous=tick;
            }
            return v;
        }
        // aggregate inputId binds reservation + preparation + ALL prefix journals upstream.
        // Individual journal inputIds live in the coordinator wrapper, not in sealed JSON.
        public static Bo5RoundInput Bind(string blueJson,string redJson,string matchId,string epoch,string inputId,int round,int previousResultTicks)
        {
            var b=Parse(blueJson);var r=Parse(redJson);
            foreach(var v in new[]{b,r})if(v.matchId!=matchId||v.epoch!=epoch||v.round!=round)throw new ArgumentException("Journal/reservation binding mismatch.");
            if(b.side!=0||r.side!=1)throw new ArgumentException("Side mismatch.");
            Bo5CommandAt[] Convert(Bo5JournalEnvelope v)
            {var a=new Bo5CommandAt[v.commands.Length];for(int i=0;i<a.Length;i++)a[i]=new Bo5CommandAt{Tick=v.commandTicks[i],Command=v.commands[i]};return a;}
            return new Bo5RoundInput{InputId=inputId,Round=round,PreparationTicks=Math.Max(b.preparationTicks,r.preparationTicks),PreviousResultTicks=previousResultTicks,Blue=Convert(b),Red=Convert(r)};
        }
    }
    // Compact lower-case wire expected by the persistent coordinator; raw localized reason
    // and full diagnostic state stay internal to Bo5RoundReceipt.
    [Serializable] public sealed class Bo5AuthorityResult
    {
        public int schema,round,blueWins,redWins,combatTicks,resultTicks;
        public string epoch;
        public string matchId,inputId,winner,roundWinner,reason,receiptHash;
        public bool terminal;
        public static Bo5AuthorityResult FromReceipt(Bo5RoundReceipt r)=>new Bo5AuthorityResult
        {schema=r.Schema,matchId=r.MatchId,epoch=r.Epoch,inputId=r.InputId,round=r.Round,blueWins=r.BlueWins,redWins=r.RedWins,terminal=r.Complete,combatTicks=r.CombatSteps,resultTicks=r.ResultTicks,
         winner=r.Winner?.ToLowerInvariant(),roundWinner=r.RoundWinner=="draw"?null:r.RoundWinner.ToLowerInvariant(),reason=r.ReasonCode,receiptHash=r.ReceiptHash.ToLowerInvariant()};
    }
}
