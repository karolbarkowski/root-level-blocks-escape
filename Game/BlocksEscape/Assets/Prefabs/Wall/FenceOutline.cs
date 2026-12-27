using System.Collections.Generic;
using UnityEngine;

namespace BlocksEscape
{
    // The outline of a pen's floor, one edge per floor cell side that has no floor behind it, and the fence along it.
    // The fence stands just outside the floor, so what it encloses is exactly the space blocks can use. Level
    // coordinates: x right, y down, cell centres on whole numbers.
    public sealed class FenceOutline
    {
        // From the floor's edge to the middle of the rails: half a post, so posts don't stand on the floor.
        public const float Gap = 0.13f;

        enum Kind { None, Fence, Gate }

        readonly struct Edge
        {
            public readonly Vector2Int Cell, Out; // the floor cell and the direction away from it
            public Edge(Vector2Int cell, Vector2Int outward) { Cell = cell; Out = outward; }
            public Vector2Int Along => new(-Out.y, Out.x); // clockwise around the floor
            public Vector2 End => Cell + (Vector2)(Out + Along) * 0.5f;
        }

        // A place where two edges meet: a post, or just a rail's end where the fence runs into the side of a gate.
        public readonly struct Piece
        {
            public readonly Vector2 Position;
            public readonly bool Post;
            public readonly Vector2 ArmA, ArmB; // to halfway along the rails on either side; zero without a rail
            public Piece(Vector2 position, bool post, Vector2 armA, Vector2 armB) { Position = position; Post = post; ArmA = armA; ArmB = armB; }
        }

        public readonly List<Piece> Pieces = new();
        public readonly List<Rect> Floor = new(); // the floor cells and the strip up to the fence; may overlap

        public FenceOutline(IEnumerable<Vector2Int> floor, ICollection<Vector2Int> walls, ICollection<Vector2Int> gates)
        {
            var cells = new HashSet<Vector2Int>(floor);
            var outward = new[] { new Vector2Int(0, -1), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(-1, 0) };

            Kind KindOf(Edge e) => gates.Contains(e.Cell + e.Out) ? Kind.Gate : walls.Contains(e.Cell + e.Out) ? Kind.Fence : Kind.None;
            Edge Next(Edge e)
            {
                var ahead = e.Cell + e.Along;
                if (!cells.Contains(ahead)) return new Edge(e.Cell, e.Along);
                return cells.Contains(ahead + e.Out) ? new Edge(ahead + e.Out, -e.Along) : new Edge(ahead, e.Out);
            }
            // Where the fence changes from edge a to b. Only edges with a fence move it off the floor's edge.
            Vector2 Joint(Edge a, Edge b)
            {
                var p = a.End;
                if (KindOf(a) == Kind.Fence) p += (Vector2)a.Out * Gap;
                if (KindOf(b) == Kind.Fence && (b.Out != a.Out || KindOf(a) != Kind.Fence)) p += (Vector2)b.Out * Gap;
                return p;
            }

            foreach (var cell in cells)
            {
                Floor.Add(new Rect(cell.x - 0.5f, cell.y - 0.5f, 1f, 1f));
                foreach (var direction in outward)
                {
                    if (cells.Contains(cell + direction)) continue;
                    var edge = new Edge(cell, direction);
                    var next = Next(edge);
                    AddStrip(edge.End - edge.Along, edge.End + (Vector2)direction * Gap);
                    bool corner = next.Cell == cell;
                    if (corner) AddStrip(edge.End, edge.End + (Vector2)(direction + next.Out) * Gap);

                    bool before = KindOf(edge) == Kind.Fence, after = KindOf(next) == Kind.Fence;
                    if (!before && !after) continue;
                    var position = Joint(edge, next);
                    // The rail behind starts at the joint before this edge; the one ahead ends at the joint after the next.
                    Vector2 armA = before ? (Joint(Previous(edge, cells), edge) - position) * 0.5f : Vector2.zero;
                    Vector2 armB = after ? (Joint(next, Next(next)) - position) * 0.5f : Vector2.zero;
                    Pieces.Add(new Piece(position, before && after || corner, armA, armB));
                }
            }
        }

        // The edge that leads to e: Next, walked the other way.
        static Edge Previous(Edge e, HashSet<Vector2Int> cells)
        {
            var behind = e.Cell - e.Along;
            if (!cells.Contains(behind)) return new Edge(e.Cell, -e.Along);
            return cells.Contains(behind + e.Out) ? new Edge(behind + e.Out, e.Along) : new Edge(behind, e.Out);
        }

        void AddStrip(Vector2 a, Vector2 b)
        {
            var min = Vector2.Min(a, b);
            Floor.Add(new Rect(min, Vector2.Max(a, b) - min));
        }
    }
}
