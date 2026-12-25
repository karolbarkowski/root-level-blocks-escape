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

    public static void Run(int count, int seed, string shapes, string output, double seconds, int threads, double minScore, bool campaign)
    {
        Directory.CreateDirectory(output);
        var recipes = Designer.RecipeNames.ToArray(); int done = 0, tries = 0; var watch = System.Diagnostics.Stopwatch.StartNew();
        Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = threads }, n =>
        {
            double d = count == 1 ? .5 : n / (double)(count - 1); string recipe = recipes[n % recipes.Length];
            (Level Level, PhaseResult Result, double Score)? best = null; Brief? used = null;
            for (int attempt = 0; attempt < 12 && (best == null || best.Value.Score < minScore); attempt++)
            {
                Interlocked.Increment(ref tries);
                var r = new Random(seed * 1000003 + n * 101 + attempt);
                HashSet<string>? specials = null;
                if (campaign) (d, specials) = CampaignStep(r, n, count);
                var brief = BriefFor(r, recipe, d, shapes == "all", specials);
                var made = new Designer(r, brief).Run(TimeSpan.FromSeconds(seconds), 12000);
                if (made != null && (best == null || made.Value.Score > best.Value.Score)) { best = made; used = brief; }
            }
            if (best == null) { Console.WriteLine($"{n}: nothing"); return; }
            var (level, _, score) = best.Value;
            var result = PhaseSolver.Solve(level, 200000);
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
