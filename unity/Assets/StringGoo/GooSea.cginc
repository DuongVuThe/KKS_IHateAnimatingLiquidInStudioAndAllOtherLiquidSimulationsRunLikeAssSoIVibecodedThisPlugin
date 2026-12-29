// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
#ifndef STRINGGOO_SEA
#define STRINGGOO_SEA
// 0.25.0: the ocean of a puddle: 16 waves added up, their shoaling at a beach, the wash that runs up it, and the grid
// that is fine near the camera. PuddleSea.cs works out the same surface for what falls into it and stands in it:
// change one, change the other. Everything depends on time alone, nothing is remembered.
#define SEA_N 16
#define SEA_R 10
float4 _SeaA[SEA_N];    // wave: number along X and Z, its length (1/m), height of its crest (m)
float4 _SeaB[SEA_N];    // its phase now, radians a second, how far it moves water to and fro (m), weight in what breaks
float4 _SeaR[SEA_R];    // small waves, only shaded: number along X and Z, slope, phase now
float4 _SeaP;           // the painted box's middle, X and Z (m), lift (times the waves' usual height), how far under it troughs go (m, 0: as deep as they are)
float4 _SeaH;           // usual height (standard deviation, m), waves calm down over this way to the rim (m, 0: not), depth as painted (m), small waves
float4 _SeaF;           // a crest above this breaks (in standard deviations), trails (s), lace pictures a metre, foam on bodies
float4 _SeaS;           // beach: on, wash (m), wash and shallows (m), slope (m a metre)
float4 _SeaT;           // beach: thickness of the wash (m), noise scale (1/m), size of a grid step, how far one sees through the water (m)
float4 _SeaGx, _SeaGz;  // grid: stretch, sharpness (0: even), its fine place, half size (m)
float4 _SeaO;           // the ripples' patch: middle X and Z, half sizes (m)
sampler2D_float _SeaTab;    // a row a wave: phase to add, number along Z, height times, to and fro times; last row: usual height times, breaking, lean, depth (m)
sampler2D_float _SeaWash;   // along the beach: how far up the water is, how far up it is wet (m), how hard it runs up, foam left behind (m)

float SeaWarp(float v, float4 g) { return g.y > 0 ? clamp(g.w - g.x * (sinh(g.y * (1 - g.z)) - sinh(g.y * (v - g.z))), -g.w, g.w) : g.w * v; }
float SeaStep(float v, float4 g) { return g.y > 0 ? g.x * g.y * cosh(g.y * (v - g.z)) : g.w; }

float SeaHash(float2 p) { p = frac(p * float2(123.34, 345.45)); p += dot(p, p + 34.345); return frac(p.x * p.y); }
float SeaNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(SeaHash(i), SeaHash(i + float2(1, 0)), f.x), lerp(SeaHash(i + float2(0, 1)), SeaHash(i + float2(1, 1)), f.x), f.y);
}

// the beach's own row at a place `s` m from the dry side
float4 SeaShore(float s) { return tex2Dlod(_SeaTab, float4(saturate(s / _SeaS.z), (SEA_N + 0.5) / (SEA_N + 1.0), 0, 0)); }

struct Sea
{
    float2 d;       // where the water that rests at p is now, m from there
    float h;        // height, m
    float2 g;       // slope along the resting water
    float3 j;       // how much closer together it is: along X, along Z, across
    float lost;     // slopes too fine to see here (variance)
};

// `fine`: waves shorter than about twice this are left out (m)
Sea SeaWaves(float2 p, float fine)
{
    Sea o;
    o.d = 0; o.h = 0; o.g = 0; o.j = 0; o.lost = 0;
    float2 q = p + _SeaP.xy;
    float u = 0, lean = 0;
    if (_SeaS.x > 0) { float s = _SeaGz.w - p.y; u = saturate(s / _SeaS.z); lean = SeaShore(s).z; }
    for (int n = 0; n < SEA_N; n++)
    {
        float4 A = _SeaA[n], B = _SeaB[n];
        float2 k = A.xy;
        float ph = dot(k, q) - B.x, a = A.w, b = B.z, m = A.z;
        if (_SeaS.x > 0)
        {
            float4 t = tex2Dlod(_SeaTab, float4(u, (n + 0.5) / (SEA_N + 1.0), 0, 0));
            ph += t.x; k.y = t.y; a *= t.z; b *= t.w; m = length(k);
        }
        float see = saturate(3.1416 / (m * fine + 1e-5) - 1);
        float s0, c0, s1, c1;
        sincos(ph, s0, c0);
        float by = 1 + lean * s0;
        sincos(ph - lean * c0, s1, c1);
        o.lost += (1 - see * see) * 0.5 * a * a * m * m;
        a *= see; b *= see;
        float2 e = k / m;
        o.h += a * c1;
        o.d -= e * (b * s1);
        o.g -= k * (a * by * s1);
        o.j += float3(e * e, e.x * e.y) * (b * m * by * c1);
    }
    return o;
}

// slope of the surface as it is, not as it rests
float2 SeaSlope(Sea w)
{
    float a = 1 - w.j.x, b = 1 - w.j.y, c = -w.j.z;
    float det = max(0.2, a * b - c * c);
    return float2(b * w.g.x - c * w.g.y, a * w.g.y - c * w.g.x) / det;
}

// the wash at `x` along the beach: x: m it is up, y: m up to where it is wet, z: runs up, w: foam line
float4 SeaWashAt(float x) { return tex2Dlod(_SeaWash, float4(saturate(x / (2 * _SeaGx.w) + 0.5), 0.5, 0, 0)); }

// height of the drawn surface over the item's plane. rim: 0 at a shape's rim to 1; x, s: along the beach, from its dry side
float SeaTop(float h, float rim, float x, float s)
{
    float part = 1;
    if (_SeaS.x > 0) part = SeaShore(s).x;
    float y = (h + _SeaP.z * _SeaH.x * part) * rim;
    if (_SeaP.w > 0 && y < 0) y = -_SeaP.w * (1 - exp(y / _SeaP.w));
    if (_SeaS.x > 0 && s < _SeaS.y + 0.35 * (_SeaS.z - _SeaS.y))
    {
        float behind = s - (_SeaS.y - SeaWashAt(x).x), sand = (_SeaS.y - s) * _SeaS.w;
        float film = _SeaT.x * (1 - exp(-max(0, behind) / 0.2));
        if (s < _SeaS.y) y = sand + max(0.0015, film);
        else y = max(y, (sand < 0 ? sand : 0) + film * exp(-(s - _SeaS.y) / 0.3));
    }
    return y;
}

// 0 at the rim of a round or painted shape (or of a rectangle on a floor) to 1 inside it, by the distance to its edge
float SeaRim(float d) { if (_SeaH.y <= 0) return 1; d = saturate(d / _SeaH.y); return d * d * (3 - 2 * d); }
#endif
