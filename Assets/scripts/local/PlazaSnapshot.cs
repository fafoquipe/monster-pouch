using System;

namespace MonsterPouch.Local
{
    // Display-only snapshots. A balance never authorizes a local wallet write.
    public sealed class PlazaSnapshot
    {
        readonly PlazaMember[] members, world, requests;
        readonly PlazaListing[] directory;
        readonly PlazaMessage[] messages;
        readonly PlazaEvent[] events;
        public string Self { get; }
        public long Balance { get; }
        public long Revision { get; }
        public string Room { get; }
        public string Title { get; }
        public int Flag { get; }
        public bool Accepted { get; }
        public PlazaMember[] Members => (PlazaMember[])members.Clone();
        public PlazaMessage[] Messages => (PlazaMessage[])messages.Clone();
        public PlazaEvent[] Events => (PlazaEvent[])events.Clone();
        public PlazaMember[] World => (PlazaMember[])world.Clone();
        public string Access { get; }
        public string Description { get; }
        public long Minimum { get; }
        public long PolicyRevision { get; }
        public PlazaListing[] Directory => (PlazaListing[])directory.Clone();
        public PlazaMember[] Requests => (PlazaMember[])requests.Clone();
        public PlazaSnapshot(string self,long balance,long revision,string room,string title,int flag,bool accepted,
            PlazaMember[] members,PlazaMessage[] messages,PlazaMember[] world,string access="",PlazaListing[] directory=null,
            PlazaMember[] requests=null,string description="",long minimum=0,long policyRevision=0,PlazaEvent[] events=null)
        {
            Self=self;Balance=balance;Revision=revision;Room=room;Title=title;Flag=flag;Accepted=accepted;
            this.members=(PlazaMember[])(members??throw new ArgumentNullException(nameof(members))).Clone();
            this.messages=(PlazaMessage[])(messages??throw new ArgumentNullException(nameof(messages))).Clone();
            this.events=(PlazaEvent[])(events??Array.Empty<PlazaEvent>()).Clone();
            this.world=(PlazaMember[])(world??throw new ArgumentNullException(nameof(world))).Clone();
            Access=access;Description=description;Minimum=minimum;PolicyRevision=policyRevision;
            this.directory=(PlazaListing[])(directory??Array.Empty<PlazaListing>()).Clone();
            this.requests=(PlazaMember[])(requests??Array.Empty<PlazaMember>()).Clone();
        }
    }
    public sealed class PlazaListing
    {
        readonly PlazaMember[] members;
        public string Id { get; }
        public string Title { get; }
        public int Flag { get; }
        public string Access { get; }
        public long Total { get; }
        public bool Pending { get; }
        public long Ticket { get; }
        public PlazaMember[] Members => (PlazaMember[])members.Clone();
        public string Description { get; }
        public long Minimum { get; }
        public PlazaListing(string id,string title,int flag,string access,long total,bool pending,PlazaMember[] members,string description="",long ticket=0,long minimum=0)
        {
            Id=id;Title=title;Flag=flag;Access=access;Total=total;Pending=pending;Ticket=ticket;Description=description;Minimum=minimum;
            this.members=(PlazaMember[])(members??throw new ArgumentNullException(nameof(members))).Clone();
        }
    }
    public sealed class PlazaMember
    {
        public string Id { get; }
        public string Name { get; }
        public string Avatar { get; }
        public long Trophies { get; }
        public bool Owner { get; }
        public string Role { get; }
        public bool Blocked { get; }
        public long Ticket { get; }
        public PlazaMember(string id,string name,string avatar,long trophies,bool owner,bool blocked,long ticket=0,string role=null)
        { Id=id;Name=name;Avatar=avatar;Trophies=trophies;Owner=owner;Blocked=blocked;Ticket=ticket;Role=role??(owner?"owner":"member"); }
    }
    public sealed class PlazaMessage
    {
        public string Id { get; }
        public string Author { get; }
        public string Text { get; }
        public long Time { get; }
        public PlazaMessage(string id,string author,string text,long time)
        { Id=id;Author=author;Text=text;Time=time; }
    }
    public sealed class PlazaEvent
    {
        public string Id { get; }
        public string Kind { get; }
        public string Name { get; }
        public string By { get; }
        public long Minimum { get; }
        public long Time { get; }
        public PlazaEvent(string id,string kind,string name,string by,long minimum,long time)
        { Id=id;Kind=kind;Name=name;By=by;Minimum=minimum;Time=time; }
    }
}
