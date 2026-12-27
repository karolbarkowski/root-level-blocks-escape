namespace BlockPuzzle.Design;

// Boards in the style of the hand-drawn levels: tidy outlines, mostly the same top and bottom, a few gates in the
// middle of the sides or in matching pairs, and a type of its own for every gate. Because each type has one gate, the
// image of a gate gives the image of its type, so a block and its mirror image can want mirrored exits.
public sealed record Pen(bool[,] Floor, int Width, int Height, int Cells, Symmetry Symmetry);

public static class NeatBoards
{
    // Rows of a pen's edge, from the corner inwards: how many cells each is set in from the side.
    private static readonly int[][] Corners = [[], [1], [1, 1], [2], [2, 1], [2, 2], [2, 1, 1], [2, 2, 1], [1, 1, 1], [2, 2, 2],
        [1, 1, 1, 1], [2, 1, 1, 1], [2, 2, 1, 1], [2, 2, 2, 1], [2, 2, 2, 2]];
    private static readonly (int Inset, int Rows)[] Waists = [(0, 0), (1, 1), (1, 2), (1, 3), (2, 1), (2, 2), (1, 4), (1, 5), (2, 3), (2, 4), (2, 5)];
    // Cuts into the top or bottom edge: none, one in the middle, two between middle and sides.
    private static readonly (int Column, int Depth)[] Slots = [(0, 0), (-1, 1), (-1, 2), (2, 1), (3, 1), (2, 2)];

    // All pens the parts can form, no two alike even when mirrored or upside down, in random order.
    public static List<Pen> Pens(int seed)
    {
        var pens = new List<Pen>(); var seen = new HashSet<string>();
        void Add(int width, int height, Symmetry symmetry, Action<Action<int, int>> cut)
        {
            var floor = new bool[width + 2, height + 2]; int cells = width * height;
            for (int x = 1; x <= width; x++) for (int y = 1; y <= height; y++) floor[x, y] = true;
            cut((x, y) =>
            {
                if (x < 1 || y < 1 || x > width || y > height) return;
                foreach (var (a, b) in symmetry == Symmetry.Mirror ? new[] { (x, y), (width + 1 - x, y) } : [(x, y), (width + 1 - x, height + 1 - y)])
                    if (floor[a, b]) { floor[a, b] = false; cells--; }
            });
            // An edge that is cut away completely would repeat a smaller pen.
            bool Row(int y) => Enumerable.Range(1, width).Any(x => floor[x, y]);
            bool Column(int x) => Enumerable.Range(1, height).Any(y => floor[x, y]);
            if (cells < 20 || !Row(1) || !Row(height) || !Column(1) || !Column(width) || !Tidy(floor, width, height)) return;
            string Key(bool flipX, bool flipY) => width + ":" + string.Concat(Enumerable.Range(0, width * height).Select(i =>
                floor[flipX ? width - i % width : i % width + 1, flipY ? height - i / width : i / width + 1] ? '#' : '.'));
            if (seen.Add(new[] { Key(false, false), Key(true, false), Key(false, true), Key(true, true) }.Min(StringComparer.Ordinal)!)) pens.Add(new(floor, width, height, cells, symmetry));
        }
        void Corner(Action<int, int> cut, int[] rows, int width, int height, bool right, bool bottom)
        {
            for (int y = 0; y < rows.Length; y++) for (int x = 1; x <= rows[y]; x++) cut(right ? width + 1 - x : x, bottom ? height - y : y + 1);
        }
        void Slot(Action<int, int> cut, (int Column, int Depth) slot, int width, int height, bool bottom)
        {
            for (int y = 0; y < slot.Depth; y++)
            {
                if (slot.Column > 0) { cut(slot.Column, bottom ? height - y : y + 1); continue; }
                cut((width + 1) / 2, bottom ? height - y : y + 1); // with an even width its image makes it two wide
            }
        }
        for (int width = 5; width <= 7; width++) for (int height = 5; height <= 9; height++)
            foreach (var a in Corners) foreach (var b in Corners) foreach (var waist in Waists) foreach (int shift in new[] { 0, 1, 2 })
            {
                if (a.Length + b.Length + waist.Rows > height - 2 || shift > 0 && waist.Rows == 0) continue;
                int from = 1 + (height - waist.Rows) / 2 - shift;
                void Waist(Action<int, int> cut) { for (int y = 0; y < waist.Rows; y++) for (int x = 1; x <= waist.Inset; x++) cut(x, from + y); }
                foreach (var top in Slots) foreach (var bottom in Slots)
                    if ((top.Depth == 0 || a.Length < 2) && (bottom.Depth == 0 || b.Length < 2) && (waist.Rows == 0 || top.Depth + bottom.Depth == 0))
                        Add(width, height, Symmetry.Mirror, cut => { Corner(cut, a, width, height, false, false); Corner(cut, b, width, height, false, true); Waist(cut); Slot(cut, top, width, height, false); Slot(cut, bottom, width, height, true); });
                // A patch of grass in the middle, or a little above it: two or three cells across.
                if (waist.Rows == 0) foreach (int across in new[] { 2, 3 }) foreach (int rows in new[] { 2, 3 }) foreach (int up in new[] { 0, 1, 2 })
                    if ((width - across) % 2 == 0 && width - across >= 4 && (height - rows) / 2 - up >= 2)
                        Add(width, height, Symmetry.Mirror, cut =>
                        {
                            Corner(cut, a, width, height, false, false); Corner(cut, b, width, height, false, true);
                            for (int y = 0; y < rows; y++) for (int x = 0; x < across; x++) cut(1 + (width - across) / 2 + x, 1 + (height - rows) / 2 - up + y);
                        });
                // Half a turn: one corner of the top differs from the other, and the bottom repeats them the other way round.
                if (a != b && shift == 0 && a.Length + b.Length <= height - 2)
                    Add(width, height, Symmetry.Turn, cut => { Corner(cut, a, width, height, false, false); Corner(cut, b, width, height, true, false); Waist(cut); });
            }
        var r = new Random(seed); return pens.OrderBy(_ => r.Next()).ToList();
    }

