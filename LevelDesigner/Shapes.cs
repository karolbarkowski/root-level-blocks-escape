namespace BlockPuzzle.Design;

// Every orientation of every block shape, with links between mirrored and turned versions.
// Game = the game already has models for it; the others need new models first.
public sealed class Shape
{
    public required string Name; public required Cell[] Cells; public required int Index; public required bool Game;
    public int W, H; public int MirrorX, Turn180;
    public int Area => Cells.Length;
    public bool Bar => W == 1 || H == 1;
}

public static class Shapes
{
    private static readonly (string Name, bool Game, string Rows)[] Base =
    [
        ("1x1", true, "#"), ("2x1", true, "##"), ("3x1", true, "###"), ("4x1", true, "####"),
        ("Corner", true, "##/#."), ("2x2", true, "##/##"), ("L", true, "###/#.."), ("S", true, ".##/##."), ("T", true, "###/.#."),
        ("Plus", false, ".#./###/.#."), ("BigCorner", false, "###/#../#.."), ("P", false, "##/##/#."), ("U", false, "###/#.#"),
        ("2x3", false, "###/###"), ("BigT", false, "###/.#./.#."),
        ("LongL", false, "####/#..."), ("3x3", false, "###/###/###")
    ];
    public static readonly Shape[] All = Build();

    private static Cell[] Normalize(IEnumerable<Cell> cells)
    {
        var list = cells.ToArray(); int x = list.Min(c => c.X), y = list.Min(c => c.Y);
        return list.Select(c => new Cell(c.X - x, c.Y - y)).OrderBy(c => c.Y).ThenBy(c => c.X).ToArray();
    }
    private static string Key(Cell[] cells) => string.Join(";", cells.Select(c => $"{c.X},{c.Y}"));

    private static Shape[] Build()
    {
        var list = new List<Shape>(); var index = new Dictionary<string, int>();
        foreach (var (name, game, rows) in Base)
        {
            var cells = Normalize(rows.Split('/').SelectMany((r, y) => r.Select((c, x) => (c, x, y))).Where(t => t.c == '#').Select(t => new Cell(t.x, t.y)));
            foreach (var source in new[] { cells, Normalize(cells.Select(c => new Cell(-c.X, c.Y))) })
            {
                var turned = source;
                for (int r = 0; r < 4; r++, turned = Normalize(turned.Select(c => new Cell(-c.Y, c.X))))
                    if (index.TryAdd(Key(turned), list.Count))
                        list.Add(new Shape { Name = name, Game = game, Cells = turned, Index = list.Count, W = turned.Max(c => c.X) + 1, H = turned.Max(c => c.Y) + 1 });
            }
        }
        foreach (var s in list)
        {
            s.MirrorX = index[Key(Normalize(s.Cells.Select(c => new Cell(-c.X, c.Y))))];
            s.Turn180 = index[Key(Normalize(s.Cells.Select(c => new Cell(-c.X, -c.Y))))];
        }
        return list.ToArray();
    }
}
