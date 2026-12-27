using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BlocksEscape
{
    // The level picker in two steps, both in the middle of the screen between the sign and the back arrow, on the game's own
    // meadow. The countryside shows the regions as places joined by a path, each with only its number of solved levels.
    // Tapping one opens its levels: stepping stones in groups of ten, each group on its own patch of sand, in a list that
    // scrolls. An animal sits on a patch once all its levels are solved. The bar on the right shows how far each group is
    // and scrolls anywhere at once. The cow pin marks the level to play next.
    //
    // The map follows the number of levels: ten regions of Levels Per Region at most, bigger ones only when they don't fit.
    // With a single region the countryside is skipped.
    //
    // GameFlow decides when it shows and where a tap leads (a locked level opens the unlock screen); this draws it,
    // animates it, scrolls it and reports taps. Everything is one mesh with one material, numbers included, drawn under the
    // trees and the sign and rebuilt only while something moves. Positions are in units: the screen is 393 wide (wider
    // screens leave room at the sides), x to the right and y down from the top left corner of that strip.
    [DisallowMultipleComponent]
    public sealed class LevelMap : MonoBehaviour
    {
        public enum View { Countryside, Levels }

        // In the order of the places farm_land.py draws.
        static readonly string[] Regions =
            { "MEADOW", "ORCHARD", "POND", "BARNYARD", "HAYLOFT", "HILLTOP", "GARDEN", "WOODLAND", "MARKET", "HARVEST" };

        [SerializeField] MapArt art;
        [SerializeField] Camera viewCamera;

        [Header("Size")]
        [Tooltip("Levels in a region, in tens; more than ten regions can hold makes them longer.")]
        [SerializeField, Min(10)] int levelsPerRegion = 300;
        [Tooltip("Levels at the start of every region that can be played without the unlock.")]
        [SerializeField, Min(1)] int freeLevelsPerRegion = 30;

        [Header("Movement")]
        [SerializeField, Min(0.05f)] float zoomTime = 0.42f;
        [Tooltip("How quickly a flicked list comes to rest; higher is sooner.")]
        [SerializeField, Range(0.5f, 10f)] float scrollFriction = 2.6f;

        public event Action<int> RegionPicked;
        public event Action<int> LevelPicked;  // catalog index

        const int PerRow = 5, PerGroup = 10;
        const int MostRegions = 10;
        const float Width = 393f, Distance = 2f, DragStart = 9f; // units a finger moves before it drags
        const int MeshOrder = -42, PinOrder = -41; // under the trees and the sign
        const float LabelsOut = 0.12f, LabelsIn = 0.22f, BadgeHeight = 31f, PlaceDelay = 0.045f;
        const float PixelsToUnits = 0.364f, StoneSize = 0.98f;
        // The list, in units: a patch per group, its rows of stones, and the bar beside it.
        const float PatchLeft = 16f, PatchWidth = 322f, PatchHeight = 138f, PatchPitch = 162f, RowPitch = 60f, FirstRow = 46f, ListPad = 9f;
        const float BarX = 366f, BarWidth = 12f, BarReach = 20f;
        const float DigitCap = 44f, DigitPad = 7f; // of farm_digits.py
        static readonly string[] Animals = { "cow", "pig", "chicken", "sheep", "horse", "cat", "dog" };

        struct Box
        {
            public float x, y, w, h, a;
            public Box(float x, float y, float w, float h, float a = 1f) { this.x = x; this.y = y; this.w = w; this.h = h; this.a = a; }
            public Vector2 Center => new(x + w * 0.5f, y + h * 0.5f);
            public bool Contains(Vector2 p) => p.x >= x && p.x <= x + w && p.y >= y && p.y <= y + h;
            public Box Faded(float by) => new(x, y, w, h, a * by);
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
        Mesh _mesh;
        MapArt.Picture _solid, _lock, _stone, _stoneDone, _stoneNow;
        MapArt.Picture[] _places, _paths, _pets, _digits;

        // Boxes per region's place and path to the next: where they are, where a zoom started and where it goes.
        Box[] _now, _from, _to;
        int[] _solved; // per group
        float _height, _top, _bottom; // units: the screen, and the part of it between the sign and the back arrow
        float _unitWidth;             // units across the whole screen
        Vector2 _framedFor;
        float _clipTop = float.MinValue, _clipBottom = float.MaxValue; // what is drawn is cut off beyond these

        float _labelScale = 1f, _reveal = 1f;
        float _appear = 10f;          // seconds since the list started to appear; below 0 it goes away, gone at -1
        Vector2 _pinAt;
        float _pinSize;

        float _scroll, _speed; // units down the list, units a second
        bool _pressing, _dragging, _onBar;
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
        public bool IsShown => _shown;
        public View FirstView => _regions > 1 ? View.Countryside : View.Levels;
        public int RegionOf(int level) => Mathf.Clamp(level / _perRegion, 0, _regions - 1);
        public bool IsLevelLocked(int level) => !Entitlements.IsUnlocked && level - RegionOf(level) * _perRegion >= freeLevelsPerRegion;

        // The sign's words for a step of the map.
        public string Caption(View view, int region) => view == View.Levels && _regions > 1 ? Regions[region] : "PICK LEVEL";

        int GroupsPerRegion => _perRegion / PerGroup;
        int LevelsInRegion(int region) => Mathf.Clamp(_levels - region * _perRegion, 0, _perRegion);
        int LevelsInGroup(int group) => Mathf.Clamp(_levels - group * PerGroup, 0, PerGroup);

        // Prepares the map for this many levels and hides it; GameFlow calls it from Awake.
        public void Setup(int levelCount)
        {
            _levels = Mathf.Max(1, levelCount);
            _perRegion = PerGroup * Mathf.Max(levelsPerRegion / PerGroup, Mathf.CeilToInt(_levels / (float)(MostRegions * PerGroup)));
            _regions = (_levels + _perRegion - 1) / _perRegion;
            if (!_built) Build();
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
            yield return null;
            yield return null;
            if (_shown) yield break;
            _root.gameObject.SetActive(false);
        }

        void Build()
        {
            _built = true;
            if (viewCamera == null) viewCamera = Camera.main;

            _solid = art.Find("solid"); _lock = art.Find("lock");
            _stone = art.Find("stone"); _stoneDone = art.Find("stone_done"); _stoneNow = art.Find("stone_now");
            _pets = Array.ConvertAll(Animals, a => art.Find("animal_" + a));
            _digits = new MapArt.Picture[11];
            for (int i = 0; i < 10; i++) _digits[i] = art.Find("digit_" + i);
            _digits[10] = art.Find("digit_dash");
            _places = new MapArt.Picture[_regions];
            _paths = new MapArt.Picture[_regions - 1];
            for (int r = 0; r < _regions; r++) _places[r] = art.Find($"place{r + 1}");
            for (int i = 0; i < _paths.Length; i++) _paths[i] = art.Find($"path{i + 1}");
            _now = new Box[_regions + _paths.Length]; _from = new Box[_now.Length]; _to = new Box[_now.Length];
            _solved = new int[(_levels + PerGroup - 1) / PerGroup];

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
            _top = safeTop + safeHeight * 0.215f;        // below the sign
            _bottom = safeTop + safeHeight * 0.775f;     // above the back arrow
            float unit = 2f * Distance * Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) / _height;
            _root.localPosition = new Vector3(-Width * 0.5f * unit, _height * 0.5f * unit, Distance);
            _root.localRotation = Quaternion.identity;
            _root.localScale = Vector3.one * unit;
            _framedFor = screen;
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
            float start = _top, room = _bottom - start, scale = Mathf.Min(1f, room / (bottom - top)), y = start + (room - (bottom - top) * scale) * 0.5f;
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

        // Fills _to with where the places and paths belong at the current step. With the levels they have slid away as if the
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

        // ---------------------------------------------------------------- the list

        int GroupsHere => (LevelsInRegion(_region) + PerGroup - 1) / PerGroup;
        float ListHeight => GroupsHere * PatchPitch - (PatchPitch - PatchHeight) + 2f * ListPad;
        float MostScroll => Mathf.Max(0f, ListHeight - (_bottom - _top));

        // Where a group's patch lies now; the group counts from the region's first.
        Box PatchOf(int group) => new(PatchLeft, _top + ListPad + group * PatchPitch - _scroll, PatchWidth, PatchHeight);

        // Where a level's stone stands now; the level counts from the region's first.
        Vector2 StoneAt(int level)
        {
            var patch = PatchOf(level / PerGroup);
            int i = level % PerGroup;
            return new Vector2(patch.x + 6f + (i % PerRow + 0.5f) * (patch.w - 12f) / PerRow, patch.y + FirstRow + i / PerRow * RowPitch);
        }

        // The scroll that puts a level's group in the middle.
        float ScrollFor(int level) => Mathf.Clamp(ListPad + (level / PerGroup) * PatchPitch + PatchHeight * 0.5f - (_bottom - _top) * 0.5f, 0f, MostScroll);

        // The bar runs along the whole list; a height on it, 0 to 1, is that share of the way down.
        Box Bar => new(BarX - BarWidth * 0.5f, _top + ListPad, BarWidth, _bottom - _top - 2f * ListPad);
        bool HasBar => MostScroll > PatchPitch;

        // Scrolls so that the point of the list under a finger on the bar is in the middle.
        void ScrollToBar(float y)
        {
            var bar = Bar;
            _speed = 0f;
            _scroll = Mathf.Clamp(Mathf.Clamp01((y - bar.y) / bar.h) * ListHeight - (_bottom - _top) * 0.5f, 0f, MostScroll);
            Draw();
        }

        // ---------------------------------------------------------------- showing and zooming

        // Reads the progress again; currentLevel is where the pin goes.
        public void Refresh(int currentLevel)
        {
            _current = Mathf.Clamp(currentLevel, 0, _levels - 1);
            for (int g = 0; g < _solved.Length; g++)
            {
                _solved[g] = 0;
                for (int i = 0; i < LevelsInGroup(g); i++) if (Progress.IsSolved(g * PerGroup + i)) _solved[g]++;
            }
            if (_shown) { Arrange(); Settle(); }
        }

        void Settle()
        {
            Array.Copy(_to, _now, _now.Length);
            Draw();
        }

        // Level -1 keeps the place in the list when the region is the same.
        void SetView(View view, int region, int level)
        {
            bool same = _region == region;
            _view = view;
            _region = Mathf.Clamp(region, 0, _regions - 1);
            _speed = 0f; _pressed = -1; _pressing = _dragging = _onBar = false;
            if (view != View.Levels) return;
            if (level >= 0) _scroll = ScrollFor(level - _region * _perRegion);
            else _scroll = same ? Mathf.Clamp(_scroll, 0f, MostScroll) : 0f;
        }

        // Pops the map up at a step; Refresh first.
        public IEnumerator Open(View view, int region, int level)
        {
            Measure();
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
                Settle();
                yield return null;
            }
            _reveal = _appear = 10f; _labelScale = 1f;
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
                Draw();
                yield return null;
            }
            _shown = false;
            _root.gameObject.SetActive(false);
        }

        // Zooms from the step shown to the other.
        public IEnumerator ZoomTo(View view, int region, int level)
        {
            bool leaving = _view == View.Levels && view != View.Levels;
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
            float whole = view == View.Levels ? zoomTime * 0.4f + 0.7f : zoomTime + 0.1f;
            for (float t = 0f; t < whole; t += Time.deltaTime)
            {
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / zoomTime));
                for (int i = 0; i < _now.Length; i++) _now[i] = Box.Lerp(_from[i], _to[i], e);
                _labelScale = Ease.OutBack(Mathf.Clamp01((t - zoomTime + LabelsIn - 0.1f) / LabelsIn));
                if (view == View.Levels) _appear = Mathf.Max(0f, t - zoomTime * 0.4f);
                Draw();
                yield return null;
            }
            _labelScale = 1f; _appear = 10f;
            Settle();
        }

        // ---------------------------------------------------------------- drawing

        void Draw()
        {
            Clear();
            bool list = _view == View.Levels;
            if (list) // under the places while they fade
            {
                _clipTop = _top; _clipBottom = _bottom;
                DrawList();
                _clipTop = float.MinValue; _clipBottom = float.MaxValue;
            }
            DrawPlaces();
            Upload(_mesh);
            _pinSize = 0f;
            if (_shown && !IsLevelLocked(_current))
            {
                int region = RegionOf(_current);
                if (!list)
                {
                    var at = _to[PlaceAt(region)];
                    _pinAt = new Vector2(at.x + at.w * 0.8f, Mathf.Max(at.y + at.h * 0.42f, _top + 52f)); // clear of the sign
                    _pinSize = 1f;
                }
                else if (region == _region)
                {
                    _pinAt = StoneAt(_current - _region * _perRegion) + new Vector2(0f, -17f);
                    // Slips away before its head would stick out at the top, and at the bottom with its stone.
                    _pinSize = 0.8f * Mathf.Clamp01((_pinAt.y - _top - 22f) / 22f) * Mathf.Clamp01((_bottom - _pinAt.y) / 12f);
                }
            }
            bool pin = _pinSize > 0f && _labelScale > 0.01f && _pinAt.y > -10f && _pinAt.y < _height + 60f;
            if (_pin.gameObject.activeSelf != pin) _pin.gameObject.SetActive(pin);
            PlacePin();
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
            for (int g = region * GroupsPerRegion; g < (region + 1) * GroupsPerRegion && g < _solved.Length; g++) solved += _solved[g];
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

        // How far something in the list has popped up: from the middle of the screen outwards.
        float ListPop(float y)
        {
            if (_appear >= 10f) return 1f;
            if (_appear < 0f) return Mathf.Clamp01(1f - Ease.InBack(Mathf.Clamp01(-_appear)));
            float far = Mathf.Abs(y - (_top + _bottom) * 0.5f) / _height;
            return Ease.OutBack(Mathf.Clamp01((_appear - far * 0.5f) / 0.3f));
        }

        void DrawList()
        {
            if (_appear <= -1f) return;
            int first = Mathf.Max(0, Mathf.FloorToInt((_scroll - ListPad - PatchHeight) / PatchPitch)), start = _region * _perRegion;
            for (int g = first; g < GroupsHere && PatchOf(g).y < _bottom + 20f; g++)
            {
                var patch = PatchOf(g);
                float shown = ListPop(patch.Center.y);
                if (shown < 0.01f) continue;
                int from = g * PerGroup, group = _region * GroupsPerRegion + g, count = LevelsInGroup(group);
                bool closed = IsLevelLocked(start + from);
                DrawPatch(patch.Scaled(shown, patch.Center), closed);
                for (int i = from; i < from + count; i++)
                {
                    int level = start + i;
                    float pop = shown * (_pressed == level ? 0.9f : 1f);
                    var at = patch.Center + (StoneAt(i) - patch.Center) * shown;
                    bool locked = IsLevelLocked(level);
                    AddStanding(level == _current && !locked ? _stoneNow : Progress.IsSolved(level) ? _stoneDone : _stone, at, StoneSize * pop, locked ? new Color(0.66f, 0.68f, 0.70f) : Color.white);
                    DrawNumber(level + 1, -1, at + new Vector2(0f, -7f * pop), (level < 999 ? 14.5f : 12.5f) * pop, locked ? 0.75f : 1f);
                }
                var corner = new Vector2(patch.x + patch.w - 14f, patch.y + 6f);
                if (closed) AddLock(corner, 22f * shown, 1f);
                else if (_solved[group] >= count)
                {
                    var pet = _pets[(group + _region) % _pets.Length];
                    float w = 36f * shown, h = w * pet.HeightPerWidth;
                    Add(pet, new Box(corner.x - w * 0.5f, corner.y - h * 0.5f, w, h), Color.white);
                }
            }
            if (HasBar) DrawBar(_appear < 0f ? 1f + _appear : Mathf.Clamp01(_appear / 0.25f));
        }

        // A patch of sand with a wooden rim, like the pens.
        void DrawPatch(Box box, bool locked)
        {
            void Panel(Box b, float corner, Color color) => AddPanel(_solid, b, corner, color);
            Panel(new Box(box.x + 2f, box.y + 5f, box.w, box.h), 20f, new Color(0.08f, 0.16f, 0.04f, 0.30f));
            Panel(box, 20f, locked ? new Color32(112, 86, 62, 255) : new Color32(150, 92, 52, 255));
            Panel(new Box(box.x + 4f, box.y + 3.5f, box.w - 8f, box.h - 8.5f), 17f, locked ? new Color32(176, 154, 116, 255) : new Color32(228, 188, 128, 255));
        }

        // The whole list at a glance: a mark per group (green solved, gold begun), a frame around what shows, and the cow
        // at the level to play next. While a finger is on it, the levels in the middle are written beside it.
        void DrawBar(float alpha)
        {
            var bar = Bar;
            Box Part(float from, float to, float grow) => new(bar.x - grow, bar.y + from * bar.h, bar.w + 2f * grow, (to - from) * bar.h, alpha);
            AddPanel(_solid, bar.Faded(alpha).Grown(4f), 10f, new Color32(112, 66, 36, 255));
            int groups = GroupsHere;
            for (int g = 0; g < groups; g++)
            {
                int group = _region * GroupsPerRegion + g;
                var box = Part(g / (float)groups, (g + 1f) / groups, 0f);
                box.y += 0.8f; box.h -= 1.6f;
                AddPanel(_solid, box, 3f, IsLevelLocked(group * PerGroup) ? new Color32(120, 100, 82, 255) : _solved[group] >= LevelsInGroup(group) ? new Color32(126, 196, 74, 255)
                    : _solved[group] > 0 ? new Color32(255, 201, 60, 255) : new Color32(214, 160, 108, 255));
            }
            float top = Mathf.Clamp01(_scroll / ListHeight), bottom = Mathf.Clamp01((_scroll + _bottom - _top) / ListHeight);
            var window = Part(top, bottom, 7f);
            AddPanel(_solid, window, 8f, new Color(1f, 0.97f, 0.88f, _onBar ? 0.75f : 0.55f));
            if (RegionOf(_current) == _region && !IsLevelLocked(_current))
            {
                float w = 22f, h = w * _pets[0].HeightPerWidth, y = bar.y + (_current - _region * _perRegion + 0.5f) / LevelsInRegion(_region) * bar.h;
                Add(_pets[0], new Box(BarX - w * 0.5f, y - h * 0.5f, w, h, alpha), Color.white);
            }
            if (!_onBar) return;
            int middle = Mathf.Clamp(Mathf.FloorToInt((_scroll + (_bottom - _top) * 0.5f - ListPad) / PatchPitch), 0, groups - 1);
            int from = _region * _perRegion + middle * PerGroup + 1, to = from - 1 + LevelsInGroup(_region * GroupsPerRegion + middle);
            float wide = 34f + 11f * (Digits(from) + Digits(to) + 0.7f);
            var bubble = new Box(BarX - 22f - wide, Mathf.Clamp(window.Center.y - 19f, _top, _bottom - 38f), wide, 38f);
            DrawPill(bubble, 1f, 1);
            DrawNumber(from, to, bubble.Center + new Vector2(0f, -0.8f), 17f, 1f);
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
            if (at.x > BarX - BarReach && HasBar) return -1;
            best = 34f * 34f;
            for (int i = 0; i < LevelsInRegion(_region); i++)
            {
                float d = (StoneAt(i) + new Vector2(0f, -6f) - at).sqrMagnitude;
                if (d < best) { best = d; nearest = _region * _perRegion + i; }
            }
            return nearest;
        }

        // Where on screen (in pixels) a region or level of the current step lies.
        public Vector2 ScreenPointOf(int item) =>
            ToPixels(_view == View.Countryside ? _to[PlaceAt(item)].Center : StoneAt(item - _region * _perRegion) + new Vector2(0f, -6f));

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
            if (_framedFor != new Vector2(Screen.width, Screen.height)) { Measure(); if (_view == View.Levels) _scroll = Mathf.Clamp(_scroll, 0f, MostScroll); Arrange(); Settle(); }
            PlacePin();
            var pointer = Pointer.current;
            if (pointer != null && Interactive)
            {
                Follow(pointer.position.ReadValue(), pointer.press.wasPressedThisFrame, pointer.press.wasReleasedThisFrame);
                if (_view == View.Levels && Mouse.current != null && Mouse.current.scroll.ReadValue().y is var wheel && wheel != 0f) _speed -= Mathf.Sign(wheel) * 420f;
            }
            if (!Interactive) { _pressing = _dragging = _onBar = false; return; }
            Glide();
        }

        // Comes to rest after a flick, and back from beyond an end.
        void Glide()
        {
            if (_view != View.Levels || _dragging || _onBar) return;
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
            _scroll = scroll + _speed * dt;
            Draw();
        }

        // One frame of the pointer: a press squashes what it is on and letting go over it taps it; dragging scrolls the list,
        // on the bar at once to wherever the finger is.
        public void Follow(Vector2 screen, bool down, bool up)
        {
            var at = ToUnits(screen);
            if (down)
            {
                _pressing = at.y > _top && at.y < _bottom + (_view == View.Countryside ? 6f : 0f); // not on the sign or the back arrow
                _dragging = false;
                _pressedAt = _lastAt = at;
                bool moving = Mathf.Abs(_speed) > 60f;
                _speed = 0f;
                _onBar = _pressing && _view == View.Levels && HasBar && at.x > BarX - BarReach;
                if (_onBar) ScrollToBar(at.y);
                else if (_pressing && !moving) Press(Hit(at)); // a touch on a gliding list only stops it
                return;
            }
            if (!_pressing) return;
            if (_onBar)
            {
                if (up) _onBar = _pressing = false;
                ScrollToBar(at.y);
                return;
            }
            if (!_dragging && (at - _pressedAt).magnitude > DragStart)
            {
                Press(-1);
                _dragging = _view == View.Levels;
                _lastAt = at;
            }
            if (_dragging)
            {
                float move = at.y - _lastAt.y, dt = Mathf.Max(Time.deltaTime, 0.001f);
                _lastAt = at;
                if (_scroll < 0f || _scroll > MostScroll) move *= 0.35f; // pulls against the end
                if (!up || move != 0f) _speed = Mathf.Lerp(_speed, Mathf.Clamp(-move / dt, -5200f, 5200f), 1f - Mathf.Exp(-dt * 22f));
                if (move != 0f) { _scroll -= move; Draw(); }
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
