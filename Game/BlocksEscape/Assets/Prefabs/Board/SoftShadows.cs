using System.Collections.Generic;
using UnityEngine;

namespace BlocksEscape
{
    // A soft shadow under every block and along the fence, as flat vertex-shaded meshes. Each shape's mesh is
    // made once. A held block's shadow moves away from the light and fades as the block lifts.
    [RequireComponent(typeof(Board))]
    public sealed class SoftShadows : MonoBehaviour
    {
        [SerializeField] Material material;
        [SerializeField, Range(0f, 1f)] float strength = 0.55f;
        [SerializeField] float softness = 0.42f;                       // cells
        [SerializeField] Vector2 offset = new Vector2(0.16f, -0.15f); // cells, x right and z up the board

        Board _board;
        readonly Dictionary<Block, Transform> _shadows = new();
        readonly List<Block> _gone = new();
        readonly Dictionary<string, Mesh> _meshes = new();
        Transform _root;
        MeshRenderer _fence;
        Transform _floor;
        MaterialPropertyBlock _fenceFade;
        float _shownFade;
        static readonly int FadeId = Shader.PropertyToID("_Fade");

        void Awake() { _board = GetComponent<Board>(); _board.Initialized += Rebuild; }
        void OnDestroy() => _board.Initialized -= Rebuild;

        void Rebuild()
        {
            if (_root != null) Destroy(_root.gameObject);
            _shadows.Clear();
            _root = new GameObject("Soft Shadows").transform;
            _root.SetParent(transform, false);
            var cells = new HashSet<Vector2Int>();
            foreach (var w in GetComponentsInChildren<WallCell>()) cells.Add(CellOf(w.transform));
            foreach (var g in GetComponentsInChildren<GateCell>()) cells.Add(CellOf(g.transform));
            var fence = Make(FenceMesh(cells), "Fence");
            fence.localPosition = Vector3.up * 0.004f;
            _fence = fence.GetComponent<MeshRenderer>();
            _fenceFade ??= new MaterialPropertyBlock();
            _shownFade = 1f;
            _floor = _board.Content != null ? _board.Content.Find(Board.FloorName) : null;
        }

        Vector2Int CellOf(Transform t) { var p = transform.InverseTransformPoint(t.position); return new Vector2Int(Mathf.RoundToInt(p.x / GridUnits.CellSize - 0.5f), Mathf.RoundToInt(p.z / GridUnits.CellSize - 0.5f)); }

