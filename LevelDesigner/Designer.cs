using System.Diagnostics;

namespace BlockPuzzle.Design;

// What one level should be like. The recipe decides its look, the targets decide how it plays.
public sealed record Brief(string Recipe, int Width, int Height, int Types, int Setup, int Deepest, double Coverage,
    bool AllShapes, int Arrows, int Frozen, int Layers, int Neutral, Pen? Pen = null)
{
    public bool Neat => Pen != null; // the hand-drawn style
}

public sealed class Item
{
    public int Shape, Pos, Mate = -1, FrozenFor; // Mate: index of the mirrored block; its own index when it sits on the axis
    public string[] Types = [];
    public Axis Axis;
    public Item Copy() => (Item)MemberwiseClone();
}

// A candidate level: its blocks, and the gates at their current widths.
public sealed record Plan(List<Item> Items, Opening Opening);

public sealed class Designer(Random r, Brief brief)
{
    private Layout board = null!; private bool[] floor = null!; private Symmetry symmetry; private PhaseSolver solver = null!;
    private ShapeTable?[] tables = null!; private int floorCount;
    private Opening opening = null!; // of the candidate being changed or judged
    private string[] types = null!; private double[] weights = null!;
    private int hero = -1;
    private Dictionary<string, string>? typeImages; // neat boards only: a block's mirror image wants the mirrored exits

    private static readonly Dictionary<string, (Symmetry[] Symmetry, string[] Outlines, double WideGates, Dictionary<string, double> Shapes)> Recipes = new()
    {
        // A big block in the middle with matched pairs around it.
        ["centrepiece"] = ([Symmetry.Mirror], ["rect", "corners", "fingers", "cross", "shoulders", "steps"], .7, new() { ["2x1"] = 2, ["3x1"] = 1.5, ["Corner"] = 2, ["L"] = 2, ["1x1"] = 1, ["2x2"] = 1, ["P"] = 1 }),
        ["mirror"] = ([Symmetry.Mirror], ["corners", "steps", "waist", "slot", "shoulders", "cross", "fingers"], .7, new() { ["2x1"] = 2, ["3x1"] = 1, ["Corner"] = 2.5, ["L"] = 2, ["1x1"] = 1, ["2x2"] = 1.5, ["S"] = 1, ["T"] = 1, ["P"] = 1, ["BigCorner"] = 1.5, ["2x3"] = 1, ["LongL"] = 1 }),
        ["pinwheel"] = ([Symmetry.Turn], ["rect", "corners", "steps", "waist", "slot", "pillar"], .75, new() { ["2x1"] = 1.5, ["Corner"] = 2, ["L"] = 3, ["S"] = 2, ["1x1"] = 1, ["T"] = 1, ["LongL"] = 1.5, ["BigCorner"] = 1, ["U"] = 1, ["P"] = 1 }),
        // Few big blocks and hardly any room.
        ["chunky"] = ([Symmetry.None, Symmetry.Mirror], ["rect", "corners", "waist", "slot", "shoulders"], 1, new() { ["2x2"] = 2, ["L"] = 3, ["T"] = 2, ["S"] = 2, ["Corner"] = 1.5, ["2x3"] = 1.5, ["P"] = 2, ["U"] = 1, ["BigCorner"] = 2, ["LongL"] = 1, ["BigT"] = 1, ["1x1"] = .7, ["2x1"] = 1 }),
        ["jigsaw"] = ([Symmetry.None], ["rect", "corners", "steps", "waist", "shoulders", "pillar"], .85, new() { ["Corner"] = 3, ["L"] = 3, ["S"] = 3, ["T"] = 2, ["U"] = 1.5, ["Plus"] = 1, ["BigT"] = 1, ["LongL"] = 1, ["1x1"] = 1.2, ["2x1"] = 1.5, ["P"] = 1 }),
        ["lanes"] = ([Symmetry.None, Symmetry.Turn], ["rect", "fingers", "corners", "pillar"], .4, new() { ["2x1"] = 3, ["3x1"] = 3, ["4x1"] = 1.2, ["1x1"] = 1, ["Corner"] = 1.5, ["2x2"] = 1, ["L"] = 1, ["LongL"] = 1.5, ["2x3"] = .7 })
    };
    // In the style of the hand-drawn levels (see NeatBoards). Tall shapes matter: they can't turn, so passing each other takes room.
    private static readonly Dictionary<string, Dictionary<string, double>> NeatRecipes = new()
    {
        ["vault"] = new() { ["BigCorner"] = 3, ["L"] = 2, ["T"] = 1, ["BigT"] = 1, ["Corner"] = 1, ["1x1"] = 1, ["LongL"] = 1, ["U"] = .7 },
        ["starfish"] = new() { ["T"] = 4, ["1x1"] = 2, ["Corner"] = 1, ["2x1"] = 1, ["Plus"] = .6 },
        ["totem"] = new() { ["L"] = 3, ["Corner"] = 2, ["T"] = 2, ["1x1"] = 1.2, ["P"] = .7 },
        ["millstone"] = new() { ["L"] = 3, ["Corner"] = 3, ["T"] = 2, ["S"] = 1.5, ["2x1"] = .7, ["2x2"] = .7 },
        ["clover"] = new() { ["T"] = 3, ["Corner"] = 3, ["L"] = 1, ["3x1"] = 1, ["1x1"] = .7, ["2x2"] = 1, ["P"] = 1 }
    };
    public static IReadOnlyCollection<string> NeatRecipeNames => NeatRecipes.Keys;
    public static IReadOnlyCollection<string> RecipeNames => Recipes.Keys;
    public Symmetry Chosen => symmetry;

