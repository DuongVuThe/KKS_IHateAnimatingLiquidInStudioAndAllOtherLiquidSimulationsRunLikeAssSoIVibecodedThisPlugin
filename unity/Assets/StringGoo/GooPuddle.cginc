// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
// The water of puddles, for GooPuddle.shader and GooPuddleLate.shader. PUDDLE_GRAB: the picture of what is under it.
sampler2D PUDDLE_GRAB;
sampler2D _PudTex;
sampler2D_float _PudMask;   // 0.20.0: a painted shape: how far inside its edge (m), how deep (0-1)
sampler2D_float _CameraDepthTexture;
sampler2D _PudMirror;       // 0.21.0: the scene mirrored in it (PuddleMirror)
float _PudMirrorOn;         // how strong that shows; below 0: this very puddle is not drawn (its mirror's camera renders)
float4 _PudDeep;     // depth (m, 0: a flat film as before), foam, the real bottom is seen, sharper crests (m)
float _PudTime;
float4 _PudSize;     // half X, half Z (m), soft edge (m), round (0.12.0: a puddle; 2: painted)
float4 _PudShape;    // 0.12.0: a rectangle's rounded corners (m), reflection, highlights, how far troughs go down (m, 0: as deep as they are)
float4 _PudH0, _PudH1, _PudH2;   // a puddle's outline: (amount, phase) of its 2nd..6th waves, its scale
float4 _PudCol;      // colour, see-through
float4 _PudPar;      // ripple height, refraction, 1/cells X, 1/cells Z
float4 _PudIdle;     // idle wave height (m)
float4 _PudW0, _PudW1, _PudW2;   // direction x z, wave number, phase now
float4 _LightColor0;

#ifdef SEA
#include "GooSea.cginc"
sampler2D _SeaMap;      // GooSeaFoam's picture
sampler2D _SeaBody;     // foam round bodies, over the ripples' patch
sampler2D _SeaLace;
sampler2D _SeaDamp;     // how wet the sand is: along the beach, up to as far as the water runs (A)
#endif

struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
struct v2f
{
    float4 pos : SV_POSITION;
    float2 uv : TEXCOORD0;
    float2 at : TEXCOORD1;        // metres across the puddle
    float3 world : TEXCOORD2;
    float4 grab : TEXCOORD3;
    float4 screen : TEXCOORD4;
    float high : TEXCOORD5;       // height here, m
#ifdef SEA
    float2 rest : TEXCOORD6;      // where this water rests, metres across
#endif
};

// the idle waves at a point: height, and its slope along X and Z
float3 Idle(float2 p)
{
    float3 r = 0;
    float4 w[3] = { _PudW0, _PudW1, _PudW2 };
    for (int k = 0; k < 3; k++)
    {
        float a = dot(p, w[k].xy) * w[k].z - w[k].w;
        r.x += sin(a);
        r.yz += cos(a) * w[k].z * w[k].xy;
    }
    return r * (_PudIdle.x / 3.0);
}

float Ripple(float2 uv) { return tex2Dlod(_PudTex, float4(uv, 0, 0)).r * _PudPar.x; }

float Hash(float2 p) { p = frac(p * float2(123.34, 345.45)); p += dot(p, p + 34.345); return frac(p.x * p.y); }
float Noise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
}

#ifdef SEA
// how far inside its edge a place is, m (as the edge in frag)
float SeaIn(float2 at)
{
    if (_PudSize.w > 1.5) return tex2Dlod(_PudMask, float4(at / (2 * _PudSize.xy) + 0.5, 0, 0)).r;
    if (_PudSize.w > 0.5)
    {
        float2 q = at / _PudSize.xy;
        float a = atan2(q.y, q.x);
        float r = _PudH2.z + _PudH0.x * cos(2 * a + _PudH0.y) + _PudH0.z * cos(3 * a + _PudH0.w)
                + _PudH1.x * cos(4 * a + _PudH1.y) + _PudH1.z * cos(5 * a + _PudH1.w) + _PudH2.x * cos(6 * a + _PudH2.y);
        return (r - length(q)) * min(_PudSize.x, _PudSize.y);
    }
    float2 e = _PudSize.xy - abs(at);
    if (_SeaS.x > 0 && at.y > 0) e.y = 1e3;     // the beach side runs out by itself
    return min(e.x, e.y);
}

