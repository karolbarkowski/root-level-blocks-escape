namespace BlockPuzzle.Design;

public enum Symmetry { None, Mirror, Turn }

// Draws an outline with wide gates. Outlines are symmetric unless asked otherwise, and gates come in matching
// positions with different colours, which is most of what makes a board look designed.
public static class Boards
{
    public static Layout? Draw(Random r, int width, int height, Symmetry symmetry, string[] outlines, int typeCount, double wideGates)
    {
        int W = width + 2, H = height + 2;
        var floor = new bool[W, H];
        for (int x = 1; x <= width; x++) for (int y = 1; y <= height; y++) floor[x, y] = true;
        void Cut(int x, int y, int w, int h)
        {
            for (int i = x; i < x + w; i++) for (int j = y; j < y + h; j++)
            {
                if (i < 1 || j < 1 || i > width || j > height) continue;
                floor[i, j] = false;
                if (symmetry == Symmetry.Mirror) floor[W - 1 - i, j] = false;
                if (symmetry == Symmetry.Turn) floor[W - 1 - i, H - 1 - j] = false;
            }
        }
        foreach (var outline in outlines) switch (outline)
        {
            case "corners": { int a = r.Next(1, 3), b = r.Next(1, 3); Cut(1, 1, a, b); if (r.Next(3) > 0) Cut(1, H - 1 - b, a, b); break; }
            case "steps": Cut(1, 1, 2, 1); Cut(1, 2, 1, 1); if (r.Next(2) == 0) { Cut(1, height, 2, 1); Cut(1, height - 1, 1, 1); } break;
            case "waist": { int d = r.Next(1, Math.Max(2, (width - 2) / 2)), t = r.Next(1, 3); Cut(1, 1 + (height - t) / 2, d, t); break; }
            // Arms reaching up and down, like fingers: slots are cut into the top and bottom edges.
            case "fingers":
            {
                int d = r.Next(1, 3); bool both = r.Next(3) > 0;
                for (int x = 2; x <= (width + 1) / 2; x += r.Next(2, 4)) { Cut(x, 1, 1, d); if (both) Cut(x, H - 1 - d, 1, d); }
                break;
            }
            case "slot": { int w = width % 2 == 0 ? 2 : 1, d = r.Next(1, 3); Cut(1 + (width - w) / 2, 1, w, d); if (r.Next(2) == 0) Cut(1 + (width - w) / 2, H - 1 - d, w, d); break; }
            case "pillar": { int w = width % 2 == 0 ? 2 : 1, h = height % 2 == 0 ? 2 : 1; Cut(1 + (width - w) / 2, 1 + (height - h) / 2, w, h); break; }
            case "cross": { int a = Math.Max(1, (width - 3) / 2), b = Math.Max(1, (height - 4) / 2); Cut(1, 1, a, b); Cut(1, H - 1 - b, a, b); break; }
            case "shoulders": { int b = r.Next(1, 4); Cut(1, 1, 1, b); break; }
        }
        var spans = Spans(floor, W, H); if (spans == null) return null;
        // Cut the stretches into gates 1-3 wide with gaps, then keep a matching subset.
        var places = new List<(Side Side, int Line, int Start, int Length)>();
        foreach (var s in spans)
            for (int a = s.Start; a < s.Start + s.Length;)
            {
                int left = s.Start + s.Length - a;
                int len = Math.Min(left, r.NextDouble() < wideGates ? r.Next(2, 4) : 1);
                places.Add((s.Side, s.Line, a, len)); a += len + r.Next(0, 2);
            }
        if (symmetry != Symmetry.None)
        {
            var paired = new List<(Side Side, int Line, int Start, int Length)>();
            IEnumerable<(int, int)> CellsOf((Side Side, int Line, int Start, int Length) g) => Enumerable.Range(g.Start, g.Length).Select(a => g.Side is Side.Top or Side.Bottom ? (a, g.Line) : (g.Line, a));
            var taken = new HashSet<(int, int)>();
            foreach (var g in places.OrderBy(_ => r.Next()))
            {
                var image = Image(g, symmetry, W, H);
                var own = CellsOf(g).ToArray(); var other = CellsOf(image).ToArray();
                if (own.Any(taken.Contains) || other.Any(taken.Contains) || image != g && own.Intersect(other).Any()) continue;
                paired.Add(g); if (image != g) paired.Add(image);
                foreach (var c in own.Concat(other)) taken.Add(c);
            }
            places = paired;
        }
        int want = Math.Clamp(typeCount + r.Next(0, 3), 2, 10);
        var kept = new List<(Side Side, int Line, int Start, int Length)>();
        if (symmetry == Symmetry.None) places = places.OrderBy(_ => r.Next()).ToList();
        // Pairs sit next to each other in the list, so taking a prefix keeps the symmetry.
        kept.AddRange(places.Take(want));
        if (kept.Count < Math.Max(2, typeCount) || kept.Select(g => g.Side).Distinct().Count() < 2) return null;

        var all = BlockTypes.All.Select(t => t.Id).OrderBy(_ => r.Next()).Take(typeCount).ToArray();
        var order = Enumerable.Range(0, kept.Count).Select(i => i < typeCount ? all[i] : all[r.Next(typeCount)]).ToArray();
        r.Shuffle(order);
        return Finish(floor, W, H, kept, order);
    }