    public (Level Level, PhaseResult Result, double Score)? Run(TimeSpan budget, int searchStates)
    {
        Layout? drawn = null; Dictionary<string, double> shapes;
        if (brief.Neat)
        {
            shapes = NeatRecipes[brief.Recipe]; symmetry = brief.Pen!.Symmetry;
            for (int i = 0; i < 300 && drawn == null; i++) drawn = NeatBoards.Draw(r, brief.Pen);
            if (drawn != null) typeImages = NeatBoards.TypeImages(drawn, symmetry);
        }
        else
        {
            var recipe = Recipes[brief.Recipe]; shapes = recipe.Shapes;
            symmetry = recipe.Symmetry[r.Next(recipe.Symmetry.Length)];
            for (int i = 0; i < 200 && drawn == null; i++)
                drawn = Boards.Draw(r, brief.Width, brief.Height, symmetry, OutlineFor(recipe.Outlines), brief.Types, recipe.WideGates);
        }
        if (drawn == null) return null;
        board = drawn; floor = new Geometry(board).Floor; floorCount = floor.Count(f => f);
        solver = new(board.Width, board.Height); types = board.Gates.Select(g => g.Type).Distinct().ToArray();
        tables = new ShapeTable?[Shapes.All.Length];
        weights = Shapes.All.Select(s => (brief.AllShapes || s.Game) && shapes.TryGetValue(s.Name, out var w) ? w / Shapes.All.Count(o => o.Name == s.Name) : 0).ToArray();

        opening = new(board, floor, symmetry);
        var items = Fill(); if (items == null) return null;
        var current = new Plan(items, opening);
        var (score, _, _) = Evaluate(current, searchStates);
        // Only levels that meet the rules (see Rules) can win; the search may pass through others.
        Plan? best = null; double bestScore = double.MinValue; PhaseResult? bestResult = null;
        var watch = Stopwatch.StartNew(); int stall = 0;
        while (watch.Elapsed < budget && stall < 2500 && bestScore < 98)
        {
            var next = Mutate(current); if (next == null) { stall++; continue; }
            var (s, res, valid) = Evaluate(next, searchStates);
            double temperature = Math.Max(.4, 6 * (1 - watch.Elapsed / budget));
            if (s >= score || r.NextDouble() < Math.Exp((s - score) / temperature)) { current = next; score = s; }
            if (valid && s > bestScore) { best = next; bestScore = s; bestResult = res; stall = 0; } else stall++;
        }
        return best == null ? null : (ToLevel(best), bestResult!, bestScore);
    }

