namespace BlockPuzzle.Design;

// Rules every level must meet beyond being solvable:
// 1. No block starts at a gate it can leave through, where a tap alone would send it out. Frozen blocks count too.
// 2. Every gate is exactly as wide as the widest block that can leave through it, so none is oversized or useless.
//    Two gates of one type side by side read as a single wide one, so they aren't allowed either.
public static class Rules
{
    // One line per problem. exits: for every block, the exits of each of its layers on this board.
    public static List<string> Problems(Layout board, IReadOnlyList<(int Pos, int Width, int Height, ExitPose[][] Exits)> blocks)
    {
        var problems = new List<string>(); var needed = new int[board.Gates.Length];
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            if (b.Exits.Length > 0 && b.Exits[0].Any(e => e.Pos == b.Pos)) problems.Add($"block {i + 1} starts at its gate");
            foreach (var layer in b.Exits) foreach (var e in layer)
                needed[e.Gate] = Math.Max(needed[e.Gate], board.Gates[e.Gate].Side is Side.Top or Side.Bottom ? b.Width : b.Height);
        }
        for (int g = 0; g < needed.Length; g++)
        {
            var gate = board.Gates[g];
            // One line per spare cell, so a search sees that a slightly wide gate is better than a very wide one.
            for (int spare = needed[g]; spare < gate.Length; spare++) problems.Add($"{gate.Type} gate {gate.Id} is {gate.Length} wide, needs {needed[g]}");
            for (int o = 0; o < needed.Length; o++)
                if (board.Gates[o] is var other && other.Type == gate.Type && other.Side == gate.Side && other.Line == gate.Line && other.Start == gate.Start + gate.Length)
                    problems.Add($"{gate.Type} gates {gate.Id} and {other.Id} touch");
        }
        return problems;
    }

    public static List<string> Problems(Level level)
    {
        var board = level.Board; var floor = new Geometry(board).Floor;
        return Problems(board, level.Blocks.Select(b =>
        {
            var table = new ShapeTable(b.Shape, floor, board.Width, board.Height);
            return (b.Position.Y * board.Width + b.Position.X, table.Width, table.Height, b.Types.Select(t => PhaseSolver.ExitsFor(board, floor, b.Shape, table, t, b.Axis)).ToArray());
        }).ToArray());
    }
}
