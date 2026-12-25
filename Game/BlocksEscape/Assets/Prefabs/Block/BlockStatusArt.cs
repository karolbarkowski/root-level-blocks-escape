using TMPro;
using UnityEngine;

namespace BlocksEscape
{
    // Materials, models and sizes for the state markers on blocks: the blanket over a sleeping (frozen) animal with its
    // turns-to-wake number, the rider on a layered block, and the arrow on an axis-locked block. See Block.ShowStatus.
    [CreateAssetMenu(menuName = "Blocks Escape/Block Status Art")]
    public sealed class BlockStatusArt : ScriptableObject
    {
        [SerializeField] Material blanketMaterial;
        [Tooltip("Hides faces and nightcaps: for the lower layers of a stack, and for the blanket of a block without a face.")]
        [SerializeField] Material facelessMaterial;
        [SerializeField] GameObject axisArrow;
        [Tooltip("Font of the turns-to-wake number (Fonts/SupplyCenter SDF).")]
        [SerializeField] TMP_FontAsset font;
        [Tooltip("Height of the turns-to-wake number, in cells.")]
        [SerializeField, Min(0.05f)] float numberHeight = 0.66f;
        [Tooltip("The same on a one-cell block, or where the number shares its cell with an arrow.")]
        [SerializeField, Min(0.05f)] float smallNumberHeight = 0.46f;
        [Tooltip("Size of the rider, the next animal of a layered block; 1 is a one-cell block.")]
        [SerializeField, Range(0.1f, 1f)] float riderSize = 0.62f;
        [Tooltip("The same on a one-cell block, where the rider sits in the corner.")]
        [SerializeField, Range(0.1f, 1f)] float smallRiderSize = 0.44f;

        public Material BlanketMaterial => blanketMaterial;
        public Material FacelessMaterial => facelessMaterial;
        public GameObject AxisArrow => axisArrow;
        public TMP_FontAsset Font => font;
        public float NumberHeight => numberHeight;
        public float SmallNumberHeight => smallNumberHeight;
        public float RiderSize => riderSize;
        public float SmallRiderSize => smallRiderSize;
    }
}
