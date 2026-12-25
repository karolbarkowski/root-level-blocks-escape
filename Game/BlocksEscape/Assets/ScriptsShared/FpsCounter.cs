#if UNITY_EDITOR || DEVELOPMENT_BUILD
using TMPro;
using UnityEngine;

namespace BlocksEscape
{
    // Frames per second in the top right corner, inside the safe area. Creates itself at startup in the editor and in
    // Development Builds; release builds don't contain it. The number is the average over the last half second.
    // Written in the world just in front of the camera: OnGUI doesn't show with the tile-only renderer.
    sealed class FpsCounter : MonoBehaviour
    {
        const float Interval = 0.5f;

        const float Distance = 4f; // in front of the camera, nearer than the backdrop

        TextMeshPro _text;
        float _elapsed;
        int _frames, _shown = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            var counter = new GameObject("FPS Counter");
            DontDestroyOnLoad(counter);
            counter.AddComponent<FpsCounter>();
        }

        void Update()
        {
            _frames++;
            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed < Interval) return;
            int fps = Mathf.RoundToInt(_frames / _elapsed);
            _frames = 0;
            _elapsed = 0f;
            var cam = Camera.main;
            if (cam == null || (fps == _shown && _text != null)) return; // nothing to redraw while the number stands still
            _shown = fps;
            float height = 2f * Distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), pixel = height / Screen.height;
            float letter = Mathf.Min(Screen.width, Screen.height) * 0.025f * pixel;
            _text = WorldText.Show(cam.transform, "FPS", $"{fps} FPS", TMP_Settings.defaultFontAsset, letter);
            if (_text == null) return;
            var safe = Screen.safeArea;
            _text.sortingOrder = 1000;
            _text.transform.localPosition = new Vector3((safe.xMax - Screen.width * 0.5f) * pixel - letter * 3.6f, (safe.yMax - Screen.height * 0.5f) * pixel - letter * 1.4f, Distance);
        }
    }
}
#endif