float2 SeaPatch(float2 at) { return (at - _SeaO.xy) / (2 * _SeaO.zw) + 0.5; }
float SeaRipple(float2 at)
{
    float2 u = SeaPatch(at);
    return any(abs(u - 0.5) > 0.5) ? 0 : Ripple(u);
}

v2f vert(appdata v)
{
    v2f o;
    float2 g = v.uv * 2 - 1;
    float2 p = float2(SeaWarp(g.x, _SeaGx), SeaWarp(g.y, _SeaGz));
    float fine = max(SeaStep(g.x, _SeaGx), SeaStep(g.y, _SeaGz)) * _SeaT.z;
    Sea w = SeaWaves(p, fine);
    float rim = SeaRim(SeaIn(p));
    float2 at = p + w.d * rim;
    float s = _PudSize.y - at.y;
    float h = SeaTop(w.h, rim, at.x, s) + SeaRipple(at) + Idle(at).x * rim;
    float4 wp = mul(unity_ObjectToWorld, float4(at.x / _PudSize.x, 0, at.y / _PudSize.y, 1));
    wp.xyz += normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 1, 0))) * h;
    o.high = w.h * rim;
    o.world = wp.xyz;
    o.pos = mul(UNITY_MATRIX_VP, wp);
    o.uv = v.uv;
    o.at = at;
    o.rest = p;
    o.grab = ComputeGrabScreenPos(o.pos);
    o.screen = ComputeScreenPos(o.pos);
    o.screen.z = -mul(UNITY_MATRIX_V, wp).z;
    if (_PudMirrorOn < 0) o.pos = float4(2, 2, 2, 1);
    return o;
}
#else
v2f vert(appdata v)
{
    v2f o;
    float2 at = v.vertex.xz * _PudSize.xy;
    float h = Ripple(v.uv) + Idle(at).x;
    float3 local = float3(v.vertex.x, 0, v.vertex.z);
    if (_PudDeep.w > 0)
    {
        // the points move uphill: crests get narrower, troughs wider
        float2 t = _PudPar.zw;
        float2 g = float2((Ripple(v.uv + float2(t.x, 0)) - Ripple(v.uv - float2(t.x, 0))) / (4 * _PudSize.x * t.x),
                          (Ripple(v.uv + float2(0, t.y)) - Ripple(v.uv - float2(0, t.y))) / (4 * _PudSize.y * t.y));
        local.xz += clamp(g, -0.7, 0.7) * _PudDeep.w / _PudSize.xy;
    }
    float4 wp = mul(unity_ObjectToWorld, float4(local, 1));
    float3 up = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 1, 0)));
    o.high = h;
    // 0.20.0: painted water lies just over the floor: its troughs come close to that, never through it
    if (_PudShape.w > 0 && h < 0) h = -_PudShape.w * (1 - exp(h / _PudShape.w));
    wp.xyz += up * h;
    o.world = wp.xyz;
    o.pos = mul(UNITY_MATRIX_VP, wp);
    o.uv = v.uv;
    o.at = at;
    o.grab = ComputeGrabScreenPos(o.pos);
    o.screen = ComputeScreenPos(o.pos);
    o.screen.z = -mul(UNITY_MATRIX_V, wp).z;
    if (_PudMirrorOn < 0) o.pos = float4(2, 2, 2, 1);
    return o;
}
#endif

