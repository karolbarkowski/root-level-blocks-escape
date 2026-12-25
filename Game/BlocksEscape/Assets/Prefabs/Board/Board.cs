using System;
using System.Collections.Generic;
using BlocksEscape.Levels;
using UnityEngine;
using UnityEngine.Serialization;
using Object = UnityEngine.Object;

namespace BlocksEscape
{
    // Flat board surface spanning X Tiles by Y Tiles cells.
    // The pivot is the board's corner: tiles extend along +X and +Z from the GameObject's position,
    // so the tile edges line up with the editor grid. The surface is a child quad scaled to fit,
    // keeping the board root unscaled for anything parented to it later.
    //
    // Level cell (x, y) has y growing downwards, so level row 0 is the far (+Z) edge of the board.
    // Initialize also creates the level's BoardRules (the live game state); in Play mode the level is rebuilt on Start,
    // and Drop applies a move to both the rules and the spawned blocks.
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class Board : MonoBehaviour
    {
        public const int MaxTiles = 20; // block-puzzle board limit
        const string LevelRootName = "Level"; // root of everything Initialize spawns
        const string BlocksRootName = "Blocks";
        public const string FloorName = "Floor", WallsName = "Walls", GatesName = "Gates";

        [SerializeField, Range(1, MaxTiles)] int xTiles = 8;
        [SerializeField, Range(1, MaxTiles)] int yTiles = 8;
        [SerializeField] Transform surface;

        [Header("Level")]
        [SerializeField] TextAsset level;
        [SerializeField] TextAsset blockTypes; // Packages/com.rootlevel.blocktypes/block-types.json
        [SerializeField, FormerlySerializedAs("blockTypeMaterials")] BlockTypeModels models; // block and gate prefabs per type
        [SerializeField] GameObject wallPrefab;
        [SerializeField] Material floorMaterial; // pen floor inside the fence; UVs are in cells
        [SerializeField] BlockStatusArt statusArt; // blankets, riders and axis arrows on blocks
        [Tooltip("How far each layer of a layered block steps in from the one below, per side, in cells.")]
        [SerializeField, Range(0f, 0.25f)] float layerRim = 0.12f;
        [Tooltip("Glow over the gates a held block fits (Shaders/GateGlow.shader).")]
        [SerializeField] Material gateGlow;
        [SerializeField] BlockExitSettings exit = new();
        [Tooltip("Build the assigned level when Play mode starts. Off when GameFlow picks the levels.")]
        [SerializeField] bool buildOnStart = true;
        [SerializeField, HideInInspector] Transform content; // everything spawned by Initialize

        BoardRules _rules;
        Block[] _blocks = Array.Empty<Block>(); // spawned block per level block index; null when skipped or removed
        readonly List<GateCell> _gates = new();

        BlockTypeSet _types;    // parsed block types, kept in Play mode
        TextAsset _typesSource; // the file _types was parsed from

        // Play mode: fence pieces and gate tiles are kept between levels instead of being destroyed and spawned again
        // (a level has dozens of them, each with children). They wait, inactive, under the Pool child.
        Transform _pool;
        readonly Dictionary<GameObject, Stack<GameObject>> _pooled = new();                // per prefab
        readonly List<(GameObject prefab, GameObject instance)> _inLevel = new();          // taken for the current level

        public int XTiles
        {
            get => xTiles;
            set { xTiles = Mathf.Clamp(value, 1, MaxTiles); UpdateSurface(); }
        }

        public int YTiles
        {
            get => yTiles;
            set { yTiles = Mathf.Clamp(value, 1, MaxTiles); UpdateSurface(); }
        }

        public TextAsset Level
        {
            get => level;
            set => level = value;
        }

        public TextAsset BlockTypes
        {
            get => blockTypes;
            set => blockTypes = value;
        }

        public GameObject WallPrefab => wallPrefab;
        public BlockTypeModels Models => models;
        public Material GateGlowMaterial => gateGlow;
        public BlockExitSettings Exit => exit;
        public Transform Surface => surface;
        public Transform Content => content;
        public Vector2 Size => new Vector2(xTiles, yTiles) * GridUnits.CellSize;

        public BoardRules Rules => _rules;

        // Raised after a level has been spawned.
        public event Action Initialized;

        // Raised when the last typed block has left the board.
        public event Action Completed;

        public Block BlockAt(int index) => index >= 0 && index < _blocks.Length ? _blocks[index] : null;

        // Center of a level cell on the board surface, in the board's local space.
        public Vector3 CellToLocal(int x, int y) => LevelToLocal(new Vector2(x, y));

        // Level coordinates (x right, y down, cell centers on whole numbers) to the board's local space, on the surface.
        public Vector3 LevelToLocal(Vector2 p) =>
            new Vector3((p.x + 0.5f) * GridUnits.CellSize, 0f, (yTiles - p.y - 0.5f) * GridUnits.CellSize);

        public Vector2 LocalToLevel(Vector3 local) =>
            new Vector2(local.x / GridUnits.CellSize - 0.5f, yTiles - 0.5f - local.z / GridUnits.CellSize);

        // Local position of block i resting with its level position (anchor) at the given, possibly fractional, cell.
        public Vector3 BlockLocalPosition(int i, Vector2 anchor) =>
            LevelToLocal(anchor + _blocks[i].PivotCell) + Vector3.up * _blocks[i].PivotHeight;

        public void Initialize() => Initialize(LevelData.Parse(level != null ? level.text : throw new InvalidOperationException("No level assigned.")));

        // Clears previously spawned content, resizes the board to the level and spawns its walls, gates and blocks.
        public void Initialize(LevelData data)
        {
            if (data?.board == null || data.board.width < 1 || data.board.height < 1 ||
                data.board.width > MaxTiles || data.board.height > MaxTiles)
                throw new ArgumentException("Level has no board or an unsupported board size.");
            if (blockTypes == null) throw new InvalidOperationException("No block types assigned.");
            var types = Types();
            // Check every type before clearing, so a bad level leaves the current board untouched.
            foreach (var gate in data.board.gates ?? Array.Empty<GateData>()) types.Get(gate.type);
            foreach (var block in data.blocks ?? Array.Empty<BlockData>())
            foreach (var type in block.types ?? Array.Empty<string>())
                types.Get(type);
            var rules = new BoardRules(data);

            Clear();
            _rules = rules;
            XTiles = data.board.width;
            YTiles = data.board.height;

            content = NewChild(LevelRootName, transform);

            // Walls and gate cells form the fence line that each wall connects to.
            var barriers = new HashSet<Vector2Int>();
            foreach (var cell in data.board.walls ?? Array.Empty<CellData>()) barriers.Add(new Vector2Int(cell.x, cell.y));
            foreach (var gate in data.board.gates ?? Array.Empty<GateData>()) barriers.UnionWith(data.GateCells(gate));
            if (floorMaterial != null) BuildFloor(barriers);

            var walls = NewChild(WallsName, content);
            if (wallPrefab != null)
            {
                foreach (var cell in data.board.walls ?? Array.Empty<CellData>())
                {
                    var wall = Take(wallPrefab, walls);
                    wall.name = $"Wall {cell.x},{cell.y}";
                    wall.transform.localPosition = CellToLocal(cell.x, cell.y);
                    RecordPrefabInstanceChanges(wall.transform);
                    if (wall.TryGetComponent<WallCell>(out var wallCell)) wallCell.Connect(new Vector2Int(cell.x, cell.y), barriers);
                }
            }

            var gates = NewChild(GatesName, content);
            foreach (var gate in data.board.gates ?? Array.Empty<GateData>())
            {
                var type = types.Get(gate.type);
                var prefab = models != null ? models.GateOf(type.Id) : null;
                if (prefab == null) continue;
                var gateRoot = NewChild($"Gate {gate.id} ({type.Name}, {gate.side})", gates);
                foreach (var cell in data.GateCells(gate))
                {
                    // Unrotated whatever the side, so the face on the tile is upright like the blocks' faces.
                    var gateCell = Take(prefab.gameObject, gateRoot).GetComponent<GateCell>();
                    gateCell.name = $"Gate Cell {cell.x},{cell.y}";
                    gateCell.transform.localPosition = CellToLocal(cell.x, cell.y);
                    gateCell.transform.localRotation = Quaternion.identity;
                    gateCell.Setup(gate.id, type);
                    _gates.Add(gateCell);
                    RecordPrefabInstanceChanges(gateCell.transform);
                    RecordPrefabInstanceChanges(gateCell);
                }
            }

            NewChild(BlocksRootName, content);
            _blocks = new Block[rules.BlockCount];
            for (int i = 0; i < _blocks.Length; i++) SpawnBlock(i, rules.Anchor(i), rules.Data(i).types);
            RefreshStatus();

            Initialized?.Invoke();
        }

        // The block types file, parsed once in Play mode; in the editor it is read every time, as it may have changed.
        BlockTypeSet Types()
        {
            if (_types == null || _typesSource != blockTypes || !Application.isPlaying)
            {
                _types = BlockTypeSet.Parse(blockTypes.text);
                _typesSource = blockTypes;
            }
            return _types;
        }

        // A fence piece or gate tile for the level: one waiting in the pool if there is any, otherwise a new instance.
        // Pooled ones come back at the prefab's own rotation and scale (BoardAppear leaves hidden pieces tiny).
        GameObject Take(GameObject prefab, Transform parent)
        {
            if (!Application.isPlaying) return Spawn(prefab, parent);
            GameObject instance = null;
            if (_pooled.TryGetValue(prefab, out var waiting))
                while (waiting.Count > 0 && instance == null) instance = waiting.Pop();
            if (instance == null) instance = Object.Instantiate(prefab, parent, false);
            else
            {
                instance.transform.SetParent(parent, false);
                instance.transform.localRotation = prefab.transform.localRotation;
                instance.transform.localScale = prefab.transform.localScale;
            }
            _inLevel.Add((prefab, instance));
            return instance;
        }

        // Moves the current level's fence pieces and gate tiles to the pool, before the level root is destroyed.
        void PoolLevelPieces()
        {
            if (_pool == null)
            {
                _pool = NewChild("Pool", transform);
                _pool.gameObject.SetActive(false);
            }
            foreach (var (prefab, instance) in _inLevel)
            {
                if (instance == null) continue;
                if (instance.TryGetComponent<BoardAppear>(out var appear)) DestroyImmediate(appear);
                if (instance.TryGetComponent<GateCell>(out var gate)) gate.SetGlow(0f, gateGlow);
                instance.transform.SetParent(_pool, false);
                if (!_pooled.TryGetValue(prefab, out var waiting)) _pooled[prefab] = waiting = new Stack<GameObject>();
                waiting.Push(instance);
            }
            _inLevel.Clear();
        }

        // Pen floor: the cells the fence encloses, found by flooding the grid (plus a margin) from outside.
        // Its edge runs through the fence cell centres like the rails do, with a triangle where a rail runs diagonally.
        // If the fence doesn't close, the whole board is floored.
        void BuildFloor(HashSet<Vector2Int> barriers)
        {
            int minX = -2, minY = -2, maxX = xTiles + 1, maxY = yTiles + 1;
            var outside = new HashSet<Vector2Int> { new Vector2Int(minX, minY) };
            var queue = new Queue<Vector2Int>(outside);
            var steps = new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                foreach (var step in steps)
                {
                    var next = cell + step;
                    if (next.x < minX || next.y < minY || next.x > maxX || next.y > maxY) continue;
                    if (!barriers.Contains(next) && outside.Add(next)) queue.Enqueue(next);
                }
            }

            bool InGrid(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < xTiles && c.y < yTiles;
            bool open = true;
            for (int y = 0; y < yTiles && open; y++)
            for (int x = 0; x < xTiles && open; x++)
            {
                var c = new Vector2Int(x, y);
                if (!barriers.Contains(c) && !outside.Contains(c)) open = false;
            }
            bool Inside(Vector2Int c) => !barriers.Contains(c) && (open ? InGrid(c) : !outside.Contains(c));

            const float lift = 0.002f; // above the meadow, below everything standing on the board
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var corners = new Vector2Int[4];
            var inPen = new bool[4];
            for (int y = minY; y < maxY; y++)
            for (int x = minX; x < maxX; x++)
            {
                // A square between four cell centres, corners in order around it.
                corners[0] = new Vector2Int(x, y);
                corners[1] = new Vector2Int(x + 1, y);
                corners[2] = new Vector2Int(x + 1, y + 1);
                corners[3] = new Vector2Int(x, y + 1);
                int count = 0;
                bool anyInside = false;
                for (int k = 0; k < 4; k++)
                {
                    inPen[k] = Inside(corners[k]) || barriers.Contains(corners[k]);
                    if (inPen[k]) count++;
                    anyInside |= Inside(corners[k]);
                }
                if (!anyInside || count < 3) continue;

                int first = vertices.Count;
                for (int k = 0; k < 4; k++)
                    if (inPen[k]) vertices.Add(LevelToLocal(corners[k]) + Vector3.up * lift);
                triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
                if (count == 4) { triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3); }
            }

            var uvs = new List<Vector2>(vertices.Count);
            foreach (var v in vertices) uvs.Add(new Vector2(v.x, v.z) / GridUnits.CellSize);
            var mesh = new Mesh { name = FloorName };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var floor = new GameObject(FloorName, typeof(MeshFilter), typeof(MeshRenderer));
            floor.transform.SetParent(content, false);
            floor.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = floor.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = floorMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // Spawns block i at the given anchor from the prefab set of its outermost remaining type.
        void SpawnBlock(int i, Vector2 anchor, string[] remaining)
        {
            var blockData = _rules.Data(i);
            if (!TryFindBlockPrefab(blockData, remaining, out var prefab, out int quarterTurns, out var pivotCell))
            {
                Debug.LogWarning($"No block prefab matches the shape of block {blockData.id}; it was skipped.", this);
                return;
            }

            var block = Spawn(prefab.gameObject, content.Find(BlocksRootName)).GetComponent<Block>();
            block.name = $"Block {blockData.id} ({prefab.name})";
            block.Setup(blockData, remaining, pivotCell, quarterTurns);
            _blocks[i] = block;
            block.transform.localPosition = BlockLocalPosition(i, anchor);
            block.transform.localRotation = Quaternion.Euler(0f, quarterTurns * 90f, 0f);
            if (remaining != null && remaining.Length > 1)
            {
                block.StackLayers(SpawnLayers(blockData, anchor, remaining, block.transform.parent), layerRim, statusArt);
                foreach (var single in models.BlocksOf(new[] { remaining[1] }))
                {
                    if (single == null || single.Footprint.Count != 1) continue;
                    block.AddRider(Object.Instantiate(single.gameObject, block.transform.parent, false), statusArt);
                    break;
                }
            }
            RecordPrefabInstanceChanges(block.transform);
            RecordPrefabInstanceChanges(block);
        }

        // One full-size model per remaining type, outermost first, posed where a block of that type would stand.
        // Plain copies rather than prefab instances: they only exist to be stacked inside the block.
        // Empty if any type lacks a model for the shape; the block then shows only its outer type.
        List<GameObject> SpawnLayers(BlockData blockData, Vector2 anchor, string[] remaining, Transform parent)
        {
            var layers = new List<GameObject>();
            foreach (var type in remaining)
            {
                if (!TryFindBlockPrefab(blockData, new[] { type }, out var prefab, out int turns, out var pivotCell))
                {
                    Debug.LogWarning($"No {type} block prefab matches the shape of block {blockData.id}; its layers are not shown.", this);
                    foreach (var spawned in layers) DestroyObject(spawned);
                    layers.Clear();
                    break;
                }
                var layer = Object.Instantiate(prefab.gameObject, parent, false);
                layer.transform.localPosition = LevelToLocal(anchor + pivotCell);
                layer.transform.localRotation = Quaternion.Euler(0f, turns * 90f, 0f);
                layers.Add(layer);
            }
            return layers;
        }

        static void DestroyObject(GameObject go)
        {
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        // Drops block i at a whole-cell anchor: a matching gate peels its outer type or removes it from the board.
        public DropResult Drop(int i, Vector2Int anchor)
        {
            var before = _rules.RemainingTypes(i);
            var result = _rules.Drop(i, anchor);
            var block = _blocks[i];
            if (block != null)
            {
                block.transform.localPosition = BlockLocalPosition(i, anchor);
                if (result != DropResult.Moved)
                {
                    // Removed blocks leave; peeled ones are respawned, as the new outer type may have its own models.
                    // In Play mode the leaving block (for a peel, just its top layer) goes out through its gate first.
                    _blocks[i] = null;
                    var gate = before.Length > 0 ? _rules.Exit(i, before[0]) : null;
                    bool animate = Application.isPlaying && gate != null && exit.dissolve != null;
                    if (result == DropResult.Peeled)
                    {
                        SpawnBlock(i, anchor, _rules.RemainingTypes(i));
                        if (animate && _blocks[i] != null)
                        {
                            var rider = block.Rider;
                            if (rider != null) RiderHop.Play(rider, _blocks[i], statusArt, exit.slideTime * 0.5f, 0.45f);
                            block.KeepTopLayerOnly();
                            BlockGrow.Play(_blocks[i], 1f - 1f / before.Length, exit.slideTime * 0.6f);
                        }
                    }
                    if (animate) PlayExit(block, gate);
                    else DestroyObject(block.gameObject);
                }
            }
            if (result != DropResult.Moved) RefreshStatus(); // a layer left: frozen blocks count down
            if (result != DropResult.Moved && _rules.Solved)
            {
                Debug.Log("Level complete.", this);
                Completed?.Invoke();
            }
            return result;
        }

        void PlayExit(Block block, GateData gate)
        {
            var outward = BoardRules.Outward(gate.side); // level coordinates: y grows down the board, towards -Z
            var direction = transform.TransformDirection(new Vector3(outward.x, 0f, -outward.y)) * GridUnits.CellSize;
            var cells = _gates.FindAll(g => g != null && g.GateId == gate.id);
            BlockExit.Play(block.gameObject, direction, cells, gateGlow, exit);
        }

        // Updates every block's frozen and axis markers from the rules.
        void RefreshStatus()
        {
            for (int i = 0; i < _blocks.Length; i++)
                if (_blocks[i] != null) _blocks[i].ShowStatus(_rules.TurnsToWake(i), _rules.Axis(i), statusArt);
        }

        // Lights the gates of the given block type at amount (0..1) and puts out every other gate.
        public void GlowGates(string type, float amount)
        {
            foreach (var gate in _gates)
                if (gate != null) gate.SetGlow(gate.BlockTypeId == type ? amount : 0f, gateGlow);
        }

        // Matches the block's shape against the prefabs of its outermost remaining type.
        bool TryFindBlockPrefab(BlockData data, string[] remaining, out Block prefab, out int quarterTurns, out Vector2Int pivotCell)
        {
            foreach (var candidate in models != null ? models.BlocksOf(remaining) : Array.Empty<Block>())
            {
                if (candidate != null && candidate.TryMatch(data.shape, out quarterTurns, out pivotCell))
                {
                    prefab = candidate;
                    return true;
                }
            }
            prefab = null;
            quarterTurns = 0;
            pivotCell = default;
            return false;
        }

        // Every spawned level root under the board. Normally just Content, but an undo can restore an old root
        // without its reference; those are found by name so they are never left behind as a duplicate level.
        public List<GameObject> LevelRoots()
        {
            var roots = new List<GameObject>();
            foreach (Transform child in transform)
                if (child == content || child.name == LevelRootName) roots.Add(child.gameObject);
            return roots;
        }

        public void Clear()
        {
            if (Application.isPlaying) PoolLevelPieces();
            foreach (var root in LevelRoots())
            {
                // The floor mesh is generated per level, so it goes with it.
                var floor = root.transform.Find(FloorName);
                if (floor != null && floor.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null)
                {
                    if (Application.isPlaying) Destroy(filter.sharedMesh);
                    else DestroyImmediate(filter.sharedMesh);
                }
                if (Application.isPlaying)
                {
                    // Destroy waits for the end of the frame: hide and detach the old level now, so a level built or
                    // framed in the same frame doesn't see it.
                    root.SetActive(false);
                    root.transform.SetParent(null, false);
                    Destroy(root);
                }
                else DestroyImmediate(root);
            }
            content = null;
            _rules = null;
            _gates.Clear();
            _blocks = Array.Empty<Block>();
        }

        static Transform NewChild(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        internal static void RecordPrefabInstanceChanges(Object instance)
        {
#if UNITY_EDITOR
            // Values changed by script on a prefab instance are only saved once recorded as overrides.
            if (!Application.isPlaying) UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
#endif
        }

        internal static GameObject Spawn(GameObject prefab, Transform parent)
        {
#if UNITY_EDITOR
            // Keep the prefab link when building in the editor, so prefab edits propagate.
            if (!Application.isPlaying)
                return (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, parent);
#endif
            return Object.Instantiate(prefab, parent, false);
        }

        void OnEnable() => UpdateSurface();

        // The spawned level in the scene has no live state after loading, so Play rebuilds it from the level file.
        void Start()
        {
            if (Application.isPlaying && buildOnStart && level != null) Initialize();
        }

        void OnValidate() => UpdateSurface();

        void UpdateSurface()
        {
            if (surface == null) return;
            var size = Size;
            surface.localPosition = new Vector3(size.x * 0.5f, 0f, size.y * 0.5f);
            surface.localRotation = Quaternion.Euler(90f, 0f, 0f); // built-in quad faces -Z; this turns it face-up
            surface.localScale = new Vector3(size.x, size.y, 1f);
        }

        void OnDrawGizmos()
        {
            // Tile lines, so the cells are visible on the plain surface in the Scene view.
            var cell = GridUnits.CellSize;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0f, 0f, 0f, 0.35f);
            const float lift = 0.001f;
            for (int x = 0; x <= xTiles; x++)
                Gizmos.DrawLine(new Vector3(x * cell, lift, 0f), new Vector3(x * cell, lift, yTiles * cell));
            for (int y = 0; y <= yTiles; y++)
                Gizmos.DrawLine(new Vector3(0f, lift, y * cell), new Vector3(xTiles * cell, lift, y * cell));
        }
    }
}
