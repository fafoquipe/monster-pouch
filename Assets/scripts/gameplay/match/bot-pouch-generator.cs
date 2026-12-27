using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;

namespace MonsterPouch.Gameplay.Match
{
    /// <summary>A detached, validated team choice. Combat decisions do not depend on how it was generated.</summary>
    public sealed class BotPouchSelection
    {
        public string MonsterId { get; }
        public IReadOnlyList<string> WhelpIds { get; }

        internal BotPouchSelection(string monsterId, string[] whelpIds)
        {
            MonsterId = monsterId;
            WhelpIds = new ReadOnlyCollection<string>(whelpIds);
        }
    }

    /// <summary>Seeded bot roster generation, kept separate from purchasing, placement and combat AI.</summary>
    public static class BotPouchGenerator
    {
        // Compatibility for authored test catalogues. Production always uses CreateForTrophies.
        public static BotPouchSelection Create(MatchConfig config, int seed, string excludedMonsterId = null)
            => CreateEligible(config,seed,null,excludedMonsterId,new BotPreparationSettings());

        public static BotPouchSelection CreateForTrophies(MatchConfig config, int seed, long currentTrophies,
            string excludedMonsterId = null, BotPreparationSettings settings = null)
            => CreateEligible(config,seed,EligibleIds(currentTrophies),excludedMonsterId,
                settings ?? new BotPreparationSettings());

        public static HashSet<string> EligibleIds(long currentTrophies)
        {
            // Current progress, not the highest historic score, selected cosmetic map or private inventory.
            long trophies=Math.Max(0,currentTrophies);
            var eligible=new HashSet<string>(StringComparer.Ordinal);
            foreach(var world in GuestProgressionCatalogue.Worlds)
            {
                if(world.StartTrophies>trophies)continue;
                eligible.UnionWith(world.CharacterIds);
#if !ERONYA_BOT_BETA
                // Miko belongs to Naturalis but is unlocked by a victory, not by a random drop.
                // Use his faction here without granting him to the player or editing reward pools.
                if(world.Id==EconomyCharacterCatalog.FactionOf(MikoDefinition.Id))eligible.Add(MikoDefinition.Id);
#endif
            }
            return eligible;
        }

        static BotPouchSelection CreateEligible(MatchConfig config,int seed,HashSet<string> eligible,
            string excludedMonsterId,BotPreparationSettings settings)
        {
            if(config==null)throw new ArgumentNullException(nameof(config));
            var heroes=new List<string>();var pieces=new List<string>();
            foreach(var definition in config.Units ?? Array.Empty<UnitDefinition>())
            {
                if(definition==null || string.IsNullOrWhiteSpace(definition.Id) ||
                    eligible!=null && !eligible.Contains(definition.Id))continue;
                if(definition.IsMonster)heroes.Add(definition.Id);
                else if(definition.Tricks?.Length==3 && Array.TrueForAll(definition.Tricks,t=>t!=null))pieces.Add(definition.Id);
            }
            if(heroes.Count==0 || pieces.Count==0)
                throw new ArgumentException("El catálogo de esta arena necesita un héroe y una pieza disponibles.",nameof(config));
            heroes.Sort(StringComparer.Ordinal);pieces.Sort(StringComparer.Ordinal);
            var random=new System.Random(seed);
            // Choose narrative category first: excluding the player's sole leader must not force 100% Monsters.
            var heroPool=ChooseGroup(heroes,settings.EronyaHeroPercent,random);
            var alternatives=heroPool.Where(id=>!string.Equals(id,excludedMonsterId,StringComparison.Ordinal)).ToList();
            if(alternatives.Count>0)heroPool=alternatives;
            string hero=heroPool[random.Next(heroPool.Count)];
            var requested=new List<string>();
            while(requested.Count<config.SelectionLimit && pieces.Count>0)
            {
                var pool=ChooseGroup(pieces,settings.EronyaPiecePercent,random);
                string id=pool[random.Next(pool.Count)];requested.Add(id);pieces.Remove(id);
            }
            if(!config.TryResolveWhelpSelection(requested,out string[] selected,out string reason))
                throw new ArgumentException(reason,nameof(config));
            return new BotPouchSelection(hero,selected);
        }

        static List<string> ChooseGroup(List<string> ids,int eronyaPercent,System.Random random)
        {
            var eronya=ids.Where(EronyaRoster.IsId).ToList();
            var legacy=ids.Where(id=>!EronyaRoster.IsId(id)).ToList();
            if(eronya.Count==0)return legacy;if(legacy.Count==0)return eronya;
            return random.Next(100)<Math.Max(0,Math.Min(100,eronyaPercent))?eronya:legacy;
        }

        internal static void Shuffle<T>(List<T> values, System.Random random)
        {
            for (int i = values.Count - 1; i > 0; i--)
            {
                int selected = random.Next(i + 1);
                T value = values[i];
                values[i] = values[selected];
                values[selected] = value;
            }
        }
    }
}