float4 frag(v2f i) : SV_Target
{
    // the edge: fades over Soft edge
    float edge, bowl;
    float2 rim = 0;     // with depth: the water curves down to the floor at its edge
    if (_PudSize.w > 1.5)
    {
        float2 m = i.at / (2 * _PudSize.xy) + 0.5, e = 0.0015 / _PudSize.xy;
        float2 q = tex2Dlod(_PudMask, float4(m, 0, 0)).rg;
        edge = saturate(q.x / max(1e-4, _PudSize.z));
        bowl = saturate(q.y);
        if (_PudDeep.x > 0)
        {
            float2 g = float2(tex2Dlod(_PudMask, float4(m + float2(e.x, 0), 0, 0)).r - tex2Dlod(_PudMask, float4(m - float2(e.x, 0), 0, 0)).r,
                              tex2Dlod(_PudMask, float4(m + float2(0, e.y), 0, 0)).r - tex2Dlod(_PudMask, float4(m - float2(0, e.y), 0, 0)).r);
            rim = -g / max(1e-5, length(g)) * 0.55 * exp(-max(0, q.x) / 0.007);
        }
    }
    else if (_PudSize.w > 0.5)
    {
        // a puddle: an oval whose radius wanders round it (all 0 and a scale of 1: the exact oval)
        float2 q = i.at / _PudSize.xy;
        float rr = length(q);
        float a = atan2(q.y, q.x);
        float r = _PudH2.z + _PudH0.x * cos(2 * a + _PudH0.y) + _PudH0.z * cos(3 * a + _PudH0.w)
                + _PudH1.x * cos(4 * a + _PudH1.y) + _PudH1.z * cos(5 * a + _PudH1.w) + _PudH2.x * cos(6 * a + _PudH2.y);
        float m = min(_PudSize.x, _PudSize.y);
        edge = saturate((r - rr) * m / max(1e-4, _PudSize.z));
        bowl = saturate(1 - rr / max(1e-3, r));
        if (_PudDeep.x > 0) rim = -normalize(q / _PudSize.xy + 1e-5) * 0.55 * exp(-max(0, r - rr) * m / 0.007);
    }
    else
    {
        // a rectangle, its corners rounded by _PudShape.x (0: sharp)
        float rc = _PudShape.x;
        float2 q = abs(i.at) - (_PudSize.xy - rc);
        float sd = length(max(q, 0)) + min(max(q.x, q.y), 0) - rc;
        edge = saturate(-sd / max(1e-4, _PudSize.z));
        bowl = saturate(-sd / min(_PudSize.x, _PudSize.y));
    }
    if (edge <= 0) discard;

    // slopes: of the ripples (texture differences) and of the idle waves
    float2 t = _PudPar.zw;
#ifdef SEA
    float2 puv = SeaPatch(i.at), across = _SeaO.zw;
    float inside = any(abs(puv - 0.5) > 0.49) ? 0 : 1;
#else
    float2 puv = i.uv, across = _PudSize.xy;
#endif
    float x1 = tex2D(_PudTex, puv + float2(t.x, 0)).r, x0 = tex2D(_PudTex, puv - float2(t.x, 0)).r;
    float z1 = tex2D(_PudTex, puv + float2(0, t.y)).r, z0 = tex2D(_PudTex, puv - float2(0, t.y)).r;
    float hx = (x1 - x0) * _PudPar.x / (4 * across.x * t.x);
    float hz = (z1 - z0) * _PudPar.x / (4 * across.y * t.y);
    float3 idle = Idle(i.at);
    float2 slope = float2(hx, hz) + idle.yz + rim;
#ifdef SEA
    slope = float2(hx, hz) * inside;
    // how much of the water one point of the screen covers: waves finer than that are only a rougher shine
    float2 fx = ddx(i.rest), fy = ddy(i.rest);
    float wide = max(length(fx), length(fy)), slim = abs(fx.x * fy.y - fx.y * fy.x) / max(1e-6, wide);
    float foot = sqrt(wide * max(slim, 0.15 * wide));
    Sea sea = SeaWaves(i.rest, foot);
    float calm = SeaRim(SeaIn(i.rest)), rough = sea.lost * calm * calm;
    slope += SeaSlope(sea) * calm;
    // the face of a wave about to break: no steeper than water stands, and a soft sheen rather than a hard spark
    float face = length(slope);
    slope /= 1 + 0.7 * max(0, face - 0.6);
    rough += 0.06 * smoothstep(0.35, 0.9, face);
    // small waves in gusts
    float gust = 0.35 + 1.3 * SeaNoise((i.rest + _SeaP.xy) * _SeaT.y * 1.7);
    float2 bend = float2(SeaNoise((i.rest + _SeaP.xy) * _SeaT.y * 5 + 11), SeaNoise((i.rest + _SeaP.xy) * _SeaT.y * 23)) * 6 - 3;
    float shallow = 1, behind = 1e3, wet = 0, sLine = 1e3;
    float4 wash = 0;
    if (_SeaS.x > 0)
    {
        sLine = _PudSize.y - i.at.y;
        wash = SeaWashAt(i.at.x);
        behind = sLine - (_SeaS.y - wash.x);
        // it dries where it lies, a little unevenly
        wet = tex2Dlod(_SeaDamp, float4(i.at.x / (2 * _SeaGx.w) + 0.5, (_SeaS.y - sLine) / max(0.01, _SeaS.y), 0, 0)).a;
        wet = saturate(wet * 1.2 - 0.2 * SeaNoise(i.at * 2.3)) * saturate(wet * 8);
        shallow = saturate((sLine - _SeaS.y) / (0.5 * (_SeaS.z - _SeaS.y)) + 0.12);
    }
    for (int sn = 0; sn < SEA_R; sn++)
    {
        float4 R = _SeaR[sn];
        float m = length(R.xy), see = saturate(3.1416 / (m * foot + 1e-5) - 1);
        float some = SeaNoise((i.rest + _SeaP.xy) * m * 0.1 + sn * 17);
        float am = R.z * gust * calm * lerp(0.3, 1, shallow) * (0.25 + 1.5 * some) * (sn > 6 ? 0.75 : 1);
        // bent by a slow unevenness and by one of its own size, or each would be a ruler's line and all of them woven cloth
        slope -= R.xy / m * (am * see * sin(dot(R.xy, i.rest + _SeaP.xy) - R.w + bend.x * (3 + sn) * 0.8 + bend.y + 9 * some));
        rough += (1 - see * see) * 0.5 * am * am;
    }
    // sand does not ripple
    if (_SeaS.x > 0) { float on = saturate(behind / 0.05); slope *= on; rough = lerp(0.02, rough, on); }
#endif

    float3 ax = normalize(mul((float3x3)unity_ObjectToWorld, float3(1, 0, 0)));
    float3 up = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 1, 0)));
    float3 az = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 0, 1)));
    float3 n = normalize(up - ax * slope.x - az * slope.y);
    float3 view = normalize(_WorldSpaceCameraPos - i.world);
    if (dot(n, view) < 0) n = -n;

    // what is under it, bent by the waves
    float2 off = slope * (_PudPar.y * 0.08);
    float way = 0;      // through the water to what is seen, m
