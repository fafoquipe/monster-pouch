using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MonsterPouch.Local
{
    [Serializable] public sealed class ServiceStatusSnapshot
    {
        public int schemaVersion, revision, minimumAndroidVersionCode;
        public long serverUnixMs, startsAtUnixMs, estimatedEndAtUnixMs;
        public string phase, maintenanceId;
    }
    public interface IServiceStatusQuery
    {
        bool IsDone { get; }
        bool Succeeded { get; }
        ServiceStatusSnapshot Result { get; }
        void Cancel();
    }
    public interface IServiceStatusProvider { IServiceStatusQuery Query(); }
    public sealed class ServiceStatusPolicy
    {
        // Flat, exact v1 wire contract: no duplicate/missing/foreign keys or numeric coercion.
        static readonly Regex Field=new Regex("\\G\\s*\"(?<key>[A-Za-z]+)\"\\s*:\\s*(?:(?<str>\"(?:[^\"\\\\\\x00-\\x1f]|\\\\(?:[\"\\\\/bfnrt]|u[0-9A-Fa-f]{4}))*\")|(?<num>-?(?:0|[1-9][0-9]*)))\\s*(?<end>[,}])",RegexOptions.CultureInvariant);
        public static bool ExactJsonFields(string json)
        {
            if(json==null||json.Length>4096)return false;
            json=json.Trim();if(json.Length<2||json[0]!='{')return false;
            var keys=new HashSet<string>(StringComparer.Ordinal){"schemaVersion","revision","serverUnixMs","phase","maintenanceId","startsAtUnixMs","estimatedEndAtUnixMs","minimumAndroidVersionCode"};
            int offset=1;
            while(offset<json.Length)
            {
                var m=Field.Match(json,offset);if(!m.Success)return false;
                string key=m.Groups["key"].Value;if(!keys.Remove(key))return false;
                bool text=key=="phase"||key=="maintenanceId";if(text!=m.Groups["str"].Success)return false;
                if(!text&&!long.TryParse(m.Groups["num"].Value,System.Globalization.NumberStyles.AllowLeadingSign,System.Globalization.CultureInfo.InvariantCulture,out _))return false;
                offset=m.Index+m.Length;
                if(m.Groups["end"].Value=="}")return keys.Count==0&&offset==json.Length;
            }
            return false;
        }
        public static bool Valid(ServiceStatusSnapshot s)
        {
            if(s==null||s.schemaVersion!=1||s.revision<1||s.minimumAndroidVersionCode<1||s.serverUnixMs<1||s.serverUnixMs>253402300799999L)return false;
            if(s.phase!="open"&&s.phase!="draining"&&s.phase!="maintenance")return false;
            if(s.maintenanceId==null||s.maintenanceId.Length>100||s.startsAtUnixMs<0||s.estimatedEndAtUnixMs<0)return false;
            foreach(char c in s.maintenanceId)if(!(char.IsLetterOrDigit(c)||c=='-'||c=='_'))return false;
            if(s.phase!="open" && (s.maintenanceId.Length==0||s.startsAtUnixMs<1))return false;
            if(s.estimatedEndAtUnixMs!=0&&s.estimatedEndAtUnixMs<s.startsAtUnixMs)return false;
            return true;
        }
        readonly IServiceStatusProvider provider;
        IServiceStatusQuery query;
        double deadline,receivedAt,nextPoll;
        bool failed;
        int highestRevision;
        public ServiceStatusSnapshot Snapshot { get; private set; }
        public bool Checking=>query!=null;
        public bool Verified { get; private set; }
        public bool Failed=>failed;
        public string Phase(double now) => Snapshot==null?"unknown":Snapshot.phase=="draining" && ServerNow(now)>=Snapshot.startsAtUnixMs?"maintenance":Snapshot.phase;
        public long ServerNow(double now)=>Snapshot==null?0:Snapshot.serverUnixMs+(long)(Math.Max(0,now-receivedAt)*1000);
        public long RemainingMs(double now)=>Snapshot==null?0:Math.Max(0,Snapshot.startsAtUnixMs-ServerNow(now));
        public bool BlocksApplication(double now)=>Snapshot==null || Phase(now)=="maintenance";
        public bool CanEnter(double now)=>Verified && !Checking && Phase(now)=="open";
        public ServiceStatusPolicy(IServiceStatusProvider provider){this.provider=provider;}
        public void Check(double now)
        {
            if(query!=null)return;
            Verified=false;failed=false;deadline=now+15;nextPoll=now+60;
            try{query=provider.Query();if(query==null)Fail();}catch{Fail();}
        }
        public void Suspend()
        {
            var old=query;query=null;Verified=false;
            try{old?.Cancel();}catch{}
        }
        public void Tick(double now)
        {
            if(query==null){if(now>=nextPoll)Check(now);return;}
            try
            {
                if(!query.IsDone){if(now>=deadline){query.Cancel();Fail();}return;}
                var result=query;query=null;
                var snapshot=result.Succeeded?result.Result:null;
                if(!Valid(snapshot)||snapshot.revision<highestRevision){Fail();return;}
                highestRevision=snapshot.revision;Snapshot=snapshot;receivedAt=now;Verified=true;failed=false;
            }
            catch{Fail();}
        }
        void Fail(){query=null;Verified=false;failed=true;}
    }
}
