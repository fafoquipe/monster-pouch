using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Gameplay.Profiles
{
    public enum EconomyCharacterCategory { Erony, Leader, Whelp, Monster }

    // Stable acquisition groups shared by Brief, Road, cases and machines.
    // Equipment slots and all combat values remain in the existing character definitions.
    public static class EconomyCharacterCatalog
    {
        public const int Version = 1;
        static readonly string[] Factions = { "naturalis", "aquarion", "geothar", "volkanar", "aireola" };
        static readonly string[][] Members = {
            "anuik,flo,rosie,kayon,kazuru,cael,guarda-veterano,arboreo,antidota".Split(','),
            "bugaloo,suki,pokrak,tokoro,tsu,hymay,drayven,titanica,jabalinero,maestro-de-las-mareas".Split(','),
            "tauris,trimol,blotan,atong,korran,golem-tectonico,la-minera,protectora-del-mausoleo".Split(','),
            "popow,gochan,jazar,atori,serya,legionario,dagata,canonero-del-orvek".Split(','),
            "sepora,stein,aky,bugui,martio,alveyr,zephalontropo,alboguera,palista".Split(',')
        };
        static readonly Dictionary<string,string> Membership = CreateMembership();
        static Dictionary<string,string> CreateMembership()
        {
            var map = new Dictionary<string,string>(StringComparer.Ordinal);
            for (int i=0;i<Factions.Length;i++) foreach(string id in Members[i]) map.Add(id,Factions[i]);
#if !ERONYA_BOT_BETA
            map.Add("miko","naturalis"); // UI and category only. No new random drops.
#endif
            return map;
        }
        public static GuestProgressionWorld[] Worlds => Factions.Select((id,i)=>new GuestProgressionWorld {
            Id=id, BoardId=id, StartTrophies=i*300, EndTrophies=(i+1)*300,
            CharacterIds=Members[i].OrderBy(x=>x,StringComparer.Ordinal).ToArray()
        }).ToArray();
        public static string FactionOf(string id) => id!=null&&Membership.TryGetValue(id,out var faction)?faction:null;
        public static EconomyCharacterCategory CategoryOf(UnitDefinition unit)
        {
            if(unit==null||!Membership.ContainsKey(unit.Id??"")) throw new ArgumentException("Unknown economy character.");
            bool eronya=EronyaRoster.IsId(unit.Id);
            return unit.IsMonster?(eronya?EconomyCharacterCategory.Leader:EconomyCharacterCategory.Monster):
                eronya?EconomyCharacterCategory.Erony:EconomyCharacterCategory.Whelp;
        }
        public static void Validate(MatchConfig catalogue)
        {
            int extra=catalogue?.Units?.Any(u=>u?.Id=="miko")==true?1:0;
            if(catalogue?.Units==null||catalogue.Units.Length!=44+extra||catalogue.Units.Any(u=>u==null)||
                catalogue.Units.Select(u=>u.Id).Distinct(StringComparer.Ordinal).Count()!=44+extra||
                catalogue.Units.Any(u=>FactionOf(u.Id)==null)) throw new InvalidOperationException("Economy requires unique known characters.");
            int[] expected={15,5,18+extra,6};
            for(int type=0;type<expected.Length;type++)
                if(catalogue.Units.Count(u=>(int)CategoryOf(u)==type)!=expected[type])
                    throw new InvalidOperationException("Economy category count differs from the approved roster.");
            int[,] factionTypes={{3,1,3+extra,2},{3,1,5,1},{3,1,3,1},{3,1,3,1},{3,1,4,1}};
            for(int i=0;i<Factions.Length;i++) for(int type=0;type<4;type++)
                if(catalogue.Units.Count(u=>FactionOf(u.Id)==Factions[i]&&(int)CategoryOf(u)==type)!=factionTypes[i,type])
                    throw new InvalidOperationException("Economy faction/type distribution differs from the approved roster.");
        }
    }
}