        Transform Make(Mesh mesh, string name)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(_root, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        void LateUpdate()
        {
            if (_root == null || _board.Rules == null) return;
            for (int i = 0; i < _board.Rules.BlockCount; i++)
            {
                var block = _board.BlockAt(i);
                if (block == null) continue;
                if (!_shadows.TryGetValue(block, out var shadow)) _shadows[block] = shadow = Make(BlockMesh(block), block.name);
                var p = transform.InverseTransformPoint(block.transform.position);
                float lift = Mathf.Max(0f, p.y - block.PivotHeight);
                shadow.localPosition = new Vector3(p.x + offset.x * lift * 2.2f, 0.008f, p.z + offset.y * lift * 2.2f);
                shadow.localScale = Vector3.one * block.transform.localScale.x;
            }
            // The fence's shadow comes and goes with the pen's floor (BoardAppear).
            float fade = _floor != null ? Mathf.Clamp01(_floor.localScale.x * 2f - 1f) : 0f;
            if (fade != _shownFade)
            {
                _shownFade = fade;
                _fence.enabled = fade > 0f;
                _fenceFade.SetFloat(FadeId, fade);
                _fence.SetPropertyBlock(fade < 1f ? _fenceFade : null);
            }
            _gone.Clear();
            foreach (var pair in _shadows) if (pair.Key == null || !pair.Key.enabled) _gone.Add(pair.Key);
            foreach (var block in _gone) { if (_shadows[block] != null) Destroy(_shadows[block].gameObject); _shadows.Remove(block); }
        }

        // Turned to the block's rotation, so the shadow always falls the same way.
        Mesh BlockMesh(Block block)
        {
            var rects = new List<Vector2>();
            var key = new System.Text.StringBuilder();
            foreach (var c in block.Footprint)
            {
                var v = block.transform.localRotation * new Vector3(c.x, 0f, -c.y);
                rects.Add(new Vector2(Mathf.Round(v.x), Mathf.Round(v.z)));
                key.Append(rects[^1]);
            }
            if (!_meshes.TryGetValue(key.ToString(), out var mesh)) _meshes[key.ToString()] = mesh = Grid(rects, 0.42f, offset, softness, strength);
            return mesh;
        }

        Mesh FenceMesh(HashSet<Vector2Int> cells)
        {
            var points = new List<Vector2>();
            foreach (var c in cells) points.Add(new Vector2(c.x + 0.5f, c.y + 0.5f));
            return Grid(points, 0.10f, new Vector2(0.14f, -0.12f), 0.62f, 0.42f, cells);
        }

        // A fine grid over the cells; darkness falls off with the distance to the nearest cell's square. With a fence, the
        // squares are joined along neighbouring cells.
        static Mesh Grid(List<Vector2> cells, float half, Vector2 shift, float soft, float strength, HashSet<Vector2Int> fence = null)
        {
            const float step = 0.125f;
            var min = new Vector2(1e9f, 1e9f); var max = -min;
            foreach (var c in cells) { min = Vector2.Min(min, c); max = Vector2.Max(max, c); }
            min += shift - Vector2.one * (half + soft + step); max += shift + Vector2.one * (half + soft + step);
            int w = Mathf.CeilToInt((max.x - min.x) / step) + 1, h = Mathf.CeilToInt((max.y - min.y) / step) + 1;
            var alpha = new float[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = min + new Vector2(x, y) * step - shift;
                float d = 1e9f;
                foreach (var c in cells)
                {
                    if (Mathf.Abs(c.x - p.x) > 2f || Mathf.Abs(c.y - p.y) > 2f) continue;
                    d = Mathf.Min(d, Box(p - c, half, half));
                    foreach (var n in new[] { Vector2.right, Vector2.up })
                        if (fence != null ? fence.Contains(new Vector2Int(Mathf.FloorToInt(c.x + n.x), Mathf.FloorToInt(c.y + n.y))) : cells.Contains(c + n))
                            d = Mathf.Min(d, Box(p - c - n * 0.5f, n.x > 0 ? 0.5f + half : half, n.y > 0 ? 0.5f + half : half));
                }
                float t = Mathf.Clamp01(1f - (d + soft * 0.35f) / soft);
                alpha[y * w + x] = t * t * (3f - 2f * t) * strength;
            }
            var vertices = new List<Vector3>(); var colors = new List<Color>(); var triangles = new List<int>(); var index = new int[w * h];
            for (int i = 0; i < index.Length; i++) index[i] = -1;
            int V(int i)
            {
                if (index[i] >= 0) return index[i];
                index[i] = vertices.Count;
                vertices.Add(new Vector3((min.x + i % w * step) * GridUnits.CellSize, 0f, (min.y + i / w * step) * GridUnits.CellSize));
                colors.Add(new Color(1f, 1f, 1f, alpha[i]));
                return index[i];
            }
            for (int y = 0; y + 1 < h; y++)
            for (int x = 0; x + 1 < w; x++)
            {
                int a = y * w + x, b = a + 1, c = a + w, d = c + 1;
                if (alpha[a] + alpha[b] + alpha[c] + alpha[d] < 0.004f) continue;
                triangles.Add(V(a)); triangles.Add(V(c)); triangles.Add(V(d)); triangles.Add(V(a)); triangles.Add(V(d)); triangles.Add(V(b));
            }
            var mesh = new Mesh { name = "Soft Shadow", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices); mesh.SetColors(colors); mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
            return mesh;
        }

        static float Box(Vector2 p, float hx, float hy)
        {
            const float round = 0.08f;
            var q = new Vector2(Mathf.Abs(p.x) - hx + round, Mathf.Abs(p.y) - hy + round);
            return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - round;
        }
    }
}
