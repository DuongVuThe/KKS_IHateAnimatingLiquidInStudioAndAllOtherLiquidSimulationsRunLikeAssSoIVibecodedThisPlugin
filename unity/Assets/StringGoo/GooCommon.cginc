// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
#ifndef STRINGGOO_COMMON
#define STRINGGOO_COMMON
#include "UnityCG.cginc"
#include "GooDepth.cginc"

// One camera-facing splat. The plugin fills the buffer; must match GooRenderer.Splat (16 floats).
struct Splat
{
    float3 pos;
    float  radius;
    float3 nrm;      // surface it lies on, 0 = free in the air
    float  flatten;  // 0 = round, 1 = pressed flat on that surface
    float  white;    // 0 = milky tail, 1 = dense head
    float  weight;   // how much field it adds
    float  hole;     // > 0: a bubble, cuts the field instead; < 0: goo that turns see-through, -1 = all gone
    float  layer;    // 0 = strings, 0.3 = film between them, 1 = pools
    float4 col;      // colour; a = how clear thin goo of it is
};

StructuredBuffer<Splat> _Splats;
sampler2D_float _CameraDepthTexture;
float _GooBias;      // how far a splat may sink into what is behind it, in world units
float _GooXray;      // 1 = draw through the scene
float _GooMin;       // smallest radius a thread may have at distance 1, so that its cut is never narrower than the field's pixels

struct v2f
{
    float4 pos : SV_POSITION;
    float2 uv : TEXCOORD0;                  // -1..1
    float4 screen : TEXCOORD1;
    nointerpolation float4 a : TEXCOORD2;   // radius, white, weight, hole
    nointerpolation float4 col : TEXCOORD4;
    float2 b : TEXCOORD3;                   // eye depth: of the centre, or along the surface it lies on; 1 = film
    float cut : SV_ClipDistance0;
};

static const float2 CORNER[6] = { float2(-1,-1), float2(1,-1), float2(1,1), float2(-1,-1), float2(1,1), float2(-1,1) };

v2f GooVert(uint id, float wantLayer)
{
    Splat s = _Splats[id / 6];
    float2 c = CORNER[id % 6];
    v2f o;
    UNITY_INITIALIZE_OUTPUT(v2f, o);
    float3 view = mul(UNITY_MATRIX_V, float4(s.pos, 1)).xyz;
    float depth = -view.z;
    // only across: along the thread it stays as it is, so the field on its middle line is the same
    float wide = s.hole > 0 ? s.radius : max(s.radius, _GooMin * depth);
    float2 off = c * wide;
    if (s.flatten < -0.001)
    {
        // a piece of a thread: long along it (nrm = its direction, -flatten = how many times)
        float2 ax = mul((float3x3)UNITY_MATRIX_V, s.nrm).xy;
        float al = length(ax);
        float2 ad = al > 1e-4 ? ax / al : float2(1, 0);
        float2 an = float2(-ad.y, ad.x);
        off = ad * (c.x * max(wide, max(1.0, -s.flatten * al) * s.radius)) + an * (c.y * wide);
    }
    if (s.flatten > 0.001)
    {
        // the disc is squeezed along the surface normal as the camera sees it
        float3 n = mul((float3x3)UNITY_MATRIX_V, s.nrm);
        float l = length(n.xy);
        if (l > 1e-4)
        {
            float2 nd = n.xy / l;
            float2 td = float2(-nd.y, nd.x);
            float face = abs(n.z) / max(1e-4, length(n));
            float k = lerp(1.0, max(0.28, face), s.flatten);
            off = td * (c.x * wide) + nd * (c.y * max(k * s.radius, min(wide, _GooMin * depth)));
        }
    }
    if (s.flatten > 0.001)
    {
        // lying on a surface, the disc leans with it
        float3 m = mul((float3x3)UNITY_MATRIX_V, s.nrm);
        float nz = m.z >= 0 ? max(m.z, 0.15) : min(m.z, -0.15);
        depth += clamp(dot(m.xy, off) / nz, -2.5 * s.radius, 2.5 * s.radius) * s.flatten;
    }
    view.xy += off;
    o.pos = mul(UNITY_MATRIX_P, float4(view, 1));
    o.cut = GooCut(o.pos);
    o.uv = c;
    o.screen = ComputeScreenPos(o.pos);
    // what was made wider lets more light through instead
    o.a = float4(s.radius, s.white * lerp(0.45, 1.0, s.radius / max(wide, 1e-5)), s.weight, s.hole);
    o.b = float2(depth, (s.layer > 0.1 && s.layer < 0.9) ? 1.0 : 0.0);
    o.col = s.col;
    if (abs(s.layer - wantLayer) > 0.5 || s.radius <= 0)
        o.pos = float4(2, 2, 2, 1);          // not in this pass: off screen
    return o;
}

// 1 in front of the scene, 0 behind it, soft over the depth of the splat itself
float GooVisible(v2f i)
{
    if (_GooXray > 0.5)
        return 1;
    float scene = GooEye(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(i.screen)), i.screen.xy / i.screen.w);
    float tol = _GooBias + 0.8 * i.a.x;
    return saturate((scene + tol - i.b.x) / max(1e-5, 0.5 * tol));
}

#endif
