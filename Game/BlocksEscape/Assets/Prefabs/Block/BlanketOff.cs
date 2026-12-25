using UnityEngine;

namespace BlocksEscape
{
    // A sleeping block's blanket and nightcap as it wakes: tossed up and away, tumbling and shrinking to nothing.
    // Play mode only; destroys itself when done.
    [DisallowMultipleComponent]
    public sealed class BlanketOff : MonoBehaviour
    {
        const float Duration = 0.55f;

        Vector3 _start, _middle, _scale;
        Quaternion _rotation;
        float _time;

        // The blanket moves out of its block, so the block can be dragged or leave meanwhile.
        public static void Play(Transform blanket, Transform parent)
        {
            blanket.SetParent(parent, true);
            var off = blanket.gameObject.AddComponent<BlanketOff>();
            off._start = blanket.position;
            off._middle = blanket.GetComponent<MeshRenderer>().bounds.center;
            off._scale = blanket.localScale;
            off._rotation = blanket.rotation;
        }

        void Update()
        {
            _time += Time.deltaTime;
            float t = Mathf.Clamp01(_time / Duration);
            float up = 1f - (1f - t) * (1f - t), size = Mathf.Max(1f - t * t * t, 1e-3f);
            // Turned and shrunk about its middle: big blankets have their pivot in a corner.
            var turn = Quaternion.Euler(-40f * t, 0f, -25f * t);
            transform.rotation = turn * _rotation;
            transform.localScale = _scale * size;
            transform.position = _middle + turn * (_start - _middle) * size + new Vector3(0.5f * t, 1.6f * up, 0.6f * up) * GridUnits.CellSize;
            if (t >= 1f) Destroy(gameObject);
        }
    }
}
