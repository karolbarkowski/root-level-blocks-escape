namespace BlockPuzzle.Design;

// The gates of a board at their current widths. The search starts from the gates as drawn and narrows, regrows or
// closes them to suit the blocks; on symmetric boards a gate and its image always change together.
public sealed class Opening
{
    public Layout Board { get; }
    private readonly Layout drawn; private readonly bool[] floor; private readonly Symmetry symmetry;
    private readonly (int Start, int Length)[] spans; // per drawn gate; length 0 is a closed gate
    private readonly Dictionary<(int, string, Axis), ExitPose[]> exits = [];

    public Opening(Layout drawn, bool[] floor, Symmetry symmetry) : this(drawn, floor, symmetry, drawn.Gates.Select(g => (g.Start, g.Length)).ToArray()) { }
    private Opening(Layout drawn, bool[] floor, Symmetry symmetry, (int Start, int Length)[] spans)
    {
        this.drawn = drawn; this.floor = floor; this.symmetry = symmetry; this.spans = spans;
        var gates = drawn.Gates.Select((g, i) => g with { Start = spans[i].Start, Length = spans[i].Length }).Where(g => g.Length > 0).ToArray();
        var open = gates.SelectMany(g => Geometry.GateCells(drawn, g)).ToHashSet();
        Board = drawn with { Gates = gates, Walls = [.. drawn.Walls, .. drawn.Gates.SelectMany(g => Geometry.GateCells(drawn, g)).Where(c => !open.Contains(c))] };
    }

    public ExitPose[] Exits(int shape, ShapeTable table, string type, Axis axis)
    {
        if (!exits.TryGetValue((shape, type, axis), out var e)) exits[(shape, type, axis)] = e = PhaseSolver.ExitsFor(Board, floor, Shapes.All[shape].Cells, table, type, axis);
        return e;
    }

    // Another width for one gate and its image, or null when nothing changes.
    public Opening? Change(Random r)
    {
        int g = r.Next(spans.Length), image = ImageOf(g);
        var (start, length) = spans[g]; var full = drawn.Gates[g];
        bool atStart = r.Next(2) == 0;
        if (r.Next(4) > 0) // narrower
        {
            if (length == 0) return null;
            if (image == g) { start++; length = Math.Max(0, length - 2); }
            else { if (atStart) start++; length--; }
        }
        else if (image == g) { if (length == full.Length) return null; length = length == 0 ? 2 - full.Length % 2 : length + 2; start = full.Start + (full.Length - length) / 2; }
        else if (length == 0) { length = 1; start = full.Start + r.Next(full.Length); }
        else if (atStart && start > full.Start) { start--; length++; }
        else if (!atStart && start + length < full.Start + full.Length) length++;
        else return null;
        var next = ((int Start, int Length)[])spans.Clone(); next[g] = (start, length);
        if (image >= 0 && image != g) next[image] = Reversed(image) ? (Size(image) - start - length, length) : (start, length);
        return new(drawn, floor, symmetry, next);
    }

    private int Size(int g) => drawn.Gates[g].Side is Side.Top or Side.Bottom ? drawn.Width : drawn.Height;
    // A mirror flips columns only, so gates on the left and right keep their rows; half a turn flips both.
    private bool Reversed(int g) => symmetry == Symmetry.Turn || drawn.Gates[g].Side is Side.Top or Side.Bottom;
    private int ImageOf(int g)
    {
        if (symmetry == Symmetry.None) return -1;
        var a = drawn.Gates[g]; bool vertical = a.Side is Side.Top or Side.Bottom;
        var side = symmetry == Symmetry.Mirror && vertical ? a.Side : (Side)(((int)a.Side + 2) % 4);
        int line = symmetry == Symmetry.Mirror && vertical ? a.Line!.Value : (vertical ? drawn.Height : drawn.Width) - 1 - a.Line!.Value;
        int start = Reversed(g) ? Size(g) - a.Start - a.Length : a.Start;
        return Array.FindIndex(drawn.Gates, b => b.Side == side && b.Line == line && b.Start == start && b.Length == a.Length);
    }
}