    // Plain rectangles stay rare, and half the boards combine two kinds of cut.
    private string[] OutlineFor(string[] options)
    {
        if (r.NextDouble() < .12) return ["rect"];
        var cuts = options.Where(o => o != "rect").ToArray();
        return cuts.OrderBy(_ => r.Next()).Take(r.Next(1, 3)).ToArray();
    }

    private ShapeTable Table(int shape) => tables[shape] ??= new(Shapes.All[shape].Cells, floor, board.Width, board.Height);
    private ExitPose[] Exits(int shape, string type, Axis axis) => opening.Exits(shape, Table(shape), type, axis);
    private UInt128 Mask(Item i) => Table(i.Shape).Masks[i.Pos];
    private static UInt128 Occupied(List<Item> items, ShapeTable?[] tables) { UInt128 m = 0; foreach (var i in items) m |= tables[i.Shape]!.Masks[i.Pos]; return m; }

    private (int Shape, int Pos) Image(int shape, int pos)
    {
        var s = Shapes.All[shape]; int x = pos % board.Width, y = pos / board.Width;
        return symmetry == Symmetry.Mirror ? (s.MirrorX, y * board.Width + board.Width - x - s.W)
            : (s.Turn180, (board.Height - y - s.H) * board.Width + board.Width - x - s.W);
    }

    private string? PickType(int shape, Axis axis, string? not = null)
    {
        var fit = types.Where(t => t != not && Exits(shape, t, axis).Length > 0).ToArray();
        return fit.Length == 0 ? null : fit[r.Next(fit.Length)];
    }

    // Adds a block, and its mirror image on symmetric boards. False if it doesn't fit.
    private bool Place(List<Item> items, int shape, int pos, Item? like = null, Item? mateLike = null)
    {
        var used = Occupied(items, tables); var m = Table(shape).Masks[pos];
        if (m == 0 || (m & used) != 0) return false;
        Item? Make(int s, int p, Item? from)
        {
            var axis = from?.Axis ?? Axis.Free;
            var t = from is { Types.Length: > 0 } && Exits(s, from.Types[0], axis).Length > 0 ? from.Types : from is { Types.Length: 0 } ? [] : PickType(s, axis) is string x ? [x] : null;
            return t == null ? null : new Item { Shape = s, Pos = p, Types = t, Axis = axis, FrozenFor = from?.FrozenFor ?? 0 };
        }
        var item = Make(shape, pos, like); if (item == null) return false;
        if (symmetry == Symmetry.None) { items.Add(item); return true; }
        var (s2, p2) = Image(shape, pos); var m2 = Table(s2).Masks[p2];
        if (m2 == m) { item.Mate = items.Count; items.Add(item); return true; }
        if (m2 == 0 || (m2 & (used | m)) != 0) return false;
        var mate = typeImages == null ? Make(s2, p2, mateLike) : ImageOf(item, s2, p2); if (mate == null) return false;
        item.Mate = items.Count + 1; mate.Mate = items.Count; items.Add(item); items.Add(mate); return true;
    }

    private Item ImageOf(Item i, int shape, int pos) => new() { Shape = shape, Pos = pos, Types = i.Types.Select(t => typeImages![t]).ToArray(), Axis = i.Axis, FrozenFor = i.FrozenFor };
    // Carries a change of one block over to its mirror image.
    private List<Item> Mirrored(List<Item> items, params Item[] changed)
    {
        if (typeImages != null) foreach (var i in changed) if (i.Mate >= 0 && items[i.Mate] != i)
        {
            var image = ImageOf(i, items[i.Mate].Shape, items[i.Mate].Pos); image.Mate = items.IndexOf(i); items[i.Mate] = image;
        }
        return items;
    }

    private int RandomShape()
    {
        double pick = r.NextDouble() * weights.Sum();
        for (int i = 0; i < weights.Length; i++) if ((pick -= weights[i]) < 0) return i;
        return 0;
    }