#ifdef SEA
    // light goes steeper in water: however low one looks over a sea, its bottom is seen at 49 degrees at most
    float down = 1 / sqrt(1 - (1 - dot(up, view) * dot(up, view)) / 1.77), straight = 0;
#endif
    if (_PudDeep.x > 0)
    {
        // steep waves would tear the picture apart
        off *= 1 / (1 + 4 * length(slope));
        float slant = 1 / max(0.3, abs(dot(up, view)));
        if (_PudDeep.z > 0.5)
        {
            float2 at = i.screen.xy / i.screen.w;
            float ray = length(_WorldSpaceCameraPos - i.world) / max(1e-4, i.screen.z);
            float2 bent = off;
        #if UNITY_UV_STARTS_AT_TOP
            bent.y = _ProjectionParams.x < 0 ? bent.y : -bent.y;
        #endif
            float there = GooEye(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(at + bent, 0, 0)), at + bent);
            // that is something in front of the water: not seen through it
            if (there < i.screen.z) { off = 0; there = GooEye(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(at, 0, 0)), at); }
#ifdef SEA
            straight = max(0, there - i.screen.z) * ray;
            way = straight * min(1, down * abs(dot(up, view)) + 0.02);
#else
            way = min(max(0, there - i.screen.z) * ray, 3 * slant * max(_PudDeep.x, 0.05));
