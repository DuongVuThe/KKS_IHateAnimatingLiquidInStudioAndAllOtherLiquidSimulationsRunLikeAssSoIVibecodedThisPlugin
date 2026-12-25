// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
// 0.11.0: a splash picture standing where a rain drop hit. Its four points all sit on that place; here they are spread
// into a quad whose up is the surface's normal, turned about it to face the camera that draws it, the picture's
// ground line on the place. Seen from straight above it fades out (the wet patch under it shows instead).
//   normal: the surface's normal, uv: (corner across +-(1 + see-through), corner up 0..1), uv2: (half width m, ground
//   line in the picture from its bottom), uv3: where in the atlas, colour: the source's colour and the strength.
// 0.12.0: colour is the finished colour (lightened and tinted on the CPU), uv4: (brightness, scene light), and the
//   normal's length is the splash's height (times half its width).
Shader "StringGoo/RainSplash"
{
    Properties { _MainTex ("Atlas", 2D) = "white" {} }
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

            sampler2D _MainTex;
            float4 _LightColor0;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                float2 uv3 : TEXCOORD2;
                float2 uv4 : TEXCOORD3;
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
                float3 upl = mul((float3x3)unity_ObjectToWorld, v.normal);
                float tall = max(1e-4, length(upl));
                float3 up = upl / tall;
                float3 toCam = _WorldSpaceCameraPos - p;
                float d = max(1e-5, length(toCam));
                float3 view = toCam / d;
                float3 side = cross(up, view);
                float sl = length(side);
                side = sl > 1e-5 ? side / sl : normalize(cross(up, float3(0.01, 0.0, 1.0)));
                float hw = v.uv2.x, g = v.uv2.y;
                float sx = v.uv.x < 0 ? -1.0 : 1.0;
                // the picture is twice as wide as high: its height is the half width (times Splash height)
                float hh = hw * tall;
                p += side * (sx * hw) + up * ((v.uv.y - g) * hh);
                // what of it lies under the ground line would sink into the surface: it is brought that much nearer the camera
                p += view * (g * hh + 0.002);
                o.pos = mul(UNITY_MATRIX_VP, float4(p, 1));
                o.uv = v.uv3;
                float facing = abs(dot(up, view));
                float px = unity_OrthoParams.w > 0.5 ? 2.0 * unity_OrthoParams.y / _ScreenParams.y : 2.0 * d / (abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y);
                // smaller than a few pixels: fainter, not flickering
                o.a = v.color.a * (1 - smoothstep(0.8, 0.97, facing)) * saturate(hw / (3.0 * px));
                float3 lit = lerp(float3(1, 1, 1), ShadeSH9(float4(view, 1)) + _LightColor0.rgb * 0.45, v.uv4.y) * v.uv4.x;
                o.col = v.color.rgb * lit;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                return float4(i.col, saturate(tex2D(_MainTex, i.uv).a * i.a));
            }
            ENDCG
        }
    }
}
