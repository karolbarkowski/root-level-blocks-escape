using UnityEngine;

namespace BlocksEscape
{
    // A tile in the level picker's grid: shows a level number (WorldLabel) and, once that level is solved, the solved
    // model (green top with a check) instead of the plain one. Both meshes come from scenery.py (LevelTile and
    // LevelTileDone), wired by "Blocks Escape/Build Scenery From Blender".
    [DisallowMultipleComponent]
    [RequireComponent(typeof(WorldLabel))]
    public sealed class LevelTile : MonoBehaviour
    {
        [SerializeField] Material plainMaterial;
        [SerializeField] Material solvedMaterial;

        WorldLabel _label;
        MeshRenderer _model;

        // Catalog index of the level the tile opens; -1 when unused.
        public int Level { get; private set; } = -1;

        public void Show(int level, bool solved)
        {
            if (_label == null) _label = GetComponent<WorldLabel>();
            if (_model == null) _model = transform.GetChild(0).GetComponent<MeshRenderer>();
            Level = level;
            _label.Text = (level + 1).ToString();
            var material = solved ? solvedMaterial : plainMaterial;
            if (_model != null && material != null) _model.sharedMaterial = material;
        }
    }
}