#endif
        }
        else
        {
            // a bowl, its middle Depth deep; twice as strong, as there is nothing in it to judge it by
            float b = 1 - (1 - bowl) * (1 - bowl);
#ifdef SEA
            // its painted depth, less towards the beach
            way = down * _SeaH.z * (_PudSize.w > 0.5 ? b : 1);
            if (_SeaS.x > 0) way = down * min(_SeaH.z, sLine < _SeaS.y ? 0.004 : 0.004 + 0.3 * SeaShore(sLine).w + max(0, 0.5 * i.high));
#else
            way = 2 * slant * max(0, _PudDeep.x * b * b + i.high);
#endif
        }
    }
    float2 suv = i.grab.xy / i.grab.w + off;
    float3 under = tex2D(PUDDLE_GRAB, suv).rgb;

    float3 col = _PudCol.rgb;
    float clear = _PudCol.a;
    float3 L = normalize(_WorldSpaceLightPos0.xyz);
    float lit = 0.45 + 0.55 * saturate(dot(n, L));
    float3 amb = ShadeSH9(float4(n, 1));
    // see-through: what is under it, tinted; solid: its own colour, lit
    float3 body = lerp(col * (amb + _LightColor0.rgb * lit * 0.6), under * lerp(float3(1, 1, 1), col, 0.6), clear);
    if (_PudDeep.x > 0)
    {
        // the colour the water lets through: what its colour lacks goes first (red, in water)
        float3 hue = col / max(1e-3, max(col.r, max(col.g, col.b)));
        float real = _PudDeep.z > 0.5 ? 1 : 0;     // things stand in it: they fade into the water, not into the dark
#ifdef SEA
        // by how many metres one sees through it; what is left of the light on the way there and back
        float ext = 3 / max(0.01, _SeaT.w);
        float left = exp(-way * ext * 0.7);
        float3 through = under * exp(-way * ext * (0.3 + 1.2 * (1 - hue)));
        // waves are lenses: they throw a net of light on the bottom. It lies there, and sways with them (so it loops as they do)
        float deepAt = way / down, net = saturate(deepAt * 5 - 0.1) * exp(-way * ext * 0.4) * calm * saturate(_SeaH.w);
        if (net > 0.01)
        {
            float2 flat2 = float2(dot(view, ax), dot(view, az));
            float2 bp = i.at + _SeaP.xy - flat2 * (_PudDeep.z > 0.5 ? straight : deepAt * sqrt(max(0, down * down - 1)) / max(0.05, length(flat2)));
            float2 sway = 0, sway2 = 0;
            for (int cn = 0; cn < 4; cn++)
            {
                float4 R = _SeaR[cn];
                float m = length(R.xy), ph = dot(R.xy, bp);
                sway += R.xy / (m * m) * sin(ph - R.w);
                sway2 += R.yx / (m * m) * sin(ph * 0.7 - R.w + 2);
            }
            float2 c1 = (bp + sway * 0.45) * _SeaT.y * 0.8, c2 = (bp + sway2 * 0.45) * _SeaT.y * 0.6;
            c2 = float2(0.8 * c2.x - 0.6 * c2.y, 0.6 * c2.x + 0.8 * c2.y) + 0.31;
            float g = tex2D(_SeaLace, c1).g + tex2D(_SeaLace, c2).g;
            through *= lerp(1, 0.72 + 0.62 * g * g, net);
        }
#else
        float left = exp(-way * (2.2 + real + 12 * (1 - clear)));
        float3 through = under * exp(-way * (1.0 + (22 - 12 * real) * (1 - hue)));
#endif
        // crests gather the light on the bottom, troughs spread it
        float2 cell = 2 * across * t;
        float mid = tex2D(_PudTex, puv).r;
        float bend = ((x1 + x0 - 2 * mid) / (cell.x * cell.x) + (z1 + z0 - 2 * mid) / (cell.y * cell.y)) * _PudPar.x;
        through *= clamp(1 - 0.25 * min(_PudDeep.x, 0.25) * bend, 0.6, 1.8);
        // what the water itself gives back: little of it if clear, and that darker than its colour
        float3 deep = lerp(col, hue * hue * hue * (0.17 + 0.1 * real), sqrt(clear)) * (amb + _LightColor0.rgb * lit * 0.6);
#ifdef SEA
        deep = col * (amb + _LightColor0.rgb * lit * 0.6);
        body = lerp(deep, through, left);
#else
        body = lerp(deep, through, left * lerp(0.15, 1, saturate(clear * 1.2)));
#endif
    }
    // a sky-ish reflection where it is seen from the side
    float fres = 0.02 + 0.98 * pow(1 - saturate(dot(n, view)), 5);
    float3 refl = ShadeSH9(float4(reflect(-view, n), 1)) * 1.1 + 0.08;
