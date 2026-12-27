using System.Collections.Generic;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    /// <summary>Completed basics in the current cycle. The final attack is the proc.</summary>
    public readonly struct PassiveProgress
    {
        public readonly string Id;
        public readonly int Completed, Every, ActivationCount;
        public int AttacksUntilTrigger => Every - Completed;
        public bool Ready => AttacksUntilTrigger == 1;
        // Monotonic activation projection; UI reconstruction establishes a baseline and
        // never replays old cycles. An explicit count supports mechanics with modulo counters.
        public PassiveProgress(string id, int attacks, int every, int activationCount = -1)
        {
            Id = id; Every = Mathf.Max(1, every);
            int total = Mathf.Max(0, attacks); Completed = total % Every;
            ActivationCount = activationCount < 0 ? total / Every : Mathf.Max(0, activationCount);
        }
    }

    public sealed partial class CombatSimulation
    {
        // The same counter and balance parameters as QueueBasicAttack. A UI refresh,
        // projectile bounce or energy Super never advances the displayed progress.
        public void CollectPassiveProgress(BattleUnit unit, List<PassiveProgress> output)
        {
            output.Clear();
            if (!begun || Finished || unit == null || !unit.IsAlive || unit.IsReviving) return;
            var actor = Clock(unit);
            if (actor == null) return;
            if(EronyaOwns(actor)){EronyaCollectPassiveProgress(actor,output);return;}
            if (!unit.BaseStats.UsesDocumentedRules)
            {
                if (unit.BaseStats.BonusEveryHits > 0)
                    output.Add(new PassiveProgress("bonus-hit", actor.Hits, unit.BaseStats.BonusEveryHits));
                if (unit.BaseStats.LethalEveryHits > 0)
                    output.Add(new PassiveProgress("lethal-hit", actor.Hits, unit.BaseStats.LethalEveryHits));
                return;
            }
            switch (Id(actor))
            {
                case "trimol": output.Add(new PassiveProgress("trimol-boulder", actor.Attacks, N(actor, "trimol-boulder", "every", 3))); break;
                case "tsu": output.Add(new PassiveProgress("tsu-root", actor.Attacks, N(actor, "tsu-root", "every", 3))); break;
                case "aky": if(Has(actor,"akryn-draining-spin"))output.Add(new PassiveProgress("akryn-draining-spin",actor.Attacks,N(actor,"akryn-draining-spin","every",3)));break;
                case "atong": output.Add(new PassiveProgress("robtron-alternating-critical", actor.Attacks,
                    Has(actor, "robtron-perfect-strike") ? 1 : N(actor, "robtron-alternating-critical", "every", 2))); break;
                case "popow":
                    if (Has(actor, "popow-sweep")) output.Add(new PassiveProgress("popow-sweep", actor.Attacks, N(actor, "popow-sweep", "every", 3)));
                    break;
            }
        }
    }
}