    private List<Item>? Fill()
    {
        for (int attempt = 0; attempt < 60; attempt++)
        {
            var items = new List<Item>(); hero = -1;
            if (brief.Recipe == "centrepiece")
            {
                string[] names = brief.AllShapes ? ["Plus", "3x3", "BigT", "U", "2x3", "Plus"] : ["T", "2x2", "T"];
                var options = Shapes.All.Where(s => s.Name == names[r.Next(names.Length)] && s.MirrorX == s.Index && (board.Width - s.W) % 2 == 0).ToArray();
                if (options.Length == 0) continue;
                var s = options[r.Next(options.Length)];
                int y = (board.Height - s.H) / 2 + r.Next(-1, 2);
                if (!Place(items, s.Index, y * board.Width + (board.Width - s.W) / 2)) continue;
                hero = 0;
            }
            if (brief is { Neat: true, Neutral: > 0 } && floor[board.Height / 2 * board.Width + board.Width / 2])
            {
                // A hay bale in the very middle keeps the board tight to the end.
                string[] names = ["Plus", "T", "1x1", "2x1", "3x1", "2x2", "1x1", "Plus"];
                var options = Shapes.All.Where(s => s.Name == names[r.Next(names.Length)] && (symmetry == Symmetry.Mirror ? s.MirrorX : s.Turn180) == s.Index
                    && (board.Width - s.W) % 2 == 0 && (symmetry == Symmetry.Mirror || (board.Height - s.H) % 2 == 0)).ToArray();
                if (options.Length == 0) continue;
                var s = options[r.Next(options.Length)];
                if (!Place(items, s.Index, (board.Height - s.H) / 2 * board.Width + (board.Width - s.W) / 2, new Item())) continue;
                hero = 0;
            }
            for (int tries = 0; tries < 900 && Coverage(items) < brief.Coverage; tries++)
            {
                // Big blocks first; small ones fill the gaps that remain.
                int shape = RandomShape();
                if (tries < 60 && Shapes.All[shape].Area < 3) continue;
                Place(items, shape, r.Next(floor.Length));
            }
            if (Coverage(items) >= brief.Coverage - .12) return items;
        }
        return null;
    }
    private double Coverage(List<Item> items) => items.Sum(i => Shapes.All[i.Shape].Area) / (double)floorCount;

    private static List<Item> CopyAll(List<Item> items) => items.Select(i => i.Copy()).ToList();

    private (Item Item, Item? Mate) Remove(List<Item> items, int index)
    {
        var item = items[index]; int mate = item.Mate; var other = mate >= 0 && mate != index ? items[mate] : null;
        foreach (int k in other == null ? [index] : new[] { Math.Max(index, mate), Math.Min(index, mate) })
        {
            items.RemoveAt(k);
            foreach (var i in items) if (i.Mate > k) i.Mate--;
        }
        return (item, other);
    }

    private Plan? Mutate(Plan source)
    {
        opening = source.Opening;
        if (r.NextDouble() < .1) // another gate width
        {
            if (source.Opening.Change(r) is not Opening changed) return null;
            opening = changed;
            return source.Items.All(i => CanLeave(i, i.Types)) ? source with { Opening = changed } : null;
        }
        return MutateItems(source.Items) is { } items ? source with { Items = items } : null;
    }

