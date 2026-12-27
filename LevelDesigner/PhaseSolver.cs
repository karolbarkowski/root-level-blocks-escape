namespace BlockPuzzle.Design;

// The rules are monotone: a removal (or peel) only frees cells and only advances the freeze counter, and every
// other move can be undone. So taking an available exit is never a mistake, and a level is solvable exactly when
// "find the nearest exit, take it, repeat" clears it. Each round of that is a phase; its depth is the number of
// setup moves needed before some block can leave. The list of depths shows how much thinking a level asks for
// from start to finish, not only at its opening.
public sealed record Phase(int Depth, int Visited, int Block);
public sealed record PhaseResult(string Status, List<Phase> Phases, List<(int Block, int Pos)> Moves, int Events, int TotalLayers)
{
    public bool Solved => Status == "solved";
    public int Setup => Phases.Sum(p => p.Depth);
    public int Deepest => Phases.Count == 0 ? 0 : Phases.Max(p => p.Depth);
    // Phases a player has to think about: one setup move is usually visible at a glance, two are not.
    public int Thoughtful => Phases.Count(p => p.Depth >= 2);
    // Orders of magnitude of positions searched, summed over the phases that need setup.
    public double Effort => Phases.Where(p => p.Depth > 0).Sum(p => Math.Log2(Math.Max(1, p.Visited)));
}

// What the solver needs to know about one shape on one board: its cells at every anchor.
public sealed class ShapeTable
{
    public readonly UInt128[] Masks; // 0 where the shape does not lie wholly on floor
    public readonly int Width, Height, Area;
    public ShapeTable(Cell[] shape, bool[] floor, int w, int h)
    {
        Width = shape.Max(c => c.X) + 1; Height = shape.Max(c => c.Y) + 1; Area = shape.Length;
        Masks = new UInt128[w * h];
        for (int y = 0; y + Height <= h; y++)
            for (int x = 0; x + Width <= w; x++)
            {
                UInt128 m = 0; bool ok = true;
                foreach (var c in shape)
                {
                    int i = (y + c.Y) * w + x + c.X;
                    if (!floor[i]) { ok = false; break; }
                    m |= UInt128.One << i;
                }
                if (ok) Masks[y * w + x] = m;
            }
    }
}

// Anchor from which a block leaves when dropped, the floor cells its way out sweeps, and the gate (index) it uses.
public readonly record struct ExitPose(int Pos, UInt128 Sweep, int Gate);

public sealed class SolverPiece
{
    public required ShapeTable Table;
    public required ExitPose[][] Exits; // per type layer, already filtered by axis
    public int Pos, FrozenFor;
    public Axis Axis;
}

public sealed class PhaseSolver
{
    public static ExitPose[] ExitsFor(Layout board, bool[] floor, Cell[] shape, ShapeTable table, string type, Axis axis)
    {
        int w = board.Width, h = board.Height;
        var solid = new bool[w * h];
        foreach (var c in board.Walls) solid[c.Y * w + c.X] = true;
        var owner = new int[w * h]; Array.Fill(owner, -1);
        for (int g = 0; g < board.Gates.Length; g++) foreach (var c in Geometry.GateCells(board, board.Gates[g])) owner[c.Y * w + c.X] = g;
        var result = new List<ExitPose>();
        for (int g = 0; g < board.Gates.Length; g++)
        {
            var gate = board.Gates[g];
            bool vertical = gate.Side is Side.Top or Side.Bottom;
            if (gate.Type != type || axis == Axis.Horizontal && vertical || axis == Axis.Vertical && !vertical) continue;
            var (dx, dy) = gate.Side switch { Side.Top => (0, -1), Side.Bottom => (0, 1), Side.Left => (-1, 0), _ => (1, 0) };
            int line = gate.Line!.Value;
            for (int along = gate.Start; along + (vertical ? table.Width : table.Height) <= gate.Start + gate.Length; along++)
            {
                int x = vertical ? along : gate.Side == Side.Left ? line + 1 : line - table.Width;
                int y = !vertical ? along : gate.Side == Side.Top ? line + 1 : line - table.Height;
                if (x < 0 || y < 0 || x >= w || y >= h || table.Masks[y * w + x] == 0) continue;
                UInt128 sweep = 0; bool clear = true;
                for (int step = 1; step <= Math.Max(table.Width, table.Height) + 1 && clear; step++)
                    foreach (var c in shape)
                    {
                        int cx = x + c.X + dx * step, cy = y + c.Y + dy * step;
                        if (cx < 0 || cy < 0 || cx >= w || cy >= h) continue;
                        int i = cy * w + cx;
                        if (solid[i] || owner[i] >= 0 && owner[i] != g) { clear = false; break; }
                        if (floor[i]) sweep |= UInt128.One << i;
                    }
                if (clear) result.Add(new(y * w + x, sweep & ~table.Masks[y * w + x], g));
            }
        }
        return result.ToArray();
    }

