using System.Text;

namespace BlockPuzzle.Design;

// Turns boards drawn as text (see handmade/levels.txt) into level files. Nothing is searched for or changed here:
// a drawing either passes the checks as it is, or the report says what is wrong with it.
//
//   == name              then the board, one character per cell, then the key of its blocks
//   . floor   A-Z blocks   # or space: not floor (walls are drawn around the floor by themselves)
//   gates, on the cell just outside the floor: c cow, p pig, k cat, s sheep, h chicken, o horse, d dog
//   key: A:c  B:c>p (layers, outside first)  C:c-  D:c| (moves only sideways, only up and down)  E:c*3 (sleeps for 3 exits)  F: (never leaves)
public static class Compose
{
    private static readonly Dictionary<char, string> Types = new() { ['c'] = "cow", ['p'] = "pig", ['k'] = "cat", ['s'] = "sheep", ['h'] = "chicken", ['o'] = "horse", ['d'] = "dog" };

    public static void Run(string file, string? output, int first, bool moves)
    {
        var entries = File.ReadAllText(file).Replace("\r", "").Split("\n== ").Skip(1).Select(e => e.Split('\n')).ToArray();
        var reports = new string[entries.Length]; int bad = 0;
        if (output != null) Directory.CreateDirectory(output);
        Parallel.For(0, entries.Length, n =>
        {
            var name = entries[n][0].Trim(); var problems = new List<string>(); var text = new StringBuilder();
            try
            {
                var level = Parse(entries[n].Skip(1).TakeWhile(l => !l.StartsWith("//")).ToArray());
                problems.AddRange(Rules.Problems(level).Distinct()); problems.AddRange(Looks(level));
                _ = new Engine(level).Initial();
                var result = PhaseSolver.Solve(level, 400000);
                text.Append($"{level.Board.Width}x{level.Board.Height} setup {result.Setup} deepest {result.Deepest} {string.Join("", result.Phases.Select(p => p.Depth))}");
                if (moves || !result.Solved) text.Append("\n   " + string.Join(" ", result.Moves.Select(m => $"{level.Blocks[m.Block].Id}>{m.Pos % level.Board.Width},{m.Pos / level.Board.Width}")));
                if (!result.Solved) problems.Add($"{result.Status} after {result.Events} of {result.TotalLayers} exits, left with:{Draw(level, result)}");
                else
                {
                    level.Solution = Measure.Check(level, result);
                    level.Analysis = new() { ["recipe"] = "handmade", ["name"] = name, ["setupMoves"] = result.Setup, ["deepestPhase"] = result.Deepest,
                        ["phaseDepths"] = result.Phases.Select(p => p.Depth).ToArray(), ["solutionMoves"] = level.Solution.Length };
                    if (output != null && problems.Count == 0) Files.Write(Path.Combine(output, $"{first + n:D4}-{name}.json"), level);
                }
            }
            catch (ArgumentException e) { problems.Add(e.Message); }
            if (problems.Count > 0) Interlocked.Increment(ref bad);
            reports[n] = $"{first + n} {name}: {text}" + string.Concat(problems.Select(p => $"\n   ! {p}"));
        });
        Console.WriteLine(string.Join("\n", reports));
        Console.WriteLine($"{entries.Length - bad} of {entries.Length} are fine");
    }

