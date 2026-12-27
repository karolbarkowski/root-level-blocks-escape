using System;
using UnityEngine;

namespace BlocksEscape
{
    // The level map's pictures, packed into one atlas by "Blocks Escape/Build Farm Art" (MapArtSetup).
    public sealed class MapArt : ScriptableObject
    {
        [Serializable]
        public struct Picture
        {
            public string name;
            public Rect uv;
            public Vector2 size; // in atlas pixels
            public Rect frame;   // the places and paths of the first step: where in its layout, in units from the top left
            public Vector2 front; // the middle of a place's front edge, there
            public Vector2 stand; // stones, the gate and decorations: the point on the ground, in pixels from the top left
            public float HeightPerWidth => size.y / size.x;
        }

        public Material material;
        [Tooltip("The meadow without flowers, repeating from top to bottom.")]
        public Texture2D ground;
        public Picture[] pictures = Array.Empty<Picture>();

        public Picture Find(string picture)
        {
            foreach (var p in pictures) if (p.name == picture) return p;
            Debug.LogError($"The map's atlas has no {picture}; run Blocks Escape > Build Farm Art.");
            return new Picture { name = picture, size = Vector2.one };
        }
    }
}
