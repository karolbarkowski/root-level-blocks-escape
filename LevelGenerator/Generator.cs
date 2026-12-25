using System.Diagnostics;

namespace BlockPuzzle;

public sealed record GenerateOptions(int Seed = 42, int Width = 6, int Height = 6,
    decimal Coverage = 80, decimal SingleCellRatio = .2m, int MaxCandidates = 1,
    int MinOpening = 3, Layout? FixedLayout = null, string Method = "anneal", decimal BlockSize = 2.8m,
    bool Neutral = true, bool Layered = true, bool Frozen = true, bool Directional = true, int TypeSpread = 1,
    int MaxCluster = 2, decimal ClusterPenalty = 4)
{
    public bool AnySpecials => Neutral || Layered || Frozen || Directional;
}
public sealed record GenerationResult(List<Level> Levels, int Attempts, int Constructed, int Evaluated, double Seconds);
// Prefix holds the moves that lead from a mutated board back to the constructed one, newest first.
// Level.Solution stays the constructed solution, so an annealing step never copies the whole witness.
internal sealed record Candidate(Level Level, double Score, DepthResult Opening, double Density, Engine Engine, ClusterResult Clusters, Prefix? Prefix = null);
internal sealed record Prefix(Move[] Moves, Prefix? Next);

public sealed partial class Generator(GenerateOptions options)
{
    private readonly Random random = new(options.Seed);
    private readonly Stopwatch watch = new();
    private Action reportProgress = () => { };
    private const int StallLimit = 150;
    // Up to four cells; the catalog adds every rotation and mirror image (so J, Z and the like).
    // The 1x4 bar is left out: it looks out of place on the board.
    private static readonly Cell[][] Shapes =
    [
        [new(0,0)], [new(0,0),new(1,0)], [new(0,0),new(1,0),new(2,0)],
        [new(0,0),new(0,1),new(1,1)],
        [new(0,0),new(1,0),new(0,1),new(1,1)],
        [new(0,0),new(0,1),new(0,2),new(1,2)],
        [new(1,0),new(2,0),new(0,1),new(1,1)],
        [new(0,0),new(1,0),new(2,0),new(1,1)]
    ];