    private List<Item>? MutateItems(List<Item> source)
    {
        var items = CopyAll(source); int index = r.Next(items.Count); var item = items[index];
        double kind = r.NextDouble();
        if (kind < .34) // slide a block
        {
            if (index == hero) return null;
            var (a, b) = Remove(items, index);
            int to = a.Pos + (r.Next(4) switch { 0 => 1, 1 => -1, 2 => board.Width, _ => -board.Width }) * r.Next(1, 3);
            return to >= 0 && to < floor.Length && Place(items, a.Shape, to, a, b) ? items : null;
        }
        if (kind < .52) // another block in its place
        {
            if (index == hero) return null;
            var (a, b) = Remove(items, index);
            for (int i = 0; i < 12; i++) if (Place(items, RandomShape(), r.Next(floor.Length), Plain(a), b == null ? null : Plain(b))) return items;
            return null;
        }
        if (kind < .58) { if (index == hero || items.Count < 5) return null; Remove(items, index); return items; }
        if (kind < .66) { for (int i = 0; i < 12; i++) if (Place(items, RandomShape(), r.Next(floor.Length))) return items; return null; }
        if (kind < .78) { if (item.Types.Length != 1 || PickType(item.Shape, item.Axis, item.Types[0]) is not string t) return null; item.Types = [t]; return Mirrored(items, item); }
        if (kind < .88) // swap two blocks' types
        {
            var other = items[r.Next(items.Count)];
            if (other == item || item.Types.Length == 0 || other.Types.Length == 0 || item.Types[0] == other.Types[0] || !CanLeave(item, other.Types) || !CanLeave(other, item.Types)) return null;
            if (typeImages != null && item.Mate == items.IndexOf(other)) return null;
            (item.Types, other.Types) = (other.Types, item.Types); return Mirrored(items, item, other);
        }
        // Specials: at most as many as the brief allows, and Evaluate only rewards the ones that matter.
        if (kind < .92)
        {
            if (brief.Arrows == 0 || brief.Neat && item.Types.Length == 0) return null;
            if (item.Axis != Axis.Free) item.Axis = Axis.Free;
            else
            {
                if (Shapes.All[item.Shape].Area == 1 && r.Next(3) > 0) return null;
                item.Axis = r.Next(2) == 0 ? Axis.Horizontal : Axis.Vertical;
            }
            return CanLeave(item, item.Types) ? Mirrored(items, item) : null;
        }
        if (kind < .95)
        {
            if (brief.Frozen == 0 || brief.Neat && item.Types.Length == 0) return null;
            item.FrozenFor = item.FrozenFor > 0 && r.Next(2) == 0 ? 0 : r.Next(2, Math.Max(3, items.Count * 2 / 3)); return Mirrored(items, item);
        }
        if (kind < .98 || typeImages != null && kind < .99)
        {
            if (brief.Layers == 0 || item.Types.Length == 0) return null;
            if (item.Types.Length > 1) item.Types = item.Types[1..];
            else if (PickType(item.Shape, item.Axis, item.Types[0]) is string outer) item.Types = [outer, .. item.Types];
            return Mirrored(items, item);
        }
        if (brief.Neutral == 0 || index == hero) return null;
        item.Types = item.Types.Length == 0 ? PickType(item.Shape, item.Axis) is string n ? [n] : [] : [];
        return Mirrored(items, item);
    }
    private static Item Plain(Item i) => new() { Shape = i.Shape, Types = i.Types };
    private bool CanLeave(Item i, string[] t) => t.All(x => Exits(i.Shape, x, i.Axis).Length > 0);

