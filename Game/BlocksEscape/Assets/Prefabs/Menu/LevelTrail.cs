using UnityEngine;

namespace BlocksEscape
{
    // Where everything on a region's level trail lies: rows of five levels winding up the meadow, and after every thirty
    // levels a wider gap for the field they grow. The same region always gets the same trail. Positions are in LevelMap's
    // units, x from the left of its strip and y up from the first row.
    public sealed class LevelTrail
    {
        public const int PerRow = 5, PerField = 30;
        const int RowsPerField = PerField / PerRow;
        const float RowPitch = 74f, FieldGap = 134f, Left = 76f, Right = 317f;

        // A picture beside the trail.
        public struct Decoration
        {
            public MapArt.Picture picture;
            public Vector2 at;
            public float size;
        }

        readonly int _seed;

        public int Levels { get; }
        public int Rows { get; }
        public int Fields { get; }
        public Vector2[] Path { get; }                 // points along the middle of the path, PathSteps between levels
        public Decoration[][] Decorations { get; }     // per row
        public float Height { get; }                   // to above the last field
        public const int PathSteps = 10;

        public LevelTrail(int seed, int levels, MapArt.Picture[] small, MapArt.Picture[] large)
        {
            _seed = seed;
            Levels = Mathf.Max(1, levels);
            Rows = (Levels + PerRow - 1) / PerRow;
            Fields = (Levels + PerField - 1) / PerField;
            Height = FieldAt(Fields - 1).y + 72f;

            Path = new Vector2[(Levels - 1) * PathSteps + 1];
            for (int i = 0; i < Levels - 1; i++)
                for (int k = 0; k < PathSteps; k++) Path[i * PathSteps + k] = Between(i, k / (float)PathSteps);
            Path[^1] = LevelAt(Levels - 1);

            Decorations = new Decoration[Rows][];
            for (int row = 0; row < Rows; row++) Decorations[row] = Decorate(row, small, large);
        }

        public static int RowOf(int level) => level / PerRow;
        public float RowY(int row) => row * RowPitch + row / RowsPerField * FieldGap;

        // The rows around a height, so only those need drawing.
        public int RowBelow(float y) => Mathf.Clamp(Mathf.FloorToInt(y / (RowPitch + FieldGap / RowsPerField)) - 2, 0, Rows - 1);

        // Even rows run to the right, odd ones back; a row starts right above where the one below ended.
        float EndX(int row) => row < 0 ? Left : (row % 2 == 0 ? Right : Left) + (Random01(row, 1) - 0.5f) * 22f;

        public Vector2 LevelAt(int level)
        {
            int row = level / PerRow, i = level % PerRow;
            float t = i / (PerRow - 1f), wave = Mathf.Sin(t * Mathf.PI * (Random01(row, 3) < 0.45f ? 2f : 1f)) * (Random01(row, 2) < 0.5f ? -1f : 1f) * (8f + 5f * Random01(row, 4));
            return new Vector2(Mathf.Lerp(EndX(row - 1), EndX(row), t), RowY(row) + wave);
        }

        // The field that grows with levels 1-30, 31-60 and so on stands above them.
        public Vector2 FieldAt(int field)
        {
            int last = Mathf.Min((field + 1) * RowsPerField, Rows) - 1;
            return new Vector2(208f, RowY(last) + (RowPitch + FieldGap) * 0.5f - 2f);
        }

        // On the path from a level to the next, t from 0 to 1.
        public Vector2 Between(int level, float t)
        {
            Vector2 b = LevelAt(level), c = LevelAt(level + 1);
            if (level % PerRow != PerRow - 1)
            {
                Vector2 a = level % PerRow == 0 ? b - (c - b) * 0.6f : LevelAt(level - 1), d = level % PerRow == PerRow - 2 ? c + (c - b) * 0.6f : LevelAt(level + 2);
                return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t);
            }
            // A turn: bulges outwards, or past a field sways once.
            float side = level / PerRow % 2 == 0 ? 1f : -1f, rise = c.y - b.y;
            if (rise < RowPitch * 1.6f)
            {
                var p = b + new Vector2(side * 32f, 4f); var q = c + new Vector2(side * 32f, -4f); float u = 1f - t;
                return u * u * u * b + 3f * u * u * t * p + 3f * u * t * t * q + t * t * t * c;
            }
            return new Vector2(Mathf.Lerp(b.x, c.x, t) + side * (Mathf.Sin(t * Mathf.PI) * 16f - Mathf.Sin(t * Mathf.PI * 2f) * 12f), Mathf.Lerp(b.y, c.y, t));
        }

        Decoration[] Decorate(int row, MapArt.Picture[] small, MapArt.Picture[] large)
        {
            var found = new System.Collections.Generic.List<Decoration>();
            float y = RowY(row);
            for (int side = 0; side < 2; side++)
            {
                if (Random01(row, 10 + side) > 0.62f) continue;
                int pick = (int)(Random01(row, 12 + side) * small.Length) % small.Length;
                float x = 12f + Random01(row, 14 + side) * 10f;
                found.Add(new Decoration { picture = small[pick], at = new Vector2(side == 0 ? x : 389f - x, y + 24f + Random01(row, 16 + side) * 14f), size = 0.86f + 0.2f * Random01(row, 18 + side) });
            }
            bool beforeGap = row % RowsPerField == RowsPerField - 1 || row == Rows - 1;
            if (beforeGap) // something bigger next to the field
                found.Add(new Decoration { picture = large[row / RowsPerField % large.Length], at = new Vector2(338f, y + 96f + Random01(row, 20) * 12f), size = 1f });
            found.Sort((a, b) => b.at.y.CompareTo(a.at.y));
            return found.ToArray();
        }

        // The same for the same region, row and use every time.
        float Random01(int row, int use)
        {
            unchecked
            {
                uint h = (uint)(_seed * 73856093 ^ (row + 1) * 19349663 ^ use * 83492791);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; h *= 0x27d4eb2d; h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }
    }
}
