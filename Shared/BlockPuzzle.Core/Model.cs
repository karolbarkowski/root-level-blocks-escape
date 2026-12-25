using System.Text.Json;
using System.Text.Json.Serialization;

namespace BlockPuzzle;

public readonly record struct Cell(int X, int Y);
public enum Axis { Free, Horizontal, Vertical }
public enum Side { Top, Right, Bottom, Left }
public enum BoundaryMode { Rectangle, Enclosed }
// Type and Types hold block type ids from BlockTypes (Shared/BlockTypes/block-types.json).
public sealed record Gate(string Id, Side Side, int Start, int Length, string Type,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Line = null);
public sealed record Piece(string Id, Cell[] Shape, Cell Position, string[] Types, Axis Axis = Axis.Free, int FrozenFor = 0);
public sealed record Layout(int Width, int Height, Cell[] Walls, Gate[] Gates,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] BoundaryMode BoundaryMode = BoundaryMode.Rectangle);
public sealed record Move(string Block, Cell To);
public sealed record Level
{
    public const string CurrentFormat = "block-puzzle/v2";
    public string Format { get; init; } = CurrentFormat;
    public string Rules { get; init; } = "grid-drag-drop/v1";
    public int Seed { get; init; }
    // [JsonRequired] instead of `required`: Unity's C# 9 compiler cannot construct types with required members.
    [JsonRequired] public Layout Board { get; init; } = null!;
    [JsonRequired] public Piece[] Blocks { get; init; } = null!;
    public Move[] Solution { get; set; } = [];
    public Dictionary<string, object> Analysis { get; set; } = [];
}

public static class Files
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };
    public static T Read<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json)
        ?? throw new ArgumentException("Empty JSON document.");
    public static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(value, Json));
    }
}

// Layer is the number of types already peeled, including the final removal.
// A removed typed piece has Position=-1 and Layer=Types.Length.
public sealed class State(int[] positions, int[] layers)
{
    public int[] Positions { get; } = positions;
    public int[] Layers { get; } = layers;
    public int Events
    {
        get { int sum = 0; foreach (int layer in Layers) sum += layer; return sum; }
    }
    public State Copy() => new((int[])Positions.Clone(), (int[])Layers.Clone());
    public string Key()
    {
        var data = new char[Positions.Length * 2];
        for (int i = 0; i < Positions.Length; i++)
        {
            data[i * 2] = (char)(Positions[i] + 1);
            data[i * 2 + 1] = (char)Layers[i];
        }
        return new string(data);
    }
}

