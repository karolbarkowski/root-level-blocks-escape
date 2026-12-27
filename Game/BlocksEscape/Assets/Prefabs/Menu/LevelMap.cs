using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BlocksEscape
{
    // The level picker: a farm map in three steps. The countryside shows the regions as places on
    // the meadow, joined by a path, each with only its number of solved levels; a region shows its ten fields, a field its
    // level tiles. Tapping zooms in, so any level is three taps away without scrolling. A field grows with its solved
    // levels (soil, sprouts, growing) and is ripe with an animal in it once all are solved. The cow pin marks the
    // level to play next.
    //
    // The map follows the number of levels: Levels Per Field at most as set, more only when a hundred fields can't hold them
    // all. With a single region the countryside is skipped and the region is the first step.
    //
    // GameFlow decides when it shows and where a tap leads (a locked field opens the unlock screen); this draws it, animates
    // it and reports taps. Everything but the lettering is one mesh with one material, drawn over the meadow in the
    // plane facing the camera and rebuilt only while something moves. Positions are in units: the screen is 393 wide
    // (wider screens leave room at the sides), x to the right and y down from the top left corner of that strip.
    [DisallowMultipleComponent]
    public sealed class LevelMap : MonoBehaviour
    {
        public enum View { Countryside, Region, Field }

        [Serializable]
        public struct RegionLook
        {
            public string name;
            public Color color;
            public string evenCrop, oddCrop;

            public RegionLook(string name, uint rgb, string evenCrop, string oddCrop)
            {
                this.name = name; this.evenCrop = evenCrop; this.oddCrop = oddCrop;
                color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            }
        }

        [SerializeField] MapArt art;
        [SerializeField] TMP_FontAsset font;
        [SerializeField] Camera viewCamera;
        [SerializeField] WorldButton myLevelButton;
        [SerializeField] WorldButton previousButton;
        [SerializeField] WorldButton nextButton;

        [Header("Size")]
        [Tooltip("Levels in a field. 10 suits up to 1,000 levels, 30 up to 3,000; more levels than fit make the fields bigger.")]
        [SerializeField, Min(5)] int levelsPerField = 10;
        [Tooltip("Levels that can be played without the unlock.")]
        [SerializeField, Min(1)] int freeLevels = 10;

        [Header("Look")]
        [Tooltip("In the order of the places farm_land.py draws.")]
        [SerializeField] RegionLook[] regions =
        {
            new("MEADOW", 0xA9D860, "wheat", "sunflower"), new("ORCHARD", 0x8ECB58, "carrot", "cabbage"),
            new("POND", 0x8FD3A6, "cabbage", "sunflower"), new("BARNYARD", 0xDCB36C, "corn", "pumpkin"),
            new("HAYLOFT", 0xECD06A, "wheat", "corn"), new("HILLTOP", 0xB3C98A, "carrot", "pumpkin"),
            new("GARDEN", 0xBFE07A, "sunflower", "cabbage"), new("WOODLAND", 0x7DBB62, "pumpkin", "carrot"),
            new("MARKET", 0xE3B878, "cabbage", "corn"), new("HARVEST", 0xE8C257, "pumpkin", "wheat"),
        };
        [SerializeField, Min(0.05f)] float zoomTime = 0.42f;
        [Tooltip("Horizontal drag that goes to the next or previous field, as a share of the screen width.")]
        [SerializeField, Range(0.02f, 0.5f)] float swipeDistance = 0.12f;

        public event Action<int> RegionPicked;
        public event Action<int> FieldPicked;  // counted across all regions
        public event Action<int> LevelPicked;  // catalog index
        public event Action<int> Stepped;      // +1 next field, -1 previous
        public event Action MyLevelPicked;

        const int FieldsPerRegion = 10, MostFields = 100, TileColumns = 5;
        const float Width = 393f, Distance = 2f, DragTolerance = 0.03f;
        const int MeshOrder = -20, TextOrder = -19, PinOrder = -18; // over the scenery, under the menu props
        const float LabelsOut = 0.12f, LabelsIn = 0.22f, BadgeHeight = 31f, PlaceDelay = 0.045f;
        static readonly string[] Animals = { "cow", "pig", "chicken", "sheep", "horse", "cat", "dog" };

        struct Box
        {
            public float x, y, w, h, a;
            public Box(float x, float y, float w, float h, float a = 1f) { this.x = x; this.y = y; this.w = w; this.h = h; this.a = a; }
            public Vector2 Center => new(x + w * 0.5f, y + h * 0.5f);
            public Box Faded(float alpha) => new(x, y, w, h, alpha);
            public bool Contains(Vector2 p) => p.x >= x && p.x <= x + w && p.y >= y && p.y <= y + h;
            public Box Grown(float by) => new(x - by, y - by, w + 2f * by, h + 2f * by, a);
            public Box Scaled(float s, Vector2 about) => new(about.x + (x - about.x) * s, about.y + (y - about.y) * s, w * s, h * s, a);
            public static Box Lerp(Box p, Box q, float t) => new(Mathf.Lerp(p.x, q.x, t), Mathf.Lerp(p.y, q.y, t), Mathf.Lerp(p.w, q.w, t), Mathf.Lerp(p.h, q.h, t), Mathf.Lerp(p.a, q.a, t));
        }

        sealed class Label
        {
            public Transform holder;
            public TextMeshPro text;
        }

        int _levels, _perField, _fields, _regions;
        int _current; // the level the pin stands on
        bool _built, _shown;
        View _view;
        int _region, _field; // the field counts across all regions

        Transform _root, _pin;
        Mesh _mesh;
        MapArt.Picture _panel, _solid, _ring, _lock, _tile, _tileDone, _soil;
        MapArt.Picture[] _places, _paths, _pets;
        MapArt.Picture[,] _crops;     // region * 2 + odd field, growth 1..3
        float _fieldShape;            // height of a field's picture for its width

        // Boxes per region's panel, its place on the meadow, field, and path to the next region: where they are, where a zoom started and where it goes.
        Box[] _now, _from, _to;
        int[] _solved, _seenGrowth;   // per field; the growth its player last saw
        float _height, _top, _bottom; // units: the screen, and the part of it the map fills
        float _unitWidth;             // units across the whole screen
        Vector2 _framedFor;

        Label[] _counts, _ranges, _numbers;
        float _labelScale = 1f, _tileTime = 10f, _reveal = 1f, _petTime;
        Vector2 _pinAt;
        float _pinSize;

        int _pressed = -1;
        Vector2 _pressedAt;

        readonly List<Vector3> _vertices = new();
        readonly List<Vector2> _uvs = new();
        readonly List<Color32> _colors = new();
        readonly List<int> _triangles = new();

        // Reacts to taps and swipes while true; GameFlow turns it off during switches.
        public bool Interactive { get; set; }

        public int FreeLevels => freeLevels;
        public int LevelsPerField => _perField;
        public int FieldCount => _fields;
        public View CurrentView => _view;
        public int CurrentField => _field;
        public int CurrentRegion => _region;
        public View FirstView => _regions > 1 ? View.Countryside : View.Region;
        public int FieldOf(int level) => Mathf.Clamp(level / _perField, 0, Mathf.Max(0, _fields - 1));
        public static int RegionOf(int field) => field / FieldsPerRegion;
        public bool IsFieldLocked(int field) => !Entitlements.IsUnlocked && field * _perField >= freeLevels;
        public bool IsRegionLocked(int region) => IsFieldLocked(region * FieldsPerRegion);

        // The sign's words for a step of the map.
        public string Caption(View view, int region, int field) =>
            view == View.Field ? Range(field) : view == View.Region && _regions > 1 ? Look(region).name : "PICK LEVEL";

        public ScreenAnchor MyLevelProp => myLevelButton.GetComponent<ScreenAnchor>();
        ScreenAnchor PreviousProp => previousButton.GetComponent<ScreenAnchor>();
        ScreenAnchor NextProp => nextButton.GetComponent<ScreenAnchor>();
        public ScreenAnchor[] StepProps => new[] { PreviousProp, NextProp };

        // The arrows that apply to a field, moved to its sides.
        public List<ScreenAnchor> StepPropsFor(int field)
        {
            Measure();
            var picture = FieldLayout().picture;
            float side = Mathf.Max(34f, picture.x - 40f), y = picture.Center.y;
            PreviousProp.ViewportPoint = ToSafeViewport(new Vector2(side, y));
            NextProp.ViewportPoint = ToSafeViewport(new Vector2(Width - side, y));
            var shown = new List<ScreenAnchor>();
            if (field > 0) shown.Add(PreviousProp);
            if (field < _fields - 1) shown.Add(NextProp);
            return shown;
        }

        RegionLook Look(int region) => regions[region % regions.Length];
        int FieldsIn(int region) => Mathf.Clamp(_fields - region * FieldsPerRegion, 0, FieldsPerRegion);
        int LevelsIn(int field) => Mathf.Clamp(_levels - field * _perField, 0, _perField);
        string Range(int field) => $"{field * _perField + 1}-{field * _perField + LevelsIn(field)}";

        // How far a field has grown: 0 soil, 1 sprouts, 2 growing, 3 ripe.
        int Growth(int field) => _solved[field] == 0 ? 0 : _solved[field] >= LevelsIn(field) ? 3 : _solved[field] * 2 < LevelsIn(field) ? 1 : 2;

        // Prepares the map for this many levels and hides its props; GameFlow calls it from Awake.
        public void Setup(int levelCount)
        {
            _levels = levelCount;
            _perField = Mathf.Max(levelsPerField, Mathf.CeilToInt(levelCount / (float)(MostFields * TileColumns)) * TileColumns);
            _fields = Mathf.Max(1, (levelCount + _perField - 1) / _perField);
            _regions = (_fields + FieldsPerRegion - 1) / FieldsPerRegion;
            if (!_built) Build();
            foreach (var prop in new[] { MyLevelProp, PreviousProp, NextProp }) prop.gameObject.SetActive(false);
            _root.gameObject.SetActive(false);
            if (isActiveAndEnabled) StartCoroutine(WarmUp());
        }

        // Draws a speck of the map while the game starts, so its texture, shader and lettering are ready when it first opens.
        IEnumerator WarmUp()
        {
            Measure();
            Clear();
            AddQuad(0f, 0f, 1f, 1f, _soil.uv, new Color32(255, 255, 255, 2));
            Upload(_mesh);
            _root.gameObject.SetActive(true);
            foreach (var labels in new[] { _counts, _ranges, _numbers })
                foreach (var label in labels) Place(label, Vector2.zero, 0.02f, true);
            yield return null;
            yield return null;
            if (_shown) yield break;
            PlaceLabels(); // hides them
            _root.gameObject.SetActive(false);
        }

        void Build()
        {
            _built = true;
            if (viewCamera == null) viewCamera = Camera.main;
            myLevelButton.Clicked.AddListener(() => MyLevelPicked?.Invoke());
            previousButton.Clicked.AddListener(() => Stepped?.Invoke(-1));
            nextButton.Clicked.AddListener(() => Stepped?.Invoke(1));

            _panel = art.Find("panel"); _solid = art.Find("solid"); _ring = art.Find("ring"); _lock = art.Find("lock");
            _tile = art.Find("Tile"); _tileDone = art.Find("TileDone"); _soil = art.Find("field_soil0");
            _fieldShape = _soil.HeightPerWidth;
            _pets = Array.ConvertAll(Animals, a => art.Find("animal_" + a));
            _places = new MapArt.Picture[_regions];
            _paths = new MapArt.Picture[_regions - 1];
            for (int i = 0; i < _paths.Length; i++) _paths[i] = art.Find($"path{i + 1}");
            _crops = new MapArt.Picture[_regions * 2, 4];
            for (int r = 0; r < _regions; r++)
            {
                var look = Look(r);
                _places[r] = art.Find($"place{r + 1}");
                for (int g = 0; g < 4; g++)
                {
                    _crops[r * 2, g] = g == 0 ? _soil : art.Find($"field_{look.evenCrop}{g}");
                    _crops[r * 2 + 1, g] = g == 0 ? _soil : art.Find($"field_{look.oddCrop}{g}");
                }
            }
            _now = new Box[2 * _regions + _fields + _paths.Length]; _from = new Box[_now.Length]; _to = new Box[_now.Length];
            _solved = new int[_fields]; _seenGrowth = null;

            _root = new GameObject("Map").transform;
            _root.SetParent(viewCamera.transform, false);
            _mesh = NewMesh("Map");
            AddRenderer(_root.gameObject, _mesh, MeshOrder);
            _pin = new GameObject("Pin").transform;
            _pin.SetParent(_root, false);
            var pinMesh = NewMesh("Pin");
            AddRenderer(_pin.gameObject, pinMesh, PinOrder);
            Clear();
            var drop = art.Find("pin");
            float h = 44f * drop.HeightPerWidth, face = 30f;
            Add(drop, new Box(-22f, -h, 44f, h), Color.white);
            Add(_pets[0], new Box(-face * 0.5f, -h + 22f - face * _pets[0].HeightPerWidth * 0.5f, face, face * _pets[0].HeightPerWidth), Color.white);
            Upload(pinMesh);

            _counts = NewLabels("Solved", _regions, TextAlignmentOptions.Center);
            _ranges = NewLabels("Range", Mathf.Min(_fields, FieldsPerRegion), TextAlignmentOptions.Center);
            _numbers = NewLabels("Level", _perField, TextAlignmentOptions.Center);
        }

        static Mesh NewMesh(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            return mesh;
        }

        void AddRenderer(GameObject go, Mesh mesh, int order)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = art.material;
            r.sortingOrder = order;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_pin != null) Destroy(_pin.GetComponent<MeshFilter>().sharedMesh);
        }

        // ---------------------------------------------------------------- lettering

        Label[] NewLabels(string name, int count, TextAlignmentOptions alignment)
        {
            var labels = new Label[count];
            for (int i = 0; i < count; i++)
            {
                labels[i] = new Label { holder = new GameObject($"{name} {i + 1}").transform };
                labels[i].holder.SetParent(_root, false);
                Write(labels[i], "0", 10f, 100f, alignment);
                labels[i].text.renderer.enabled = false;
            }
            return labels;
        }

        void Write(Label label, string text, float capHeight, float maxWidth, TextAlignmentOptions alignment)
        {
            if (label.text != null && label.text.text == text) return;
            label.text = WorldText.Show(label.holder, "Label", text, font, capHeight, maxWidth);
            label.text.alignment = alignment == TextAlignmentOptions.Center ? TextAlignmentOptions.CenterGeoAligned : alignment;
            label.text.sortingOrder = TextOrder;
            // Left and right aligned lettering starts at the holder's place instead of being centred on it.
            label.text.transform.localPosition = Vector3.right * (alignment == TextAlignmentOptions.Left ? maxWidth * 0.5f : alignment == TextAlignmentOptions.Right ? -maxWidth * 0.5f : 0f);
        }

        void Place(Label label, Vector2 at, float scale, bool show)
        {
            show &= scale > 0.01f;
            if (label.text.renderer.enabled != show) label.text.renderer.enabled = show;
            if (!show) return;
            label.holder.localPosition = new Vector3(at.x, -at.y, 0f);
            label.holder.localScale = Vector3.one * scale;
        }

        // Letters a step's words, before they show.
        void WriteLabels(View view)
        {
            if (view == View.Countryside)
                for (int r = 0; r < _regions; r++) Write(_counts[r], SolvedIn(r).ToString(), 15f, 70f, TextAlignmentOptions.Center);
            else if (view == View.Region)
                for (int j = 0; j < FieldsIn(_region); j++) Write(_ranges[j], Range(_region * FieldsPerRegion + j), 12.5f, 150f, TextAlignmentOptions.Center);
            else
                for (int i = 0; i < LevelsIn(_field); i++) Write(_numbers[i], (_field * _perField + i + 1).ToString(), 16f, 46f, TextAlignmentOptions.Center);
        }

        void PlaceLabels()
        {
            bool countryside = _shown && _view == View.Countryside, region = _shown && _view == View.Region, field = _shown && _view == View.Field;
            for (int r = 0; r < _regions; r++)
                Place(_counts[r], BadgeBox(r).Center + new Vector2(0f, -0.6f), BadgePop(r), countryside && !IsRegionLocked(r));
            for (int j = 0; j < _ranges.Length; j++)
            {
                bool used = region && j < FieldsIn(_region);
                var box = used ? _to[FieldAt(_region * FieldsPerRegion + j)] : default;
                Place(_ranges[j], new Vector2(box.Center.x, box.y + box.h + 8f), _labelScale, used);
            }
            for (int i = 0; i < _numbers.Length; i++)
            {
                bool used = field && i < LevelsIn(_field);
                var tile = used ? TileBox(i) : default;
                float pop = used ? TilePop(i) * (_pressed == i ? 0.92f : 1f) : 0f;
                Place(_numbers[i], tile.Center + new Vector2(-0.03f, -0.07f) * tile.w * pop, pop * tile.w / 72f, used);
            }
        }

        // ---------------------------------------------------------------- layout

        int PlaceAt(int region) => _regions + region;
        int FieldAt(int field) => 2 * _regions + field;
        int PathAt(int path) => 2 * _regions + _fields + path;

        // The screen in units, and the root that puts the units in front of the camera.
        void Measure()
        {
            var screen = new Vector2(Screen.width, Screen.height);
            float aspect = screen.x / screen.y;
            _height = Mathf.Max(Width / aspect, 640f); // screens wider than a phone's leave room at the sides
            _unitWidth = _height * aspect;
            var safe = Screen.safeArea;
            float perPixel = _height / screen.y, safeTop = (screen.y - safe.yMax) * perPixel, safeHeight = safe.height * perPixel;
            _top = safeTop + safeHeight * 0.2f;          // below the sign
            _bottom = safeTop + safeHeight * 0.905f;     // above the bottom buttons
            float unit = 2f * Distance * Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) / _height;
            _root.localPosition = new Vector3(-Width * 0.5f * unit, _height * 0.5f * unit, Distance);
            _root.localRotation = Quaternion.identity;
            _root.localScale = Vector3.one * unit;
            _framedFor = screen;
        }

        Vector2 ToUnits(Vector2 pixel) =>
            new((pixel.x / Screen.width - 0.5f) * _unitWidth + Width * 0.5f, (1f - pixel.y / Screen.height) * _height);

        Vector2 ToSafeViewport(Vector2 units)
        {
            var safe = Screen.safeArea;
            var pixel = new Vector2(((units.x - Width * 0.5f) / _unitWidth + 0.5f) * Screen.width, (1f - units.y / _height) * Screen.height);
            return new Vector2((pixel.x - safe.xMin) / safe.width, (pixel.y - safe.yMin) / safe.height);
        }

        // From farm_land.py's layout to the screen: as many places as there are regions, in the middle of the room there is.
        Box Framed(in MapArt.Picture picture)
        {
            float top = float.MaxValue, bottom = 0f;
            foreach (var place in _places) { top = Mathf.Min(top, place.frame.yMin); bottom = Mathf.Max(bottom, place.frame.yMax); }
            float start = _top - 10f, room = _bottom + 4f - start, scale = Mathf.Min(1f, room / (bottom - top)), y = start + (room - (bottom - top) * scale) * 0.5f;
            var f = picture.frame;
            return new Box(Width * 0.5f + (f.x - Width * 0.5f) * scale, y + (f.y - top) * scale, f.width * scale, f.height * scale);
        }

        // A region's number stands on the front edge of its place.
        Box BadgeBox(int region)
        {
            var place = _to[PlaceAt(region)];
            var picture = _places[region];
            var front = new Vector2(place.x + (picture.front.x - picture.frame.x) / picture.frame.width * place.w, place.y + (picture.front.y - picture.frame.y) / picture.frame.height * place.h);
            float w = Mathf.Max(38f, 22f + 11f * SolvedIn(region).ToString().Length);
            return new Box(front.x - w * 0.5f, front.y - BadgeHeight * 0.7f, w, BadgeHeight);
        }

        // A field in the region step.
        Box BigBox(int j)
        {
            int count = FieldsIn(_region), columns = count == 1 ? 1 : 2, rows = (count + columns - 1) / columns;
            float rh = Mathf.Min((_bottom - _top - 20f) / rows, 180f), w = Mathf.Min((Width - 44f) / 2f, (rh - 34f) / _fieldShape);
            float y0 = _top + (_bottom - _top - rh * rows) * 0.5f;
            return new Box(Width * (0.5f + j % columns) / columns - w * 0.5f, y0 + j / columns * rh + 4f, w, w * _fieldShape);
        }

        // The field step: the field's picture, then its tiles below.
        (Box picture, Box tiles, float tile) FieldLayout()
        {
            int rows = (_perField + TileColumns - 1) / TileColumns;
            float space = _bottom - _top - 24f;
            float tile = Mathf.Min((Width - 34f) / TileColumns, (space - 100f) / rows / 0.86f);
            float tilesHeight = tile * 0.86f * rows;
            float w = Mathf.Min(230f, (space - tilesHeight - 18f) / _fieldShape);
            float y = _top + 8f + (space - tilesHeight - 18f - w * _fieldShape) * 0.4f;
            return (new Box((Width - w) * 0.5f, y, w, w * _fieldShape), new Box((Width - tile * TileColumns) * 0.5f, y + w * _fieldShape + 20f, tile * TileColumns, tilesHeight), tile);
        }

        Box TileBox(int i)
        {
            var (_, tiles, size) = FieldLayout();
            return new Box(tiles.x + i % TileColumns * size, tiles.y + i / TileColumns * size * 0.86f, size, size * 0.86f);
        }

        // Fills _to with where everything belongs at the current step. What lies outside slides away as if the camera zoomed.
        void Arrange()
        {
            Vector2 picked = Framed(_places[_region]).Center;
            var middle = new Vector2(Width * 0.5f, (_top + _bottom) * 0.5f);
            Box Away(Box b, Vector2 from, float zoom)
            {
                var c = middle + (new Vector2(b.x, b.y) - from) * zoom;
                return new Box(c.x, c.y, b.w * zoom, b.h * zoom, 0f);
            }
            bool countryside = _view == View.Countryside;
            for (int r = 0; r < _regions; r++)
            {
                var place = Framed(_places[r]);
                _to[r] = countryside ? place.Faded(0f) : r == _region ? new Box(5f, _top - 4f, Width - 10f, _bottom - _top + 4f) : Away(place, picked, 2.4f);
                _to[PlaceAt(r)] = countryside ? place : Away(place, picked, 2.4f);
                // A small field leaves room under its tiles: the region's place stands there.
                if (_view != View.Field || r != _region) continue;
                var tiles = FieldLayout().tiles;
                float y = tiles.y + tiles.h + 14f, room = _bottom - y - 8f, h = Mathf.Min(room, 120f), w = h / _places[r].HeightPerWidth;
                if (room > 70f) _to[PlaceAt(r)] = new Box((Width - w) * 0.5f, y + (room - h) * 0.5f, w, h);
            }
            for (int i = 0; i < _paths.Length; i++) _to[PathAt(i)] = countryside ? Framed(_paths[i]) : Away(Framed(_paths[i]), picked, 2.4f);
            for (int f = 0; f < _fields; f++)
            {
                int r = RegionOf(f), j = f % FieldsPerRegion;
                Box box;
                if (countryside || r != _region) // out of sight inside its place, where it comes from
                {
                    var place = _to[PlaceAt(r)];
                    float w = place.w * 0.2f;
                    var at0 = place.Center + new Vector2((j % 2 - 0.5f) * place.w * 0.5f, (j / 2 - 2f) * place.h * 0.16f);
                    box = new Box(at0.x - w * 0.5f, at0.y - w * _fieldShape * 0.5f, w, w * _fieldShape, 0f);
                }
                else if (_view == View.Region) box = BigBox(j);
                else if (f == _field) box = FieldLayout().picture;
                else box = Away(BigBox(j), BigBox(_field % FieldsPerRegion).Center, 2.2f);
                _to[FieldAt(f)] = box;
            }
            int cf = FieldOf(_current);
            var at = _to[countryside ? PlaceAt(RegionOf(cf)) : FieldAt(cf)];
            _pinSize = 0f;
            if (IsFieldLocked(cf)) return; // the lock stands there
            if (countryside) { _pinAt = new Vector2(at.x + at.w * 0.8f, Mathf.Max(at.y + at.h * 0.42f, _top + 52f)); _pinSize = 1f; } // clear of the sign
            else if (_view == View.Region && RegionOf(cf) == _region) { _pinAt = new Vector2(at.Center.x, at.y + at.h * 0.62f); _pinSize = 1f; }
            else if (_view == View.Field && cf == _field)
            {
                var tile = TileBox(_current % _perField);
                _pinAt = new Vector2(tile.x + tile.w * 0.84f, tile.y + tile.h * 0.24f); _pinSize = 0.62f;
            }
        }

        // ---------------------------------------------------------------- showing and zooming

        // Reads the progress again; currentLevel is where the pin goes.
        public void Refresh(int currentLevel)
        {
            _current = Mathf.Clamp(currentLevel, 0, Mathf.Max(0, _levels - 1));
            for (int f = 0; f < _fields; f++)
            {
                _solved[f] = 0;
                for (int i = 0; i < LevelsIn(f); i++) if (Progress.IsSolved(f * _perField + i)) _solved[f]++;
            }
            _seenGrowth ??= Array.ConvertAll(AllFields(), Growth);
            for (int f = 0; f < _fields; f++) if (!IsFresh(f)) _seenGrowth[f] = Growth(f);
            myLevelButton.GetComponent<WorldLabel>().Text = $"MY LEVEL {_current + 1}";
            if (_shown) { WriteLabels(_view); Arrange(); Settle(); }
        }

        void Settle()
        {
            Array.Copy(_to, _now, _now.Length);
            Draw();
        }

        // Pops the map up at a step; Refresh first.
        public IEnumerator Open(View view, int region, int field)
        {
            SetView(view, region, field);
            _root.gameObject.SetActive(true);
            _shown = true;
            _labelScale = 0f; _tileTime = 0f; _reveal = 0f; _pressed = -1;
            Measure();
            WriteLabels(_view);
            Arrange();
            for (float t = 0f; t < (_view == View.Countryside ? 0.95f : 0.62f); t += Time.deltaTime)
            {
                _reveal = t;
                _labelScale = Ease.OutBack(Mathf.Clamp01((t - (_view == View.Countryside ? 0.6f : 0.3f)) / LabelsIn));
                _tileTime = t - 0.25f;
                Settle();
                yield return null;
            }
            _reveal = _tileTime = 10f; _labelScale = 1f;
            yield return Welcome();
            Settle();
        }

        int[] AllFields() { var all = new int[_fields]; for (int f = 0; f < _fields; f++) all[f] = f; return all; }

        // Finished since its player last saw it: its animal is still to move in.
        bool IsFresh(int field) => _seenGrowth != null && Growth(field) == 3 && _seenGrowth[field] < 3;

        // The animals of newly finished fields in view move in.
        IEnumerator Welcome()
        {
            if (_view == View.Countryside) yield break;
            var fresh = new List<int>();
            for (int f = 0; f < _fields; f++) if (IsFresh(f) && (_view == View.Region ? RegionOf(f) == _region : f == _field)) fresh.Add(f);
            if (fresh.Count == 0) yield break;
            for (_petTime = 0f; _petTime < 0.6f; _petTime += Time.deltaTime) { Settle(); yield return null; }
            foreach (int f in fresh) _seenGrowth[f] = 3;
            _petTime = 0f;
            Settle();
        }

        public IEnumerator Close()
        {
            if (!_shown) yield break;
            for (float t = 0f; t < 0.16f; t += Time.deltaTime)
            {
                _reveal = -1f - t / 0.16f;
                _labelScale = 1f - Mathf.Clamp01(t / 0.08f);
                _tileTime = -1f;
                Draw();
                yield return null;
            }
            _shown = false;
            _root.gameObject.SetActive(false);
        }

        // Zooms from the step shown to another.
        public IEnumerator ZoomTo(View view, int region, int field)
        {
            bool sameWords = view == _view; // field to field: the numbers change once the old ones are gone
            var old = (_view, _region, _field);
            _pressed = -1;
            for (float t = 0f; t < LabelsOut; t += Time.deltaTime)
            {
                _labelScale = 1f - t / LabelsOut;
                _tileTime = -1f - t / LabelsOut;
                Draw();
                yield return null;
            }
            _labelScale = 0f; _tileTime = 0f;
            Array.Copy(_now, _from, _now.Length);
            SetView(view, region, field);
            Arrange();
            if (sameWords && old._field != field) SlideFrom(field > old._field ? 1f : -1f);
            WriteLabels(_view);
            yield return null; // lettering takes a moment: the movement starts after it
            for (float t = 0f; t < zoomTime + 0.1f; t += Time.deltaTime)
            {
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / zoomTime));
                for (int i = 0; i < _now.Length; i++) _now[i] = Box.Lerp(_from[i], _to[i], e);
                _labelScale = Ease.OutBack(Mathf.Clamp01((t - zoomTime + LabelsIn - 0.1f) / LabelsIn));
                _tileTime = t - zoomTime * 0.45f;
                Draw();
                yield return null;
            }
            _labelScale = 1f;
            for (; _tileTime < 0.45f && _view == View.Field; _tileTime += Time.deltaTime) { Draw(); yield return null; }
            _tileTime = 10f;
            Settle();
            yield return Welcome();
        }

        // Going to the next field: the new one comes in from the side it lies on, the old one leaves the other way.
        void SlideFrom(float side)
        {
            for (int f = 0; f < _fields; f++)
            {
                int i = FieldAt(f);
                if (f == _field) { _from[i] = _to[i]; _from[i].x += side * Width; _from[i].a = 0f; }
                else if (_from[i].a > 0.5f) { _to[i] = _from[i]; _to[i].x -= side * Width; _to[i].a = 0f; }
                else _from[i] = _to[i];
            }
        }

        void SetView(View view, int region, int field)
        {
            _view = view;
            _field = Mathf.Clamp(field, 0, _fields - 1);
            _region = view == View.Field ? RegionOf(_field) : Mathf.Clamp(region, 0, _regions - 1);
        }

        // ---------------------------------------------------------------- drawing

        float TilePop(int i) => _tileTime < 0f ? Mathf.Clamp01(_tileTime <= -1f ? 2f + _tileTime : 0f)
            : Ease.OutBack(Mathf.Clamp01((_tileTime - i % TileColumns * 0.02f - i / TileColumns * 0.025f) / 0.22f));

        // Appearing one after the other: the panel, or the places with the path running from each to the next.
        float Reveal(int region) => _reveal < 0f ? Mathf.Clamp01(1f - Ease.InBack(Mathf.Clamp01(-_reveal - 1f)))
            : Ease.OutBack(Mathf.Clamp01((_reveal - region * PlaceDelay) / 0.3f));

        // How much of a path is drawn.
        float PathReveal(int path) => _reveal < 0f ? 1f : Mathf.Clamp01((_reveal - 0.12f - path * PlaceDelay) / 0.2f);

        float BadgePop(int region) => _labelScale * (_pressed == region && _view == View.Countryside ? 0.94f : 1f);

        enum Badge { Open, Current, Done }

        int SolvedIn(int region)
        {
            int solved = 0;
            for (int j = 0; j < FieldsIn(region); j++) solved += _solved[region * FieldsPerRegion + j];
            return solved;
        }

        Badge BadgeOf(int region)
        {
            for (int j = 0; j < FieldsIn(region); j++)
                if (Growth(region * FieldsPerRegion + j) < 3) return RegionOf(FieldOf(_current)) == region ? Badge.Current : Badge.Open;
            return Badge.Done;
        }

        void DrawBadge(int region)
        {
            float pop = BadgePop(region);
            if (pop < 0.01f) return;
            var box = BadgeBox(region);
            var middle = box.Center;
            if (IsRegionLocked(region)) { AddLock(middle + new Vector2(0f, -6f), 28f * pop, 1f); return; }
            var (edge, face, shine) = BadgeOf(region) switch
            {
                Badge.Done => (new Color32(63, 122, 34, 255), new Color32(109, 179, 63, 255), new Color32(143, 208, 90, 255)),
                Badge.Current => (new Color32(168, 102, 26, 255), new Color32(255, 201, 60, 255), new Color32(255, 224, 122, 255)),
                _ => (new Color32(98, 58, 32, 255), new Color32(181, 114, 66, 255), new Color32(207, 143, 92, 255)),
            };
            void Pill(Box b, Color color) => AddPanel(_solid, b.Scaled(pop, middle), b.h * 0.5f * pop, color);
            Pill(new Box(box.x + 1f, box.y + 3.5f, box.w, box.h), new Color(0.08f, 0.16f, 0.04f, 0.35f));
            Pill(box, edge);
            Pill(new Box(box.x + 2.6f, box.y + 2.2f, box.w - 5.2f, box.h - 5.8f), face);
            Pill(new Box(box.x + 9f, box.y + 4.4f, box.w - 18f, 3.2f), shine);
        }

        void Draw()
        {
            Clear();
            bool countryside = _view == View.Countryside;
            for (int i = 0; i < _paths.Length; i++)
            {
                var box = _now[PathAt(i)];
                if (_reveal < 0f) box.a *= Mathf.Clamp01(2f + _reveal); // closing
                box.a = Mathf.Clamp01(box.a * 2f - 1f); // gone before the places are see-through
                AddWiped(_paths[i], box, PathReveal(i), _places[i].frame.center, _places[i + 1].frame.center);
            }
            // The region that fills the screen goes over the others while they fade.
            for (int pass = 0; pass < 2; pass++)
                for (int r = 0; r < _regions; r++)
                {
                    if ((r == _region && !countryside) != (pass == 1)) continue;
                    bool locked = IsRegionLocked(r);
                    float scale = Reveal(countryside ? r : 0);
                    if (scale < 0.01f) continue;
                    var panel = _now[r];
                    var middle = panel.Center;
                    if (panel.a > 0.01f)
                    {
                        var tint = Look(r).color;
                        if (locked) tint = Color.Lerp(tint, new Color(0.62f, 0.66f, 0.58f), 0.55f);
                        var shadow = panel; shadow.y += 4f; shadow.x += 1f;
                        AddPanel(_solid, shadow.Scaled(scale, middle), 24f * scale, new Color(0.1f, 0.2f, 0.05f, 0.4f));
                        AddPanel(_panel, panel.Scaled(scale, middle), 24f * scale, tint);
                    }
                    var place = _now[PlaceAt(r)];
                    if (countryside && _pressed == r) place = place.Scaled(0.95f, place.Center);
                    Add(_places[r], countryside ? place.Scaled(scale, place.Center) : place.Scaled(scale, middle), locked ? new Color(0.70f, 0.74f, 0.70f) : Color.white);
                    for (int j = 0; j < FieldsIn(r); j++) if (r * FieldsPerRegion + j != _field) DrawField(r * FieldsPerRegion + j, scale, middle);
                    if (RegionOf(_field) == r) DrawField(_field, scale, middle);
                }
            if (_shown && countryside) for (int r = 0; r < _regions; r++) DrawBadge(r);
            if (_shown && _view == View.Field) DrawTiles();
            Upload(_mesh);
            PlaceLabels();
            bool pin = _shown && _pinSize > 0f && _labelScale > 0.01f;
            if (_pin.gameObject.activeSelf != pin) _pin.gameObject.SetActive(pin);
            PlacePin();
        }

        void DrawField(int f, float scale, Vector2 middle)
        {
            var box = _now[FieldAt(f)];
            if (box.a < 0.01f) return;
            bool big = _view != View.Countryside;
            if (_view == View.Region && _pressed == f) box = box.Scaled(0.95f, box.Center);
            int growth = Growth(f), region = RegionOf(f);
            bool locked = IsFieldLocked(f);
            float wake = IsFresh(f) ? Mathf.Clamp01(_petTime / 0.45f) : 1f;
            box = box.Scaled(scale, middle);
            Add(_crops[region * 2 + f % 2, growth], box, locked ? new Color(0.72f, 0.74f, 0.72f) : Color.white);
            if (growth == 3)
            {
                var pet = _pets[(f * 3 + region) % _pets.Length];
                float w = box.w * 0.34f, h = w * pet.HeightPerWidth;
                var stand = new Box(box.x + box.w * 0.99f - w, box.y + box.h * 0.95f - h, w, h, box.a);
                Add(pet, stand.Scaled(Mathf.Max(0.01f, Ease.OutBack(wake, 2.5f)), new Vector2(stand.Center.x, stand.y + h)), Color.white);
            }
            if (locked && big) AddLock(box.Center, Mathf.Min(box.w * 0.24f, 40f), box.a);
            // How much of the field is solved, under its levels.
            if (_view != View.Region || region != _region || locked) return;
            float a = Mathf.Clamp01(_labelScale), bw = _to[FieldAt(f)].w * 0.7f;
            var bar = new Box(box.Center.x - bw * 0.5f, box.y + box.h + 18f, bw, 8f, a);
            AddPanel(_solid, bar, 4f, new Color(0.13f, 0.22f, 0.04f, 0.4f));
            float share = _solved[f] / (float)LevelsIn(f);
            if (share > 0f) { bar.w = Mathf.Max(8f, bw * share); AddPanel(_solid, bar, 4f, new Color(1f, 0.82f, 0.24f)); }
        }

        void DrawTiles()
        {
            var (_, tiles, _) = FieldLayout();
            float a = _tileTime < 0f ? Mathf.Clamp01(_tileTime <= -1f ? 2f + _tileTime : 0f) : Mathf.Clamp01(_tileTime / 0.12f);
            a *= _reveal < 0f ? 0f : 1f;
            tiles.a = a;
            AddPanel(_solid, tiles.Grown(8f), 20f, new Color(0.45f, 0.28f, 0.16f, 0.85f));
            for (int i = 0; i < LevelsIn(_field); i++)
            {
                int level = _field * _perField + i;
                var box = TileBox(i);
                float pop = TilePop(i) * (_pressed == i ? 0.92f : 1f);
                if (pop < 0.01f) continue;
                bool solved = Progress.IsSolved(level), locked = !Entitlements.IsUnlocked && level >= freeLevels;
                var picture = solved ? _tileDone : _tile;
                var shown = new Box(box.x + box.w * 0.04f, box.y + box.h * 0.02f, box.w * 0.94f, box.w * 0.94f * picture.HeightPerWidth).Scaled(pop, box.Center);
                Add(picture, shown, locked ? new Color(0.62f, 0.62f, 0.66f) : Color.white);
                if (level == _current) AddPanel(_ring, new Box(shown.x - 3f, shown.y - 3f, shown.w * 0.92f + 5f, shown.h * 0.88f + 5f), 15f * pop, new Color(1f, 0.82f, 0.24f));
                if (locked) AddLock(new Vector2(shown.x + shown.w * 0.78f, shown.y + shown.h * 0.2f), 17f * pop, 1f);
            }
        }

        void AddLock(Vector2 at, float width, float alpha)
        {
            float h = width * _lock.HeightPerWidth;
            Add(_lock, new Box(at.x - width * 0.5f, at.y - h * 0.5f, width, h, alpha), Color.white);
        }

        void Clear() { _vertices.Clear(); _uvs.Clear(); _colors.Clear(); _triangles.Clear(); }

        void Upload(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(_vertices); mesh.SetUVs(0, _uvs); mesh.SetColors(_colors); mesh.SetTriangles(_triangles, 0, false);
            mesh.bounds = new Bounds(new Vector3(Width * 0.5f, -500f, 0f), new Vector3(4000f, 4000f, 10f)); // always in view while shown
        }

        void Add(in MapArt.Picture picture, Box b, Color color) => AddQuad(b.x, b.y, b.x + b.w, b.y + b.h, picture.uv, Tint(color, b.a));

        // Part of a path, from the place it starts at towards the next.
        void AddWiped(in MapArt.Picture picture, Box b, float share, Vector2 from, Vector2 to)
        {
            if (share <= 0f) return;
            float x0 = 0f, x1 = 1f, y0 = 0f, y1 = 1f;
            if (Mathf.Abs(to.x - from.x) < Mathf.Abs(to.y - from.y)) y1 = share;
            else if (to.x > from.x) x1 = share;
            else x0 = 1f - share;
            var uv = picture.uv;
            AddQuad(b.x + b.w * x0, b.y + b.h * y0, b.x + b.w * x1, b.y + b.h * y1, Rect.MinMaxRect(Mathf.Lerp(uv.xMin, uv.xMax, x0),
                Mathf.Lerp(uv.yMax, uv.yMin, y1), Mathf.Lerp(uv.xMin, uv.xMax, x1), Mathf.Lerp(uv.yMax, uv.yMin, y0)), Tint(Color.white, b.a));
        }

        // A panel of any size from a small picture: its corners keep their shape, the rest stretches.
        void AddPanel(in MapArt.Picture picture, Box b, float corner, Color color)
        {
            corner = Mathf.Min(corner, b.w * 0.5f, b.h * 0.5f);
            var uv = picture.uv;
            var tint = Tint(color, b.a);
            Span<float> x = stackalloc[] { b.x, b.x + corner, b.x + b.w - corner, b.x + b.w }, y = stackalloc[] { b.y, b.y + corner, b.y + b.h - corner, b.y + b.h };
            Span<float> at = stackalloc[] { 0f, 0.42f, 0.58f, 1f }; // the pictures' corners take up 42% of each side
            for (int r = 0; r < 3; r++)
            for (int c = 0; c < 3; c++)
                AddQuad(x[c], y[r], x[c + 1], y[r + 1], Rect.MinMaxRect(Mathf.Lerp(uv.xMin, uv.xMax, at[c]), Mathf.Lerp(uv.yMax, uv.yMin, at[r + 1]),
                    Mathf.Lerp(uv.xMin, uv.xMax, at[c + 1]), Mathf.Lerp(uv.yMax, uv.yMin, at[r])), tint);
        }

        void AddQuad(float x0, float y0, float x1, float y1, Rect uv, Color32 color)
        {
            if (color.a == 0) return;
            int i = _vertices.Count;
            _vertices.Add(new Vector3(x0, -y0)); _vertices.Add(new Vector3(x0, -y1)); _vertices.Add(new Vector3(x1, -y1)); _vertices.Add(new Vector3(x1, -y0));
            _uvs.Add(new Vector2(uv.xMin, uv.yMax)); _uvs.Add(new Vector2(uv.xMin, uv.yMin)); _uvs.Add(new Vector2(uv.xMax, uv.yMin)); _uvs.Add(new Vector2(uv.xMax, uv.yMax));
            for (int k = 0; k < 4; k++) _colors.Add(color);
            _triangles.Add(i); _triangles.Add(i + 3); _triangles.Add(i + 2); _triangles.Add(i); _triangles.Add(i + 2); _triangles.Add(i + 1);
        }

        // Vertex colours reach the shader as they are, so they are converted here for linear rendering.
        static Color32 Tint(Color color, float alpha)
        {
            var c = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
            c.a = color.a * Mathf.Clamp01(alpha);
            return c;
        }

        // The pin hops gently on its level.
        void PlacePin()
        {
            float hop = Mathf.Abs(Mathf.Sin(Time.time * 2.6f)) * 5f, scale = _pinSize * _labelScale;
            _pin.localPosition = new Vector3(_pinAt.x, -_pinAt.y + hop * _pinSize, 0f);
            _pin.localScale = Vector3.one * Mathf.Max(scale, 0.001f);
        }

        // ---------------------------------------------------------------- taps

        // What lies under a point: the region, the field (across all regions) or the tile, whatever the step shows; or -1.
        int Hit(Vector2 at)
        {
            if (_view == View.Countryside)
            {
                // Neighbours overlap a little: the nearest one counts.
                int nearest = -1;
                float best = float.MaxValue;
                for (int r = 0; r < _regions; r++)
                {
                    float d = (_to[PlaceAt(r)].Center - at).sqrMagnitude;
                    if (d < best && (_to[PlaceAt(r)].Contains(at) || BadgeBox(r).Grown(4f).Contains(at))) { best = d; nearest = r; }
                }
                return nearest;
            }
            if (_view == View.Region)
            {
                for (int j = 0; j < FieldsIn(_region); j++)
                {
                    int f = _region * FieldsPerRegion + j;
                    var box = _to[FieldAt(f)];
                    box.h += 28f; // its levels and bar belong to it
                    if (box.Grown(5f).Contains(at)) return f;
                }
            }
            else for (int i = 0; i < LevelsIn(_field); i++) if (TileBox(i).Contains(at)) return i;
            return -1;
        }

        // Where on screen (in pixels) a region, field or tile of the current step lies.
        public Vector2 ScreenPointOf(int item)
        {
            var c = _view == View.Countryside ? _to[PlaceAt(item)].Center : _view == View.Region ? _to[FieldAt(item)].Center : TileBox(item).Center;
            return new Vector2(((c.x - Width * 0.5f) / _unitWidth + 0.5f) * Screen.width, (1f - c.y / _height) * Screen.height);
        }

        public void Tap(Vector2 pixel)
        {
            int hit = Hit(ToUnits(pixel));
            if (hit < 0) return;
            WorldButton.AnnounceClick();
            if (_view == View.Countryside) RegionPicked?.Invoke(hit);
            else if (_view == View.Region) FieldPicked?.Invoke(hit);
            else LevelPicked?.Invoke(_field * _perField + hit);
        }

        void Press(int item)
        {
            if (_pressed == item) return;
            _pressed = item;
            Draw();
        }

        void Update()
        {
            if (!_shown) return;
            if (_framedFor != new Vector2(Screen.width, Screen.height)) { Measure(); Arrange(); Settle(); }
            PlacePin();
            var pointer = Pointer.current;
            if (pointer != null && Interactive) Follow(pointer.position.ReadValue(), pointer.press.wasPressedThisFrame, pointer.press.wasReleasedThisFrame);
        }

        // One frame of the pointer: a press squashes what it is on, letting go over it taps it, dragging sideways steps fields.
        public void Follow(Vector2 screen, bool down, bool up)
        {
            if (down)
            {
                _pressedAt = screen;
                Press(Hit(ToUnits(screen)));
            }
            else if (up)
            {
                int pressed = _pressed;
                Press(-1);
                var moved = screen - _pressedAt;
                if (pressed >= 0 && Hit(ToUnits(screen)) == pressed) Tap(screen);
                else if (_view == View.Field && Mathf.Abs(moved.x) > swipeDistance * Screen.width && Mathf.Abs(moved.x) > 1.5f * Mathf.Abs(moved.y))
                    Stepped?.Invoke(moved.x < 0f ? 1 : -1); // dragging left brings the next field
            }
            else if (_pressed >= 0 && (screen - _pressedAt).magnitude > DragTolerance * Screen.height) Press(-1);
        }
    }
}
