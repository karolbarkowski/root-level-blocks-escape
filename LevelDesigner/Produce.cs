using System.Collections.Concurrent;

namespace BlockPuzzle.Design;

public static class Produce
{
    // Difficulty 0..1 decides size and targets; recipes rotate so neighbours never look alike.
    // The game's sections, each introducing one special block; the last mixes all of them.
    private static readonly string[][] Sections = [[], ["arrows"], ["frozen"], ["layers"], ["neutral"], ["arrows", "frozen", "layers", "neutral"]];

    // A section starts a little easier than the previous one ended, and always shows its own special.
    public static (double Difficulty, HashSet<string> Specials) CampaignStep(Random r, int n, int count)
    {
        int per = count / Sections.Length, section = Math.Min(n / per, Sections.Length - 1);
        double within = per < 2 ? 0 : (n - section * per) / (double)(per - 1);
        var specials = Sections[section].OrderBy(_ => r.Next()).Take(3).ToHashSet();
        if (section is > 1 and < 5 && within > .5) specials.Add(Sections[r.Next(1, section)][0]);
        return (-.1 + section * .17 + within * .25, specials);
    }

    public static Brief BriefFor(Random r, string recipe, double d, bool allShapes, HashSet<string>? specialKinds = null)
    {
        double jitter = Math.Clamp(d + (r.NextDouble() - .5) * .15, 0, 1);
        int width = 5 + (int)Math.Round(jitter * 2 + r.NextDouble() * .9 - .4), height = width + r.Next(0, 3);
        width = Math.Clamp(width, 5, 8); height = Math.Clamp(height, 5, 9);
        if (recipe == "centrepiece" && width % 2 == 0) width += width < 7 ? 1 : -1;
        int setup = Math.Max(1, (int)Math.Round(4 + 18 * d)), deepest = d < 0 ? 1 : d < .15 ? 2 : d < .5 ? 3 : d < .85 ? 4 : 5;
        int specials = d < .1 ? 0 : d < .4 ? 1 : 2;
        var kinds = new[] { "arrows", "frozen", "layers", "neutral" }.OrderBy(k => (recipe == "lanes" && k == "arrows" ? 0 : 1) + r.NextDouble() * .9).Take(specials).ToHashSet();
        if (specialKinds != null) kinds = specialKinds;
        return new(recipe, width, height, Math.Clamp(3 + (int)Math.Round(d * 3 + r.NextDouble()), 3, 7), setup, deepest,
            (recipe == "chunky" ? .74 : .68) + r.NextDouble() * .1, allShapes,
            kinds.Contains("arrows") ? recipe == "lanes" ? 5 : 3 : 0, kinds.Contains("frozen") ? 2 : 0, kinds.Contains("layers") ? 2 : 0, kinds.Contains("neutral") ? 1 : 0);
    }

    // The hand-drawn style. setup is the number of moves that only clear the way; kinds limits the specials.
    public static Brief NeatBrief(Random r, string recipe, Pen pen, int setup, HashSet<string> kinds) =>
        new(recipe, pen.Width, pen.Height, setup < 8 ? 3 : 4, setup, Math.Clamp((int)Math.Round(2.2 + .152 * setup), 1, (setup + 1) / 2), (setup < 10 ? .42 : .5) + r.NextDouble() * (setup < 10 ? .16 : .24), true,
            kinds.Contains("arrows") ? 2 : 0, kinds.Contains("frozen") ? 2 : 0, kinds.Contains("layers") ? setup < 8 ? 4 : setup < 16 ? 8 : 12 : 0, kinds.Contains("neutral") ? 1 : 0, pen);

    // One level of the whole game: ten locations that each start gentler than the last one ended. Every ten levels
    // form a wave with a breather after each peak. Layers come first (level 11), then hay bales, sleepers and arrows
    // with locations 2, 3 and 4; after that everything mixes. peak is the setup of the hardest levels.
    private static readonly double[] Wave = [.5, .65, .8, .55, .75, .9, .6, .8, .95, 1.1];
    public static (int Setup, HashSet<string> Specials) GameStep(Random r, int n, int count, int peak)
    {
        int per = Math.Max(1, count / 10), location = Math.Min(n / per, 9), at = n - location * per;
        double within = at / (double)Math.Max(1, per - 1);
        double rise = location == 0 ? .04 + .3 * within : .2 + .5 * location / 9 + .3 * within;
        int setup = (int)Math.Round(Math.Clamp(1 + (peak - 1) * rise * Wave[at % 10], 1, peak));
        var specials = new HashSet<string>(); string[] order = ["layers", "neutral", "frozen", "arrows"];
        if (location > 0 || at >= 10) specials.Add("layers");
        for (int k = 1; k < 4; k++)
            if (location == k ? at < 10 || r.NextDouble() < .7 : location > k && r.NextDouble() < (k == 1 ? .55 : .3)) specials.Add(order[k]);
        return (setup, specials);
    }

