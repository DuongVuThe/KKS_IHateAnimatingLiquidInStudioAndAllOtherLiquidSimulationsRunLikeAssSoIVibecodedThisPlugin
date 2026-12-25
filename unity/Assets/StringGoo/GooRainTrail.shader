// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
// 0.10.1: the trail of a falling rain drop. Each is a quad whose four points sit on the drop (head) and on the end of
// its trail (tail), and (0.11.0) a short one across the drop itself, its round dot; here they are spread sideways to face the camera that draws them. Far away a trail is kept at
// least most of a pixel wide and made fainter by as much, so it stays a thin line rather than broken dots.
//   normal: the trail (head minus tail), uv: (side -1..1, 0 at the head .. 1 at the tail),
//   uv2: (half width m, strength), colour: the source's colour and see-through.
// 0.12.0: colour is the finished colour (lightened by see-through and tinted on the CPU), uv3: (brightness, scene light).
Shader "StringGoo/RainTrail"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _LightColor0;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                float2 uv3 : TEXCOORD2;
                float4 color : COLOR;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float a : TEXCOORD1;
                float3 col : TEXCOORD2;
            };

            v2f vert(appdata v)
            {
                v2f o;
                float3 p = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1)).xyz;
                float3 axis = mul((float3x3)unity_ObjectToWorld, v.normal);
                float3 toCam = _WorldSpaceCameraPos - p;
                float d = length(toCam);
                float3 side = cross(axis, toCam);
                float sl = length(side);
                // seen end-on: any way across
                side = sl > 1e-8 ? side / sl : normalize(cross(toCam, float3(0, 1, 0.01)));
                // a pixel's width at this distance (perspective; for an orthographic camera its fixed size)
                float px = unity_OrthoParams.w > 0.5 ? 2.0 * unity_OrthoParams.y / _ScreenParams.y : 2.0 * d / (abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y);
                float hw = v.uv2.x;
                float shown = max(hw, 0.75 * px);
                p += side * (v.uv.x * shown);
                o.pos = mul(UNITY_MATRIX_VP, float4(p, 1));
                o.uv = v.uv;
                o.a = v.uv2.y * (hw / max(1e-7, shown));
                // water shows as light streaks: its colour (lightened by how clear it is), lit by the sky and the sun
                float3 n = normalize(toCam);
                float3 lit = lerp(float3(1, 1, 1), ShadeSH9(float4(n, 1)) + _LightColor0.rgb * 0.45, v.uv3.y) * v.uv3.x;
                o.col = v.color.rgb * lit;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                // 0.11.0: the drop itself, a round dot (uv.y 2 at its front .. 3 at its back)
                if (i.uv.y > 1.5)
                {
                    float y = (i.uv.y - 2.5) * 2.0;
                    float d2 = i.uv.x * i.uv.x + y * y;
                    return float4(i.col * 1.15, saturate(i.a * saturate((1 - d2) * 2.5)));
                }
                float along = pow(saturate(1 - i.uv.y), 1.5);
                float across = saturate(1 - i.uv.x * i.uv.x);
                return float4(i.col, saturate(i.a * along * across));
            }
            ENDCG
        }
    }
}