    // Straight stretches of outline from which the way out is open; null when the floor is in pieces or too small.
    public static List<(Side Side, int Line, int Start, int Length)>? Spans(bool[,] floor, int W, int H)
    {
        // One piece of floor, no scraps.
        var seen = new HashSet<(int, int)>(); var queue = new Queue<(int, int)>(); int cells = 0;
        for (int x = 1; x <= W - 2; x++) for (int y = 1; y <= H - 2; y++) if (floor[x, y]) { cells++; if (seen.Count == 0) { seen.Add((x, y)); queue.Enqueue((x, y)); } }
        while (queue.TryDequeue(out var c)) foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            if (floor[c.Item1 + dx, c.Item2 + dy] && seen.Add((c.Item1 + dx, c.Item2 + dy))) queue.Enqueue((c.Item1 + dx, c.Item2 + dy));
        if (seen.Count != cells || cells < Math.Max(14, (W - 2) * (H - 2) * .55)) return null;

        // Straight stretches of outline from which the way out is open.
        bool Open(int x, int y, int dx, int dy) { for (x += dx, y += dy; x >= 0 && y >= 0 && x < W && y < H; x += dx, y += dy) if (floor[x, y]) return false; return true; }
        var spans = new List<(Side Side, int Line, int Start, int Length)>();
        foreach (var side in Enum.GetValues<Side>())
        {
            bool vertical = side is Side.Top or Side.Bottom;
            var (dx, dy) = side switch { Side.Top => (0, -1), Side.Bottom => (0, 1), Side.Left => (-1, 0), _ => (1, 0) };
            for (int line = 0; line < (vertical ? H : W); line++)
                for (int a = 0, run = 0; a <= (vertical ? W : H); a++)
                {
                    int x = vertical ? a : line, y = vertical ? line : a, ix = x - dx, iy = y - dy;
                    bool ok = a < (vertical ? W : H) && ix >= 0 && iy >= 0 && ix < W && iy < H && !floor[x, y] && floor[ix, iy] && Open(x, y, dx, dy);
                    if (ok) run++; else { if (run > 0) spans.Add((side, line, a - run, run)); run = 0; }
                }
        }
        return spans;
    }

    public static (Side Side, int Line, int Start, int Length) Image((Side Side, int Line, int Start, int Length) g, Symmetry symmetry, int W, int H) => g.Side switch
    {
        Side.Left => (Side.Right, W - 1 - g.Line, symmetry == Symmetry.Mirror ? g.Start : H - g.Start - g.Length, g.Length),
        Side.Right => (Side.Left, W - 1 - g.Line, symmetry == Symmetry.Mirror ? g.Start : H - g.Start - g.Length, g.Length),
        _ => (symmetry == Symmetry.Mirror ? g.Side : g.Side == Side.Top ? Side.Bottom : Side.Top, symmetry == Symmetry.Mirror ? g.Line : H - 1 - g.Line, W - g.Start - g.Length, g.Length)
    };

    // Walls around the floor, and the gates with their types.
    public static Layout? Finish(bool[,] floor, int W, int H, List<(Side Side, int Line, int Start, int Length)> kept, string[] types)
    {
        var gateCells = new HashSet<(int, int)>();
        foreach (var g in kept) for (int a = g.Start; a < g.Start + g.Length; a++) if (!gateCells.Add(g.Side is Side.Top or Side.Bottom ? (a, g.Line) : (g.Line, a))) return null;
        var walls = new List<Cell>();
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            if (floor[x, y] || gateCells.Contains((x, y))) continue;
            bool edge = false;
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) { int nx = x + dx, ny = y + dy; edge |= nx >= 0 && ny >= 0 && nx < W && ny < H && floor[nx, ny]; }
            if (edge) walls.Add(new(x, y));
        }
        var layout = new Layout(W, H, walls.ToArray(), kept.Select((g, i) => new Gate($"g{i + 1}", g.Side, g.Start, g.Length, types[i], g.Line)).ToArray(), BoundaryMode.Enclosed);
        try { _ = new Geometry(layout); return layout; } catch (ArgumentException) { return null; }
    }
}