    public static PhaseResult Solve(Level level, int maxStates)
    {
        var board = level.Board; var floor = new Geometry(board).Floor;
        if (board.Gates.Any(g => !g.Line.HasValue)) throw new ArgumentException("The phase solver supports enclosed boards only.");
        var pieces = level.Blocks.Select(b =>
        {
            var table = new ShapeTable(b.Shape, floor, board.Width, board.Height);
            return new SolverPiece { Table = table, Pos = b.Position.Y * board.Width + b.Position.X, Axis = b.Axis, FrozenFor = b.FrozenFor,
                Exits = b.Types.Select(t => ExitsFor(board, floor, b.Shape, table, t, b.Axis)).ToArray() };
        }).ToArray();
        return new PhaseSolver(board.Width, board.Height).Solve(pieces, maxStates);
    }

    private readonly int w, h;
    private static readonly ulong[] Zobrist = MakeZobrist();
    private static ulong[] MakeZobrist()
    {
        var r = new Random(12345); var z = new ulong[64 * 128];
        for (int i = 0; i < z.Length; i++) z[i] = (ulong)r.NextInt64() ^ ((ulong)r.NextInt64() << 1);
        return z;
    }
    private byte[] nodes = new byte[1 << 16];
    private int[] parent = new int[4096], depth = new int[4096];
    private byte[] moved = new byte[4096];
    private ulong[] keys = new ulong[4096], table = new ulong[1 << 13];
    private readonly int[] queue = new int[128];

    public PhaseSolver(int width, int height)
    {
        if (width * height > 128) throw new ArgumentException("The phase solver supports canvases of up to 128 cells.");
        w = width; h = height;
    }

    public PhaseResult Solve(SolverPiece[] pieces, int maxStates)
    {
        int n = pieces.Length, total = pieces.Sum(p => p.Exits.Length), events = 0;
        var pos = pieces.Select(p => p.Pos).ToArray(); // -1 when gone
        var layer = new int[n];
        var phases = new List<Phase>(); var moves = new List<(int, int)>();
        while (events < total)
        {
            var found = Search(pieces, pos, layer, events, maxStates, out int depthFound, out int visited, out string status, moves);
            if (found < 0) return new(status, phases, moves, events, total);
            phases.Add(new(depthFound, visited, found));
            events++;
            if (++layer[found] == pieces[found].Exits.Length) pos[found] = -1;
        }
        return new("solved", phases, moves, events, total);
    }

