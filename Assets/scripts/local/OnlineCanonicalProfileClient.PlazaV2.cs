using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace MonsterPouch.Local
{
    public sealed partial class OnlineCanonicalProfileClient
    {
        public Task<PlazaSnapshot> PlazaV2Async(string action,string requestId,string room,string name,string avatar,
            string text,string target,int flag,long revision,CancellationToken cancel=default,string description="")
        {
            Guard();
            if(!OnlineCanonicalProfileWire.Hash(requestId,32)||room==null||name==null||avatar==null||text==null||target==null||
                flag<0||flag>8||revision<0||revision>OnlineCanonicalProfileWire.Max||!PlazaAvatar(avatar)||
                !PlazaWire.Description(description)||(action!="create"&&description.Length!=0))
                throw new ArgumentException("plaza-invalid-request");
            bool root=action=="view"||action=="create"||action=="enter"||action=="apply"||action=="withdraw";
            bool publicTarget=action=="enter"||action=="apply"||action=="withdraw";
            bool memberTarget=action=="block"||action=="unblock"||action=="report"||action=="remove"||action=="kick"||
                action=="approve"||action=="reject"||PlazaWire.RoleAction(action);
            bool needsRevision=PlazaWire.TicketAction(action)||PlazaWire.PolicyAction(action);
            bool modeTarget=action=="access"||action=="create";
            if(!(root||action=="join"||action=="leave"||action=="rules"||action=="send"||action=="flag"||action=="access"||action=="minimum"||action=="describe"||action=="retitle"||memberTarget)||
                (root?room.Length!=0:!PlazaWire.Room(room))||
                (action=="create"||action=="retitle"?!PlazaWire.Plain(text,3,22):action=="send"?!PlazaWire.Plain(text,1,180):
                 action=="rules"?text!="plaza-rules-1":action=="describe"?!PlazaWire.Description(text):
                 action=="minimum"?!PlazaWire.MinimumText(text):text.Length!=0)||
                (publicTarget?!PlazaWire.ListingId(target):memberTarget?!PlazaWire.Id(target):
                 modeTarget?!(PlazaWire.Access(target)||action=="create"&&target.Length==0):target.Length!=0)||
                (needsRevision?revision<=0:action!="create"&&revision!=0)||(action!="create"&&action!="flag"&&flag!=0))
                throw new ArgumentException("plaza-invalid-request");
            if(!PlazaWire.Plain(name,1,20))name="Jugador";
            string body="{\"action\":"+Q(action)+",\"requestId\":"+Q(requestId)+",\"room\":"+Q(room)+",\"name\":"+Q(name)+
                ",\"avatar\":"+Q(avatar)+",\"text\":"+Q(text)+",\"target\":"+Q(target)+",\"flag\":"+flag.ToString(CultureInfo.InvariantCulture)+
                ",\"revision\":"+revision.ToString(CultureInfo.InvariantCulture)+",\"directory\":true,\"roles\":true,\"settings\":true,\"events\":true"+
                (action=="create"?",\"description\":"+Q(description):"")+"}";
            return PlazaCoreAsync(action,requestId,room,body,cancel,directory:true,roles:true,settings:true,events:true);
        }
    }
}
