using UnityEngine;

namespace BlocksEscape
{
    // After a peel, the rider hops from the back of the animal that left to where the block's new face belongs, growing to
    // full size on the way. It is a one-cell block of the same animal, so on landing it stands exactly where the block's
    // own head is: the block then shows its face and the rider goes. Play mode only.
    [DisallowMultipleComponent]
    public sealed class RiderHop : MonoBehaviour
    {
        const float Height = 0.9f; // of the hop, in cells

        Block _block;
        Vector3 _start, _scale;
        Quaternion _rotation;
        float _time, _delay, _duration;

        // delay lets the layer that leaves slide out from under the rider.
        public static void Play(Transform rider, Block block, BlockStatusArt art, float delay, float duration)
        {
            rider.SetParent(block.transform.parent, true);
            var hop = rider.gameObject.AddComponent<RiderHop>();
            hop._block = block;
            hop._start = rider.position;
            hop._rotation = rider.rotation;
            hop._scale = rider.localScale;
            hop._delay = delay;
            hop._duration = duration;
            block.HideFace(art);
        }

        void LateUpdate()
        {
            // Gone with the level, or already leaving through its next gate, where BlockExit owns its look.
            if (_block == null || !_block.enabled) { Destroy(gameObject); return; }
            _time += Time.deltaTime;
            float t = Mathf.Clamp01((_time - _delay) / _duration), eased = t * t * (3f - 2f * t);
            transform.position = Vector3.Lerp(_start, _block.HeadPosition, eased) + Vector3.up * (Height * GridUnits.CellSize * 4f * t * (1f - t));
            transform.rotation = Quaternion.Slerp(_rotation, _block.transform.rotation, eased);
            transform.localScale = Vector3.Lerp(_scale, _block.transform.lossyScale, eased);
            if (t < 1f) return;
            _block.ShowFace();
            Destroy(gameObject);
        }
    }
}