    // Breadth-first over drops until some block can leave. Appends the moves (exit included) and updates pos.
    private int Search(SolverPiece[] pieces, int[] pos, int[] layer, int events, int maxStates, out int depthFound, out int visited, out string status, List<(int, int)> moves)
    {
        int n = pieces.Length;
        int slots = 1 << 10; while (slots < maxStates * 2) slots <<= 1;
        if (table.Length < slots) table = new ulong[slots];
        // Clearing the whole table for a phase that ends at once would dominate; grow the used part on demand.
        int mask = 1023; Array.Clear(table, 0, 1024);
        int count = 1; ulong key0 = 1;
        for (int i = 0; i < n; i++) { nodes[i] = (byte)(pos[i] < 0 ? 255 : pos[i]); if (pos[i] >= 0) key0 ^= Zobrist[i * 128 + pos[i]]; }
        keys[0] = key0; parent[0] = -1; depth[0] = 0; moved[0] = 255;
        Insert(key0, mask);
        UInt128 one = UInt128.One;
        for (int head = 0; head < count; head++)
        {
            UInt128 occupied = 0; int offset = head * n;
            for (int i = 0; i < n; i++) if (nodes[offset + i] != 255) occupied |= pieces[i].Table.Masks[nodes[offset + i]];
            for (int i = 0; i < n; i++)
            {
                int start = nodes[offset + i];
                // Moving the same block twice in a row reaches nothing new.
                if (start == 255 || events < pieces[i].FrozenFor || moved[head] == i) continue;
                var masks = pieces[i].Table.Masks;
                UInt128 others = occupied & ~masks[start], seen = one << start;
                int tail = 1; queue[0] = start;
                bool horizontal = pieces[i].Axis != Axis.Vertical, vertical = pieces[i].Axis != Axis.Horizontal;
                for (int q = 0; q < tail; q++)
                {
                    int p = queue[q];
                    if (horizontal) { Try(p - 1); Try(p + 1); }
                    if (vertical) { Try(p - w); Try(p + w); }
                    void Try(int t)
                    {
                        if (t < 0 || t >= masks.Length) return;
                        var m = masks[t];
                        if (m == 0 || (m & others) != 0 || (seen & (one << t)) != 0) return;
                        seen |= one << t; queue[tail++] = t;
                    }
                }
                if (pieces[i].Exits.Length > 0)
                    foreach (var exit in pieces[i].Exits[layer[i]])
                        if ((seen & (one << exit.Pos)) != 0 && (exit.Sweep & others) == 0)
                        {
                            Trace(head); moves.Add((i, exit.Pos));
                            for (int k = 0; k < n; k++) pos[k] = nodes[offset + k] == 255 ? -1 : nodes[offset + k];
                            pos[i] = exit.Pos; depthFound = depth[head]; visited = count; status = "solved";
                            return i;
                        }
                for (int q = 1; q < tail; q++)
                {
                    ulong key = keys[head] ^ Zobrist[i * 128 + start] ^ Zobrist[i * 128 + queue[q]];
                    if (count * 2 > mask) { mask = mask * 2 + 1; Array.Clear(table, 0, mask + 1); for (int k = 0; k < count; k++) Insert(keys[k], mask); }
                    if (!Insert(key, mask)) continue;
                    if (count >= maxStates) { depthFound = depth[head]; visited = count; status = "budget"; return -1; }
                    if (count == keys.Length) { int size = count * 2; Array.Resize(ref keys, size); Array.Resize(ref parent, size); Array.Resize(ref depth, size); Array.Resize(ref moved, size); }
                    if ((count + 1) * n > nodes.Length) Array.Resize(ref nodes, nodes.Length * 2);
                    Array.Copy(nodes, offset, nodes, count * n, n);
                    nodes[count * n + i] = (byte)queue[q];
                    keys[count] = key; parent[count] = head; depth[count] = depth[head] + 1; moved[count] = (byte)i;
                    count++;
                }
            }
        }
        depthFound = -1; visited = count; status = "unsolvable"; return -1;

        void Trace(int node)
        {
            var back = new List<(int, int)>();
            for (; parent[node] >= 0; node = parent[node]) back.Add((moved[node], nodes[node * n + moved[node]]));
            back.Reverse(); moves.AddRange(back);
        }
    }

    private bool Insert(ulong key, int mask)
    {
        if (key == 0) key = 1;
        int i = (int)(key ^ key >> 32) & mask;
        while (table[i] != 0) { if (table[i] == key) return false; i = (i + 1) & mask; }
        table[i] = key; return true;
    }
}
