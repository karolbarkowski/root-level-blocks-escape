using System.Collections.Concurrent;

namespace BlockPuzzle.Design;

// Phase profile of existing levels. Every solution found is replayed through the game's own rules engine.
public static class Measure
{
    public static void Run(string folder, int states)
    {
        var results = new ConcurrentBag<(string Name, Level Level, PhaseResult Result)>();
        Parallel.ForEach(Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories).Where(f => !f.EndsWith("run.json")), file =>
        {
            var level = Files.Read<Level>(file);
            var result = PhaseSolver.Solve(level, states);
            if (result.Solved) Check(level, result);
            results.Add((Path.GetFileNameWithoutExtension(file), level, result));
        });
        var solved = results.Where(r => r.Result.Solved).ToList();
        Console.WriteLine($"{results.Count} levels, {solved.Count} solved and replayed; others: {string.Join(", ", results.Where(r => !r.Result.Solved).GroupBy(r => r.Result.Status).Select(g => $"{g.Count()} {g.Key}"))}");
        var broken = results.Select(r => (r.Name, Problems: Rules.Problems(r.Level).Distinct().ToArray())).Where(r => r.Problems.Length > 0).OrderBy(r => r.Name).ToArray();
        Console.WriteLine($"{results.Count - broken.Length} of {results.Count} follow the gate rules");
        foreach (var b in broken) Console.WriteLine($"  {b.Name}: {string.Join("; ", b.Problems)}");
        void Row(string name, Func<PhaseResult, double> f)
        {
            var v = solved.Select(r => f(r.Result)).Order().ToArray();
            Console.WriteLine($"{name,-34} avg {v.Average(),6:F2}   p10 {v[v.Length / 10],5:F1}  median {v[v.Length / 2],5:F1}  p90 {v[v.Length * 9 / 10],5:F1}  max {v[^1],5:F1}");
        }
        Row("blocks leaving (phases)", r => r.Phases.Count);
        Row("setup moves, whole level", r => r.Setup);
        Row("setup moves before 1st exit", r => r.Phases[0].Depth);
        Row("setup moves after 1st exit", r => r.Setup - r.Phases[0].Depth);
        Row("deepest phase after 1st exit", r => r.Phases.Skip(1).Select(p => p.Depth).DefaultIfEmpty().Max());
        Row("phases needing 2+ setup moves", r => r.Thoughtful);
        Row("% exits free for the taking", r => 100.0 * r.Phases.Count(p => p.Depth == 0) / r.Phases.Count);
        Row("search effort", r => r.Effort);
        var blocks = solved.SelectMany(r => r.Level.Blocks).ToArray();
        Console.WriteLine($"straight bars and single cells: {100.0 * blocks.Count(b => b.Shape.Max(c => c.X) == 0 || b.Shape.Max(c => c.Y) == 0) / blocks.Length:F0}% of blocks; 5+ cells: {100.0 * blocks.Count(b => b.Shape.Length > 4) / blocks.Length:F0}%; average {blocks.Average(b => b.Shape.Length):F2} cells");
    }

    public static Move[] Check(Level level, PhaseResult result)
    {
        var moves = result.Moves.Select(m => new Move(level.Blocks[m.Block].Id, new Cell(m.Pos % level.Board.Width, m.Pos / level.Board.Width))).ToArray();
        new Engine(level).Replay(moves);
        return moves;
    }
}
