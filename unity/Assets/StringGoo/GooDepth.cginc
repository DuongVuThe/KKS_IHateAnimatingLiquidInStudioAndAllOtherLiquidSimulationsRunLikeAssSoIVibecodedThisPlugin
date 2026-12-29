// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
#ifndef STRINGGOO_DEPTH
#define STRINGGOO_DEPTH
// 0.21.0: how far away what the depth texture holds is. A mirror's camera has its near plane laid along the mirror, so
// there the depth is not the usual one of the distance alone: it is worked back through the camera's own projection.
float _GooMirror;    // 1 while a mirror's camera renders (GooSystem)

// What lies behind the mirror is not in it. KKS does not cut that off by itself in a command buffer (KK does), so it is
// done with a clip distance: below 0 is cut.
float GooCut(float4 pos)
{
    if (_GooMirror < 0.5)
        return 1;
#if defined(UNITY_REVERSED_Z)
    return pos.w - pos.z;
#else
    return pos.z;
#endif
}

float GooEye(float raw, float2 at)      // at: place on the screen, 0..1, as from ComputeScreenPos
{
    if (_GooMirror < 0.5)
        return LinearEyeDepth(raw);
#if defined(UNITY_REVERSED_Z)
    if (raw <= 0) return 1e6;
#else
    if (raw >= 1) return 1e6;
#endif
    float4x4 p = UNITY_MATRIX_P;
    float2 c = float2(at.x * 2 - 1, (at.y * 2 - 1) * _ProjectionParams.x);
    // the way through this pixel, for one unit of distance
    float2 v = float2((c.x + p[0][2]) / p[0][0], (c.y + p[1][2]) / p[1][1]);
    float t = p[2][3] / (raw - (p[2][0] * v.x + p[2][1] * v.y - p[2][2]));
    return t > 0 ? t : 1e6;
}
#endif
