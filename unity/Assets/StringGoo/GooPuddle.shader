// 0.10.0: the water of a puddle or bath source. A grid over -1..1 in X and Z, scaled to the puddle's half sizes by
// its transform; the ripples come in as a height texture (metres), the idle waves are three sines worked out here.
// What is under it is bent by the waves (a grab of the screen), tinted by the source's colour, with a sky-ish
// reflection at grazing angles and the main light's highlight.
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

            v2f vert(appdata v)
            {
                v2f o;
                float2 at = v.vertex.xz * _PudSize.xy;
                float h = Ripple(v.uv) + Idle(at).x;
                float3 local = float3(v.vertex.x, 0, v.vertex.z);
                float4 wp = mul(unity_ObjectToWorld, float4(local, 1));
                float3 up = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 1, 0)));
                wp.xyz += up * h;
                o.world = wp.xyz;
                o.pos = mul(UNITY_MATRIX_VP, wp);
                o.uv = v.uv;
                o.at = at;
                o.grab = ComputeGrabScreenPos(o.pos);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                // the edge: fades over Soft edge
                float edge;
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
                }
                else
                {
                    // a rectangle, its corners rounded by _PudShape.x (0: sharp)
                    float rc = _PudShape.x;
                    float2 q = abs(i.at) - (_PudSize.xy - rc);
                    float sd = length(max(q, 0)) + min(max(q.x, q.y), 0) - rc;
                    edge = saturate(-sd / max(1e-4, _PudSize.z));
                }
                if (edge <= 0) discard;

                // slopes: of the ripples (texture differences) and of the idle waves
                float2 t = _PudPar.zw;
                float hx = (tex2D(_PudTex, i.uv + float2(t.x, 0)).r - tex2D(_PudTex, i.uv - float2(t.x, 0)).r) * _PudPar.x / (4 * _PudSize.x * t.x);
                float hz = (tex2D(_PudTex, i.uv + float2(0, t.y)).r - tex2D(_PudTex, i.uv - float2(0, t.y)).r) * _PudPar.x / (4 * _PudSize.y * t.y);
                float3 idle = Idle(i.at);
                float2 slope = float2(hx, hz) + idle.yz;

                float3 ax = normalize(mul((float3x3)unity_ObjectToWorld, float3(1, 0, 0)));
                float3 up = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 1, 0)));
                float3 az = normalize(mul((float3x3)unity_ObjectToWorld, float3(0, 0, 1)));
                float3 n = normalize(up - ax * slope.x - az * slope.y);
                float3 view = normalize(_WorldSpaceCameraPos - i.world);
                if (dot(n, view) < 0) n = -n;

                // what is under it, bent by the waves
                float2 suv = i.grab.xy / i.grab.w + slope * (_PudPar.y * 0.08);
                float3 under = tex2D(_PudGrab, suv).rgb;

                float3 col = _PudCol.rgb;
                float clear = _PudCol.a;
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float lit = 0.45 + 0.55 * saturate(dot(n, L));
                float3 amb = ShadeSH9(float4(n, 1));
                // see-through: what is under it, tinted; solid: its own colour, lit
                float3 body = lerp(col * (amb + _LightColor0.rgb * lit * 0.6), under * lerp(float3(1, 1, 1), col, 0.6), clear);
                // a sky-ish reflection where it is seen from the side
                float fres = 0.02 + 0.98 * pow(1 - saturate(dot(n, view)), 5);
                float3 refl = ShadeSH9(float4(reflect(-view, n), 1)) * 1.1 + 0.08;
                float3 c = lerp(body, refl, saturate(fres * 0.7 * _PudShape.y));
                float3 hv = normalize(L + view);
                c += _LightColor0.rgb * pow(saturate(dot(n, hv)), 280) * 2.5 * _PudShape.z;
                return float4(c, edge);
            }
            ENDCG
        }
    }
}
