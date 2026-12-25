// The light on blocks, gates and the fence: soft, from the upper left, worked out from the normal alone, with ambient
// occlusion baked into vertex red. Shared by Clay.shader and BlockDissolve.shader so a leaving block doesn't change colour.
#ifndef BLOCKS_ESCAPE_CLAY
#define BLOCKS_ESCAPE_CLAY
half3 ClayOcclusion(half ao) { return lerp(half3(0.36, 0.27, 0.30), half3(1, 1, 1), ao); } // occluded places go warm and dark, not grey
half3 ClayLight(half3 n)
{
    half wrap = saturate(dot(n, half3(-0.42, 0.82, 0.39)) * 0.62 + 0.38);
    return lerp(half3(0.40, 0.36, 0.50), half3(1.10, 1.04, 0.96), wrap * wrap * (3 - 2 * wrap));
}
#endif
