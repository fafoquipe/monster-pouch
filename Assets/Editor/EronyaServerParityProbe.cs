using System;
using System.Collections.Generic;
using System.IO;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

// Golden traces for comparing an independent server implementation to the installed game.
public static class EronyaServerParityProbe
{
    [Serializable] public class Frame
    {
        public int tick, blueHp, redHp, blueX, blueY, redX, redY;
    }
    [Serializable] public class Trace
    {
        public string blueId, redId, winner;
        public int seed, blueDamage, redDamage, openingRedWound;
        public float blueWindup, redWindup, blueInterval, redInterval;
        public List<Frame> frames = new List<Frame>();
    }

    public static void Capture()
    {
        Run("legionario", "legionario", 7);
        Run("dagata", "legionario", 0);
    }

    static void Run(string blueId, string redId, int wound)
    {
        var root = new GameObject("Eronya parity fixture") { hideFlags = HideFlags.HideAndDontSave };
        CombatSimulation simulation = null;
        try
        {
            var board = root.AddComponent<BoardManager>();
            board.BuildBoard();
            BattleUnit Spawn(string id, BoardSide side, int y)
            {
                var definition = Resources.Load<CharacterDefinition>("MonsterPouch/Characters/" + id + "/Character").CreateRuntimeDefinition();
                var go = new GameObject(side.ToString());
                go.transform.SetParent(root.transform);
                var unit = go.AddComponent<WhelpUnit>();
                unit.Initialize(side + "-" + id, side, UnitStats.FromDefinition(definition, new OwnedUnit(definition)));
                if (!board.TryOccupyCell(unit, 2, y)) throw new InvalidOperationException("Occupied fixture cell");
                return unit;
            }
            var blue = Spawn(blueId, BoardSide.Blue, blueId == "dagata" ? 8 : 5);
            var red = Spawn(redId, BoardSide.Red, 4);
            simulation = new CombatSimulation(board, 7301, 0);
            simulation.Begin(new[] { blue, red });
            if (wound > 0) red.ApplyDamage(wound);
            var trace = new Trace { blueId = blueId, redId = redId, seed = 7301, openingRedWound = wound,
                blueDamage = blue.BaseStats.Attack, redDamage = red.BaseStats.Attack,
                blueWindup = blue.BaseStats.AttackWindup, redWindup = red.BaseStats.AttackWindup,
                blueInterval = blue.BaseStats.AttackInterval, redInterval = red.BaseStats.AttackInterval };
            for (int tick = 0; tick <= CombatSimulation.TimeoutTicks; tick++)
            {
                trace.frames.Add(new Frame { tick = tick, blueHp = blue.CurrentHealth, redHp = red.CurrentHealth,
                    blueX = blue.CurrentCell?.X ?? -1, blueY = blue.CurrentCell?.Y ?? -1,
                    redX = red.CurrentCell?.X ?? -1, redY = red.CurrentCell?.Y ?? -1 });
                if (simulation.Finished) break;
                simulation.Step(CombatSimulation.TickDuration);
            }
            if (!simulation.Finished) throw new InvalidOperationException("Fixture did not terminate");
            trace.winner = simulation.Winner?.ToString() ?? "draw";
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/server-parity"));
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, blueId + "-vs-" + redId + ".json"), JsonUtility.ToJson(trace, true));
        }
        finally
        {
            simulation?.Stop();
            UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
