using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BlocksEscape
{
    // The level picker: a farm map in two steps, both on the game's own meadow. The countryside shows the regions as places
    // joined by a path, each with only its number of solved levels. Tapping one opens its trail (LevelTrail): stepping stones
    // winding up the meadow, which scrolls between a hedge below the sign and one above the buttons. Every thirty levels grow a field (soil, sprouts, growing) that is ripe with an
    // animal in it once all are solved. The cow pin marks the level to play next.
    //
    // The map follows the number of levels: ten regions of Levels Per Region at most, bigger ones only when they don't fit.
    // With a single region the countryside is skipped.
    //
    // GameFlow decides when it shows and where a tap leads (a locked region or level opens the unlock screen); this draws it,
    // animates it, scrolls it and reports taps. Everything is one mesh with one material, numbers included, drawn under the
    // trees and the sign and rebuilt only while something moves. Positions are in units: the screen is 393 wide (wider
    // screens leave room at the sides), x to the right and y down from the top left corner of that strip.
    [DisallowMultipleComponent]
    public sealed class LevelMap : MonoBehaviour
    {
        public enum View { Countryside, Trail }

        readonly struct RegionLook
        {
            public readonly string name, evenCrop, oddCrop;
            public readonly string[] small, large; // decorations along the trail, and beside its fields

            public RegionLook(string name, string evenCrop, string oddCrop, string small, string large)
            {
                this.name = name; this.evenCrop = evenCrop; this.oddCrop = oddCrop;
                this.small = small.Split(' '); this.large = large.Split(' ');
            }
        }

        // In the order of the places farm_land.py draws.
        static readonly RegionLook[] Regions =
        {
            new("MEADOW", "wheat", "sunflower", "flowers1 bush2 flowers2 tree flowers3", "bush1 tree bush2"),
            new("ORCHARD", "carrot", "cabbage", "fruit flowers1 fruit crate", "fruit tree"),
            new("POND", "cabbage", "sunflower", "pond bush2 rocks pine flowers1", "pines pond"),
            new("BARNYARD", "corn", "pumpkin", "bale crate flowers3 tree", "barn bales"),
            new("HAYLOFT", "wheat", "corn", "bale wheat bale flowers1", "bales barn"),
            new("HILLTOP", "carrot", "pumpkin", "rocks flowers1 pine rocks", "mill tree"),
            new("GARDEN", "sunflower", "cabbage", "bush1 cabbages bush2 flowers2 bush3", "bush3 bush1"),
            new("WOODLAND", "pumpkin", "carrot", "pine rocks pine tree", "pines"),
            new("MARKET", "cabbage", "corn", "crate pumpkins cabbages flowers3", "stall"),
            new("HARVEST", "pumpkin", "wheat", "pumpkins wheat bale flowers3", "barn bales"),
        };

        [SerializeField] MapArt art;
        [SerializeField] Camera viewCamera;
        [SerializeField] WorldButton myLevelButton;

        [Header("Size")]
        [Tooltip("Levels on a region's trail, in thirties; more than ten regions can hold makes them longer.")]
        [SerializeField, Min(30)] int levelsPerRegion = 300;
        [Tooltip("Levels at the start of every region that can be played without the unlock.")]
        [SerializeField, Min(1)] int freeLevelsPerRegion = 30;

        [Header("Movement")]
        [SerializeField, Min(0.05f)] float zoomTime = 0.42f;
        [Tooltip("How quickly a flicked trail comes to rest; higher is sooner.")]
        [SerializeField, Range(0.5f, 10f)] float scrollFriction = 2.6f;

        public event Action<int> RegionPicked;
        public event Action<int> LevelPicked;  // catalog index
        public event Action MyLevelPicked;

        public const int LevelsPerField = LevelTrail.PerField;
        const int MostRegions = 10;
        const float Width = 393f, Distance = 2f, DragStart = 9f; // units a finger moves before it drags
        const int MeshOrder = -42, PinOrder = -41, HedgeOrder = -40; // under the trees and the sign
        const float LabelsOut = 0.12f, LabelsIn = 0.22f, BadgeHeight = 31f, PlaceDelay = 0.045f;
        const float PixelsToUnits = 0.364f, StoneSize = 0.94f, PathWidth = 40f;
        const float DigitCap = 44f, DigitPad = 7f; // of farm_digits.py
        static readonly string[] Animals = { "cow", "pig", "chicken", "sheep", "horse", "cat", "dog" };

        struct Box
        {
            public float x, y, w, h, a;
            public Box(float x, float y, float w, float h, float a = 1f) { this.x = x; this.y = y; this.w = w; this.h = h; this.a = a; }
            public Vector2 Center => new(x + w * 0.5f, y + h * 0.5f);
            public bool Contains(Vector2 p) => p.x >= x && p.x <= x + w && p.y >= y && p.y <= y + h;
            public Box Grown(float by) => new(x - by, y - by, w + 2f * by, h + 2f * by, a);
            public Box Scaled(float s, Vector2 about) => new(about.x + (x - about.x) * s, about.y + (y - about.y) * s, w * s, h * s, a);
            public static Box Lerp(Box p, Box q, float t) => new(Mathf.Lerp(p.x, q.x, t), Mathf.Lerp(p.y, q.y, t), Mathf.Lerp(p.w, q.w, t), Mathf.Lerp(p.h, q.h, t), Mathf.Lerp(p.a, q.a, t));
        }

        int _levels, _perRegion, _regions;
        int _current; // the level the pin stands on
        bool _built, _shown;
        View _view;
        int _region;

        Transform _root, _pin;
        Mesh _mesh, _hedgeMesh;
        Material _meadow; // the backdrop's own copy
        MapArt.Picture _solid, _lock, _path, _stone, _stoneDone, _stoneNow, _gate;
        MapArt.Picture[] _places, _paths, _pets, _digits, _hedges;
        MapArt.Picture[] _crops;      // of the trail shown: odd field * 4 + growth
        LevelTrail[] _trails;         // built when first opened

        // Boxes per region's place and path to the next: where they are, where a zoom started and where it goes.
        Box[] _now, _from, _to;
        int[] _solved, _seenGrowth;   // per field of thirty levels; the growth its player last saw
        float _height, _top, _bottom; // units: the screen, and the part of it between the sign and the buttons
        float _unitWidth;             // units across the whole screen
        Vector2 _framedFor;
        float _clipTop = float.MinValue, _clipBottom = float.MaxValue; // what is drawn is cut off beyond these
        float _hedgeDrawn = -2f;      // the _appear its mesh shows

        float _labelScale = 1f, _reveal = 1f;
        float _appear = 10f;          // seconds since the trail started to appear; below 0 it goes away, gone at -1
        int _wakingField = -1;        // its animal is moving in
        float _wakingTime;
        Vector2 _pinAt;
        float _pinSize;

        float _scroll, _speed, _ground; // units up the trail, units a second, and how far the grass has moved
        float _still;                 // the grass fades back to where it was, 0 to 1
        bool _pressing, _dragging;
        int _pressed = -1;
        Vector2 _pressedAt, _lastAt;

        readonly List<Vector3> _vertices = new();
        readonly List<Vector2> _uvs = new();
        readonly List<Color32> _colors = new();
        readonly List<int> _triangles = new();

        // Reacts to taps and drags while true; GameFlow turns it off during switches.
        public bool Interactive { get; set; }

        // Levels that can be played without the unlock, in all regions together.
        public int FreeLevels
        {
            get
            {
                int free = 0;
                for (int r = 0; r < _regions; r++) free += Mathf.Min(freeLevelsPerRegion, LevelsInRegion(r));
                return free;
            }
        }
        public int RegionCount => _regions;
        public View CurrentView => _view;
        public int CurrentRegion => _region;
        public float Scroll => _scroll;
        public View FirstView => _regions > 1 ? View.Countryside : View.Trail;
        public int RegionOf(int level) => Mathf.Clamp(level / _perRegion, 0, _regions - 1);
        public bool IsLevelLocked(int level) => !Entitlements.IsUnlocked && level - RegionOf(level) * _perRegion >= freeLevelsPerRegion;

        // The sign's words for a step of the map.
        public string Caption(View view, int region) => view == View.Trail && _regions > 1 ? Regions[region].name : "PICK LEVEL";

        public ScreenAnchor MyLevelProp => myLevelButton.GetComponent<ScreenAnchor>();

        int FieldsPerRegion => _perRegion / LevelsPerField;
        int LevelsInRegion(int region) => Mathf.Clamp(_levels - region * _perRegion, 0, _perRegion);
        int LevelsInField(int field) => Mathf.Clamp(_levels - field * LevelsPerField, 0, LevelsPerField);

        // How far a field has grown: 0 soil, 1 sprouts, 2 growing, 3 ripe.
        int Growth(int field) => _solved[field] == 0 ? 0 : _solved[field] >= LevelsInField(field) ? 3 : _solved[field] * 2 < LevelsInField(field) ? 1 : 2;

        // Finished since its player last saw it: its animal is still to move in.
        bool IsFresh(int field) => _seenGrowth != null && _seenGrowth[field] < 3 && Growth(field) == 3;

        // Prepares the map for this many levels and hides it; GameFlow calls it from Awake.
        public void Setup(int levelCount)
        {
            _levels = Mathf.Max(1, levelCount);
            int thirties = Mathf.Max(levelsPerRegion / LevelsPerField, Mathf.CeilToInt(_levels / (float)(MostRegions * LevelsPerField)));
            _perRegion = thirties * LevelsPerField;
            _regions = (_levels + _perRegion - 1) / _perRegion;
            if (!_built) Build();
            MyLevelProp.gameObject.SetActive(false);
            _root.gameObject.SetActive(false);
            if (isActiveAndEnabled) StartCoroutine(WarmUp());
        }

        // Draws a speck of the map while the game starts, so its texture and shader are ready when it first opens.
        IEnumerator WarmUp()
        {
            Measure();
            Clear();
            AddQuad(0f, 0f, 1f, 1f, _stone.uv, new Color32(255, 255, 255, 2));
            Upload(_mesh);
            _root.gameObject.SetActive(true);
            SetMeadow(0.004f);
            if (_regions == 1) TrailOf(0);
            yield return null;
            yield return null;
            if (_shown) yield break;
            SetMeadow(0f);
            _root.gameObject.SetActive(false);
        }

        void Build()
        {
            _built = true;
            if (viewCamera == null) viewCamera = Camera.main;
            myLevelButton.Clicked.AddListener(() => MyLevelPicked?.Invoke());

            _solid = art.Find("solid"); _lock = art.Find("lock"); _path = art.Find("trail"); _gate = art.Find("gate");
            _stone = art.Find("stone"); _stoneDone = art.Find("stone_done"); _stoneNow = art.Find("stone_now");
            _pets = Array.ConvertAll(Animals, a => art.Find("animal_" + a));
            _digits = new MapArt.Picture[11];
            for (int i = 0; i < 10; i++) _digits[i] = art.Find("digit_" + i);
            _digits[10] = art.Find("digit_dash");
            _hedges = new[] { art.Find("hedge1"), art.Find("hedge2"), art.Find("hedge4"), art.Find("hedge3") };
            _places = new MapArt.Picture[_regions];
            _paths = new MapArt.Picture[_regions - 1];
            for (int r = 0; r < _regions; r++) _places[r] = art.Find($"place{r + 1}");
            for (int i = 0; i < _paths.Length; i++) _paths[i] = art.Find($"path{i + 1}");
            _trails = new LevelTrail[_regions];
            _crops = new MapArt.Picture[8];
            _now = new Box[_regions + _paths.Length]; _from = new Box[_now.Length]; _to = new Box[_now.Length];
            _solved = new int[(_levels + LevelsPerField - 1) / LevelsPerField]; _seenGrowth = null;

            _root = new GameObject("Map").transform;
            _root.SetParent(viewCamera.transform, false);
            _mesh = NewMesh("Map");
            AddRenderer(_root.gameObject, _mesh, MeshOrder);
            var hedges = new GameObject("Hedges");
            hedges.transform.SetParent(_root, false);
            _hedgeMesh = NewMesh("Hedges");
            AddRenderer(hedges, _hedgeMesh, HedgeOrder);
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

            var backdrop = viewCamera.transform.Find("Backdrop");
            if (backdrop == null || art.ground == null) return;
            _meadow = backdrop.GetComponent<Renderer>().material;
            var picture = _meadow.mainTexture;
            _meadow.SetTexture("_PlainMap", art.ground);
            _meadow.SetFloat("_Tall", picture.height / (float)picture.width * art.ground.width / art.ground.height);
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
            if (_hedgeMesh != null) Destroy(_hedgeMesh);
            if (_pin != null) Destroy(_pin.GetComponent<MeshFilter>().sharedMesh);
            if (_meadow != null) Destroy(_meadow);
        }

        // The meadow with its flowers (0) or the plain one that scrolls (1).
        void SetMeadow(float plain)
        {
            if (_meadow == null) return;
            _meadow.SetFloat("_Plain", plain);
            SetGround();
        }

        LevelTrail TrailOf(int region)
        {
            MapArt.Picture[] Pictures(string[] names) => Array.ConvertAll(names, n => art.Find("deco_" + n));
            var look = Regions[region];
            return _trails[region] ??= new LevelTrail(region + 1, LevelsInRegion(region), Pictures(look.small), Pictures(look.large));
        }

        LevelTrail Trail => _trails[_region];

        // ---------------------------------------------------------------- layout

        int PlaceAt(int region) => region;
        int PathAt(int path) => _regions + path;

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
            _hedgeDrawn = -2f;
        }

        Vector2 ToUnits(Vector2 pixel) =>
            new((pixel.x / Screen.width - 0.5f) * _unitWidth + Width * 0.5f, (1f - pixel.y / Screen.height) * _height);

        Vector2 ToPixels(Vector2 units) =>
            new(((units.x - Width * 0.5f) / _unitWidth + 0.5f) * Screen.width, (1f - units.y / _height) * Screen.height);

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
            float w = Mathf.Max(38f, 22f + 11f * Digits(SolvedIn(region)));
            return new Box(front.x - w * 0.5f, front.y - BadgeHeight * 0.7f, w, BadgeHeight);
        }

        // Fills _to with where the places and paths belong at the current step. On the trail they have slid away as if the
        // camera zoomed into the region's place.
        void Arrange()
        {
            Vector2 picked = Framed(_places[_region]).Center, middle = new(Width * 0.5f, (_top + _bottom) * 0.5f);
            bool countryside = _view == View.Countryside;
            Box Where(in MapArt.Picture picture)
            {
                var b = Framed(picture);
                if (countryside) return b;
                var c = middle + (new Vector2(b.x, b.y) - picked) * 2.4f;
                return new Box(c.x, c.y, b.w * 2.4f, b.h * 2.4f, 0f);
            }
            for (int r = 0; r < _regions; r++) _to[PlaceAt(r)] = Where(_places[r]);
            for (int i = 0; i < _paths.Length; i++) _to[PathAt(i)] = Where(_paths[i]);
        }

        // ---------------------------------------------------------------- the trail's scrolling

        // The trail shows between these lines, which run through the hedges; they reach HedgeHalf further in.
        float TopLine => _top + 4f;
        float BottomLine => _bottom - 2f;
        const float HedgeHalf = 22f;

        float Baseline => BottomLine - 52f; // where the first row lies with nothing scrolled
        float MostScroll => Mathf.Max(0f, Trail.Height - (Baseline - TopLine - HedgeHalf + 6f));

        Vector2 OnScreen(Vector2 trail) => new(trail.x, Baseline - trail.y + _scroll);

        // The scroll that puts a level a little below the middle, so more of what comes next shows.
        float ScrollFor(int level) => Mathf.Clamp(Trail.RowY(LevelTrail.RowOf(level)) - (Baseline - _top) * 0.42f, 0f, MostScroll);

        void MoveTo(float scroll)
        {
            _ground += scroll - _scroll; // the grass goes along
            _scroll = scroll;
        }

        // Whether a level can be seen and tapped where the trail is now.
        public bool IsInView(int level)
        {
            if (_view != View.Trail || RegionOf(level) != _region) return false;
            float y = OnScreen(Trail.LevelAt(level - _region * _perRegion)).y;
            return y > TopLine + HedgeHalf + 14f && y < BottomLine - HedgeHalf;
        }

        public IEnumerator ScrollTo(int level)
        {
            _speed = 0f;
            float from = _scroll, to = ScrollFor(level - _region * _perRegion), time = Mathf.Lerp(0.35f, 0.8f, Mathf.Abs(to - from) / 3000f);
            for (float t = 0f; t < time; t += Time.deltaTime)
            {
                MoveTo(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / time)));
                Draw();
                yield return null;
            }
            MoveTo(to);
            Draw();
        }

        // ---------------------------------------------------------------- showing and zooming

        // Reads the progress again; currentLevel is where the pin goes.
        public void Refresh(int currentLevel)
        {
            _current = Mathf.Clamp(currentLevel, 0, _levels - 1);
            for (int f = 0; f < _solved.Length; f++)
            {
                _solved[f] = 0;
                for (int i = 0; i < LevelsInField(f); i++) if (Progress.IsSolved(f * LevelsPerField + i)) _solved[f]++;
            }
            if (_seenGrowth == null)
            {
                _seenGrowth = new int[_solved.Length];
                for (int f = 0; f < _solved.Length; f++) _seenGrowth[f] = Growth(f);
            }
            for (int f = 0; f < _solved.Length; f++) if (!IsFresh(f)) _seenGrowth[f] = Growth(f);
            myLevelButton.GetComponent<WorldLabel>().Text = $"MY LEVEL {_current + 1}";
            if (_shown) { Arrange(); Settle(); }
        }

        void Settle()
        {
            Array.Copy(_to, _now, _now.Length);
            Draw();
        }

        // Level -1 keeps the place on the trail when the region is the same.
        void SetView(View view, int region, int level)
        {
            bool same = _region == region && _trails[region] != null;
            _view = view;
            _region = Mathf.Clamp(region, 0, _regions - 1);
            _speed = 0f; _pressed = -1; _pressing = _dragging = false; _wakingField = -1;
            if (view != View.Trail) return;
            TrailOf(_region);
            var look = Regions[_region];
            for (int g = 0; g < 4; g++)
            {
                _crops[g] = art.Find(g == 0 ? "field_soil0" : $"field_{look.evenCrop}{g}");
                _crops[4 + g] = art.Find(g == 0 ? "field_soil0" : $"field_{look.oddCrop}{g}");
            }
            if (level >= 0) _scroll = ScrollFor(level - _region * _perRegion); // the grass stays where it is
            else _scroll = same ? Mathf.Clamp(_scroll, 0f, MostScroll) : 0f;
        }

        // Pops the map up at a step; Refresh first.
        public IEnumerator Open(View view, int region, int level)
        {
            Measure();
            _ground = 0f;
            SetView(view, region, level);
            _root.gameObject.SetActive(true);
            _shown = true;
            _labelScale = 0f; _reveal = 0f; _appear = 0f;
            Arrange();
            float time = view == View.Countryside ? 0.95f : 0.75f;
            for (float t = 0f; t < time; t += Time.deltaTime)
            {
                _reveal = _appear = t;
                _labelScale = Ease.OutBack(Mathf.Clamp01((t - (view == View.Countryside ? 0.6f : 0.35f)) / LabelsIn));
                SetMeadow(Mathf.Clamp01(t / 0.3f));
                Settle();
                yield return null;
            }
            _reveal = _appear = 10f; _labelScale = 1f;
            SetMeadow(1f);
            Settle();
        }

        public IEnumerator Close()
        {
            if (!_shown) yield break;
            for (float t = 0f; t < 0.2f; t += Time.deltaTime)
            {
                float k = t / 0.2f;
                _reveal = -1f - k; _appear = -k;
                _labelScale = 1f - Mathf.Clamp01(k * 2f);
                SetMeadow(1f - k);
                Draw();
                yield return null;
            }
            _shown = false;
            _ground = 0f;
            SetMeadow(0f);
            _root.gameObject.SetActive(false);
        }

        // Zooms from the step shown to the other.
        public IEnumerator ZoomTo(View view, int region, int level)
        {
            bool leaving = _view == View.Trail && view != View.Trail;
            for (float t = 0f; t < LabelsOut; t += Time.deltaTime)
            {
                _labelScale = 1f - t / LabelsOut;
                if (leaving) _appear = -t / LabelsOut;
                Draw();
                yield return null;
            }
            _labelScale = 0f; _appear = -1f;
            Array.Copy(_now, _from, _now.Length);
            SetView(view, region, level);
            Arrange();
            yield return null; // a first look at a trail lays it out: the movement starts after it
            float whole = view == View.Trail ? zoomTime * 0.4f + 0.7f : zoomTime + 0.1f;
            for (float t = 0f; t < whole; t += Time.deltaTime)
            {
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / zoomTime));
                for (int i = 0; i < _now.Length; i++) _now[i] = Box.Lerp(_from[i], _to[i], e);
                _labelScale = Ease.OutBack(Mathf.Clamp01((t - zoomTime + LabelsIn - 0.1f) / LabelsIn));
                if (view == View.Trail) _appear = Mathf.Max(0f, t - zoomTime * 0.4f);
                _still = leaving ? e : 0f;
                Draw();
                yield return null;
            }
            _labelScale = 1f; _appear = 10f;
            if (leaving) _ground = _still = 0f;
            Settle();
        }

        // ---------------------------------------------------------------- drawing

        void Draw()
        {
            Clear();
            bool trail = _view == View.Trail;
            if (trail) // under the places while they fade
            {
                _clipTop = TopLine; _clipBottom = BottomLine;
                DrawTrail();
                _clipTop = float.MinValue; _clipBottom = float.MaxValue;
            }
            DrawPlaces();
            Upload(_mesh);
            DrawHedges(trail ? _appear : -1f);
            SetGround();
            _pinSize = 0f;
            if (_shown && !IsLevelLocked(_current))
            {
                int region = RegionOf(_current);
                if (!trail)
                {
                    var at = _to[PlaceAt(region)];
                    _pinAt = new Vector2(at.x + at.w * 0.8f, Mathf.Max(at.y + at.h * 0.42f, _top + 52f)); // clear of the sign
                    _pinSize = 1f;
                }
                else if (region == _region)
                {
                    _pinAt = OnScreen(Trail.LevelAt(_current - _region * _perRegion)) + new Vector2(0f, -15f);
                    // Slips away before its head would show above the hedge, and behind the lower one.
                    _pinSize = 0.95f * Mathf.Clamp01((_pinAt.y - TopLine - HedgeHalf - 6f) / 26f) * Mathf.Clamp01((BottomLine - _pinAt.y) / 12f);
                }
            }
            bool pin = _pinSize > 0f && _labelScale > 0.01f && _pinAt.y > -10f && _pinAt.y < _height + 60f;
            if (_pin.gameObject.activeSelf != pin) _pin.gameObject.SetActive(pin);
            PlacePin();
        }

        void SetGround()
        {
            if (_meadow == null) return;
            _meadow.SetFloat("_Scroll", _ground / _height);
            _meadow.SetFloat("_Still", _still);
            _meadow.SetVector("_Band", new Vector4(1f - BottomLine / _height, 1f - TopLine / _height));
        }

        // A row of bushes across the screen at each end of the trail, which it slides behind.
        void DrawHedges(float appear)
        {
            if (appear == _hedgeDrawn) return;
            _hedgeDrawn = appear;
            Clear();
            const float Spacing = 35f;
            float side = (_unitWidth - Width) * 0.5f;
            int first = Mathf.FloorToInt(-side / Spacing) - 1, last = Mathf.CeilToInt((Width + side) / Spacing) + 1;
            for (int pass = 0; pass < 4 && appear > -1f; pass++) // the ones with flowers in front of the others
            {
                int row = pass / 2;
                for (int i = first; i <= last; i++)
                {
                    int k = (i * 7 + row * 3) & 7; // mostly plain ones
                    if ((k == 1 || k == 4) != (pass % 2 == 1)) continue;
                    float x = (i + (row == 0 ? 0.2f : 0.6f)) * Spacing, far = Mathf.Abs(x - Width * 0.5f) / _unitWidth;
                    float pop = appear < 0f ? 1f - Ease.InBack(Mathf.Clamp01(-appear)) : Ease.OutBack(Mathf.Clamp01((appear - far * 0.3f) / 0.25f));
                    var bush = _hedges[k == 1 ? 1 : k == 4 ? 3 : k % 2 == 0 ? 0 : 2];
                    AddStanding(bush, new Vector2(x, (row == 0 ? TopLine : BottomLine) + 9f + (i & 1) * 3f), Mathf.Max(0f, pop) * (0.98f + 0.08f * (i * 5 & 3) / 3f), Color.white);
                }
            }
            Upload(_hedgeMesh);
        }

        // Places and paths appear one after the other, the path running from each place to the next.
        float Reveal(int region) => _reveal < 0f ? Mathf.Clamp01(1f - Ease.InBack(Mathf.Clamp01(-_reveal - 1f)))
            : Ease.OutBack(Mathf.Clamp01((_reveal - region * PlaceDelay) / 0.3f));

        float PathReveal(int path) => _reveal < 0f ? 1f : Mathf.Clamp01((_reveal - 0.12f - path * PlaceDelay) / 0.2f);

        void DrawPlaces()
        {
            bool countryside = _view == View.Countryside;
            for (int i = 0; i < _paths.Length; i++)
            {
                var box = _now[PathAt(i)];
                if (_reveal < 0f) box.a *= Mathf.Clamp01(2f + _reveal); // closing
                box.a = Mathf.Clamp01(box.a * 2f - 1f); // gone before the places are see-through
                AddWiped(_paths[i], box, PathReveal(i), _places[i].frame.center, _places[i + 1].frame.center);
            }
            for (int r = 0; r < _regions; r++)
            {
                var place = _now[PlaceAt(r)];
                float scale = countryside ? Reveal(r) * (_pressed == r ? 0.95f : 1f) : 1f;
                if (place.a > 0.01f && scale > 0.01f) Add(_places[r], place.Scaled(scale, place.Center), Color.white);
            }
            if (_shown && countryside) for (int r = 0; r < _regions; r++) DrawBadge(r);
        }

        int SolvedIn(int region)
        {
            int solved = 0;
            for (int f = region * FieldsPerRegion; f < (region + 1) * FieldsPerRegion && f < _solved.Length; f++) solved += _solved[f];
            return solved;
        }

        void DrawBadge(int region)
        {
            float pop = _labelScale * (_pressed == region ? 0.94f : 1f);
            if (pop < 0.01f) return;
            var box = BadgeBox(region);
            var middle = box.Center;
            int solved = SolvedIn(region);
            DrawPill(box, pop, solved >= LevelsInRegion(region) ? 2 : RegionOf(_current) == region ? 1 : 0);
            DrawNumber(solved, -1, middle + new Vector2(0f, -0.8f), 15f * pop, 1f);
        }

        // A badge: wood, gold or green.
        void DrawPill(Box box, float pop, int kind)
        {
            var (edge, face, shine) = kind switch
            {
                2 => (new Color32(63, 122, 34, 255), new Color32(109, 179, 63, 255), new Color32(143, 208, 90, 255)),
                1 => (new Color32(168, 102, 26, 255), new Color32(255, 201, 60, 255), new Color32(255, 224, 122, 255)),
                _ => (new Color32(98, 58, 32, 255), new Color32(181, 114, 66, 255), new Color32(207, 143, 92, 255)),
            };
            var middle = box.Center;
            void Pill(Box b, Color color) { b.a = box.a; AddPanel(_solid, b.Scaled(pop, middle), b.h * 0.5f * pop, color); }
            Pill(new Box(box.x + 1f, box.y + 3.5f, box.w, box.h), new Color(0.08f, 0.16f, 0.04f, 0.35f));
            Pill(box, edge);
            Pill(new Box(box.x + 2.6f, box.y + 2.2f, box.w - 5.2f, box.h - 5.8f), face);
            Pill(new Box(box.x + 9f, box.y + 4.4f, box.w - 18f, 3.2f), shine);
        }

        // How far a row of the trail has popped up: from the middle of the screen outwards.
        float RowPop(float y)
        {
            if (_appear >= 10f) return 1f;
            if (_appear < 0f) return Mathf.Clamp01(1f - Ease.InBack(Mathf.Clamp01(-_appear)));
            float far = Mathf.Abs(y - (_top + _bottom) * 0.5f) / _height;
            return Ease.OutBack(Mathf.Clamp01((_appear - far * 0.5f) / 0.3f));
        }

        void DrawTrail()
        {
            if (_appear <= -1f) return;
            var trail = Trail;
            float low = _scroll - (_height - Baseline) - 90f, high = Baseline + _scroll + 110f; // heights in view, with room for what stands there
            int first = trail.RowBelow(low), last = first;
            while (last < trail.Rows - 1 && trail.RowY(last) < high) last++;
            int start = _region * _perRegion;

            // The path, a ribbon along its points.
            float alpha = _appear < 0f ? 1f + _appear : Mathf.Clamp01(_appear / 0.25f);
            int p0 = Mathf.Max(0, first * LevelTrail.PerRow - 1) * LevelTrail.PathSteps, p1 = Mathf.Min(trail.Path.Length - 1, (last + 1) * LevelTrail.PerRow * LevelTrail.PathSteps);
            DrawPath(trail.Path, p0, p1, alpha);

            for (int row = last; row >= first; row--)
            {
                foreach (var d in trail.Decorations[row])
                {
                    var at = OnScreen(d.at);
                    AddStanding(d.picture, at, d.size * RowPop(at.y), Color.white);
                }
            }
            for (int f = Mathf.Min(last / (LevelTrail.PerField / LevelTrail.PerRow), trail.Fields - 1); f >= 0 && trail.FieldAt(f).y > low; f--) DrawField(f, OnScreen(trail.FieldAt(f)));

            for (int row = last; row >= first; row--)
                for (int i = row * LevelTrail.PerRow; i < Mathf.Min((row + 1) * LevelTrail.PerRow, trail.Levels); i++)
                {
                    int level = start + i;
                    var at = OnScreen(trail.LevelAt(i));
                    float pop = RowPop(at.y) * (_pressed == level ? 0.9f : 1f);
                    if (pop < 0.01f) continue;
                    bool locked = IsLevelLocked(level);
                    AddStanding(level == _current && !locked ? _stoneNow : Progress.IsSolved(level) ? _stoneDone : _stone, at, StoneSize * pop, locked ? new Color(0.66f, 0.68f, 0.70f) : Color.white);
                    DrawNumber(level + 1, -1, at + new Vector2(0f, -7f * pop), (level < 999 ? 14.5f : 12.5f) * pop, locked ? 0.75f : 1f);
                }

            // The levels to buy lie behind a gate.
            int gate = freeLevelsPerRegion - 1;
            if (Entitlements.IsUnlocked || gate >= trail.Levels - 1) return;
            var stand = OnScreen(trail.Between(gate, 0.5f)) + new Vector2(0f, 12f);
            float shown = RowPop(stand.y) * (_pressed == start + gate + 1 ? 0.95f : 1f);
            if (shown < 0.01f) return;
            AddStanding(_gate, stand, 0.82f * shown, Color.white);
            AddLock(stand + new Vector2(0f, -13f * shown), 19f * shown, 1f);
        }

        void DrawField(int field, Vector2 at)
        {
            int global = _region * FieldsPerRegion + field, growth = Growth(global);
            float pop = RowPop(at.y);
            if (pop < 0.01f) return;
            bool locked = IsLevelLocked(global * LevelsPerField);
            var picture = _crops[field % 2 * 4 + growth];
            float w = 142f, h = w * picture.HeightPerWidth;
            var box = new Box(at.x - w * 0.5f, at.y - h * 0.5f, w, h).Scaled(pop, at);
            Add(picture, box, locked ? new Color(0.72f, 0.74f, 0.72f) : Color.white);
            if (growth == 3)
            {
                float wake = !IsFresh(global) ? 1f : _wakingField == global ? Mathf.Clamp01(_wakingTime / 0.45f) : 0f;
                var pet = _pets[(global * 3 + _region) % _pets.Length];
                float pw = box.w * 0.34f, ph = pw * pet.HeightPerWidth;
                var stand = new Box(box.x + box.w * 0.97f - pw, box.y + box.h * 0.92f - ph, pw, ph);
                if (wake > 0f) Add(pet, stand.Scaled(Mathf.Max(0.01f, Ease.OutBack(wake, 2.5f)), new Vector2(stand.Center.x, stand.y + ph)), Color.white);
            }
            // The levels that grow it.
            int from = global * LevelsPerField + 1, to = from - 1 + LevelsInField(global);
            float bw = 24f + 8.2f * (Digits(from) + Digits(to) + 0.7f);
            var badge = new Box(at.x - bw * 0.5f - 8f * pop, box.y + box.h - 11f * pop, bw, 24f);
            DrawPill(badge, pop, growth == 3 ? 2 : 0);
            DrawNumber(from, to, badge.Center + new Vector2(0f, -0.8f), 11f * pop, 1f);
        }

        void DrawPath(Vector2[] points, int from, int to, float alpha)
        {
            if (alpha <= 0.01f || to <= from) return;
            var uv = _path.uv;
            // The picture repeats every 256 of its 272 rows.
            float v0 = Mathf.Lerp(uv.yMin, uv.yMax, 8f / 272f), v1 = Mathf.Lerp(uv.yMin, uv.yMax, 264f / 272f);
            var tint = Tint(Color.white, alpha);
            const int Steps = 12; // points per repeat, so that it never ends between two of them
            Vector2 Across(int i)
            {
                var d = (points[Mathf.Min(i + 1, points.Length - 1)] - points[Mathf.Max(i - 1, 0)]).normalized;
                return new Vector2(-d.y, d.x) * PathWidth * 0.5f;
            }
            Vector2 a = points[from], an = Across(from);
            for (int i = from; i < to; i++)
            {
                Vector2 b = points[i + 1], bn = Across(i + 1);
                float va = Mathf.Lerp(v0, v1, i % Steps / (float)Steps), vb = Mathf.Lerp(v0, v1, (i % Steps + 1) / (float)Steps);
                float height = OnScreen(a).y;
                if (height < TopLine - 4f || height > BottomLine + 4f) { a = b; an = bn; continue; }
                Vector2 q0 = OnScreen(a + an), q1 = OnScreen(a - an), q2 = OnScreen(b - bn), q3 = OnScreen(b + bn);
                q0.y = Mathf.Clamp(q0.y, TopLine, BottomLine); q1.y = Mathf.Clamp(q1.y, TopLine, BottomLine); q2.y = Mathf.Clamp(q2.y, TopLine, BottomLine); q3.y = Mathf.Clamp(q3.y, TopLine, BottomLine);
                int k = _vertices.Count;
                _vertices.Add(new Vector3(q0.x, -q0.y)); _vertices.Add(new Vector3(q1.x, -q1.y)); _vertices.Add(new Vector3(q2.x, -q2.y)); _vertices.Add(new Vector3(q3.x, -q3.y));
                _uvs.Add(new Vector2(uv.xMin, va)); _uvs.Add(new Vector2(uv.xMax, va)); _uvs.Add(new Vector2(uv.xMax, vb)); _uvs.Add(new Vector2(uv.xMin, vb));
                for (int c = 0; c < 4; c++) _colors.Add(tint);
                _triangles.Add(k); _triangles.Add(k + 1); _triangles.Add(k + 2); _triangles.Add(k); _triangles.Add(k + 2); _triangles.Add(k + 3);
                a = b; an = bn;
            }
        }

        // A picture standing on a point of the ground.
        void AddStanding(in MapArt.Picture picture, Vector2 at, float size, Color color)
        {
            if (size < 0.01f) return;
            float k = PixelsToUnits * size;
            Add(picture, new Box(at.x - picture.stand.x * k, at.y - picture.stand.y * k, picture.size.x * k, picture.size.y * k), color);
        }

        static int Digits(int n) => n < 10 ? 1 : n < 100 ? 2 : n < 1000 ? 3 : n < 10000 ? 4 : 5;

        // A number, or a range with to at 0 or more, centred on a point; cap is the height of its digits.
        void DrawNumber(int from, int to, Vector2 middle, float cap, float alpha)
        {
            Span<int> glyphs = stackalloc int[12];
            int n = 0;
            void Write(Span<int> into, int number)
            {
                int d = Digits(number);
                for (int i = d - 1; i >= 0; i--) { into[n + i] = number % 10; number /= 10; }
                n += d;
            }
            Write(glyphs, from);
            if (to >= 0) { glyphs[n++] = 10; Write(glyphs, to); }
            float k = cap / DigitCap, gap = 3f, width = -gap;
            for (int i = 0; i < n; i++) width += _digits[glyphs[i]].size.x - 2f * DigitPad + gap;
            float x = middle.x - width * 0.5f * k, y = middle.y - (DigitCap * 0.5f + DigitPad) * k;
            for (int i = 0; i < n; i++)
            {
                var g = _digits[glyphs[i]];
                Add(g, new Box(x - DigitPad * k, y, g.size.x * k, g.size.y * k, alpha), Color.white);
                x += (g.size.x - 2f * DigitPad + gap) * k;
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
            if (color.a == 0 || y1 <= _clipTop || y0 >= _clipBottom) return;
            if (y0 < _clipTop) { uv.yMax = Mathf.Lerp(uv.yMax, uv.yMin, (_clipTop - y0) / (y1 - y0)); y0 = _clipTop; }
            if (y1 > _clipBottom) { uv.yMin = Mathf.Lerp(uv.yMin, uv.yMax, (y1 - _clipBottom) / (y1 - y0)); y1 = _clipBottom; }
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

        // ---------------------------------------------------------------- taps and drags

        // What lies under a point: the region, or the level (its catalog index); or -1. The nearest one counts.
        int Hit(Vector2 at)
        {
            int nearest = -1;
            float best = float.MaxValue;
            if (_view == View.Countryside)
            {
                for (int r = 0; r < _regions; r++)
                {
                    float d = (_to[PlaceAt(r)].Center - at).sqrMagnitude;
                    if (d < best && (_to[PlaceAt(r)].Contains(at) || BadgeBox(r).Grown(4f).Contains(at))) { best = d; nearest = r; }
                }
                return nearest;
            }
            int start = _region * _perRegion;
            var trail = Trail;
            int gate = freeLevelsPerRegion - 1;
            if (!Entitlements.IsUnlocked && gate < trail.Levels - 1 && (OnScreen(trail.Between(gate, 0.5f)) - at).magnitude < 24f) return start + gate + 1;
            best = 34f * 34f;
            int first = trail.RowBelow(Baseline + _scroll - at.y);
            for (int i = first * LevelTrail.PerRow; i < Mathf.Min(trail.Levels, (first + 7) * LevelTrail.PerRow); i++)
            {
                float d = (OnScreen(trail.LevelAt(i)) + new Vector2(0f, -6f) - at).sqrMagnitude;
                if (d < best) { best = d; nearest = start + i; }
            }
            return nearest;
        }

        // Where on screen (in pixels) a region or level of the current step lies.
        public Vector2 ScreenPointOf(int item) =>
            ToPixels(_view == View.Countryside ? _to[PlaceAt(item)].Center : OnScreen(Trail.LevelAt(item - _region * _perRegion)) + new Vector2(0f, -6f));

        public void Tap(Vector2 pixel)
        {
            int hit = Hit(ToUnits(pixel));
            if (hit < 0) return;
            WorldButton.AnnounceClick();
            if (_view == View.Countryside) RegionPicked?.Invoke(hit);
            else LevelPicked?.Invoke(hit);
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
            if (_framedFor != new Vector2(Screen.width, Screen.height)) { Measure(); if (_view == View.Trail) MoveTo(Mathf.Clamp(_scroll, 0f, MostScroll)); Arrange(); Settle(); }
            PlacePin();
            var pointer = Pointer.current;
            if (pointer != null && Interactive)
            {
                Follow(pointer.position.ReadValue(), pointer.press.wasPressedThisFrame, pointer.press.wasReleasedThisFrame);
                if (_view == View.Trail && Mouse.current != null && Mouse.current.scroll.ReadValue().y is var wheel && wheel != 0f) _speed += Mathf.Sign(wheel) * 420f;
            }
            if (!Interactive) { _pressing = _dragging = false; return; }
            Glide();
            WakeField();
        }

        // Comes to rest after a flick, and back from beyond an end.
        void Glide()
        {
            if (_view != View.Trail || _dragging) return;
            float beyond = _scroll < 0f ? _scroll : _scroll > MostScroll ? _scroll - MostScroll : 0f;
            if (_speed == 0f && beyond == 0f) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f), scroll = _scroll;
            if (beyond != 0f)
            {
                _speed *= Mathf.Exp(-14f * dt);
                scroll -= beyond * (1f - Mathf.Exp(-11f * dt));
                if (Mathf.Abs(beyond) < 0.3f && Mathf.Abs(_speed) < 5f) { scroll = beyond < 0f ? 0f : MostScroll; _speed = 0f; }
            }
            else
            {
                _speed *= Mathf.Exp(-scrollFriction * dt);
                if (Mathf.Abs(_speed) < 6f) _speed = 0f;
            }
            MoveTo(scroll + _speed * dt);
            Draw();
        }

        // The animal of a finished field moves in once the field is in view.
        void WakeField()
        {
            if (_view != View.Trail) return;
            if (_wakingField < 0)
            {
                for (int f = 0; f < Trail.Fields; f++)
                {
                    float y = OnScreen(Trail.FieldAt(f)).y;
                    if (!IsFresh(_region * FieldsPerRegion + f) || y < _top || y > _bottom) continue;
                    _wakingField = _region * FieldsPerRegion + f;
                    _wakingTime = -0.15f;
                    return;
                }
                return;
            }
            _wakingTime += Time.deltaTime;
            if (_wakingTime > 0.6f) { _seenGrowth[_wakingField] = 3; _wakingField = -1; }
            Draw();
        }

        // One frame of the pointer: a press squashes what it is on and letting go over it taps it; dragging scrolls the trail.
        public void Follow(Vector2 screen, bool down, bool up)
        {
            var at = ToUnits(screen);
            if (down)
            {
                _pressing = _view == View.Countryside ? at.y > _top - 24f && at.y < _bottom + 6f : at.y > TopLine && at.y < BottomLine; // not on the sign, the buttons or beyond the hedges
                _dragging = false;
                _pressedAt = _lastAt = at;
                bool moving = Mathf.Abs(_speed) > 60f;
                _speed = 0f;
                if (_pressing && !moving) Press(Hit(at)); // a touch on a gliding trail only stops it
                return;
            }
            if (!_pressing) return;
            if (!_dragging && (at - _pressedAt).magnitude > DragStart)
            {
                Press(-1);
                _dragging = _view == View.Trail;
                _lastAt = at;
            }
            if (_dragging)
            {
                float move = at.y - _lastAt.y, dt = Mathf.Max(Time.deltaTime, 0.001f);
                _lastAt = at;
                if (_scroll < 0f || _scroll > MostScroll) move *= 0.35f; // pulls against the end
                if (!up || move != 0f) _speed = Mathf.Lerp(_speed, Mathf.Clamp(move / dt, -5200f, 5200f), 1f - Mathf.Exp(-dt * 22f));
                if (move != 0f) { MoveTo(_scroll + move); Draw(); }
            }
            if (!up) return;
            int pressed = _pressed;
            Press(-1);
            bool tapped = !_dragging && pressed >= 0 && Hit(at) == pressed;
            _pressing = _dragging = false;
            if (tapped) Tap(screen);
        }
    }
}