    private (double Score, PhaseResult? Result, bool Valid) Evaluate(Plan plan, int states)
    {
        var items = plan.Items; opening = plan.Opening;
        int arrows = items.Count(i => i.Axis != Axis.Free), frozen = items.Count(i => i.FrozenFor > 0), layered = items.Count(i => i.Types.Length > 1), neutral = items.Count(i => i.Types.Length == 0);
        if (items.Count > 40 || arrows > brief.Arrows || frozen > brief.Frozen || layered > brief.Layers || neutral > brief.Neutral) return (-1000, null, false);
        var pieces = items.Select(i => new SolverPiece { Table = Table(i.Shape), Pos = i.Pos, Axis = i.Axis, FrozenFor = i.FrozenFor, Exits = i.Types.Select(t => Exits(i.Shape, t, i.Axis)).ToArray() }).ToArray();
        var result = solver.Solve(pieces, states);
        double coverage = Coverage(items), looks = 0;
        int problems = Rules.Problems(opening.Board, items.Select((i, n) => (i.Pos, Shapes.All[i.Shape].W, Shapes.All[i.Shape].H, pieces[n].Exits)).ToArray()).Count;
        looks -= 5 * problems;
        var outer = items.Where(i => i.Types.Length > 0).GroupBy(i => i.Types[0]).ToDictionary(g => g.Key, g => g.Count());
        looks -= 5 * types.Count(t => brief.Neat ? !items.Any(i => i.Types.Contains(t)) : !outer.ContainsKey(t));
        // Closing gates can leave a board with two or three animals only, which looks dull.
        if (brief.Neat) looks -= 12 * Math.Max(0, brief.Types - items.SelectMany(i => i.Types).Distinct().Count());
        if (brief.Neat) looks -= 3 * Math.Max(0, brief.Layers / 2 - layered); // blocks that cross the board twice carry the difficulty
        // Share of the covered area, so one type can't take over with a few big blocks either.
        looks -= 3 * Math.Max(0, outer.Values.DefaultIfEmpty(0).Max() - 1 - (double)items.Count / types.Length);
        double top = items.Where(i => i.Types.Length > 0).GroupBy(i => i.Types[0]).Select(g => g.Sum(i => Shapes.All[i.Shape].Area)).DefaultIfEmpty(0).Max() / (double)items.Sum(i => Shapes.All[i.Shape].Area);
        looks -= 60 * Math.Max(0, top - 1.0 / types.Length - .12);
        // With the big shapes available, a board without one looks bitty; more than half of them can hardly move.
        int big = items.Count(i => Shapes.All[i.Shape].Area > 4);
        if (brief is { AllShapes: true, Neat: false }) looks -= big == 0 ? 8 : 20 * Math.Max(0, big / (double)items.Count - .5);
        looks -= 40 * Math.Max(0, brief.Coverage - .06 - coverage);
        looks -= 30 * Math.Max(0, items.Count(i => Shapes.All[i.Shape].Area > 1 && Shapes.All[i.Shape].Bar) / (double)items.Count - (brief.Recipe == "lanes" ? .75 : .4));
        looks -= 30 * Math.Max(0, items.Count(i => Shapes.All[i.Shape].Area == 1) / (double)items.Count - .22);
        // Neighbours of one type read as a blob and tend to leave together.
        for (int a = 0; a < items.Count; a++) for (int b = a + 1; b < items.Count; b++)
            if (items[a].Types.Length > 0 && items[b].Types.Length > 0 && items[a].Types[0] == items[b].Types[0] && Touch(Mask(items[a]), Mask(items[b]))) looks -= brief.Neat ? 8 : 3;
        // An allowed special that isn't used costs nothing; the brief asks for at least one of each kind it lists.
        looks -= 6 * ((brief.Arrows > 0 && arrows == 0 ? 1 : 0) + (brief.Frozen > 0 && frozen == 0 ? 1 : 0) + (brief.Layers > 0 && layered == 0 ? 1 : 0) + (brief.Neutral > 0 && neutral == 0 ? 1 : 0));
        if (!result.Solved) return (-60 + 60.0 * result.Events / Math.Max(1, result.TotalLayers) + looks, result, false);

        // How it plays: total setup and the deepest phase near their targets, thinking spread over the solution
        // instead of all at the opening, and a real choice of what to move.
        double play = 60;
        play -= 40 * Math.Abs(result.Setup - brief.Setup) / Math.Max(3.0, brief.Setup);
        play -= 7 * Math.Max(0, brief.Deepest - result.Deepest) + 5 * Math.Max(0, result.Deepest - brief.Deepest);
        int phases = result.Phases.Count, half = phases / 2;
        double late = result.Setup == 0 ? 0 : result.Phases.Skip(phases / 4).Sum(p => p.Depth) / (double)result.Setup;
        play += 15 * Math.Min(1, late / .6);
        double free = result.Phases.Count(p => p.Depth == 0) / (double)phases;
        play += 15 * Math.Clamp((.85 - free) / .4, 0, 1);
        int longest = 0, run = 0; foreach (var p in result.Phases) { run = p.Depth == 0 ? run + 1 : 0; longest = Math.Max(longest, run); }
        play += 10 * Math.Clamp((phases * .6 - longest) / (phases * .35), 0, 1);
        return (play + looks, result, problems == 0);
    }
    private bool Touch(UInt128 a, UInt128 b) => ((a << 1 | a >> 1 | a << board.Width | a >> board.Width) & b) != 0;

    private Level ToLevel(Plan plan) => new()
    {
        Board = plan.Opening.Board,
        Blocks = plan.Items.Select((i, n) => new Piece($"b{n + 1}", Shapes.All[i.Shape].Cells, new(i.Pos % board.Width, i.Pos / board.Width), i.Types, i.Axis, i.FrozenFor)).ToArray()
    };
}
