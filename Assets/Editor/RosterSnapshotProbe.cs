#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using UnityEngine;

// Editor-only comparison of the actual loaded roster with the approved migration.
public static class RosterSnapshotProbe
{
    [Serializable] sealed class Names { public string es, en; }
    [Serializable] sealed class Row
    {
        public string id, displayName;
        public int hp, iq, cost, damage, range, formation, target;
        public float interval, first, move, energy;
        public Names basic, ability, passive;
        public Names[] tricks;
    }
    [Serializable] sealed class Snapshot { public Row[] characters; }

    static Names Ability(TrickDefinition ability) =>
        string.IsNullOrEmpty(ability?.EffectId) && string.IsNullOrEmpty(ability?.Id) ? null :
        new Names { es = GameText.AbilityName(ability, true), en = GameText.AbilityName(ability, false) };

    public static void Capture()
    {
        var config = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        try
        {
            var rows = config.Units.Select(u => new Row
            {
                id = u.Id, displayName = u.DisplayName, hp = u.MaxHealth, iq = u.IQSpeed,
                damage = u.Damage, range = u.AttackRange, first = u.AttackWindup, interval = u.AttackInterval,
                move = u.MoveInterval, cost = u.BaseCost, target = (int)u.TargetPolicy,
                formation = (int)u.Formation, energy = u.EnergyMax,
                basic = new Names { es = u.BasicAttackNameEs, en = u.BasicAttackNameEn },
                ability = Ability(u.BaseAbility), passive = Ability(u.PassiveAbility),
                tricks = u.Tricks.Select(Ability).ToArray()
            }).ToArray();
            string file = Path.Combine("Logs", "local-validation", "roster-snapshot.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, JsonUtility.ToJson(new Snapshot { characters = rows }, true));
        }
        finally { UnityEngine.Object.DestroyImmediate(config); }
    }
}
#endif
