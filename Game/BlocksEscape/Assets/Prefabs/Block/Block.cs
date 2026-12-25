using System;
using System.Collections.Generic;
using BlocksEscape.Levels;
using UnityEngine;
using UnityEngine.Serialization;

namespace BlocksEscape
{
    // A block on the board. The prefab declares which cells its mesh covers (its footprint), so the board
    // can match a level shape to a prefab in any of four 90° rotations; mirror images are separate prefabs.
    // Footprint cells are in level coordinates (x right, y down) relative to the cell under the pivot,
    // and the pivot must sit on that cell's center. Each prefab is a model made for one block type (see BlockTypeModels).
    [DisallowMultipleComponent]
    public sealed class Block : MonoBehaviour
    {
        [SerializeField] Vector2Int[] footprint = { Vector2Int.zero };
        [SerializeField] string blockId;
        [SerializeField, FormerlySerializedAs("colors")] string[] types = Array.Empty<string>(); // outside to inside; empty = neutral
        [SerializeField] Vector2Int pivotCell; // shape cell under the pivot, relative to the level position
        [SerializeField] string axis = "free";
        [SerializeField] int frozenFor;
        [SerializeField] int quarterTurns; // rotation on the board, see TryMatch

        [Header("Status")]
        [Tooltip("Centre of the face on top, in footprint coordinates (level x right, y down).")]
        [SerializeField] Vector2 headCell;
        [SerializeField] Material awakeMaterial;
        [Tooltip("Same model with the eyes painted shut, shown while the block is frozen.")]
        [SerializeField] Material sleepMaterial;
        [Tooltip("Blanket and nightcap for this shape, shown while the block is frozen.")]
        [SerializeField] Mesh blanket;

        const string BlanketName = "Blanket", NumberName = "Number", ArrowName = "Axis Arrow", TurnsName = "Turns", LayersName = "Layers", RiderName = "Rider";
        const float PunchTime = 0.3f;
        Transform _number; // holds the turns-to-wake number; turned to the camera and offset from its anchor on screen
        Vector3 _numberAnchor; // in block space
        Vector3 _numberShift; // along the screen: right, up, and towards the camera to stay clear of the blanket and snout
        int _shownTurns;
        float _punch; // time left of the number's hop after it changed
        Material _hiddenFace; // set while a rider is on its way to become this block's face

        float _pivotHeight = float.NaN; // cached in Play mode, where the mesh no longer changes

        public IReadOnlyList<Vector2Int> Footprint => footprint;
        public string BlockId => blockId;
        public Vector2Int PivotCell => pivotCell;
        public IReadOnlyList<string> Types => types;
        public string Axis => axis;
        public int FrozenFor => frozenFor;

        // Height from the pivot down to the bottom of the mesh, so the block can be lifted to rest on the board.
        // Read every frame while dragging, so in Play mode it is measured once (the lookup allocates).
        public float PivotHeight
        {
            get
            {
                if (!Application.isPlaying) return MeasurePivotHeight();
                if (float.IsNaN(_pivotHeight)) _pivotHeight = MeasurePivotHeight();
                return _pivotHeight;
            }
        }