#ifdef SEA
    // rough water far off is no mirror: its many small slopes take the shine down
    float sg = sqrt(rough);
    fres = 0.02 + 0.98 * pow(1 - saturate(dot(n, view)), 5 * exp(-2.7 * sg)) / (1 + 22 * sg * sqrt(sg));
    // the sky is brighter low down than overhead, or a flat grey light would show no waves at all
    float3 rv = reflect(-view, n);
    refl *= lerp(0.95, 0.45, saturate(dot(rv, up)));
    refl += _LightColor0.rgb * 0.15 * pow(saturate(dot(rv, L)), 6);
    // light through the crests
    float crest = saturate(i.high / (3 * _SeaH.x + 1e-4) + 0.15);
    float through2 = crest * (0.35 + 0.65 * pow(saturate(dot(view, -normalize(L - up * dot(L, up) + 1e-4)) * 0.5 + 0.5), 2)) * saturate(length(slope) * 2.5);
    body += (col / max(1e-3, max(col.r, max(col.g, col.b)))) * (amb + _LightColor0.rgb * 0.6) * through2 * 0.12;
#endif
    float3 c = lerp(body, refl, saturate(fres * 0.7 * _PudShape.y));
    if (_PudMirrorOn > 0)
    {
        // as far aside as the wave leans, less the further away it is
        float3 lean = mul((float3x3)UNITY_MATRIX_V, dot(n, up) < 0 ? -n - up : n - up);
        float2 aside = clamp(lean.xy * abs(float2(UNITY_MATRIX_P[0][0], UNITY_MATRIX_P[1][1])) * 0.12 / max(0.3, i.screen.z), -0.15, 0.15);
        c = lerp(c, tex2Dlod(_PudMirror, float4(saturate(i.screen.xy / i.screen.w + aside), 0, 0)).rgb, saturate(_PudMirrorOn));
    }
    float3 hv = normalize(L + view);
#ifndef SEA
    if (_PudDeep.x > 0) c += _LightColor0.rgb * pow(saturate(dot(n, hv)), 40) * 0.12 * _PudShape.z;
#endif
#ifdef SEA
    {
        // the sun's glitter: wider and dimmer the rougher it is
        float pw = 1 / (1.0 / 280 + 2 * rough);
        c += _LightColor0.rgb * pow(saturate(dot(n, hv)), pw) * 2.5 * pow(pw / 280, 0.8) * (1 - 0.8 * smoothstep(0.35, 0.9, face)) * _PudShape.z;
    }
#else
    c += _LightColor0.rgb * pow(saturate(dot(n, hv)), 280) * 2.5 * _PudShape.z;
#endif
#ifndef SEA
    if (_PudDeep.y > 0 && _PudDeep.x > 0)
    {
        // foam: on what is steep or high for this depth, broken up by a slow noise
        float steep = saturate(length(slope) * 1.6 - 0.45) + saturate(i.high / (0.35 * _PudDeep.x + 0.01) - 0.35);
        float2 q = i.at * 90;
        float grain = 0.6 * Noise(q + _PudTime * 0.7) + 0.4 * Noise(q * 2.7 - _PudTime * 1.1);
        float foam = saturate((steep * 1.3 + grain - 1.0) * 2.5) * _PudDeep.y;
        c = lerp(c, (amb + _LightColor0.rgb * lit * 0.7) * lerp(float3(1, 1, 1), col, 0.25), foam);
    }
