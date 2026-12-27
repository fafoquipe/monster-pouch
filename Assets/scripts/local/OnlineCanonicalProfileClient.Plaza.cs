using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MonsterPouch.Local
{
    public sealed partial class OnlineCanonicalProfileClient
    {
        public const int PlazaMaxResponseBytes=131072;
        public const int PlazaCreationCost=5;
        // Fail closed instead of forgetting mutation keys and allowing conflicting retries.
        const int PlazaMaxIntents=1024;
        readonly Dictionary<string,(string Body,long Started)> plazaIntents=new Dictionary<string,(string,long)>(StringComparer.Ordinal);
        // The server retains mutation receipts for ten minutes. Leave ample headroom for transport
        // and include time suspended on Android, even if the timer for an individual attempt stalled.
        internal static bool PlazaIntentCurrent(long started,long now)=>now>=started&&now-started<5*TimeSpan.TicksPerMinute;
        string plazaSelf;
        long plazaRevision=-1;
        public Task<PlazaSnapshot> PlazaAsync(string action,string requestId,string room,string name,string avatar,
            string text,string target,int flag,long revision,CancellationToken cancel=default)
        {
            Guard();
            if(!OnlineCanonicalProfileWire.Hash(requestId,32)||room==null||name==null||avatar==null||text==null||target==null||
                flag<0||flag>8||revision<0||revision>OnlineCanonicalProfileWire.Max||!PlazaAvatar(avatar))
                throw new ArgumentException("plaza-invalid-request");
            bool root=action=="view"||action=="create";
            bool targetAction=action=="block"||action=="unblock"||action=="report"||action=="remove"||action=="kick";
            if(!(root||action=="join"||action=="leave"||action=="rules"||action=="send"||action=="flag"||targetAction)||
                (root?room.Length!=0:!PlazaWire.Room(room))||
                (action=="create"?!PlazaWire.Plain(text,3,22):action=="send"?!PlazaWire.Plain(text,1,180):
                 action=="rules"?text!="plaza-rules-1":text.Length!=0)||
                (targetAction?!PlazaWire.Id(target):target.Length!=0)||
                (action!="create"&&revision!=0)||(action!="create"&&action!="flag"&&flag!=0))
                throw new ArgumentException("plaza-invalid-request");
            // Public identity is presentation only; malformed requested names use the safe fallback.
            if(!PlazaWire.Plain(name,1,20))name="Jugador";
            string body="{\"action\":"+Q(action)+",\"requestId\":"+Q(requestId)+",\"room\":"+Q(room)+",\"name\":"+Q(name)+
                ",\"avatar\":"+Q(avatar)+",\"text\":"+Q(text)+",\"target\":"+Q(target)+",\"flag\":"+flag.ToString(CultureInfo.InvariantCulture)+
                ",\"revision\":"+revision.ToString(CultureInfo.InvariantCulture)+"}";
            return PlazaCoreAsync(action,requestId,room,body,cancel);
        }
        bool PlazaAvatar(string value)=>value=="profile-neutral"||catalogue.Find(value)!=null;
        async Task<PlazaSnapshot> PlazaCoreAsync(string action,string requestId,string room,string body,CancellationToken cancel,
            bool directory=false,bool roles=false,bool settings=false,bool events=false)
        {
            long started=DateTime.UtcNow.Ticks;
            await serial.WaitAsync(cancel);
            try
            {
                Guard();cancel.ThrowIfCancellationRequested();
                if(Encoding.UTF8.GetByteCount(body)>MaxRequestBytes)throw new OnlineCanonicalProfileFault("canonical-request-too-large");
                if(plazaIntents.TryGetValue(requestId,out var prior))
                {
                    if(prior.Body!=body)throw new OnlineCanonicalProfileFault("plaza-idempotency-conflict");
                    started=prior.Started;
                }
                else if(action!="view")
                {
                    if(plazaIntents.Count>=PlazaMaxIntents)throw new OnlineCanonicalProfileFault("plaza-intent-capacity");
                    plazaIntents.Add(requestId,(body,started));
                }
                using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel,lifetime.Token))
                {
                    stop.CancelAfter(8000);
                    string token=await TokenAsync(stop.Token);OnlineAuthorityResponse response;
                    if(settings&&action!="view"&&!PlazaIntentCurrent(started,DateTime.UtcNow.Ticks))
                        throw new OnlineCanonicalProfileFault("plaza_stale",409);
                    try { response=await transport.PostAsync(endpoint+"/v2/match/plaza",token,body,PlazaMaxResponseBytes,stop.Token); }
                    catch(OperationCanceledException){throw new OperationCanceledException("canonical-request-canceled",stop.Token);}
                    catch(Exception){throw new OnlineCanonicalProfileFault("canonical-transport-unavailable");}
                    stop.Token.ThrowIfCancellationRequested();await TokenAsync(stop.Token);
                    if(response==null||response.Body==null||response.ContentType==null||
                        !response.ContentType.Split(';')[0].Trim().Equals("application/json",StringComparison.OrdinalIgnoreCase)||
                        Encoding.UTF8.GetByteCount(response.Body)>PlazaMaxResponseBytes)
                        throw new OnlineCanonicalProfileFault("invalid-plaza-response");
                    try
                    {
                        if(response.Status!=200)
                        {
                            var error=OnlineAuthorityJson.Parse(response.Body,1024);error.Keys("error");string code=error.Get("error").String();
                            string[] known={"plaza_insufficient","plaza_stale","plaza_missing","plaza_already_member","plaza_full","plaza_rules",
                                "plaza_restricted","plaza_invalid","plaza_rate","plaza_forbidden","plaza_unavailable"};
                            throw new OnlineCanonicalProfileFault(known.Contains(code)||settings&&code=="plaza_trophies"?code:"canonical-server-rejected",
                                response.Status>=400&&response.Status<=599?response.Status:0);
                        }
                        var snapshot=PlazaWire.Read(response.Body,PlazaAvatar,directory,roles,settings,events);
                        PlazaWire.Require(plazaSelf==null||plazaSelf==snapshot.Self);
                        PlazaWire.Require(snapshot.Revision>=plazaRevision&&(Last==null||snapshot.Revision>=Last.Revision));
                        if(Last!=null&&snapshot.Revision==Last.Revision)PlazaWire.Require(snapshot.Balance==Last.EarnedSaturnkens);
                        if(directory)
                        {
                            if(action=="apply"||action=="withdraw"||action=="leave")PlazaWire.Require(snapshot.Room.Length==0);
                            else if(action=="create"||action=="enter")PlazaWire.Require(snapshot.Room.Length!=0);
                            else if(action!="view")PlazaWire.Require(snapshot.Room==room);
                        }
                        else if(action=="join"||action!="view"&&action!="create"&&action!="leave")PlazaWire.Require(snapshot.Room==room);
                        if(action=="leave")PlazaWire.Require(snapshot.Room.Length==0);
                        stop.Token.ThrowIfCancellationRequested();Guard();
                        plazaSelf=snapshot.Self;plazaRevision=snapshot.Revision;
                        return snapshot;
                    }
                    catch(OnlineCanonicalProfileFault){throw;}
                    catch(OperationCanceledException){throw new OperationCanceledException("canonical-request-canceled",stop.Token);}
                    catch(Exception){throw new OnlineCanonicalProfileFault("invalid-plaza-response");}
                }
            }
            finally {serial.Release();}
        }
    }
    internal static class PlazaWire
    {
        internal static void Require(bool valid){if(!valid)throw new OnlineCanonicalProfileFault("invalid-plaza-response");}
        internal static bool Id(string value)=>value!=null&&value.Length>=3&&value.Length<=64&&
            value.All(c=>c>='A'&&c<='Z'||c>='a'&&c<='z'||c>='0'&&c<='9'||c=='_'||c=='-');
        internal static bool Room(string value)=>value!=null&&value.Length==10&&value.All(c=>c>='A'&&c<='Z'||c>='2'&&c<='9');
        internal static bool Plain(string value,int min,int max)
        {
            if(value==null||value.Length>max*2||value.Length==0||value!=value.Trim())return false;
            int count=0;
            for(int i=0;i<value.Length;i++)
            {
                char c=value[i];var category=char.GetUnicodeCategory(value,i);
                if(c=='<'||c=='>'||char.IsControl(c)||category==UnicodeCategory.Format||category==UnicodeCategory.LineSeparator||category==UnicodeCategory.ParagraphSeparator)return false;
                if(char.IsHighSurrogate(c)){if(i+1>=value.Length||!char.IsLowSurrogate(value[i+1]))return false;i++;}
                else if(char.IsLowSurrogate(c))return false;
                count++;
            }
            return count>=min&&count<=max;
        }
        internal static bool RoleAction(string action)=>action=="member"||action=="veteran"||action=="deputy";
        internal static bool PolicyAction(string action)=>action=="minimum"||action=="access"||action=="retitle"||RoleAction(action);
        internal static bool TicketAction(string action)=>action=="approve"||action=="reject"||action=="withdraw";
        internal static bool MinimumText(string text)=>text!=null&&text.Length>=1&&text.Length<=7&&
            (text.Length==1||text[0]!='0')&&text.All(c=>c>='0'&&c<='9');
        internal static PlazaSnapshot Read(string body,Func<string,bool> avatar,bool directory=false,bool roles=false,bool settings=false,bool events=false)
        {
            Require((!roles||directory)&&(!settings||roles)&&(!events||settings));
            var root=OnlineAuthorityJson.Parse(body,OnlineCanonicalProfileClient.PlazaMaxResponseBytes,10000,8);
            const string basic="self,balance,revision,room,title,flag,accepted,members,messages,world";
            const string extended=basic+",access,directory,requests,description";
            const string policy=extended+",minimum,policyRevision";
            root.Keys(events?policy+",events":settings?policy:directory?extended:basic);
            string self=root.Get("self").String(),room=root.Get("room").String(),title=root.Get("title").String();
            Require(Id(self)&&(room.Length==0||Room(room)));
            long balance=root.Get("balance").Integer(),revision=root.Get("revision").Integer();
            int flag=(int)root.Get("flag").Integer(0,8);bool accepted=root.Get("accepted").Boolean();
            var members=Members(root.Get("members"),20,false,avatar,roles:roles);var world=Members(root.Get("world"),100,true,avatar);
            var nodes=root.Get("messages").Array();Require(nodes.Count<=40);
            var messages=new List<PlazaMessage>();var ids=new HashSet<string>(StringComparer.Ordinal);long last=0;
            foreach(var node in nodes)
            {
                node.Keys("id,author,text,time");string id=node.Get("id").String(),author=node.Get("author").String(),text=node.Get("text").String();
                long time=node.Get("time").Integer();
                Require(Id(id)&&ids.Add(id)&&members.Any(m=>m.Id==author&&!m.Blocked)&&Plain(text,1,180)&&time>=last);
                messages.Add(new PlazaMessage(id,author,text,time));last=time;
            }
            if(room.Length==0)Require(title.Length==0&&flag==0&&!accepted&&members.Length==0&&messages.Count==0);
            else Require(Plain(title,3,22)&&members.Any(m=>m.Id==self&&!m.Blocked)&&members.Count(m=>m.Owner)==1);
            if(!directory)return new PlazaSnapshot(self,balance,revision,room,title,flag,accepted,members,messages.ToArray(),world);
            var notices=events?Events(root.Get("events"),room.Length!=0&&accepted,ids):Array.Empty<PlazaEvent>();
            string access=root.Get("access").String(),description=root.Get("description").String();
            Require(Description(description));
            long minimum=settings?root.Get("minimum").Integer(0,9999999):0;
            long policyRevision=settings?root.Get("policyRevision").Integer():0;
            if(settings)Require(room.Length==0?minimum==0&&policyRevision==0:policyRevision>0);
            var listings=Listings(root.Get("directory"),avatar,roles,settings);var requests=Members(root.Get("requests"),20,false,avatar,true);
            Require(requests.All(m=>!m.Owner&&!m.Blocked&&!members.Any(existing=>existing.Id==m.Id)));
            if(room.Length==0)Require(access.Length==0&&description.Length==0&&requests.Length==0);
            else Require(Access(access)&&listings.Length==0&&(requests.Length==0||access=="request"&&members.Any(m=>m.Id==self&&
                (m.Owner||roles&&(m.Role=="deputy"||m.Role=="veteran")))));
            return new PlazaSnapshot(self,balance,revision,room,title,flag,accepted,members,messages.ToArray(),world,
                access,listings,requests,description,minimum,policyRevision,notices);
        }
        // System notices share the chat's ID space, but can outlive a member and have their own chronology.
        static PlazaEvent[] Events(OnlineAuthorityJson node,bool allowed,HashSet<string> ids)
        {
            var nodes=node.Array();Require(nodes.Count<=(allowed?24:0));
            var result=new PlazaEvent[nodes.Count];long last=0;
            for(int i=0;i<nodes.Count;i++)
            {
                var n=nodes[i];n.Keys("id,kind,name,by,minimum,time");
                string id=n.Get("id").String(),kind=n.Get("kind").String(),name=n.Get("name").String(),by=n.Get("by").String();
                Require(id.Length==34&&id.StartsWith("e_",StringComparison.Ordinal)&&OnlineCanonicalProfileWire.Hash(id.Substring(2),32)&&ids.Add(id));
                Require(kind=="join"||kind=="leave"||kind=="kick"||kind=="below");
                Require(Plain(name,1,20)&&(kind=="kick"?Plain(by,1,20):by.Length==0));
                long minimum=n.Get("minimum").Integer(0,9999999),time=n.Get("time").Integer();
                Require((kind=="below"?minimum>0:minimum==0)&&time>=last);
                result[i]=new PlazaEvent(id,kind,name,by,minimum,time);last=time;
            }
            return result;
        }
        internal static bool Access(string value)=>value=="open"||value=="code"||value=="request";
        internal static bool ListingId(string value)=>value!=null&&value.StartsWith("g_",StringComparison.Ordinal)&&
            value.Length==34&&OnlineCanonicalProfileWire.Hash(value.Substring(2),32);
        internal static bool Description(string value)=>value!=null&&(value.Length==0||Plain(value,1,120));
        static PlazaListing[] Listings(OnlineAuthorityJson node,Func<string,bool> avatar,bool roles,bool settings)
        {
            var nodes=node.Array();Require(nodes.Count<=20);var listings=new List<PlazaListing>();
            var ids=new HashSet<string>(StringComparer.Ordinal);int pendingCount=0;
            foreach(var n in nodes)
            {
                const string fields="id,title,flag,access,total,pending,members,description,ticket";
                n.Keys(settings?fields+",minimum":fields);
                long minimum=settings?n.Get("minimum").Integer(0,9999999):0;
                string id=n.Get("id").String(),title=n.Get("title").String(),access=n.Get("access").String(),description=n.Get("description").String();
                int flag=(int)n.Get("flag").Integer(0,8);long total=n.Get("total").Integer();bool pending=n.Get("pending").Boolean();
                var members=Members(n.Get("members"),20,false,avatar,roles:roles);
                Require(ListingId(id)&&ids.Add(id)&&Plain(title,3,22)&&Access(access)&&Description(description)&&
                    (!pending||access=="request")&&members.Length>0&&members.Count(m=>m.Owner)==1&&members.All(m=>!m.Blocked));
                long sum=0;
                foreach(var m in members){Require(m.Trophies<=OnlineCanonicalProfileWire.Max-sum);sum+=m.Trophies;}
                long ticket=n.Get("ticket").Integer();Require(ticket>=0 && pending==(ticket>0));
                Require(total==sum);if(pending)pendingCount++;
                listings.Add(new PlazaListing(id,title,flag,access,total,pending,members,description,ticket,minimum));
            }
            Require(pendingCount<=1);return listings.ToArray();
        }
        internal static PlazaMember[] Members(OnlineAuthorityJson node,int max,bool ranking,Func<string,bool> avatar,bool applying=false,bool roles=false)
        {
            Require(!roles||!ranking&&!applying);
            var nodes=node.Array();Require(nodes.Count<=max);var members=new List<PlazaMember>();var ids=new HashSet<string>(StringComparer.Ordinal);
            long previous=OnlineCanonicalProfileWire.Max;string previousId=null;
            foreach(var n in nodes)
            {
                n.Keys(applying?"id,name,avatar,trophies,owner,blocked,ticket":roles?"id,name,avatar,trophies,owner,blocked,role":
                    "id,name,avatar,trophies,owner,blocked");string id=n.Get("id").String(),name=n.Get("name").String(),image=n.Get("avatar").String();
                long trophies=n.Get("trophies").Integer();bool owner=n.Get("owner").Boolean(),blocked=n.Get("blocked").Boolean();
                string role=roles?n.Get("role").String():owner?"owner":"member";
                Require((role=="owner"||role=="deputy"||role=="veteran"||role=="member")&&owner==(role=="owner"));
                Require(Id(id)&&ids.Add(id)&&Plain(name,1,20)&&avatar(image)&&(!ranking||trophies>=1500&&!owner&&!blocked)&&
                    (trophies<previous||trophies==previous&&(previousId==null||StringComparer.Ordinal.Compare(previousId,id)<0)));
                long ticket=applying?n.Get("ticket").Integer():0;
                Require(!applying || ticket>0 && !members.Any(m=>m.Ticket==ticket));
                members.Add(new PlazaMember(id,name,image,trophies,owner,blocked,ticket,role));previous=trophies;previousId=id;
            }
            Require(!roles||members.Count(m=>m.Role=="deputy")<=1);
            return members.ToArray();
        }
    }
}