    // Every level gets a pen of its own: roomy pens for hard levels, small ones for easy levels, with some overlap.
    // The pens left over are spares for levels whose own pen doesn't work out.
    private static (Pen[] Dealt, List<Pen> Spare) DealPens(int seed, int[] setups)
    {
        var all = NeatBoards.Pens(seed); int count = setups.Length; var r = new Random(seed);
        if (all.Count < count) throw new ArgumentException($"There are only {all.Count} different pens for {count} levels.");
        var byLevel = Enumerable.Range(0, count).OrderBy(n => setups[n]).ToArray();
        var sorted = all.Take(count).OrderBy(p => p.Cells + r.NextDouble() * 16).ToArray(); var dealt = new Pen[count];
        for (int i = 0; i < count; i++) dealt[byLevel[i]] = sorted[i];
        // The first levels get mirrored pens, which look the tidiest.
        for (int n = 0; n < Math.Min(30, count); n++)
        {
            if (dealt[n].Symmetry == Symmetry.Mirror) continue;
            int other = Enumerable.Range(30, Math.Max(0, count - 30)).Where(i => dealt[i].Symmetry == Symmetry.Mirror).DefaultIfEmpty(n).MinBy(i => Math.Abs(dealt[i].Cells - dealt[n].Cells));
            (dealt[n], dealt[other]) = (dealt[other], dealt[n]);
        }
        return (dealt, all.Skip(count).ToList());
    }

    // The unused pen of the same symmetry closest in size, or the same pen again when none are left.
    private static Pen TakeSpare(List<Pen> spare, Pen pen)
    {
        lock (spare)
        {
            if (spare.Count == 0) return pen;
            var found = spare.MinBy(p => Math.Abs(p.Cells - pen.Cells) + (p.Symmetry == pen.Symmetry ? 0 : 100))!; spare.Remove(found); return found;
        }
    }

    public static void Run(int count, int seed, string shapes, string output, double seconds, int threads, double minScore, bool campaign, bool neat = false, int states = 12000, int from = 12, int to = 45, int every = 1, int start = 1, int end = int.MaxValue)
    {
        Directory.CreateDirectory(output);
        var recipes = (neat ? Designer.NeatRecipeNames : Designer.RecipeNames).ToArray(); int done = 0, tries = 0; var watch = System.Diagnostics.Stopwatch.StartNew();
        // Each level's target, known in advance so the pens can be dealt.
        (int Setup, HashSet<string> Specials) Step(int n)
        {
            var r = new Random(seed * 7919 + n);
            if (campaign) return GameStep(r, n, count, to);
            var kinds = new[] { ("layers", 1.0), ("neutral", .7), ("frozen", .25), ("arrows", .2) }.Where(k => r.NextDouble() < k.Item2).Select(k => k.Item1).ToHashSet();
            return (count == 1 ? to : from + (to - from) * n / (count - 1), kinds);
        }
        var steps = neat ? Enumerable.Range(0, count).Select(Step).ToArray() : [];
        var (pens, spare) = neat ? DealPens(seed, steps.Select(s => s.Setup).ToArray()) : ([], []);
        Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, count).Where(n => n % every == 0 && n + 1 >= start && n + 1 <= end), EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = threads }, n =>
        {
            double d = count == 1 ? .5 : n / (double)(count - 1); string recipe = recipes[n % recipes.Length];
            (Level Level, PhaseResult Result, double Score)? best = null; Brief? used = null; var pen = neat ? pens[n] : null;
            for (int attempt = 0; attempt < 12 && (best == null || best.Value.Score < minScore); attempt++)
            {
                Interlocked.Increment(ref tries);
                if (neat && (attempt is 4 or 8)) pen = TakeSpare(spare, pen!);
                var r = new Random(seed * 1000003 + n * 101 + attempt);
                HashSet<string>? specials = null;
                if (campaign && !neat) (d, specials) = CampaignStep(r, n, count);
                var brief = neat ? NeatBrief(r, recipe, pen!, steps[n].Setup, steps[n].Specials) : BriefFor(r, recipe, d, shapes == "all", specials);
                var made = new Designer(r, brief).Run(TimeSpan.FromSeconds(seconds), states);
                if (made != null && (best == null || made.Value.Score > best.Value.Score)) { best = made; used = brief; }
            }
            if (best == null) { Console.WriteLine($"{n}: nothing"); return; }
            var (level, _, score) = best.Value;
            var result = PhaseSolver.Solve(level, Math.Max(200000, states));
            level = level with { Seed = seed * 1000 + n };
            level.Solution = Measure.Check(level, result);
            level.Analysis = new()
            {
                ["recipe"] = recipe, ["score"] = Math.Round(score, 1), ["targetSetup"] = used!.Setup, ["setupMoves"] = result.Setup, ["deepestPhase"] = result.Deepest,
                ["phaseDepths"] = result.Phases.Select(p => p.Depth).ToArray(), ["solutionMoves"] = level.Solution.Length,
                ["label"] = $"{recipe} · {string.Join("", result.Phases.Select(p => p.Depth))}"
            };
            Files.Write(Path.Combine(output, $"{n + 1:D4}-{recipe}.json"), level);
            Console.WriteLine($"{Interlocked.Increment(ref done)}/{count} #{n + 1} {recipe} score {score:F0} setup {result.Setup}/{used.Setup} deepest {result.Deepest}/{used.Deepest} [{watch.Elapsed.TotalSeconds:F0}s]");
        });
        Console.WriteLine($"{done} levels, {tries} design runs, {watch.Elapsed.TotalSeconds:F0} s");
    }
}