    public GenerationResult Run(Action<string> log, Action<Level, int>? onCandidate = null, CancellationToken cancellation = default)
    {
        if (options.Width is <2 or >20 || options.Height is <2 or >20 || options.Coverage <= 0 || options.Coverage > 100 ||
            options.SingleCellRatio < 0 || options.SingleCellRatio > 1 || options.MaxCandidates < 1 ||
            options.MinOpening < 2 || options.MinOpening > 12 || options.Method is not ("anneal" or "random") ||
            options.BlockSize < 1 || options.BlockSize > 4 || options.TypeSpread < 0 || options.MaxCluster < 0 || options.ClusterPenalty < 0)
            throw new ArgumentException("Use coverage in (0,100], single-cell-ratio in [0,1], block-size in [1,4], maxCandidates >= 1, min-opening in [2,12], type-spread >= 0, max-cluster >= 0 and cluster-penalty >= 0.");
        if (options.FixedLayout != null) GetCatalog(options.FixedLayout);
        watch.Restart();
        var levels = new List<Level>();
        var exported = new HashSet<string>();
        Candidate? current = null;
        int attempts=0, constructed=0, evaluated=0, chainSteps=0, stall=0, bestOpening=0, failedFinishes=0;
        double lastLog=0, chainBest=double.MinValue;
        log($"Starting generation: coverage >= {options.Coverage}%, 1x1 ratio {options.SingleCellRatio}, {options.MaxCandidates} verified candidates; no time limit.");
        reportProgress = () =>
        {
            cancellation.ThrowIfCancellationRequested();
            if (watch.Elapsed.TotalSeconds-lastLog < 10) return;
            // The best forced opening so far tells whether --min-opening is reachable on this layout.
            log($"{watch.Elapsed.TotalSeconds:F0}s: {attempts} attempts, {evaluated} evaluated, {levels.Count}/{options.MaxCandidates} saved; best opening {bestOpening} (need {options.MinOpening}).");
            lastLog=watch.Elapsed.TotalSeconds;
        };
        try
        {
            while (levels.Count < options.MaxCandidates)
            {
                reportProgress(); attempts++;
                // Keep annealing one board until it stops improving; large boards need long chains
                // to shuffle every block away from its exit.
                bool fresh=options.Method!="anneal" || current==null || stall>=StallLimit;
                if (fresh) { chainSteps=0; stall=0; chainBest=double.MinValue; failedFinishes=0; }
                Prefix? prefix=null;
                var level=fresh ? Construct() : Mutate(current!,out prefix);
                if (level==null) { stall++; continue; }
                constructed++;
                // A mutation only moves blocks, so its engine can share the current board's tables.
                var candidate=Evaluate(level,engine:fresh?null:current!.Engine.With(level)) with { Prefix=prefix }; evaluated++;
                // Reheat every 200 steps of a chain; an unbounded run has no time-based cooling schedule.
                double temperature=Math.Max(.1,5*(1-(chainSteps++%200)/200.0));
                if (fresh || current==null || candidate.Score>current.Score || random.NextDouble()<Math.Exp((candidate.Score-current.Score)/temperature)) current=candidate;
                if (candidate.Score>chainBest) { chainBest=candidate.Score; stall=0; } else stall++;
                bestOpening=Math.Max(bestOpening,candidate.Opening.LowerBound);
                if (candidate.Opening.LowerBound<options.MinOpening || candidate.Opening.Status=="unreachable" || TooClustered(candidate.Clusters)) continue;
                var finished=FinalizeCandidate(candidate,attempts);
                if (finished==null || !MeetsComposition(finished) || !exported.Add(Signature(finished)))
                {
                    // Finishing costs seconds, and a chain whose boards keep failing it rarely recovers.
                    if (++failedFinishes>=3) current=null;
                    continue;
                }
                new Engine(finished).Replay(finished.Solution);
                levels.Add(finished);
                onCandidate?.Invoke(finished,levels.Count);
                log($"Candidate {levels.Count}/{options.MaxCandidates} verified: {finished.Blocks.Length} blocks, {finished.Analysis["coveredCells"]} floor cells covered.");
                current=null;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            log($"Stopped: {levels.Count}/{options.MaxCandidates} verified candidates retained.");
        }
        return new(levels,attempts,constructed,evaluated,watch.Elapsed.TotalSeconds);
    }

    private Level? FinalizeCandidate(Candidate original, int attempts)
    {
        if (original.Prefix!=null)
        {
            var moves=new List<Move>();
            for (var p=original.Prefix;p!=null;p=p.Next) moves.AddRange(p.Moves);
            moves.AddRange(original.Level.Solution);
            original=original with { Level=original.Level with { Solution=moves.ToArray() },Prefix=null };
        }
        var c=options.AnySpecials?Evaluate(Decorate(original.Level),DateTime.UtcNow.AddSeconds(2)):original;
        // A new outer layer changes a block's type, so the cluster limit is checked again.
        if(c.Opening.LowerBound<options.MinOpening || TooClustered(c.Clusters))return null;
        var engine = new Engine(c.Level);
        c.Level.Solution = Search.Shorten(engine,c.Level.Solution);
        var (improved,solved)=Search.Improve(engine,c.Level.Solution,100000,8);
        c.Level.Solution=Search.Shorten(engine,improved);
        engine.Replay(c.Level.Solution);
        var opening=Search.Opening(engine,engine.Initial(),12,50000,DateTime.UtcNow.AddSeconds(2));
        if(opening.LowerBound<c.Opening.LowerBound)opening=c.Opening;
        var two=Search.Opening(engine,engine.Initial(),12,50000,DateTime.UtcNow.AddSeconds(2),2);
        var frames=engine.Replay(c.Level.Solution);
        int first=frames.FindIndex(s=>s.Events>0);
        var difficulty=Difficulty.Rate(engine,opening,two);
        c.Level.Analysis = new()
        {
            ["difficulty"] = difficulty.Score, ["difficultyFeatures"] = difficulty.Features,
            ["method"] = options.Method == "anneal" ? "reverse construction + simulated annealing" : "reverse construction + random sampling",
            ["solvability"] = "verifiedByReplay", ["solutionOptimal"] = solved.Optimal,
            ["solverStatus"] = solved.Status,["solverVisited"] = solved.Visited,
            ["solutionMoves"] = c.Level.Solution.Length, ["opening"] = opening,
            ["firstTwoFullRemovals"] = two,
            ["distinctBlocksBeforeFirstEventInWitness"] = c.Level.Solution.Take(Math.Max(0,first-1)).Select(m=>m.Block).Distinct().Count(),
            ["occupancy"] = Math.Round(c.Density,4), ["score"] = Math.Round(c.Score,3),
            ["floorCells"] = engine.Geometry.FloorCount,
            ["coveredCells"] = c.Level.Blocks.Sum(p=>p.Shape.Length),
            ["coverageRequested"] = options.Coverage,
            ["singleCellRatioRequested"] = options.SingleCellRatio, ["blockSizeRequested"] = options.BlockSize,
            ["blockCount"] = c.Level.Blocks.Length,
            ["typeCounts"] = TypeCounts(c.Level), ["typeSpreadRequested"] = options.TypeSpread,
            ["typeClusters"] = c.Clusters, ["maxClusterRequested"] = options.MaxCluster, ["clusterPenaltyRequested"] = options.ClusterPenalty,
            ["singleCellCount"] = c.Level.Blocks.Count(p=>p.Shape.Length==1),
            ["singleCellRatioActual"] = (double)c.Level.Blocks.Count(p=>p.Shape.Length==1)/c.Level.Blocks.Length,
            ["minimumOpeningRequired"] = options.MinOpening,
            ["seed"] = options.Seed, ["attempts"] = attempts,
            ["generationSeconds"] = Math.Round(watch.Elapsed.TotalSeconds,3)
        };
        return c.Level;
    }

    private Level? Construct()
    {
        Layout board = options.FixedLayout ?? CreateLayout();
        var pieces = CreateComposition(board);
        if (pieces == null) return null;
        var template = new Level { Seed=options.Seed,Board=board,Blocks=pieces.ToArray() };
        var engine = new Engine(template);
        var state = new State(Enumerable.Repeat(-1,pieces.Count).ToArray(),pieces.Select(p=>p.Types.Length).ToArray());
        for (int i=0;i<pieces.Count;i++) if (pieces[i].Types.Length==0)
        {
            var used=engine.Occupied(state);
            var fits=Enumerable.Range(0,board.Width*board.Height).Where(p=>engine.Fits(i,p,used)).ToArray();
            if (fits.Length==0) return null;
            state.Positions[i]=fits[random.Next(fits.Length)];
        }
        var undo = new List<Move>();
        int afterComplete=0;
        for (int step=0;step<pieces.Count*45;step++)
        {
            reportProgress();
            bool complete=state.Events==0 && state.Positions.All(p=>p>=0);
            if (complete && afterComplete++>=20) break;
            bool restored=false;
            if (!complete && random.NextDouble()<.75)
            {
                // Restore large pieces first, while there is still room to bring them in through a gate.
                var order=Enumerable.Range(0,pieces.Count).Where(i=>state.Layers[i]>0)
                    .OrderByDescending(i=>pieces[i].Shape.Length+random.NextDouble()*1.5).ToArray();
                // Blocks still off the board all see the same occupied cells.
                var used=engine.Occupied(state);
                foreach (int i in order)
                    if (TryRestore(engine,state,i,used,out var previous,out var forward))
                    { state=previous!; undo.Add(forward!); restored=true; break; }
            }
            if (!restored && TryReverseShift(engine,state,out var shifted,out var move))
            { state=shifted!; undo.Add(move!); }
        }
        if (state.Events!=0 || state.Positions.Any(p=>p<0)) return null;
        var level=template with { Blocks=pieces.Select((p,i)=>p with { Position=engine.Decode(state.Positions[i]) }).ToArray(),Solution=undo.AsEnumerable().Reverse().ToArray() };
        new Engine(level).Replay(level.Solution);
        return level;
    }

    // Anchors from which a shape could leave through a gate of the type on an empty board. Only these
    // can be the goal of a restore, and there are few of them, so restores skip the rest of the board.
    private readonly Dictionary<(Cell[] Shape,string Type),int[]> exitAnchors=new();
    private Layout? exitAnchorBoard;
    private int[] ExitAnchors(Engine engine,int i,string type)
    {
        if (!ReferenceEquals(exitAnchorBoard,engine.Board)) { exitAnchors.Clear();exitAnchorBoard=engine.Board; }
        var shape=engine.Pieces[i].Shape;
        if (exitAnchors.TryGetValue((shape,type),out var anchors)) return anchors;
        var probe=new Engine(new Level { Board=engine.Board,Blocks=[new("probe",shape,new(0,0),[type])] });
        var empty=probe.Occupied(new State([-1],[0]));
        anchors=Enumerable.Range(0,empty.Length).Where(p=>probe.Fits(0,p,empty) && probe.Exit(empty,0,p,type)!=null).ToArray();
        return exitAnchors[(shape,type)]=anchors;
    }
    private bool TryRestore(Engine engine,State state,int i,bool[] occupied,out State? previous,out Move? forward)
    {
        previous=null;forward=null;
        int layer=state.Layers[i]-1;
        if (state.Events-1<engine.Pieces[i].FrozenFor) return false;
        string type=engine.Pieces[i].Types[layer];
        int[] goals;
        bool[] used;
        if (state.Positions[i]>=0) { goals=[state.Positions[i]];used=engine.Occupied(state,i); }
        else
        {
            used=occupied;
            // Gate approaches fill up first, so most calls end here without touching the random source.
            goals=ExitAnchors(engine,i,type).Where(p=>engine.Fits(i,p,used) && engine.Exit(used,i,p,type)!=null).ToArray();
            for (int n=goals.Length-1;n>0;n--) { int k=random.Next(n+1);(goals[n],goals[k])=(goals[k],goals[n]); }
        }
        if (goals.Length==0) return false;
        var restored=state.Copy();restored.Layers[i]=layer;
        foreach (int goal in goals)
        {
            restored.Positions[i]=goal;
            if (engine.Exit(used,i,goal,type)==null) continue;
            var reachable=engine.Reachable(restored,i,used);
            if (reachable.Count==0) continue;
            // Bias insertion away from the boundary to keep gate approaches free
            // for later inverse insertions. Exploration still includes all poses.
            var interiorPoses=reachable.Where(p=>engine.Exit(used,i,p,type)==null).ToArray();
            if(interiorPoses.Length==0)continue;
            // Also keep the block away from others of its type, so types don't pile up by their gate.
            int pos=interiorPoses.OrderByDescending(p=>Interior(engine,p)+random.NextDouble()*3
                -(options.ClusterPenalty>0?3*SameTypeNeighbours(engine,state,i,p,type):0)).First();
            restored.Positions[i]=pos;
            var action=new Move(engine.Pieces[i].Id,engine.Decode(goal));
            if (engine.Apply(restored,action).Key()!=state.Key()) continue;
            previous=restored;forward=action;return true;
        }
        return false;
    }
    private bool TooClustered(ClusterResult clusters)=>options.MaxCluster>0 && clusters.LargestGroup>options.MaxCluster;
    // Blocks of the type already on the board that would touch block i anchored at pos.
    private static int SameTypeNeighbours(Engine e,State state,int i,int pos,string type)
    {
        var at=e.Decode(pos);int count=0;
        for (int j=0;j<e.Pieces.Length;j++)
        {
            var other=e.Pieces[j];
            if (j==i || state.Positions[j]<0 || other.Types.Length==0 || other.Types[state.Layers[j]]!=type) continue;
            var o=e.Decode(state.Positions[j]);
            if (e.Pieces[i].Shape.Any(a=>other.Shape.Any(b=>Math.Abs(at.X+a.X-o.X-b.X)+Math.Abs(at.Y+a.Y-o.Y-b.Y)==1))) count++;
        }
        return count;
    }
    private static int Interior(Engine e,int pos)
    {
        var c=e.Decode(pos);return Math.Min(Math.Min(c.X,e.Board.Width-1-c.X),Math.Min(c.Y,e.Board.Height-1-c.Y));
    }
    private bool TryReverseShift(Engine engine,State state,out State? previous,out Move? forward)
    {
        previous=null;forward=null;
        foreach (int i in Enumerable.Range(0,engine.Pieces.Length).OrderBy(_=>random.Next()))
        {
            if (state.Positions[i]<0) continue;
            var p=engine.Pieces[i];
            var used=engine.Occupied(state,i);
            if (p.Types.Length>0 && engine.Exit(used,i,state.Positions[i],p.Types[state.Layers[i]])!=null) continue;
            var reachable=engine.Reachable(state,i,used).Where(pos=>pos!=state.Positions[i] &&
                (p.Types.Length==0 || engine.Exit(used,i,pos,p.Types[state.Layers[i]])==null)).ToArray();
            if (reachable.Length==0) continue;
            int target=reachable[random.Next(reachable.Length)];
            if (options.ClusterPenalty>0 && p.Types.Length>0 && reachable.Length>1)
            {
                // Of two random destinations take the one touching fewer blocks of the same type.
                int other=reachable[random.Next(reachable.Length)];
                string type=p.Types[state.Layers[i]];
                if (SameTypeNeighbours(engine,state,i,other,type)<SameTypeNeighbours(engine,state,i,target,type)) target=other;
            }
            previous=state.Copy();previous.Positions[i]=target;
            forward=new Move(p.Id,engine.Decode(state.Positions[i]));return true;
        }
        return false;
    }
    private Level? Mutate(Candidate candidate,out Prefix? prefix)
    {
        prefix=null;
        var level=candidate.Level;var engine=candidate.Engine;var state=engine.Initial();var undo=new List<Move>();
        for (int j=0;j<random.Next(1,5);j++)
            if (TryReverseShift(engine,state,out var previous,out var forward)) { state=previous!;undo.Add(forward!); }
        if (undo.Count==0) return null;
        undo.Reverse();
        prefix=new(undo.ToArray(),candidate.Prefix);
        return level with { Blocks=level.Blocks.Select((p,i)=>p with { Position=engine.Decode(state.Positions[i]) }).ToArray(),Analysis=[] };
    }
    private Candidate Evaluate(Level level,DateTime? evaluationDeadline=null,Engine? engine=null)
    {
        engine??=new Engine(level);var initial=engine.Initial();
        double density=(double)level.Blocks.Sum(p=>p.Shape.Length)/engine.Geometry.FloorCount;
        int mobile=0,direct=0,exitPoses=0;
        for(int i=0;i<level.Blocks.Length;i++)
        {
            var used=engine.Occupied(initial,i);
            var reachable=engine.Reachable(initial,i,used);
            if(reachable.Count>1)mobile++;
            if(level.Blocks[i].Types.Length==0)continue;
            int exits=reachable.Count(p=>engine.Exit(used,i,p,level.Blocks[i].Types[0])!=null);
            if(exits>0)direct++;
            exitPoses+=exits;
        }
        var clusters=Clusters.Measure(level);
        // A block that can leave at once makes the forced opening exactly one move; no search needed.
        // A board over the cluster limit can't be saved whatever its opening, so it isn't searched
        // either: the chain has to break the cluster up first, and stalls quickly if it can't.
        var opening=direct>0 ? new DepthResult(1,1,"exact",1) :
            TooClustered(clusters) ? new DepthResult(null,2,"notSearched",1) :
            Search.Opening(engine,initial,Math.Max(options.MinOpening,5),12000,evaluationDeadline??DateTime.UtcNow.AddMilliseconds(800));
        double score=opening.LowerBound*20-direct*7-exitPoses*.15+density*8-Math.Abs(mobile-3)*.25-(double)options.ClusterPenalty*clusters.Penalty;
        // Rank it below any board that can be saved.
        if (TooClustered(clusters)) score-=100+20*(clusters.LargestGroup-options.MaxCluster);
        if (opening.Status=="unreachable") score=-1000;
        return new(level,score,opening,density,engine,clusters);
    }

    private Level Decorate(Level original)
    {
        // Start from a known witness. Every accepted modifier is replayed through
        // the same forward rules, then the opening is measured again from scratch.
        var level=original with { Solution=Search.Shorten(new Engine(original),original.Solution),Analysis=[] };
        var baseEngine=new Engine(level);
        level.Solution=Search.Improve(baseEngine,level.Solution,30000,1.5).Moves;
        if (options.Neutral)
        {
            string last=level.Solution[^1].Block;
            var neutral=level with { Blocks=level.Blocks.Select(p=>p.Id==last?p with {Types=[]}:p).ToArray(),Solution=level.Solution[..^1] };
            if (MeetsComposition(neutral)) level=neutral;
            new Engine(level).Replay(level.Solution);
        }

        // Insert one extra peel after the first full removal. A return drop restores
        // the witness geometry; revalidation catches any earlier accidental peel.
        var engine=new Engine(level);var frames=engine.Replay(level.Solution);
        bool layered=!options.Layered;
        for(int t=1;t<frames.Count-1&&!layered;t++)
        {
            var s=frames[t];if(s.Events==0)continue;
            for(int i=0;i<level.Blocks.Length&&!layered;i++)
            {
                var p=level.Blocks[i];if(s.Positions[i]<0||p.Types.Length==0)continue;
                foreach(int pos in engine.Reachable(s,i))
                {
                    string? type=level.Board.Gates.Select(g=>g.Type).Distinct().FirstOrDefault(type=>type!=p.Types[0]&&engine.Exit(s,i,pos,type)!=null);
                    if(type==null)continue;
                    var blocks=level.Blocks.ToArray();blocks[i]=p with {Types=[type,..p.Types]};
                    var moves=level.Solution.Take(t).Concat([new Move(p.Id,engine.Decode(pos)),new Move(p.Id,engine.Decode(s.Positions[i]))]).Concat(level.Solution.Skip(t)).ToArray();
                    var candidate=level with {Blocks=blocks,Solution=moves};
                    if (!MeetsComposition(candidate)) continue;
                    try
                    {
                        new Engine(candidate).Replay(moves);
                        var assessment=Evaluate(candidate,DateTime.UtcNow.AddMilliseconds(400));
                        if(assessment.Opening.LowerBound<options.MinOpening || TooClustered(assessment.Clusters))continue;
                        level=candidate;layered=true;break;
                    }
                    catch(ArgumentException) { }
                }
            }
        }

        // Specials are an occasional twist in the genre, so cap them instead of applying them
        // to every eligible block. Freeze late-used pieces; the counter is global and layers count too.
        int cap=1+level.Blocks.Length/8, frozen=options.Frozen?0:cap, directional=options.Directional?0:cap;
        engine=new Engine(level);frames=engine.Replay(level.Solution);
        foreach(int i in Enumerable.Range(0,level.Blocks.Length).OrderBy(_=>random.Next()))
        {
            if(frozen>=cap)break;
            var p=level.Blocks[i];int first=Array.FindIndex(level.Solution,m=>m.Block==p.Id);
            if(first<0||frames[first].Events==0)continue;
            var blocks=level.Blocks.ToArray();blocks[i]=p with {FrozenFor=Math.Min(3,frames[first].Events)};
            var candidate=level with {Blocks=blocks};
            try {new Engine(candidate).Replay(candidate.Solution);level=candidate;frozen++;}catch(ArgumentException) { }
        }
        // Try both axis restrictions; corner-turning witnesses are rejected. Prefer pieces that
        // actually move in the solution, so the arrow matters.
        var moved=level.Solution.Select(m=>m.Block).ToHashSet();
        foreach(int i in Enumerable.Range(0,level.Blocks.Length).OrderBy(i=>(moved.Contains(level.Blocks[i].Id)?0:1)+random.NextDouble()))
        {
            if(directional>=cap)break;
            if(level.Blocks[i].Shape.Length==1 && random.NextDouble()<.5)continue;
            foreach(var axis in new[]{Axis.Horizontal,Axis.Vertical}.OrderBy(_=>random.Next()))
            {
                var blocks=level.Blocks.ToArray();blocks[i]=blocks[i] with {Axis=axis};
                var candidate=level with {Blocks=blocks};
                try {new Engine(candidate).Replay(candidate.Solution);level=candidate;directional++;break;}catch(ArgumentException) { }
            }
        }
        new Engine(level).Replay(level.Solution);
        return level;
    }
    private Layout CreateLayout()
    {
        int w=options.Width,h=options.Height;
        var gates=new List<Gate>();
        for (int i=0;i<4;i++)
        {
            int size=i%2==0?w:h;
            int length=Math.Min(size,random.Next(2,4));
            // One gate per side, using the first shared block types.
            gates.Add(new($"g{i+1}",(Side)i,random.Next(size-length+1),length,BlockTypes.All[i%BlockTypes.All.Count].Id));
        }
        var walls=new HashSet<Cell>();
        if (w>=5 && h>=5)
            for (int i=0;i<random.Next(1,4);i++) walls.Add(new(random.Next(1,w-1),random.Next(1,h-1)));
        return new(w,h,walls.ToArray(),gates.ToArray());
    }
    private static Cell[] Rotate(Cell[] cells,int times)
    {
        var result=cells.ToArray();
        for (int i=0;i<times;i++) result=result.Select(c=>new Cell(-c.Y,c.X)).ToArray();
        int x=result.Min(c=>c.X),y=result.Min(c=>c.Y);
        return result.Select(c=>new Cell(c.X-x,c.Y-y)).ToArray();
    }
    private static string Signature(Level l)=>System.Text.Json.JsonSerializer.Serialize(new { l.Board,l.Blocks },Files.Json);
}

