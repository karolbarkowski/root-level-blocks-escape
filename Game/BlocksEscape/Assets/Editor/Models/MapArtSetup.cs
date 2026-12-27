using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BlocksEscape.EditorTools
{
    // Packs the level map's pictures into one atlas with its material and MapArt: the fields and animals farm_map.py renders
    // into Farm/Pictures/Map, the places and paths farm_land.py renders there, the level tiles, and simple shapes drawn
    // here. "Build Farm Art" and "Pack Level Map" run it.
    // "Set Up Level Map" puts the map into the open game scene in place of the old level picker.
    public static class MapArtSetup
    {
        const string Pictures = "Assets/Farm/Pictures", Atlas = Pictures + "/Map_Atlas.png", ArtPath = "Assets/Prefabs/Menu/MapArt.asset";
        const int AtlasSize = 4096, Padding = 8;
        const float UnitsPerPixel = 393f / 1080f; // of farm_land.py's layout

        public static void Build(System.Action<string, int> import)
        {
            if (!Directory.Exists(Pictures + "/Map")) return;
            var textures = new List<Texture2D>();
            foreach (var path in Directory.GetFiles(Pictures + "/Map", "*.png").OrderBy(p => p)) textures.Add(Read(path, 1000));
            foreach (var tile in new[] { "Tile", "TileDone" }) textures.Add(Read($"{Pictures}/{tile}.png", 240));
            textures.Add(Shape("panel", 96, 96, p => Rounded(p, 48, 48, 46, 40), (p, d) => Mathf.Lerp(1f, 0.95f, Mathf.Clamp01((-d - 3f) / 2f))));
            textures.Add(Shape("solid", 96, 96, p => Rounded(p, 48, 48, 46, 40)));
            textures.Add(Shape("ring", 96, 96, p => { float d = Rounded(p, 48, 48, 46, 38); return Mathf.Max(d, -d - 9f); }));
            textures.Add(Shape("pin", 128, 152, p =>
            {
                var c = new Vector2(64f, 90f);
                float round = (p - c).magnitude - 58f, edge = Mathf.Abs(p.x - 64f) - Mathf.Max(0f, p.y - 4f) * 0.85f;
                return Mathf.Min(round, p.y < 62f ? Mathf.Max(edge, 4f - p.y) : round);
            }));
            float LockShape(Vector2 p)
            {
                float body = Rounded(p, 48, 36, 32, 10, 26), arch = Mathf.Abs((new Vector2(p.x, Mathf.Max(p.y, 72f)) - new Vector2(48f, 72f)).magnitude - 20f) - 5.5f;
                return Mathf.Min(body, p.y > 50f ? arch : 100f);
            }
            textures.Add(Shape("lock", 96, 112, p => LockShape(p) - 5f, null, p => LockShape(p) > -0.5f ? new Color(0.30f, 0.18f, 0.10f)
                : (p - new Vector2(48f, 36f)).magnitude < 7f ? new Color(0.45f, 0.28f, 0.12f) : new Color(1f, 0.87f, 0.52f)));

            var frames = new Dictionary<string, (Rect frame, Vector2 front)>();
            foreach (var path in Directory.GetFiles(Pictures + "/Map", "frames_*.txt"))
                foreach (var line in File.ReadAllLines(path))
                {
                    var w = line.Split(' ');
                    float N(int i) => float.Parse(w[i], System.Globalization.CultureInfo.InvariantCulture) * UnitsPerPixel;
                    if (w.Length >= 5) frames[w[0]] = (new Rect(N(1), N(2), N(3), N(4)), w.Length > 6 ? new Vector2(N(5), N(6)) : Vector2.zero);
                }

            var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var rects = atlas.PackTextures(textures.ToArray(), Padding, AtlasSize, false);
            if (Mathf.Abs(rects[0].width * atlas.width - textures[0].width) > 1f) Debug.LogError("The map's pictures don't fit their atlas at full size.");
            var full = new Texture2D(atlas.width, atlas.height, TextureFormat.RGBA32, false);
            full.SetPixels32(atlas.GetPixels32());
            File.WriteAllBytes(Atlas, full.EncodeToPNG());
            AssetDatabase.ImportAsset(Atlas);
            import(Atlas, AtlasSize);

            var art = AssetDatabase.LoadAssetAtPath<MapArt>(ArtPath);
            if (art == null) AssetDatabase.CreateAsset(art = ScriptableObject.CreateInstance<MapArt>(), ArtPath);
            const string materialPath = "Assets/Farm/Materials/Map.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null) AssetDatabase.CreateAsset(material = new Material(Shader.Find("BlocksEscape/Map")), materialPath);
            material.shader = Shader.Find("BlocksEscape/Map");
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Atlas));
            art.material = material;
            art.pictures = textures.Select((t, i) => new MapArt.Picture { name = t.name, uv = rects[i], size = new Vector2(t.width, t.height), frame = frames.GetValueOrDefault(t.name).frame, front = frames.GetValueOrDefault(t.name).front }).ToArray();
            EditorUtility.SetDirty(material); EditorUtility.SetDirty(art);
            foreach (var t in textures) Object.DestroyImmediate(t);
            Object.DestroyImmediate(atlas); Object.DestroyImmediate(full);
            AssetDatabase.SaveAssets();
            Debug.Log($"Packed {rects.Length} pictures for the level map.");
        }

        // A picture cut to what shows, halved until its longer side is at most this many pixels.
        static Texture2D Read(string path, int most)
        {
            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            source.LoadImage(File.ReadAllBytes(path));
            int w = source.width, h = source.height, x0 = w, y0 = h, x1 = 0, y1 = 0;
            var pixels = source.GetPixels();
            bool cut = !Path.GetFileName(path).StartsWith("field_"); // the fields share one frame
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (!cut || pixels[y * w + x].a > 0.03f) { x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y); }
            float scale = Mathf.Min(1f, most / (float)Mathf.Max(x1 - x0 + 1, y1 - y0 + 1));
            int rw = Mathf.RoundToInt((x1 - x0 + 1) * scale), rh = Mathf.RoundToInt((y1 - y0 + 1) * scale);
            var result = new Color[rw * rh];
            for (int y = 0; y < rh; y++)
            for (int x = 0; x < rw; x++)
            {
                // The average of the source pixels under this one, weighted by how much they show.
                int ax = x0 + (int)(x / scale), bx = Mathf.Max(ax + 1, Mathf.Min(x1 + 1, x0 + (int)((x + 1) / scale))), ay = y0 + (int)(y / scale), by = Mathf.Max(ay + 1, Mathf.Min(y1 + 1, y0 + (int)((y + 1) / scale)));
                Color sum = Color.clear; int n = 0;
                for (int sy = ay; sy < by; sy++) for (int sx = ax; sx < bx; sx++) { var c = pixels[sy * w + sx]; sum += new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a); n++; }
                result[y * rw + x] = sum.a > 0f ? new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a / n) : new Color(0.09f, 0.19f, 0.06f, 0f);
            }
            Object.DestroyImmediate(source);
            var texture = new Texture2D(rw, rh, TextureFormat.RGBA32, false) { name = Path.GetFileNameWithoutExtension(path) };
            texture.SetPixels(result); texture.Apply();
            return texture;
        }

        // Distance from a rounded square (or box) around a centre; negative inside.
        static float Rounded(Vector2 p, float cx, float cy, float half, float radius, float halfHeight = -1f)
        {
            var q = new Vector2(Mathf.Abs(p.x - cx) - half + radius, Mathf.Abs(p.y - cy) - (halfHeight < 0f ? half : halfHeight) + radius);
            return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(0f, Mathf.Max(q.x, q.y)) - radius;
        }

        static Texture2D Shape(string name, int w, int h, System.Func<Vector2, float> distance, System.Func<Vector2, float, float> shade = null, System.Func<Vector2, Color> color = null)
        {
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = name };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float d = distance(p), s = shade != null ? shade(p, d) : 1f;
                var c = color != null ? color(p) : new Color(s, s, s);
                c.a = Mathf.Clamp01(0.5f - d);
                texture.SetPixel(x, y, c);
            }
            texture.Apply();
            return texture;
        }

        [MenuItem("Blocks Escape/Set Up Level Map")]
        public static void SetUpScene()
        {
            var flow = Object.FindAnyObjectByType<GameFlow>(FindObjectsInactive.Include);
            var anchors = Object.FindObjectsByType<ScreenAnchor>(FindObjectsInactive.Include);
            ScreenAnchor Prop(params string[] names) => anchors.FirstOrDefault(a => a != null && names.Contains(a.name));
            var myLevel = Prop("My Level", "Level Range"); var previous = Prop("Previous Page", "Previous Field"); var next = Prop("Next Page", "Next Field");
            if (flow == null || myLevel == null || previous == null || next == null) { Debug.LogError("The open scene is missing the level picker's plank or arrows."); return; }
            var map = Object.FindAnyObjectByType<LevelMap>(FindObjectsInactive.Include);
            if (map == null) map = Undo.AddComponent<LevelMap>(previous.transform.parent.gameObject);
            Undo.RecordObjects(new Object[] { map, flow, myLevel, myLevel.gameObject, previous.gameObject, next.gameObject }, "Set Up Level Map");
            foreach (var old in flow.transform.root.GetComponentsInChildren<Transform>(true)) GameObjectUtility.RemoveMonoBehavioursWithMissingScript(old.gameObject); // the old picker
            if (!myLevel.TryGetComponent<WorldButton>(out var button)) button = Undo.AddComponent<WorldButton>(myLevel.gameObject); // it only showed the range
            button.enabled = true;
            myLevel.name = "My Level"; previous.name = "Previous Field"; next.name = "Next Field";
            void Set(Object target, params (string name, object value)[] values)
            {
                var so = new SerializedObject(target);
                foreach (var (name, value) in values)
                {
                    var p = so.FindProperty(name);
                    if (value is Vector2 v) p.vector2Value = v; else if (value is float f) p.floatValue = f; else if (value is bool b) p.boolValue = b; else p.objectReferenceValue = (Object)value;
                }
                so.ApplyModifiedProperties();
            }
            var plank = Prop("Settings", "Pick Level");
            float size = new SerializedObject(plank).FindProperty("size").floatValue;
            foreach (var prop in new[] { myLevel, previous, next }) Set(prop, ("keepInSafeArea", true), ("avoidBoard", false));
            Set(button, ("pressedSquash", 0.92f));
            var arrow = next.GetComponentInChildren<MeshFilter>(true);
            Undo.RecordObjects(new Object[] { arrow, arrow.GetComponent<MeshRenderer>() }, "Set Up Level Map");
            arrow.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Farm/Meshes/ArrowRight.asset");
            arrow.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Farm/Materials/ArrowRight.mat");
            PrefabUtility.RecordPrefabInstancePropertyModifications(arrow); PrefabUtility.RecordPrefabInstancePropertyModifications(arrow.GetComponent<MeshRenderer>());
            Set(myLevel, ("viewportPoint", new Vector2(0.6f, 0.04f)), ("size", size * 0.92f));
            Set(map, ("art", AssetDatabase.LoadAssetAtPath<MapArt>(ArtPath)), ("font", AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Fonts/SupplyCenter SDF.asset")),
                ("viewCamera", Object.FindAnyObjectByType<BoardCamera>().GetComponent<Camera>()), ("myLevelButton", myLevel.GetComponent<WorldButton>()),
                ("previousButton", previous.GetComponent<WorldButton>()), ("nextButton", next.GetComponent<WorldButton>()));
            Set(flow, ("map", map));
            // The old picker's section planks and tile.
            foreach (var name in new[] { "Sections Page", "Level Tile 1" })
                foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                    if (t != null && t.name == name && t.GetComponentInChildren<LevelMap>(true) == null) Undo.DestroyObjectImmediate(t.gameObject);
            EditorSceneManager.MarkSceneDirty(flow.gameObject.scene);
            Debug.Log("Set up the level map.");
        }
    }
}
