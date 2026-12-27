using System.Collections.Concurrent;
using BlockPuzzle;
using BlockPuzzle.Design;

var opts = new Dictionary<string, string>();
var plain = new List<string>();
for (int i = 1; i < args.Length; i++) if (args[i].StartsWith("--")) opts[args[i][2..]] = args[++i]; else plain.Add(args[i]);
int Int(string name, int fallback) => opts.TryGetValue(name, out var v) ? int.Parse(v) : fallback;
switch (args.FirstOrDefault())
{
    case "measure": Measure.Run(plain[0], Int("states", 200000)); break;
    case "design": Produce.Run(Int("count", 24), Int("seed", 1), opts.GetValueOrDefault("shapes", "game"), opts["out"], Int("seconds", 6), Int("threads", 12), Int("min-score", 85), opts.GetValueOrDefault("campaign") == "true"); break;
    case "compose": Compose.Run(plain[0], opts.GetValueOrDefault("out"), Int("first", 1), opts.GetValueOrDefault("moves") == "true"); break;
    default: Console.WriteLine("compose <drawings.txt> [--out <folder>] [--first 1] [--moves true]\nmeasure <levels folder> [--states 200000]\ndesign --out <folder> [--count 24] [--seed 1] [--shapes game|all] [--seconds 6] [--threads 12] [--min-score 85] [--campaign true]"); break;
}
