using System.Collections.Generic;
using System.IO;
using System.Linq;
using BlocksEscape.Levels;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BlocksEscape.EditorTools
{
    // Builds the game's look from what the Blender scripts in Game/BlocksEscape/Blender export into Assets/Farm:
    // Models (farm_blocks.py): blocks, gates and fence, all on one atlas, into prefabs, BlockTypeModels and the wall prefab;
    // Pictures (farm_props.py, farm_backdrop.py): scenery and menu props as pictures with a .json saying where their pivot is
    // and where they stand on screen, into camera-facing meshes, materials and prefabs.
    // "Set Up Farm Scene" puts the props into the open game scene; "Build Farm Art" alone is enough after changing art.
    public static class FarmSetup
    {
        const string Root = "Assets/Farm", Models = Root + "/Models", Pictures = Root + "/Pictures", Materials = Root + "/Materials";
        const string Blocks = Root + "/Prefabs/Blocks", Props = Root + "/Prefabs/Props", Meshes = Root + "/Meshes", Ui = "Assets/Prefabs/Scenery";
        const string FontPath = "Assets/Fonts/SupplyCenter SDF.asset", ScenePath = "Assets/Prefabs/Scenes/SampleScene.unity";
        const string PictureName = "Picture";
        const float Pitch = 70f, FieldOfView = 30f; // the camera the pictures were rendered with

        // Face centre per shape, in footprint coordinates (level x right, y down); mirrors SHAPES in animals.py.
        static readonly Dictionary<string, Vector2> Heads = new()
        {
            ["1x1"] = new(0, 0), ["2x1"] = new(0, -1), ["2x2"] = new(0.5f, -1), ["3x1"] = new(0, -2), ["4x1"] = new(0, -3), ["Corner"] = new(0, -1),
            ["CornerMirror"] = new(0, -1), ["L"] = new(0, -2), ["LMirror"] = new(0, -2), ["S"] = new(1, -0.5f), ["SMirror"] = new(-1, -0.5f), ["T"] = new(0, -1),
            ["Plus"] = new(0, -2), ["BigCorner"] = new(0, -2), ["P"] = new(0.5f, -2), ["PMirror"] = new(-0.5f, -2), ["U"] = new(1, -1), ["2x3"] = new(0.5f, -2),
            ["BigT"] = new(0, -2), ["LongL"] = new(0, -3), ["LongLMirror"] = new(0, -3), ["3x3"] = new(1, -2),
        };

        static readonly string[] Animals = { "Cow", "Pig", "Chicken", "Sheep", "Horse", "Cat", "Dog" };

        // Scenery, back to front, with how it answers a tap. Orders are negative: particles and glows (0 and up) go on top.
        static readonly (string name, int order, TapReaction.Kind? kind)[] Scenery =
        {
            ("Pond", -40, TapReaction.Kind.Ripple), ("BushWhite", -38, TapReaction.Kind.Shrug), ("RockFlat", -36, null), ("Barn", -34, TapReaction.Kind.Doors),
            ("BushMixed", -32, TapReaction.Kind.Shrug), ("BushPink", -31, TapReaction.Kind.Shrug), ("Fence", -35, null), ("Butterfly", -5, TapReaction.Kind.TakeOff),
            ("Rocks", -29, null), ("BushLeft", -28, TapReaction.Kind.Shrug), ("Crate", -27, null), ("Bucket", -26, null),
            ("TreeTop", -25, TapReaction.Kind.Shake), ("TreeLeft", -24, TapReaction.Kind.Shake), ("TreeRight", -23, TapReaction.Kind.Shake),
        };

        // Where a prop stands and how big, where that isn't as rendered: low enough to stay clear of most boards.
        static readonly Dictionary<string, (float u, float v, float scale)> Places = new()
        {
            ["Barn"] = (0.875f, 0.045f, 0.85f), ["Pond"] = (0.03f, 0.062f, 0.88f), ["BushWhite"] = (0.205f, 0.142f, 0.95f),
            ["RockFlat"] = (0.31f, 0.108f, 0.95f), ["Butterfly"] = (0.315f, 0.118f, 1f), ["BushPink"] = (0.415f, 0.06f, 1f),
        };

        [System.Serializable] class PictureInfo { public string name; public int w, h; public float pivotX, pivotY, pixelsPerCell, u, v, size; }

        [MenuItem("Blocks Escape/Build Farm Art")]
        public static void BuildArt()
        {
            foreach (var dir in new[] { Blocks, Props, Meshes, Materials }) Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
            BuildBlocks();
            BuildPictures();
            AssetDatabase.SaveAssets();
            Debug.Log("Built the farm art.");
        }

        // ---------------------------------------------------------------- blocks, gates, fence

        static void BuildBlocks()
        {
            Import(Models + "/Farm_Atlas.png", 2048, TextureImporterFormat.ASTC_5x5, TextureWrapMode.Clamp);
            Import(Pictures + "/Sand.png", 512, TextureImporterFormat.ASTC_6x6, TextureWrapMode.Repeat);
            foreach (var path in Directory.GetFiles(Models, "*.fbx").Select(p => p.Replace('\\', '/')))
            {
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                if (importer.materialImportMode == ModelImporterMaterialImportMode.None) continue;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importAnimation = false; importer.importCameras = false; importer.importLights = false;
                importer.animationType = ModelImporterAnimationType.None;
                importer.SaveAndReimport();
            }
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(Models + "/Farm_Atlas.png");
            var clay = Mat("Farm", "BlocksEscape/Clay", atlas);
            var asleep = Mat("Farm_Asleep", "BlocksEscape/Clay", atlas); asleep.SetFloat("_Sleep", 1);
            Mat("Farm_Faceless", "BlocksEscape/Clay", atlas).SetFloat("_Faceless", 1);
            Mat("SoftShadow", "BlocksEscape/SoftShadow", null);
            Mat("PenFloor", "BlocksEscape/PenFloorUnlit", AssetDatabase.LoadAssetAtPath<Texture2D>(Pictures + "/Sand.png")).SetTextureScale("_BaseMap", Vector2.one / 4f);

            var set = new SerializedObject(AssetDatabase.LoadAssetAtPath<BlockTypeModels>("Assets/Prefabs/BlockTypeModels.asset"));
            var entries = set.FindProperty("entries");
            entries.arraySize = Animals.Length;
            for (int i = 0; i < Animals.Length; i++)
            {
                var gate = Model(Animals[i] + "Gate", clay);
                gate.AddComponent<GateCell>();
                var entry = entries.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("type").stringValue = Animals[i].ToLowerInvariant();
                entry.FindPropertyRelative("gate").objectReferenceValue = Save(gate, Blocks).GetComponent<GateCell>();
                SetArray(entry.FindPropertyRelative("blocks"), BlockSet(Animals[i], clay, asleep));
            }
            SetArray(set.FindProperty("neutralBlocks"), BlockSet("HayBale", clay, null));
            set.ApplyModifiedPropertiesWithoutUndo();

            var status = new SerializedObject(AssetDatabase.LoadAssetAtPath<BlockStatusArt>("Assets/Prefabs/Block/BlockStatusArt.asset"));
            status.FindProperty("blanketMaterial").objectReferenceValue = clay;
            status.FindProperty("facelessMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(Materials + "/Farm_Faceless.mat");
            status.ApplyModifiedPropertiesWithoutUndo();

            // A post plus four rail arms (clockwise from +Z), set up per piece by WallCell.Connect.
            var wall = new GameObject("Wall");
            var post = Model("FencePost", clay);
            post.transform.SetParent(wall.transform, false);
            var arms = new List<Object>();
            for (int i = 0; i < 4; i++)
            {
                var arm = Model("FenceRail", clay);
                arm.name = $"Arm {i * 90}";
                arm.transform.SetParent(wall.transform, false);
                arm.transform.localRotation = Quaternion.Euler(0f, i * 90f, 0f);
                arms.Add(arm);
            }
            var so = new SerializedObject(wall.AddComponent<WallCell>());
            so.FindProperty("post").objectReferenceValue = post;
            SetArray(so.FindProperty("arms"), arms);
            so.ApplyModifiedPropertiesWithoutUndo();
            Save(wall, Blocks);
        }

        static List<Object> BlockSet(string animal, Material awake, Material asleep)
        {
            var blocks = new List<Object>();
            foreach (var (shape, head) in Heads)
            {
                var go = Model($"{animal}_{shape}", awake);
                var block = go.AddComponent<Block>();
                block.DetectFootprint();
                if (block.Footprint.Count == 0) Debug.LogError($"{go.name}: the mesh covers no cell.");
                var so = new SerializedObject(block);
                so.FindProperty("headCell").vector2Value = head;
                so.FindProperty("awakeMaterial").objectReferenceValue = awake;
                so.FindProperty("sleepMaterial").objectReferenceValue = asleep;
                so.FindProperty("blanket").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/Blanket_{shape}.fbx").GetComponentInChildren<MeshFilter>().sharedMesh;
                so.ApplyModifiedPropertiesWithoutUndo();
                blocks.Add(Save(go, Blocks).GetComponent<Block>());
            }
            return blocks;
        }

        static GameObject Model(string name, Material material)
        {
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/{name}.fbx"));
            go.name = name;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) Plain(r, material);
            return go;
        }

        // ---------------------------------------------------------------- pictures

        static void BuildPictures()
        {
            Import(Pictures + "/Meadow.png", 4096, TextureImporterFormat.ASTC_5x5, TextureWrapMode.Clamp);
            var meadow = Mat("Backdrop", "BlocksEscape/Backdrop", AssetDatabase.LoadAssetAtPath<Texture2D>(Pictures + "/Meadow.png"));
            meadow.SetFloat("_Aspect", 1080f / 2400f);
            SaveMesh(GridMesh("Backdrop", 14, 28));

            foreach (var path in Directory.GetFiles(Pictures, "*.json").Select(p => p.Replace('\\', '/')))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                Import($"{Pictures}/{name}.png", 2048, TextureImporterFormat.ASTC_5x5, TextureWrapMode.Clamp);
                Mat(name, "BlocksEscape/Picture", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Pictures}/{name}.png"));
                // One mesh for pictures that take each other's place.
                var with = name switch { "Barn" => new[] { "Barn", "BarnHalf", "BarnOpen" }, "Tile" => new[] { "Tile", "TileDone" }, _ => new[] { name } };
                if (name is "BarnHalf" or "BarnOpen" or "TileDone") continue;
                SaveMesh(PictureMesh(name, with));
            }

            foreach (var (name, order, kind) in Scenery)
            {
                var info = Info(name);
                var place = Places.TryGetValue(name, out var p) ? p : (u: info.u, v: info.v, scale: 1f);
                var root = new GameObject(name);
                AddPicture(root.transform, name, order);
                var anchor = new SerializedObject(root.AddComponent<ScreenAnchor>());
                anchor.FindProperty("viewportPoint").vector2Value = new Vector2(place.u, place.v);
                anchor.FindProperty("size").floatValue = info.size * place.scale;
                anchor.ApplyModifiedPropertiesWithoutUndo();
                if (kind != null) AddReaction(root, name, kind.Value);
                Save(root, Props);
            }

            Restyle("MenuPlank", "Plank", -10, true, new Vector3(0f, 0.47f, -0.06f), 0.52f, 3.9f);
            Restyle("BackButton", "ArrowLeft", -10, true);
            Restyle("TitleSign", "Title", -12, false);
            Restyle("Sign", "Sign", -14, false, new Vector3(0f, 1.15f, 0.08f), 0.80f, 3.7f);
            PackMap();
        }

        // Only the level map's texture, after its pictures changed.
        [MenuItem("Blocks Escape/Pack Level Map")]
        public static void PackMap()
        {
            Import(Pictures + "/MeadowPlain.png", 4096, TextureImporterFormat.ASTC_5x5, TextureWrapMode.Repeat);
            MapArtSetup.Build((path, size) => Import(path, size, TextureImporterFormat.ASTC_5x5, TextureWrapMode.Clamp));
        }

        // Puts a picture in place of a menu prop's old model; the root keeps its components and what scenes changed on it.
        static void Restyle(string prop, string picture, int order, bool button, Vector3 textAt = default, float letter = 0f, float width = 0f)
        {
            string path = $"{Ui}/{prop}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
            var shown = AddPicture(root.transform, picture, order);
            if (button)
            {
                shown.AddComponent<BoxCollider>().size += new Vector3(0.1f, 0.3f, 0.1f); // a little forgiving for fingers
                Set(root.GetComponent<WorldButton>(), ("pressedSquash", 0.92f));
            }
            var label = root.GetComponent<WorldLabel>();
            if (label != null && width == 0f) Object.DestroyImmediate(label, true);
            else if (label != null) Set(label, ("center", textAt), ("rotation", new Vector3(Pitch, 0f, 0f)), ("letterHeight", letter), ("maxWidth", width));
            if (root.TryGetComponent<LevelSign>(out var sign)) Set(sign, ("numberCenter", textAt), ("rotation", new Vector3(Pitch, 0f, 0f)), ("digitHeight", letter), ("maxWidth", width));
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
        }

        static void AddReaction(GameObject root, string name, TapReaction.Kind kind)
        {
            bool leaves = kind is TapReaction.Kind.Shake or TapReaction.Kind.Shrug, water = kind == TapReaction.Kind.Ripple;
            var leaf = new Color(0.36f, 0.62f, 0.25f);
            var so = new SerializedObject(root.AddComponent<TapReaction>());
            so.FindProperty("kind").enumValueIndex = (int)kind;
            so.FindProperty("particles").objectReferenceValue = leaves || water ? AssetDatabase.LoadAssetAtPath<Material>(water ? "Assets/Materials/Ripple.mat" : "Assets/Materials/Leaf.mat") : null;
            so.FindProperty("particleColor").colorValue = water ? new Color(1f, 1f, 1f, 0.75f) : leaf;
            so.FindProperty("particleColor2").colorValue = name == "BushWhite" ? new Color(0.97f, 0.96f, 0.92f) : name.StartsWith("Bush") ? new Color(0.96f, 0.6f, 0.75f) : new Color(0.55f, 0.75f, 0.3f);
            so.FindProperty("particleCount").intValue = water ? 3 : leaves ? 7 : 0;
            so.FindProperty("hitScale").floatValue = kind == TapReaction.Kind.TakeOff ? 2.2f : 1f; // the butterfly is tiny
            if (kind == TapReaction.Kind.Doors) SetArray(so.FindProperty("doors"), new Object[] { Load("Barn"), Load("BarnHalf"), Load("BarnOpen") });
            so.ApplyModifiedPropertiesWithoutUndo();
            if (kind == TapReaction.Kind.TakeOff) root.AddComponent<ButterflyFlight>();
        }

        static GameObject AddPicture(Transform parent, string name, int order)
        {
            var go = new GameObject(PictureName, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.SetSiblingIndex(0);
            go.GetComponent<MeshFilter>().sharedMesh = LoadMesh(name);
            var r = go.GetComponent<MeshRenderer>();
            Plain(r, Load(name));
            r.sortingOrder = order;
            return go;
        }

        static PictureInfo Info(string name) => JsonUtility.FromJson<PictureInfo>(File.ReadAllText($"{Pictures}/{name}.json"));

        // The picture as a flat mesh facing the game's camera, its pivot at the origin and one unit per cell. Made of small
        // squares without the empty ones, so the phone doesn't blend pixels that show nothing. The bounds cover only the
        // prop itself, not its shadow: they decide taps and whether the prop is in the board's way.
        static Mesh PictureMesh(string name, string[] pictures)
        {
            const int square = 32;
            var info = Info(name);
            int columns = Mathf.CeilToInt(info.w / (float)square), rows = Mathf.CeilToInt(info.h / (float)square);
            var used = new bool[columns * rows];
            int x0 = info.w, y0 = info.h, x1 = 0, y1 = 0;
            foreach (var picture in pictures)
            {
                var other = Info(picture);
                if (other.w != info.w || other.h != info.h || Mathf.Abs(other.pivotX - info.pivotX) > 0.01f) Debug.LogError($"{picture} doesn't line up with {name}.");
                var texture = new Texture2D(2, 2);
                texture.LoadImage(File.ReadAllBytes($"{Pictures}/{picture}.png"));
                var pixels = texture.GetPixels32();
                for (int y = 0; y < info.h; y++)
                for (int x = 0; x < info.w; x++)
                {
                    byte a = pixels[y * info.w + x].a;
                    if (a > 2) used[y / square * columns + x / square] = true;
                    if (a < 200) continue;
                    x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
                }
                Object.DestroyImmediate(texture);
            }
            // The butterfly turns as it flies, so it lies flat on the ground instead of facing the camera.
            var up = name == "Butterfly" ? Vector3.forward / Mathf.Sin(Pitch * Mathf.Deg2Rad) : Quaternion.Euler(Pitch, 0f, 0f) * Vector3.up;
            Vector3 At(float x, float y) => (Vector3.right * (x - info.pivotX) + up * (y - info.pivotY)) / info.pixelsPerCell * GridUnits.CellSize;
            var vertices = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>(); var index = new Dictionary<(int, int), int>();
            int V(int c, int r)
            {
                if (index.TryGetValue((c, r), out int i)) return i;
                float x = Mathf.Min(c * square, info.w), y = Mathf.Min(r * square, info.h);
                vertices.Add(At(x, y)); uv.Add(new Vector2(x / info.w, y / info.h));
                return index[(c, r)] = vertices.Count - 1;
            }
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
                if (used[r * columns + c]) triangles.AddRange(new[] { V(c, r), V(c, r + 1), V(c + 1, r + 1), V(c, r), V(c + 1, r + 1), V(c + 1, r) });
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0, false);
            var bounds = new Bounds(At(x0, y0), Vector3.zero); bounds.Encapsulate(At(x1, y1));
            mesh.bounds = bounds;
            return mesh;
        }

        // A unit square for the backdrop, with enough points for its cloud shadows.
        static Mesh GridMesh(string name, int columns, int rows)
        {
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            for (int r = 0; r <= rows; r++) for (int c = 0; c <= columns; c++) vertices.Add(new Vector3(c / (float)columns - 0.5f, r / (float)rows - 0.5f, 0f));
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++) { int a = r * (columns + 1) + c, b = a + columns + 1; triangles.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1 }); }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        // ---------------------------------------------------------------- the game scene

        [MenuItem("Blocks Escape/Set Up Farm Scene")]
        public static void SetUpScene()
        {
            BuildArt();
            SetUpPipeline();
            var scene = EditorSceneManager.OpenScene(ScenePath);

            // Scenery: the pictures in place of the old props. The sign and the back button stay, with their references.
            var scenery = Object.FindAnyObjectByType<SceneryTapper>().transform;
            for (int i = scenery.childCount - 1; i >= 0; i--)
            {
                var child = scenery.GetChild(i).gameObject;
                if (child.GetComponentInChildren<LevelSign>(true) == null && child.GetComponentInChildren<WorldButton>(true) == null) Object.DestroyImmediate(child);
            }
            foreach (var (name, _, _) in Scenery)
            {
                var prop = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{Props}/{name}.prefab"), scenery);
                if (prop.TryGetComponent<ButterflyFlight>(out var flight)) Set(flight, ("circleAround", scenery.Find("BushPink")));
            }

            // Menu props: the new pictures' own size and places.
            foreach (var anchor in Object.FindObjectsByType<ScreenAnchor>(FindObjectsInactive.Include))
            {
                if (anchor == null) continue;
                var shown = anchor.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == PictureName && f.sharedMesh != null);
                if (shown == null) continue;
                string picture = shown.sharedMesh.name;
                if (picture is not ("Plank" or "ArrowLeft" or "Title" or "Sign")) continue;
                float size = Info(picture).size;
                if (picture is "Title" or "Sign") Set(anchor, ("viewportPoint", new Vector2(Info(picture).u, Info(picture).v)));
                if (anchor.name == "Back Button") Set(anchor, ("viewportPoint", new Vector2(0.5f, 0.178f)));
                if (anchor.name == "My Level") size *= 1.1f;
                if (anchor.transform.parent.name == "Main Page") size *= 1.2f;
                if (anchor.name == "Next Field")
                {
                    shown.sharedMesh = LoadMesh("ArrowRight");
                    shown.GetComponent<MeshRenderer>().sharedMaterial = Load("ArrowRight");
                    shown.transform.localRotation = Quaternion.identity;
                }
                for (var t = shown.transform.parent; t != null; t = t.parent) // the old signs stood tilted
                {
                    t.localRotation = Quaternion.identity;
                    if (t == anchor.transform) break;
                    t.localPosition = Vector3.zero; t.localScale = Vector3.one;
                }
                Set(anchor, ("size", size));
            }

            // Board: the new pieces with soft shadows.
            var board = Object.FindAnyObjectByType<Board>();
            board.Clear();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Board/Board.prefab").GetComponent<Board>();
            Set(prefab, ("wallPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(Blocks + "/Wall.prefab")), ("floorMaterial", Load("PenFloor")));
            Set(board, ("wallPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(Blocks + "/Wall.prefab")), ("floorMaterial", Load("PenFloor")));
            if (board.Surface != null) foreach (var r in board.Surface.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            var shadows = board.GetComponent<SoftShadows>();
            Set(shadows != null ? shadows : board.gameObject.AddComponent<SoftShadows>(), ("material", Load("SoftShadow")));

            if (board.Level != null) board.Initialize(); // the level shown in the scene view, in the new art

            // Camera, light and backdrop.
            var frame = Object.FindAnyObjectByType<BoardCamera>();
            Set(frame, ("pitch", Pitch), ("fieldOfView", FieldOfView), ("reserveTop", 0.265f), ("reserveBottom", 0.16f));
            var camera = frame.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0.5f, 0.72f, 0.27f); camera.allowHDR = false;
            var data = camera.GetUniversalAdditionalCameraData(); data.renderPostProcessing = false; data.renderShadows = false;
            var backdrop = camera.transform.Find("Backdrop");
            if (backdrop == null) backdrop = new GameObject("Backdrop", typeof(MeshFilter), typeof(MeshRenderer)).transform;
            backdrop.SetParent(camera.transform, false); backdrop.localPosition = Vector3.forward * 5f;
            backdrop.GetComponent<MeshFilter>().sharedMesh = LoadMesh("Backdrop");
            Plain(backdrop.GetComponent<MeshRenderer>(), Load("Backdrop"));
            foreach (var light in Object.FindObjectsByType<Light>())
            {
                light.shadows = LightShadows.None; light.cookie = null;
            }
            foreach (var name in new[] { "Ground", "Global Volume" })
            {
                var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == name);
                if (old != null) Object.DestroyImmediate(old);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("Set up the farm scene.");
        }

        // Nothing here needs shadow maps, HDR or a copy of the screen. 2x smoothing in a tile-only renderer through OpenGL ES is
        // the cheapest smooth picture on the test phone (Adreno 610): 8 ms a frame against 19 ms through Vulkan.
        static void SetUpPipeline()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            Set(pipeline, ("m_MainLightShadowsSupported", false), ("m_RenderScale", 1f), ("m_MSAA", 2), ("m_SupportsLightCookies", false), ("m_SupportsHDR", false));
            Set(AssetDatabase.LoadMainAssetAtPath("Assets/Settings/Mobile_Renderer.asset"), ("m_IntermediateTextureMode", 0), ("m_TileOnlyMode", 1));
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3, GraphicsDeviceType.Vulkan });
        }

        // ---------------------------------------------------------------- helpers

        static void Set(Object target, params (string name, object value)[] values)
        {
            var so = new SerializedObject(target);
            foreach (var (name, value) in values)
            {
                var p = so.FindProperty(name);
                if (p == null) { Debug.LogError($"{target.name} ({target.GetType().Name}) has no {name}."); continue; }
                switch (value)
                {
                    case bool b: p.boolValue = b; break;
                    case int i: p.intValue = i; break;
                    case float f: p.floatValue = f; break;
                    case Vector2 v: p.vector2Value = v; break;
                    case Vector3 v: p.vector3Value = v; break;
                    default: p.objectReferenceValue = (Object)value; break;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }

        static Material Load(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{Materials}/{name}.mat");
        static Mesh LoadMesh(string name) => AssetDatabase.LoadAssetAtPath<Mesh>($"{Meshes}/{name}.asset");

        static void Plain(MeshRenderer r, Material material)
        {
            r.sharedMaterials = new[] { material };
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        // Updated in place, so what refers to it keeps working.
        static void SaveMesh(Mesh mesh)
        {
            string path = $"{Meshes}/{mesh.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return; }
            EditorUtility.CopySerialized(mesh, existing);
            existing.UploadMeshData(false); // or the open editor keeps drawing the old shape
            EditorUtility.SetDirty(existing);
        }

        static void Import(string path, int size, TextureImporterFormat format, TextureWrapMode wrap)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var android = importer.GetPlatformTextureSettings("Android");
            if (android.overridden && android.format == format && android.maxTextureSize == size && importer.wrapMode == wrap && importer.npotScale == TextureImporterNPOTScale.None) return;
            importer.maxTextureSize = size; importer.mipmapEnabled = true; importer.npotScale = TextureImporterNPOTScale.None; importer.wrapMode = wrap;
            importer.filterMode = FilterMode.Bilinear; importer.textureCompression = TextureImporterCompression.CompressedHQ; importer.sRGBTexture = true; importer.alphaIsTransparency = false;
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = size, format = format, compressionQuality = 100 });
            importer.SaveAndReimport();
        }

        static Material Mat(string name, string shader, Texture texture)
        {
            string path = $"{Materials}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) AssetDatabase.CreateAsset(material = new Material(Shader.Find(shader)), path);
            material.shader = Shader.Find(shader);
            if (texture != null) material.SetTexture("_BaseMap", texture);
            EditorUtility.SetDirty(material);
            return material;
        }

        static GameObject Save(GameObject go, string folder)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{folder}/{go.name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        static void SetArray(SerializedProperty array, IReadOnlyList<Object> values)
        {
            array.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
