using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    public enum CollectionOrder { Faction, Type, Cost }

    // Read-only presentation: ownership affects position, never eligibility or saved decks.
    public sealed class FactionCollectionLayout
    {
        public sealed class Group
        {
            public string Id, Faction, TitleEs, TitleEn;
            public Rect Header;
            public int FirstIndex, Count;
            public bool LockedSection;
            public string Title(bool spanish) => spanish ? TitleEs : TitleEn;
        }
        public const int Columns=4;
        public const float CardWidth=112,CardHeight=152,ColumnStride=124,RowStride=164,HeaderHeight=48;
        public UnitDefinition[] Units{get;private set;}
        public Rect[] Cells{get;private set;}
        public Group[] Groups{get;private set;}
        public float Height{get;private set;}
        public static CollectionOrder Next(CollectionOrder order) => (CollectionOrder)(((int)order+1)%3);
        public static string OrderLabel(CollectionOrder order,bool spanish) => order==CollectionOrder.Type ? (spanish?"Tipo":"Type") :
            order==CollectionOrder.Cost ? (spanish?"Costo":"Cost") : (spanish?"Facción":"Faction");
        public static int TypeRank(UnitDefinition unit) => unit.IsMonster ? (EronyaRoster.IsId(unit.Id)?0:1) : (EronyaRoster.IsId(unit.Id)?2:3);
        public static int DeploymentCost(UnitDefinition unit) => unit.IsMonster?0:Math.Max(0,unit.BaseCost);
        static readonly string[] TypeEs={"Héroes · Líderes","Héroes · Monsters","Piezas · Eronys","Piezas · Whelps"};
        static readonly string[] TypeEn={"Heroes · Leaders","Heroes · Monsters","Pieces · Eronys","Pieces · Whelps"};

        public static FactionCollectionLayout Build(IEnumerable<UnitDefinition> source,bool? heroes,string filter,
            CollectionOrder order=CollectionOrder.Faction,Func<UnitDefinition,bool> unlocked=null)
        {
            var selected=heroes.HasValue?BriefCollectionFilter.Select(source,heroes.Value,filter):
                BriefCollectionFilter.Select(source,true,filter).Concat(BriefCollectionFilter.Select(source,false,filter)).ToArray();
            var available=selected.Where(u=>unlocked==null||unlocked(u)).ToArray();
            var locked=selected.Where(u=>unlocked!=null&&!unlocked(u)).ToArray();
            var units=new List<UnitDefinition>();var cells=new List<Rect>();var groups=new List<Group>();float top=4;
            void Add(Group group,UnitDefinition[] members)
            {
                group.Header=new Rect(0,top,484,HeaderHeight);group.FirstIndex=units.Count;
                group.Count=group.LockedSection?locked.Length:members.Length;
                groups.Add(group);top+=HeaderHeight+8;
                for(int i=0;i<members.Length;i++){units.Add(members[i]);cells.Add(new Rect(i%Columns*ColumnStride,top+i/Columns*RowStride,CardWidth,CardHeight));}
                top+=Mathf.CeilToInt(members.Length/(float)Columns)*RowStride+(members.Length>0?14:0);
            }
            UnitDefinition[] ByType(IEnumerable<UnitDefinition> members) => members.OrderBy(TypeRank)
                .ThenBy(u=>u.DisplayName,StringComparer.CurrentCultureIgnoreCase).ThenBy(u=>u.Id,StringComparer.Ordinal).ToArray();
            void Section(UnitDefinition[] members,string prefix)
            {
                if(order==CollectionOrder.Type)
                {
                    for(int type=0;type<4;type++)
                    {
                        var chunk=ByType(members.Where(u=>TypeRank(u)==type));if(chunk.Length==0)continue;
                        Add(new Group{Id=prefix+"type-"+type,TitleEs=TypeEs[type],TitleEn=TypeEn[type]},chunk);
                    }
                }
                else if(order==CollectionOrder.Cost)
                {
                    var leaders=ByType(members.Where(u=>u.IsMonster));
                    if(leaders.Length>0)Add(new Group{Id=prefix+"heroes",TitleEs="Héroes",TitleEn="Heroes"},leaders);
                    foreach(var chunk in members.Where(u=>!u.IsMonster).GroupBy(DeploymentCost).OrderBy(g=>g.Key))
                        Add(new Group{Id=prefix+"cost-"+chunk.Key,TitleEs="Costo "+chunk.Key,TitleEn="Cost "+chunk.Key},ByType(chunk));
                }
                else foreach(string faction in BriefCollectionFilter.FactionIds.Concat(new[]{BriefCollectionFilter.All}))
                {
                    var chunk=ByType(members.Where(u=>BriefCollectionFilter.FactionOf(u.Id)==faction));if(chunk.Length==0)continue;
                    Add(new Group{Id=prefix+faction,Faction=faction,
                        TitleEs=faction==BriefCollectionFilter.All?"Sin facción":BriefCollectionFilter.Label(faction,true),
                        TitleEn=faction==BriefCollectionFilter.All?"Unassigned":BriefCollectionFilter.Label(faction,false)},chunk);
                }
            }
            Section(available,"");
            if(locked.Length>0)
            {
                Add(new Group{Id="locked",LockedSection=true,TitleEs="No desbloqueados",TitleEn="Not unlocked"},Array.Empty<UnitDefinition>());
                Section(locked,"locked/");
            }
            return new FactionCollectionLayout{Units=units.ToArray(),Cells=cells.ToArray(),Groups=groups.ToArray(),Height=top};
        }
        public static string Leader(string faction)=>faction=="naturalis"?"cael":faction=="aquarion"?"drayven":faction=="geothar"?"korran":faction=="volkanar"?"serya":faction=="aireola"?"alveyr":null;
    }
}