    private static Level Parse(string[] lines)
    {
        lines = lines.Where(l => l.Trim().Length > 0).ToArray();
        var rows = lines.TakeWhile(l => !l.Contains(':')).ToArray();
        var key = lines.Skip(rows.Length).SelectMany(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToDictionary(k => k[0], k => k[2..]);
        int w = rows.Max(r => r.TrimEnd().Length), h = rows.Length;
        char At(int x, int y) => x >= 0 && y >= 0 && y < h && x < w && x < rows[y].Length ? rows[y][x] : ' ';
        bool Floor(int x, int y) => At(x, y) is '.' or >= 'A' and <= 'Z';
        var walls = new List<Cell>(); var gates = new List<Gate>(); var done = new HashSet<(int, int)>();
        // Which way a gate leads: floor behind it and nothing but outside ahead.
        Side SideOf(int x, int y)
        {
            var fits = Enum.GetValues<Side>().Where(s =>
            {
                var (dx, dy) = s switch { Side.Top => (0, -1), Side.Bottom => (0, 1), Side.Left => (-1, 0), _ => (1, 0) };
                if (!Floor(x - dx, y - dy)) return false;
                for (int i = 1; i < 20; i++) if (Floor(x + dx * i, y + dy * i)) return false;
                return true;
            }).ToArray();
            return fits.Length == 1 ? fits[0] : throw new ArgumentException($"The gate at {x},{y} leads {(fits.Length == 0 ? "nowhere" : "more than one way")}.");
        }
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            char c = At(x, y);
            if (c is '.' or '#' or ' ' or >= 'A' and <= 'Z')
            {
                if (Floor(x, y)) { if (x == 0 || y == 0 || x == w - 1 || y == h - 1) throw new ArgumentException($"Floor at the edge, {x},{y}."); }
                else if (Enumerable.Range(0, 9).Any(i => Floor(x + i % 3 - 1, y + i / 3 - 1))) walls.Add(new(x, y));
                continue;
            }
            if (!Types.TryGetValue(c, out var type)) throw new ArgumentException($"Unknown character '{c}'.");
            if (!done.Add((x, y))) continue;
            var side = SideOf(x, y); bool vertical = side is Side.Top or Side.Bottom; int length = 1;
            while (vertical ? At(x + length, y) == c && SideOf(x + length, y) == side : At(x, y + length) == c && SideOf(x, y + length) == side)
                done.Add(vertical ? (x + length++, y) : (x, y + length++));
            gates.Add(new($"g{gates.Count + 1}", side, vertical ? x : y, length, type, vertical ? y : x));
        }
        var cells = Enumerable.Range(0, w * h).Where(i => At(i % w, i / w) is >= 'A' and <= 'Z').GroupBy(i => At(i % w, i / w)).OrderBy(g => g.Key).ToArray();
        if (key.Keys.Except(cells.Select(c => c.Key)).Any()) throw new ArgumentException("The key names a block that isn't on the board.");
        var blocks = cells.Select(g =>
        {
            if (!key.TryGetValue(g.Key, out var k)) throw new ArgumentException($"Block {g.Key} isn't in the key.");
            int x = g.Min(i => i % w), y = g.Min(i => i / w), sleep = 0;
            if (k.IndexOf('*') is >= 0 and var star) { sleep = int.Parse(k[(star + 1)..]); k = k[..star]; }
            var axis = k.EndsWith('-') ? Axis.Horizontal : k.EndsWith('|') ? Axis.Vertical : Axis.Free;
            return new Piece($"{g.Key}", g.Select(i => new Cell(i % w - x, i / w - y)).ToArray(), new(x, y),
                k.TrimEnd('-', '|').Split('>', StringSplitOptions.RemoveEmptyEntries).Select(t => Types[t[0]]).ToArray(), axis, sleep);
        }).ToArray();
        return new() { Board = new(w, h, walls.ToArray(), gates.ToArray(), BoundaryMode.Enclosed), Blocks = blocks };
    }

    // The board where the solver got stuck.
    private static string Draw(Level level, PhaseResult result)
    {
        int w = level.Board.Width; var floor = new Geometry(level.Board).Floor; var cells = floor.Select(f => f ? '.' : '#').ToArray();
        for (int i = 0; i < level.Blocks.Length; i++)
        {
            var b = level.Blocks[i]; var moves = result.Moves.Where(m => m.Block == i).ToArray();
            int exits = moves.Count(m => PhaseSolver.ExitsFor(level.Board, floor, b.Shape, new(b.Shape, floor, w, level.Board.Height), b.Types.FirstOrDefault() ?? "", b.Axis).Any(e => e.Pos == m.Pos));
            if (b.Types.Length == 1 && exits > 0) continue; // layered blocks are drawn even when they are gone
            int at = moves.Length > 0 ? moves[^1].Pos : b.Position.Y * w + b.Position.X;
            foreach (var c in b.Shape) cells[at + c.Y * w + c.X] = b.Id[0];
        }
        return string.Concat(cells.Chunk(w).Select(r => "\n     " + new string(r)));
    }

    private static IEnumerable<string> Looks(Level level)
    {
        var known = Shapes.All.Select(s => string.Join(";", s.Cells)).ToHashSet();
        foreach (var b in level.Blocks) if (!known.Contains(string.Join(";", b.Shape))) yield return $"the game has no model for block {b.Id}";
        // Neighbours of one type read as one big block.
        for (int i = 0; i < level.Blocks.Length; i++) for (int j = i + 1; j < level.Blocks.Length; j++)
        {
            var (a, b) = (level.Blocks[i], level.Blocks[j]);
            if (a.Types.Length == 0 || b.Types.Length == 0 || a.Types[0] != b.Types[0]) continue;
            if (a.Shape.Any(p => b.Shape.Any(q => Math.Abs(p.X + a.Position.X - q.X - b.Position.X) + Math.Abs(p.Y + a.Position.Y - q.Y - b.Position.Y) == 1)))
                yield return $"{a.Id} and {b.Id} are both {a.Types[0]} and touch";
        }
    }
}