public sealed class Engine
{
    public Level Level { get; }
    public Layout Board => Level.Board;
    public Piece[] Pieces => Level.Blocks;
    private readonly bool[] walls;
    // Search calls Fits, Reachable and Exit millions of times, so everything that depends only on
    // the board and the shapes is worked out once: linear cell offsets, bounding boxes, the anchors
    // where a shape lies wholly on floor, and which enclosed gate owns a cell.
    private readonly int[][] offsets;
    private readonly int[] widths, heights;
    private readonly bool[]?[] placeable;
    private readonly int[] gateOwner;
    private static readonly Cell[] FreeMoves = [new(-1,0),new(1,0),new(0,-1),new(0,1)];
    private static readonly Cell[] HorizontalMoves = [new(-1,0),new(1,0)];
    private static readonly Cell[] VerticalMoves = [new(0,-1),new(0,1)];
    public Geometry Geometry { get; }
    // An engine for the same board and blocks in other starting positions (another solution or
    // analysis is fine too). Skips validation and shares the precomputed tables; anything else
    // that differs gets a full new engine.
    public Engine With(Level level)
    {
        if (!ReferenceEquals(level.Board, Board) || level.Blocks.Length != Pieces.Length ||
            level.Format != Level.Format || level.Rules != Level.Rules) return new Engine(level);
        for (int i = 0; i < Pieces.Length; i++)
        {
            Piece a = Pieces[i], b = level.Blocks[i];
            if (a.Id != b.Id || !ReferenceEquals(a.Shape, b.Shape) || !ReferenceEquals(a.Types, b.Types) ||
                a.Axis != b.Axis || a.FrozenFor != b.FrozenFor) return new Engine(level);
        }
        return new Engine(level, this);
    }
    private Engine(Level level, Engine source)
    {
        Level = level; walls = source.walls; Geometry = source.Geometry; offsets = source.offsets;
        widths = source.widths; heights = source.heights; placeable = source.placeable; gateOwner = source.gateOwner;
    }
    public Engine(Level level)
    {
        Level = level;
        if(level.Board is null || level.Blocks is null || level.Board.Walls is null || level.Board.Gates is null ||
            level.Board.Gates.Any(g=>g is null) || level.Blocks.Any(p=>p is null || p.Shape is null || p.Types is null))
            throw new ArgumentException("Board, blocks, shapes, types, walls and gates must not be null.");
        if (level.Format != Level.CurrentFormat || level.Rules != "grid-drag-drop/v1")
            throw new ArgumentException(level.Format == "block-puzzle/v1"
                ? "This is a block-puzzle/v1 level with colors; convert it with LevelGenerator.Tools migrate."
                : "Unsupported format or rules version.");
        if (Board.Width is < 2 or > 20 || Board.Height is < 2 or > 20)
            throw new ArgumentException("Board dimensions must be between 2 and 20.");
        walls = new bool[Board.Width * Board.Height];
        foreach (var cell in Board.Walls)
        {
            if (!Inside(cell)) throw new ArgumentException("Wall outside board.");
            if (walls[Encode(cell)]) throw new ArgumentException("Duplicate wall.");
            walls[Encode(cell)] = true;
        }
        Geometry = new Geometry(Board);
        if (Pieces.Length == 0 || Pieces.Select(p => p.Id).Distinct().Count() != Pieces.Length)
            throw new ArgumentException("Blocks must have unique IDs and cannot be empty.");
        int events = Pieces.Sum(p => p.Types.Length);
        foreach (var p in Pieces)
        {
            if (string.IsNullOrWhiteSpace(p.Id) || p.Shape.Length == 0 || p.Shape.Distinct().Count() != p.Shape.Length ||
                p.Shape.Any(c => c.X < 0 || c.Y < 0 || c.X >= Board.Width || c.Y >= Board.Height) ||
                p.Shape.Min(c => c.X) != 0 || p.Shape.Min(c => c.Y) != 0)
                throw new ArgumentException("Shape must be unique, normalized, nonnegative cells.");
            var connected = new HashSet<Cell> { p.Shape[0] };
            bool changed;
            do
            {
                changed = false;
                foreach (var c in p.Shape)
                    if (!connected.Contains(c) && connected.Any(n => Math.Abs(n.X-c.X)+Math.Abs(n.Y-c.Y)==1))
                        changed |= connected.Add(c);
            } while (changed);
            if (connected.Count != p.Shape.Length) throw new ArgumentException("Disconnected shape.");
            if (p.FrozenFor < 0 || p.FrozenFor > events || p.Types.Length > 32)
                throw new ArgumentException($"Block {p.Id} has an invalid freeze threshold or too many types.");
            foreach (var type in p.Types)
            {
                if (!BlockTypes.IsKnown(type)) throw new ArgumentException($"Block {p.Id} has unknown block type '{type}'.");
                if (!Board.Gates.Any(g => g.Type == type)) throw new ArgumentException($"Block {p.Id} has type '{type}' but no gate accepts it.");
            }
        }
        offsets = Pieces.Select(p => p.Shape.Select(c => c.Y * Board.Width + c.X).ToArray()).ToArray();
        widths = Pieces.Select(p => p.Shape.Max(c => c.X) + 1).ToArray();
        heights = Pieces.Select(p => p.Shape.Max(c => c.Y) + 1).ToArray();
        placeable = new bool[]?[Pieces.Length];
        gateOwner = new int[walls.Length];
        for (int i = 0; i < gateOwner.Length; i++) gateOwner[i] = -1;
        for (int g = 0; g < Board.Gates.Length; g++)
            if (Board.Gates[g].Line.HasValue)
                foreach (var c in Geometry.GateCells(Board, Board.Gates[g])) gateOwner[Encode(c)] = g;
    }
    // Anchors where every cell of the shape is inside the canvas and on floor.
    private bool[] Placeable(int i)
    {
        var table = placeable[i];
        if (table != null) return table;
        table = new bool[walls.Length];
        var floor = Geometry.Floor;
        for (int y = 0; y + heights[i] <= Board.Height; y++)
            for (int x = 0; x + widths[i] <= Board.Width; x++)
            {
                int pos = y * Board.Width + x;
                bool ok = true;
                foreach (int offset in offsets[i]) if (!floor[pos + offset]) { ok = false; break; }
                table[pos] = ok;
            }
        return placeable[i] = table;
    }
    public int Encode(Cell c) => c.Y * Board.Width + c.X;
    public Cell Decode(int p) => new(p % Board.Width, p / Board.Width);
    public bool Inside(Cell c) => c.X >= 0 && c.Y >= 0 && c.X < Board.Width && c.Y < Board.Height;
    public State Initial()
    {
        if (Pieces.Any(p => !Inside(p.Position))) throw new ArgumentException("Block anchor outside board.");
        var s = new State(Pieces.Select(p => Encode(p.Position)).ToArray(), new int[Pieces.Length]);
        var used = (bool[])walls.Clone();
        for (int i = 0; i < Pieces.Length; i++)
        {
            if (!Fits(i, s.Positions[i], used)) throw new ArgumentException($"Block {Pieces[i].Id} overlaps or lies outside the board.");
            Mark(used, i, s.Positions[i]);
        }
        return s;
    }
    public bool Solved(State s)
    {
        for (int i = 0; i < Pieces.Length; i++) if (Pieces[i].Types.Length > 0 && s.Positions[i] >= 0) return false;
        return true;
    }
    public int RemovedBlocks(State s)
    {
        int removed = 0;
        foreach (int p in s.Positions) if (p < 0) removed++;
        return removed;
    }
    public bool[] Occupied(State s, int except = -1)
    {
        var used = (bool[])walls.Clone();
        for (int i = 0; i < Pieces.Length; i++) if (i != except && s.Positions[i] >= 0) Mark(used, i, s.Positions[i]);
        return used;
    }
    private void Mark(bool[] used, int i, int pos, bool value = true)
    {
        foreach (int offset in offsets[i]) used[pos + offset] = value;
    }
    public bool Fits(int i, int pos, bool[] used)
    {
        if (pos < 0 || pos >= walls.Length || !Placeable(i)[pos]) return false;
        foreach (int offset in offsets[i]) if (used[pos + offset]) return false;
        return true;
    }
    public List<int> Reachable(State s, int i, bool ignoreFreeze = false) =>
        s.Positions[i] < 0 ? [] : Reachable(s, i, Occupied(s, i), ignoreFreeze);
    // The same, for callers that already hold the cells used by the walls and the other blocks.
    public List<int> Reachable(State s, int i, bool[] usedByOthers, bool ignoreFreeze = false)
    {
        if (s.Positions[i] < 0 || (!ignoreFreeze && Pieces[i].FrozenFor > 0 && s.Events < Pieces[i].FrozenFor)) return [];
        return Flood(i, s.Positions[i], usedByOthers);
    }
    private List<int> Flood(int i, int start, bool[] used)
    {
        var seen = new bool[walls.Length];
        var result = new List<int> { start };
        seen[start] = true;
        var moves = Directions(Pieces[i].Axis);
        int width = Board.Width, height = Board.Height;
        for (int head = 0; head < result.Count; head++)
        {
            int ax = result[head] % width, ay = result[head] / width;
            foreach (var delta in moves)
            {
                int x = ax + delta.X, y = ay + delta.Y;
                if (x < 0 || y < 0 || x >= width || y >= height) continue;
                int pos = y * width + x;
                if (!seen[pos] && Fits(i, pos, used)) { seen[pos] = true; result.Add(pos); }
            }
        }
        return result;
    }
    // The arrays are shared; do not modify them.
    public static Cell[] Directions(Axis axis) => axis switch
    {
        Axis.Horizontal => HorizontalMoves, Axis.Vertical => VerticalMoves, _ => FreeMoves
    };
    // Whole silhouette must translate straight out without hitting walls or blocks.
    // The complete transverse span must be contained in one matching gate.
    public Gate? Exit(State s, int i, int pos, string type) => Exit(Occupied(s, i), i, pos, type);
    // The same, for callers that already hold the cells used by the walls and the other blocks.
    public Gate? Exit(bool[] usedByOthers, int i, int pos, string type)
    {
        var a = Decode(pos);
        int width = widths[i], height = heights[i];
        var used = usedByOthers;
        var axis = Pieces[i].Axis;
        var gates = Board.Gates;
        for (int index = 0; index < gates.Length; index++)
        {
            var g = gates[index];
            if (g.Type != type) continue;
            // Axis restrictions also apply to the outward motion.
            if (axis == Axis.Horizontal && g.Side is Side.Top or Side.Bottom) continue;
            if (axis == Axis.Vertical && g.Side is Side.Left or Side.Right) continue;
            bool aligned = g.Side switch
            {
                Side.Top => a.Y == (g.Line + 1 ?? 0) && a.X >= g.Start && a.X + width <= g.Start+g.Length,
                Side.Bottom => a.Y+height == (g.Line ?? Board.Height) && a.X >= g.Start && a.X+width <= g.Start+g.Length,
                Side.Left => a.X == (g.Line + 1 ?? 0) && a.Y >= g.Start && a.Y+height <= g.Start+g.Length,
                _ => a.X+width == (g.Line ?? Board.Width) && a.Y >= g.Start && a.Y+height <= g.Start+g.Length
            };
            if (!aligned) continue;
            Cell d = g.Side switch { Side.Top => new(0,-1), Side.Bottom => new(0,1), Side.Left => new(-1,0), _ => new(1,0) };
            bool clear = true;
            for (int step = 1; step <= Math.Max(width,height) + (g.Line.HasValue ? 1 : 0) && clear; step++)
                foreach (var c in Pieces[i].Shape)
                {
                    var t = new Cell(a.X+c.X+d.X*step,a.Y+c.Y+d.Y*step);
                    if (!Inside(t)) continue;
                    int cell = Encode(t);
                    if (used[cell] || (g.Line.HasValue && gateOwner[cell] >= 0 && gateOwner[cell] != index)) { clear = false; break; }
                }
            if (clear) return g;
        }
        return null;
    }
    public State Drop(State s, int i, int pos)
    {
        var next = s.Copy(); next.Positions[i] = pos;
        var types = Pieces[i].Types;
        if (types.Length > 0 && Exit(s,i,pos,types[s.Layers[i]]) != null)
        {
            next.Layers[i]++;
            if (next.Layers[i] == types.Length) next.Positions[i] = -1;
        }
        return next;
    }
    public IEnumerable<(Move Move, State State)> Successors(State s)
    {
        int events = s.Events;
        // One occupancy grid for the whole state; each block is lifted out while its own drops are listed.
        var used = Occupied(s);
        for (int i = 0; i < Pieces.Length; i++)
        {
            int start = s.Positions[i];
            if (start < 0 || events < Pieces[i].FrozenFor) continue;
            var types = Pieces[i].Types;
            string? type = types.Length > 0 ? types[s.Layers[i]] : null;
            Mark(used, i, start, false);
            foreach (int pos in Flood(i, start, used))
            {
                bool exits = type != null && Exit(used, i, pos, type) != null;
                if (pos == start && !exits) continue;
                var next = s.Copy(); next.Positions[i] = pos;
                if (exits && ++next.Layers[i] == types.Length) next.Positions[i] = -1;
                yield return (new Move(Pieces[i].Id,Decode(pos)),next);
            }
            Mark(used, i, start);
        }
    }
    public State Apply(State s, Move move)
    {
        int i = Array.FindIndex(Pieces,p => p.Id == move.Block);
        if (i < 0 || !Inside(move.To) || !Reachable(s,i).Contains(Encode(move.To)))
            throw new ArgumentException($"Illegal move: {move.Block} -> {move.To}.");
        return Drop(s,i,Encode(move.To));
    }
    public List<State> Replay(IEnumerable<Move> moves, bool requireSolved = true)
    {
        var frames = new List<State> { Initial() };
        foreach (var move in moves) frames.Add(Apply(frames[^1],move));
        if (requireSolved && !Solved(frames[^1])) throw new ArgumentException("Solution does not clear all typed blocks.");
        return frames;
    }
}