    // In one piece, and nowhere only one cell wide: every floor cell is part of a 2x2 square of floor.
    private static bool Tidy(bool[,] floor, int width, int height)
    {
        for (int x = 1; x <= width; x++) for (int y = 1; y <= height; y++)
            if (floor[x, y] && !new[] { (0, 0), (-1, 0), (0, -1), (-1, -1) }.Any(d => floor[x + d.Item1, y + d.Item2] && floor[x + d.Item1 + 1, y + d.Item2]
                && floor[x + d.Item1, y + d.Item2 + 1] && floor[x + d.Item1 + 1, y + d.Item2 + 1])) return false;
        return Boards.Spans(floor, width + 2, height + 2) != null;
    }

    public static Layout? Draw(Random r, Pen pen)
    {
        var (floor, _, _, _, symmetry) = pen; int W = pen.Width + 2, H = pen.Height + 2;
        // Every straight stretch of outline gets at most one gate in its middle, or two at equal distances.
        var places = new List<List<(Side Side, int Line, int Start, int Length)>>();
        var spans = Boards.Spans(floor, W, H); if (spans == null) return null;
        var used = new HashSet<(Side, int, int)>();
        foreach (var s in spans.Where(s => s.Length > 0).OrderBy(_ => r.Next()))
        {
            if (used.Contains((s.Side, s.Line, s.Start))) continue;
            var image = Boards.Image(s, symmetry, W, H);
            used.Add((s.Side, s.Line, s.Start)); used.Add((image.Side, image.Line, image.Start));
            var group = new List<(Side, int, int, int)>();
            if (image == s)
            {
                int two = r.Next(1, 3);
                if (s.Length >= 2 * two + 1 && r.NextDouble() < .45)
                {
                    int inset = r.Next(0, (s.Length - 2 * two - 1) / 2 + 1);
                    group.Add((s.Side, s.Line, s.Start + inset, two)); group.Add((s.Side, s.Line, s.Start + s.Length - inset - two, two));
                }
                else { int len = Math.Min(s.Length, s.Length % 2 == 0 ? 2 : 3); group.Add((s.Side, s.Line, s.Start + (s.Length - len) / 2, len)); }
            }
            else
            {
                int len = Math.Min(s.Length, r.Next(2, 4)), start = s.Start + (r.Next(3) == 0 ? r.Next(s.Length - len + 1) : (s.Length - len) / 2);
                group.Add((s.Side, s.Line, start, len)); group.Add(Boards.Image((s.Side, s.Line, start, len), symmetry, W, H));
            }
            places.Add(group);
        }
        var kept = new List<(Side Side, int Line, int Start, int Length)>(); int want = r.Next(4, 7);
        foreach (var g in places.OrderByDescending(g => g[0].Length + r.NextDouble() * 2)) if (kept.Count + g.Count <= want) kept.AddRange(g);
        if (kept.Count < 3 || kept.Select(g => g.Side).Distinct().Count() < 3) return null;
        var types = BlockTypes.All.Select(t => t.Id).OrderBy(_ => r.Next()).ToArray();
        return Boards.Finish(floor, W, H, kept, types);
    }

    // The type whose gate is the image of a type's gate.
    public static Dictionary<string, string> TypeImages(Layout board, Symmetry symmetry) => board.Gates.ToDictionary(g => g.Type, g =>
    {
        var i = Boards.Image((g.Side, g.Line!.Value, g.Start, g.Length), symmetry, board.Width, board.Height);
        return board.Gates.First(o => o.Side == i.Side && o.Line == i.Line && o.Start == i.Start).Type;
    });
}