        float MeasurePivotHeight()
        {
            var meshFilter = GetComponentInChildren<MeshFilter>(true);
            if (meshFilter == null || meshFilter.sharedMesh == null) return 0f;
            var bounds = meshFilter.sharedMesh.bounds;
            var bottom = meshFilter.transform.TransformPoint(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
            return transform.position.y - bottom.y;
        }

        // Finds the rotation that turns this footprint into a level shape (cells relative to the block position).
        // quarterTurns is clockwise seen from above (yaw of 90° per turn); pivotCell is the shape cell under the pivot.
        public bool TryMatch(IReadOnlyList<CellData> shape, out int quarterTurns, out Vector2Int pivotCell)
        {
            quarterTurns = 0;
            pivotCell = default;
            if (shape == null || shape.Count != footprint.Length) return false;

            var target = new HashSet<Vector2Int>();
            foreach (var cell in shape) target.Add(new Vector2Int(cell.x, cell.y));
            var targetMin = Min(target);

            for (int turns = 0; turns < 4; turns++)
            {
                var rotated = new Vector2Int[footprint.Length];
                for (int i = 0; i < footprint.Length; i++) rotated[i] = Rotate(footprint[i], turns);
                var offset = targetMin - Min(rotated); // moves the rotated footprint onto the shape
                bool matches = true;
                foreach (var cell in rotated)
                    if (!target.Contains(cell + offset)) { matches = false; break; }
                if (!matches) continue;

                quarterTurns = turns;
                pivotCell = offset; // the pivot is footprint cell (0,0), which rotation leaves in place
                return true;
            }
            return false;
        }

        // Quarter turns clockwise seen from above, in level coordinates (y down): right -> down -> left -> up.
        static Vector2Int Rotate(Vector2Int cell, int quarterTurns)
        {
            for (int i = 0; i < quarterTurns; i++) cell = new Vector2Int(-cell.y, cell.x);
            return cell;
        }

        static Vector2Int Min(IEnumerable<Vector2Int> cells)
        {
            var min = new Vector2Int(int.MaxValue, int.MaxValue);
            foreach (var cell in cells) min = Vector2Int.Min(min, cell);
            return min;
        }

        // Shows the block's state: a frozen block sleeps (eyes shut) under a blanket carrying the number of layers that
        // still have to leave the board before it wakes; an axis-locked block carries an arrow along its axis.
        public void ShowStatus(int turnsToWake, string moveAxis, BlockStatusArt art)
        {
            var body = Body();
            if (body == null || art == null) return;
            bool asleep = turnsToWake > 0, locked = moveAxis == "horizontal" || moveAxis == "vertical";
            if (awakeMaterial != null) body.sharedMaterial = _hiddenFace != null ? _hiddenFace : FaceMaterial(asleep);
            var rider = Rider;
            if (rider != null && rider.TryGetComponent<MeshRenderer>(out var riderMesh)) riderMesh.sharedMaterial = FaceMaterial(asleep);
            float top = body.bounds.max.y;

            // The number goes on the cell farthest from the face, the arrow on the middle; on short blocks they share a cell.
            bool one = footprint.Length == 1;
            bool shared = asleep && locked && !one && (TailCell() - Center()).magnitude < 0.9f;
            ShowBlanket(body, asleep, art);
            // Its height is the back's: the body's highest point is the ears.
            ShowNumber(turnsToWake, body.bounds.min.y + body.bounds.size.y * 0.8f, one || shared, 
                one ? new Vector3(0f, -0.4f, 0.35f) : !shared ? new Vector3(0f, 0f, 0.2f) : moveAxis == "vertical" ? new Vector3(-0.17f, 0f, 0.2f) : new Vector3(0f, 0.2f, 0.2f), art);

            var arrow = transform.Find(ArrowName);
            if (locked && art.AxisArrow != null)
            {
                if (arrow == null)
                {
                    arrow = Instantiate(art.AxisArrow, transform, false).transform;
                    arrow.name = ArrowName;
                }
                // Centred on the block, or behind the face where that is in the middle; on a one-cell block, which is all
                // face, it is smaller.
                bool faceInMiddle = !one && (Center() - headCell).magnitude < 0.6f;
                var spot = shared ? TailCell() : faceInMiddle ? TailCell(asleep ? 1 : 0) : Center();
                var p = transform.TransformPoint(FootprintToLocal(spot));
                // Level x is world x, level y runs along world z; the model points along x.
                var board = BoardRotation();
                if (shared) p += board * (moveAxis == "vertical" ? new Vector3(0.28f, 0f, 0f) : new Vector3(0f, 0f, -0.27f)) * GridUnits.CellSize; // beside the number
                arrow.position = new Vector3(p.x, top - 0.02f, p.z);
                arrow.rotation = board * Quaternion.Euler(0f, moveAxis == "vertical" ? 90f : 0f, 0f);
                arrow.localScale = Vector3.one * (shared ? 0.55f : one ? 0.6f : 1f);
            }
            else if (arrow != null) DestroyChild(arrow);
        }

        Material FaceMaterial(bool asleep) => asleep && sleepMaterial != null ? sleepMaterial : awakeMaterial;

        // The blanket hangs on the body, so on a stack it covers the top layer. When the block wakes it flies off.
        void ShowBlanket(MeshRenderer body, bool asleep, BlockStatusArt art)
        {
            var cover = body.transform.Find(BlanketName);
            if (asleep && cover == null && blanket != null)
            {
                cover = new GameObject(BlanketName).transform;
                cover.SetParent(body.transform, false);
                cover.gameObject.AddComponent<MeshFilter>().sharedMesh = blanket;
                var mesh = cover.gameObject.AddComponent<MeshRenderer>();
                mesh.sharedMaterial = sleepMaterial != null ? art.BlanketMaterial : art.FacelessMaterial; // no face, no nightcap
                mesh.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mesh.receiveShadows = false;
                mesh.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                mesh.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
            else if (!asleep && cover != null)
            {
                if (Application.isPlaying) BlanketOff.Play(cover, transform.parent);
                else DestroyChild(cover);
            }
        }

        void ShowNumber(int turns, float height, bool small, Vector3 shift, BlockStatusArt art)
        {
            _number = transform.Find(NumberName);
            if (turns <= 0)
            {
                if (_number != null) DestroyChild(_number);
                _number = null;
                _shownTurns = 0;
                return;
            }
            if (_number == null)
            {
                _number = new GameObject(NumberName).transform;
                _number.SetParent(transform, false);
                _shownTurns = 0;
            }
            var tail = transform.TransformPoint(FootprintToLocal(TailCell()));
            _numberAnchor = transform.InverseTransformPoint(new Vector3(tail.x, height, tail.z));
            _numberShift = shift * GridUnits.CellSize;
            if (_shownTurns != turns)
            {
                WorldText.Show(_number, TurnsName, turns.ToString(), art.Font, small ? art.SmallNumberHeight : art.NumberHeight);
                if (_shownTurns > 0 && Application.isPlaying) _punch = PunchTime;
                _shownTurns = turns;
            }
            PlaceNumber();
        }

        // The next animal of a layered block, riding on its back.
        public Transform Rider => transform.Find(RiderName);

        // Puts the rider on: model is a one-cell block of the next type. It sits on the cell farthest from the face (the
        // second farthest if a sleeping block's number is there), or in the front corner of a one-cell block.
        public void AddRider(GameObject model, BlockStatusArt art)
        {
            var body = Body();
            if (body == null || art == null) { DestroyObject(model); return; }
            bool one = footprint.Length == 1;
            var rider = model.transform;
            rider.name = RiderName;
            if (model.TryGetComponent<Block>(out var block)) DestroyImmediate(block); // a rider is only a model
            rider.SetParent(transform, true);
            var board = BoardRotation();
            rider.rotation = board; // upright whichever way the block lies
            rider.localScale = Vector3.one * (one ? art.SmallRiderSize : art.RiderSize);
            var seat = transform.TransformPoint(FootprintToLocal(TailCell(frozenFor > 0 && footprint.Length > 2 ? 1 : 0)));
            if (one) seat += board * new Vector3(0.31f, 0f, -0.33f) * GridUnits.CellSize;
            rider.position = seat;
            if (!model.TryGetComponent<MeshRenderer>(out var mesh)) return;
            // Its feet sink into the back, which is lower than the body's highest point, the ears.
            float back = body.bounds.min.y + body.bounds.size.y * (one ? 0.62f : 0.76f);
            rider.position += Vector3.up * (back - mesh.bounds.min.y);
        }

        // Hides the block's own face until ShowFace, while the rider that becomes it is still on its way (RiderHop).
        public void HideFace(BlockStatusArt art)
        {
            _hiddenFace = art != null ? art.FacelessMaterial : null;
            var body = Body();
            if (body != null && _hiddenFace != null) body.sharedMaterial = _hiddenFace;
        }

        public void ShowFace()
        {
            if (_hiddenFace == null) return;
            _hiddenFace = null;
            var body = Body();
            if (body != null) body.sharedMaterial = FaceMaterial(_shownTurns > 0);
        }

        // Where a one-cell block of the same animal would stand to have its face exactly where this block has it.
        public Vector3 HeadPosition => transform.TransformPoint(FootprintToLocal(headCell));

        Quaternion BoardRotation() => transform.parent != null ? transform.parent.rotation : Quaternion.identity;

        // Shows a block with several types as a stack of literal layers, outermost on top: one model per type, each
        // squashed to 1/n of the height so the stack is as tall as a single block. Like a stepped cake, each layer is
        // inset by rim (in cells, per side) from the one below, so every layer shows a ledge from above; the bottom one
        // keeps the full footprint. layers are full-size models of this block's shape (top first) already posed on the
        // board; they become children and lose their Block component. Lower layers show no face: their ears would stick out.
        public void StackLayers(IReadOnlyList<GameObject> layers, float rim, BlockStatusArt art)
        {
            var own = GetComponent<MeshRenderer>();
            if (own == null || layers == null || layers.Count < 2) return;
            float bottom = own.bounds.min.y, height = own.bounds.size.y;
            int n = layers.Count;

            var root = new GameObject(LayersName).transform;
            root.SetParent(transform, false);
            for (int k = 0; k < n; k++)
            {
                var layer = layers[k].transform;
                layer.name = $"Layer {k} ({types[k]})";
                var cells = Vector2.one; // the layer's footprint extent along its own x and z, in cells
                if (layer.TryGetComponent<Block>(out var block))
                {
                    cells = block.Extent();
                    DestroyImmediate(block); // a layer is only a model
                }
                layer.SetParent(root, true);
                if (!layer.TryGetComponent<MeshRenderer>(out var mesh)) continue;
                if (k > 0 && art != null && art.FacelessMaterial != null) mesh.sharedMaterial = art.FacelessMaterial;
                // Animals differ in height, so each is squashed to exactly its share, resting on the layer below;
                // layer 0 ends up on top.
                var scale = layer.localScale;
                scale.y *= height / n / Mathf.Max(mesh.bounds.size.y, 1e-4f);
                // The inset shrinks the layer about its centre seen from above, the same distance on every side. It is
                // measured against the footprint, not the mesh, as ears and snouts make animals' bounds differ.
                var center = mesh.bounds.center;
                float inset = 2f * rim * (n - 1 - k);
                scale.x *= Mathf.Max(0.1f, 1f - inset / cells.x);
                scale.z *= Mathf.Max(0.1f, 1f - inset / cells.y);
                layer.localScale = scale;
                var shift = center - mesh.bounds.center;
                layer.position += new Vector3(shift.x, bottom + (n - 1 - k) * height / n - mesh.bounds.min.y, shift.z);
            }
            own.enabled = false; // the stack stands in for the block's own model
        }

        // Footprint size in cells along the block's own x and y (level y runs along -Z).
        Vector2 Extent()
        {
            var min = Min(footprint);
            var max = new Vector2Int(int.MinValue, int.MinValue);
            foreach (var cell in footprint) max = Vector2Int.Max(max, cell);
            return max - min + Vector2Int.one;
        }

        // For a peel: strips the leaving block down to its top layer, the type that goes, with no markers.
        public void KeepTopLayerOnly()
        {
            foreach (var marker in new[] { NumberName, ArrowName, RiderName })
            {
                var child = transform.Find(marker);
                if (child != null) DestroyChild(child);
            }
            var layers = transform.Find(LayersName);
            if (layers == null) return;
            for (int k = layers.childCount - 1; k >= 1; k--) DestroyChild(layers.GetChild(k));
        }

        // The model whose face is on top: the top layer of a stack, otherwise the block's own mesh.
        MeshRenderer Body()
        {
            var layers = transform.Find(LayersName);
            if (layers != null && layers.childCount > 0 && layers.GetChild(0).TryGetComponent<MeshRenderer>(out var top)) return top;
            return GetComponentInChildren<MeshRenderer>();
        }

        void LateUpdate()
        {
            if (_number == null) return;
            _punch = Mathf.Max(0f, _punch - Time.deltaTime);
            PlaceNumber();
        }

        // The number is flat; turning it like the camera keeps it square on screen whichever way the block lies.
        void PlaceNumber()
        {
            var cam = Camera.main;
            if (cam == null || _number == null) return;
            var view = cam.transform;
            _number.rotation = view.rotation;
            _number.position = transform.TransformPoint(_numberAnchor) + view.right * _numberShift.x + view.up * _numberShift.y - view.forward * _numberShift.z;
            _number.localScale = Vector3.one * (1f + 0.45f * Mathf.Sin(Mathf.PI * _punch / PunchTime));
        }

        // Middle of the footprint, in footprint coordinates.
        Vector2 Center()
        {
            var sum = Vector2.zero;
            foreach (var c in footprint) sum += c;
            return sum / footprint.Length;
        }

        // The cell farthest from the face, or with skip the next farthest.
        Vector2 TailCell(int skip = 0)
        {
            var cells = new List<Vector2Int>(footprint);
            for (; ; skip--)
            {
                int far = 0;
                for (int i = 1; i < cells.Count; i++)
                    if ((cells[i] - headCell).sqrMagnitude > (cells[far] - headCell).sqrMagnitude + 1e-4f) far = i;
                if (skip <= 0 || cells.Count == 1) return cells[far];
                cells.RemoveAt(far);
            }
        }

        // Footprint coordinates (level x right, y down) to the block's local space, where level y grows towards -Z.
        static Vector3 FootprintToLocal(Vector2 cell) => new Vector3(cell.x, 0f, -cell.y) * GridUnits.CellSize;

        static void DestroyObject(GameObject go)
        {
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        static void DestroyChild(Transform child)
        {
            // Destroy is deferred in Play mode: hide and detach it now, so it neither shows nor turns up in Find.
            child.gameObject.SetActive(false);
            child.SetParent(null, false);
            DestroyObject(child.gameObject);
        }

        // remaining are the block's types still on it, outermost first; the prefab was chosen for the outermost one.
        public void Setup(BlockData data, string[] remaining, Vector2Int pivot, int turns)
        {
            blockId = data.id;
            pivotCell = pivot;
            quarterTurns = turns;
            axis = string.IsNullOrEmpty(data.axis) ? "free" : data.axis;
            frozenFor = data.frozenFor;
            types = remaining ?? Array.Empty<string>();
        }

#if UNITY_EDITOR
        // Reads the footprint from the mesh: a cell belongs to the block when the mesh covers its center
        // seen from above. Run it after changing a block's mesh.
        [ContextMenu("Detect Footprint From Mesh")]
        public void DetectFootprint()
        {
            var meshFilter = GetComponentInChildren<MeshFilter>(true);
            if (meshFilter == null || meshFilter.sharedMesh == null) return;
            var mesh = meshFilter.sharedMesh;
            var toBlock = transform.worldToLocalMatrix * meshFilter.transform.localToWorldMatrix;
            var scale = transform.lossyScale; // footprint is measured in board units, not the block's local units
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = Vector3.Scale(toBlock.MultiplyPoint3x4(vertices[i]), scale);
            var triangles = mesh.triangles;

            var cells = new List<Vector2Int>();
            float cell = GridUnits.CellSize;
            int reach = Board.MaxTiles;
            for (int y = -reach; y <= reach; y++)
            for (int x = -reach; x <= reach; x++)
                if (CoversFromAbove(vertices, triangles, x * cell, -y * cell)) // level y grows towards -Z
                    cells.Add(new Vector2Int(x, y));

            UnityEditor.Undo.RecordObject(this, "Detect Footprint");
            footprint = cells.ToArray();
            UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(this);
        }

        static bool CoversFromAbove(Vector3[] v, int[] t, float px, float pz)
        {
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(d) < 1e-6f) continue;
                float l1 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / d;
                float l2 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / d;
                if (l1 >= 0f && l2 >= 0f && l1 + l2 <= 1f) return true;
            }
            return false;
        }
#endif
    }
}
