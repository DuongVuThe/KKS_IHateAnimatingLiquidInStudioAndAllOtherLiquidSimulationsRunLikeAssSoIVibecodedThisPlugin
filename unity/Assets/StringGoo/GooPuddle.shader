// 0.10.0: the water of a puddle or bath source. A grid over -1..1 in X and Z, scaled to the puddle's half sizes by
// its transform; the ripples come in as a height texture (metres), the idle waves are three sines worked out here.
// What is under it is bent by the waves (a grab of the screen), tinted by the source's colour, with a sky-ish
// reflection at grazing angles and the main light's highlight.
// 0.18.0: with depth its colour grows with the way the look goes through it: to what is really there (a bath), or to
// a painted bowl (a puddle on a flat floor); high waves have sharper crests, steep ones foam.
Shader "StringGoo/Puddle"
{
    Properties
    {
        _PudTex ("Heights", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        GrabPass { "_PudGrab" }

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _PudTex;
            sampler2D _PudGrab;
            sampler2D_float _CameraDepthTexture;
            float4 _PudDeep;     // depth (m, 0: a flat film as before), foam, the real bottom is seen, sharper crests (m)
            float _PudTime;
            float4 _PudSize;     // half X, half Z (m), soft edge (m), round (0.12.0: a puddle)
            float4 _PudShape;    // 0.12.0: a rectangle's rounded corners (m), reflection, highlights
            float4 _PudH0, _PudH1, _PudH2;   // a puddle's outline: (amount, phase) of its 2nd..6th waves, its scale
            float4 _PudCol;      // colour, see-through
            float4 _PudPar;      // ripple height, refraction, 1/cells X, 1/cells Z
            float4 _PudIdle;     // idle wave height (m)
            float4 _PudW0, _PudW1, _PudW2;   // direction x z, wave number, phase now
            float4 _LightColor0;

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
                wp.xyz += up * h;
                o.world = wp.xyz;
                o.pos = mul(UNITY_MATRIX_VP, wp);
                o.uv = v.uv;
                o.at = at;
                o.grab = ComputeGrabScreenPos(o.pos);
                o.screen = ComputeScreenPos(o.pos);
                o.screen.z = -mul(UNITY_MATRIX_V, wp).z;
                o.high = h;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                // the edge: fades over Soft edge
                float edge, bowl;
                float2 rim = 0;     // with depth: the water curves down to the floor at its edge
                if (_PudSize.w > 0.5)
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
                float x1 = tex2D(_PudTex, i.uv + float2(t.x, 0)).r, x0 = tex2D(_PudTex, i.uv - float2(t.x, 0)).r;
                float z1 = tex2D(_PudTex, i.uv + float2(0, t.y)).r, z0 = tex2D(_PudTex, i.uv - float2(0, t.y)).r;
                float hx = (x1 - x0) * _PudPar.x / (4 * _PudSize.x * t.x);
                float hz = (z1 - z0) * _PudPar.x / (4 * _PudSize.y * t.y);
                float3 idle = Idle(i.at);
                float2 slope = float2(hx, hz) + idle.yz + rim;

                float3 ax = normalize(mul((float3x3)unity_ObjectToWorld, float3(1, 0, 0)));
                float3 up = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 1, 0)));
                float3 az = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 0, 1)));
                float3 n = normalize(up - ax * slope.x - az * slope.y);
                float3 view = normalize(_WorldSpaceCameraPos - i.world);
                if (dot(n, view) < 0) n = -n;

                // what is under it, bent by the waves
                float2 off = slope * (_PudPar.y * 0.08);
                float way = 0;      // through the water to what is seen, m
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
                        float there = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(at + bent, 0, 0)));
                        // that is something in front of the water: not seen through it
                        if (there < i.screen.z) { off = 0; there = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(at, 0, 0))); }
                        way = min(max(0, there - i.screen.z) * ray, 3 * slant * max(_PudDeep.x, 0.05));
                    }
                    else
                    {
                        // a bowl, its middle Depth deep; twice as strong, as there is nothing in it to judge it by
                        float b = 1 - (1 - bowl) * (1 - bowl);
                        way = 2 * slant * max(0, _PudDeep.x * b * b + i.high);
                    }
                }
                float2 suv = i.grab.xy / i.grab.w + off;
                float3 under = tex2D(_PudGrab, suv).rgb;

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
                    float left = exp(-way * (2.2 + real + 12 * (1 - clear)));
                    float3 through = under * exp(-way * (1.0 + (22 - 12 * real) * (1 - hue)));
                    // crests gather the light on the bottom, troughs spread it
                    float2 cell = 2 * _PudSize.xy * t;
                    float mid = tex2D(_PudTex, i.uv).r;
                    float bend = ((x1 + x0 - 2 * mid) / (cell.x * cell.x) + (z1 + z0 - 2 * mid) / (cell.y * cell.y)) * _PudPar.x;
                    through *= clamp(1 - 0.25 * min(_PudDeep.x, 0.25) * bend, 0.6, 1.8);
                    // what the water itself gives back: little of it if clear, and that darker than its colour
                    float3 deep = lerp(col, hue * hue * hue * (0.17 + 0.1 * real), sqrt(clear)) * (amb + _LightColor0.rgb * lit * 0.6);
                    body = lerp(deep, through, left * lerp(0.15, 1, saturate(clear * 1.2)));
                }
                // a sky-ish reflection where it is seen from the side
                float fres = 0.02 + 0.98 * pow(1 - saturate(dot(n, view)), 5);
                float3 refl = ShadeSH9(float4(reflect(-view, n), 1)) * 1.1 + 0.08;
                float3 c = lerp(body, refl, saturate(fres * 0.7 * _PudShape.y));
                float3 hv = normalize(L + view);
                if (_PudDeep.x > 0) c += _LightColor0.rgb * pow(saturate(dot(n, hv)), 40) * 0.12 * _PudShape.z;
                c += _LightColor0.rgb * pow(saturate(dot(n, hv)), 280) * 2.5 * _PudShape.z;
                if (_PudDeep.y > 0 && _PudDeep.x > 0)
                {
                    // foam: on what is steep or high for this depth, broken up by a slow noise
                    float steep = saturate(length(slope) * 1.6 - 0.45) + saturate(i.high / (0.35 * _PudDeep.x + 0.01) - 0.35);
                    float2 q = i.at * 90;
                    float grain = 0.6 * Noise(q + _PudTime * 0.7) + 0.4 * Noise(q * 2.7 - _PudTime * 1.1);
                    float foam = saturate((steep * 1.3 + grain - 1.0) * 2.5) * _PudDeep.y;
                    c = lerp(c, (amb + _LightColor0.rgb * lit * 0.7) * lerp(float3(1, 1, 1), col, 0.25), foam);
                }
                return float4(c, edge);
            }
            ENDCG
        }
    }
}