#endif
#ifdef SEA
    {
        float4 map = tex2D(_SeaMap, i.uv);
        float amount = max(map.r, map.g) * calm, fresh = saturate(map.g * 2.2 - 1.2) * calm;
        if (inside > 0)
        {
            amount = max(amount, tex2D(_SeaBody, puv).r);
            // and on the ripples bodies make, as on any puddle
            amount = max(amount, saturate(length(float2(hx, hz)) * 1.6 - 0.35) * _PudDeep.y);
        }
        if (_SeaS.x > 0)
        {
            // the wash: white where it runs up, lace behind it that thins out
            float front = exp(-max(0, behind) / 0.05) * (0.45 + 0.55 * wash.z);
            float sheet = (sLine < _SeaS.y + 0.4 ? 1 : exp(-(sLine - _SeaS.y - 0.4) / 0.5)) * 0.42 * exp(-max(0, behind) / (0.5 * _SeaS.y + 0.05));
            amount = max(amount, max(front, sheet));
        }
        float2 q = (i.rest + _SeaP.xy) * _SeaF.z;
        // pulled out along the crests' way a little, and turned against itself so its tile is not seen
        float2 q2 = float2(0.8 * q.x - 0.6 * q.y, 0.6 * q.x + 0.8 * q.y) * 0.43 + 0.37;
        float4 l1 = tex2D(_SeaLace, q), l2 = tex2D(_SeaLace, q2);
        float lace = 0.62 * l1.r + 0.38 * l2.r;
        lace = saturate((lace - 0.5) * 1.35 + 0.5);
        // far off the picture is a mere grey: the edge gets as soft as that
        float soft = lerp(0.10, 0.5, saturate(foot * _SeaF.z * 40 - 0.3));
        amount = saturate(amount);
        float above = lace - (1 - amount * 1.12);       // how thick it lies here
        float foam = saturate(above / (soft * 1.6) + amount * 0.3);
        foam = max(foam * saturate(amount * 6), fresh * 0.9);
        // a film of single bubbles where it runs out: their walls are seen, the water through them
        float film = saturate((above + 0.16) / 0.16) * saturate(amount * 5) * (0.10 + 0.55 * l1.g * l1.g);
        foam = max(foam, film);
        // it lies in clots that stand up a little: lighter towards the sun, darker away from it
        float2 toSun = float2(dot(L, ax), dot(L, az));
        toSun /= max(0.05, length(toSun));
        float2 toSun2 = float2(0.8 * toSun.x - 0.6 * toSun.y, 0.6 * toSun.x + 0.8 * toSun.y);
        float2 q3 = q2 * 7.3 + 0.19;
        float relief = (l1.r - tex2D(_SeaLace, q + toSun * 0.012).r) * 1.1 + (tex2D(_SeaLace, q3).r - tex2D(_SeaLace, q3 + toSun2 * 0.03).r) * 0.55;
        relief = clamp(relief, -0.45, 0.3) * saturate(above * 4 + 0.4);
        // white, but never past white: its own light and shade stay to be seen
        float3 sun = amb + _LightColor0.rgb * (0.25 + 0.75 * saturate(dot(n, L)));
        sun /= max(1, max(sun.r, max(sun.g, sun.b)));
        float3 white = sun * lerp(float3(1, 1, 1), col, 0.12) * saturate(0.66 + 0.10 * l1.g + 0.20 * saturate(above * 1.6) + 0.55 * relief);
        c = lerp(c, white, foam * 0.95);
        if (_SeaS.x > 0 && sLine < _SeaS.y + 0.02)
        {
            // beyond the water's front the beach is dark and shines a little
            float have = saturate(behind / 0.012);
            float3 damp = under * 0.58 + refl * fres * 0.35;
            c = lerp(damp, c, have);
            edge *= lerp(wet, 1, have);
            if (edge <= 0.002) discard;
        }
    }
#endif
    return float4(c, edge);
}
