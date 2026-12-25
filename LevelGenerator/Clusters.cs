namespace BlockPuzzle;

// How much blocks of one type bunch together at the start. Two blocks touch when they share a cell
// edge; a group is a set of blocks with the same outer type joined by touching. Neutral blocks are
// ignored. Penalty is the sum of (size - 1)^2 over the groups, so one group of three costs more
// than two separate pairs.
public sealed record ClusterResult(int TouchingPairs, int LargestGroup, int BlocksTouchingOwnType, int Penalty);

public static class Clusters
{
    public static ClusterResult Measure(Level level)
    {
        var blocks = level.Blocks;
        int width = level.Board.Width, height = level.Board.Height, count = blocks.Length;
        var owner = new int[width * height];
        for (int i = 0; i < owner.Length; i++) owner[i] = -1;
        for (int i = 0; i < count; i++)
        {
            if (blocks[i].Types.Length == 0) continue;
            foreach (var c in blocks[i].Shape) owner[(blocks[i].Position.Y + c.Y) * width + blocks[i].Position.X + c.X] = i;
        }
        var group = new int[count];
        for (int i = 0; i < count; i++) group[i] = i;
        int Find(int i) { while (group[i] != i) i = group[i] = group[group[i]]; return i; }
        var touching = new bool[count * count];
        int pairs = 0;
        void Join(int a, int b)
        {
            if (b < 0 || a == b || blocks[a].Types[0] != blocks[b].Types[0]) return;
            int key = Math.Min(a, b) * count + Math.Max(a, b);
            if (touching[key]) return;
            touching[key] = true; pairs++;
            group[Find(a)] = Find(b);
        }
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int a = owner[y * width + x];
                if (a < 0) continue;
                if (x + 1 < width) Join(a, owner[y * width + x + 1]);
                if (y + 1 < height) Join(a, owner[(y + 1) * width + x]);
            }
        var sizes = new int[count];
        for (int i = 0; i < count; i++) if (blocks[i].Types.Length > 0) sizes[Find(i)]++;
        int largest = 0, clustered = 0, penalty = 0;
        foreach (int size in sizes)
        {
            if (size == 0) continue;
            largest = Math.Max(largest, size);
            if (size > 1) { clustered += size; penalty += (size - 1) * (size - 1); }
        }
        return new(pairs, largest, clustered, penalty);
    }
}
