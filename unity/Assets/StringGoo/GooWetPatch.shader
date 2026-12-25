// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
// 0.11.0: the wet patch a rain drop leaves on something hard: a blot lying on the surface that makes it darker and
// gives it a little shine, fading as it dries. Drawn after everything solid, before what is see-through.
// 0.12.0: two passes, so it can tint what it lies on colour by colour: the first multiplies what is there (darker,
// tinted), the second adds the shine. With white and the 0.11.0 numbers it is the same sum as 0.11.0's one pass.
//   normal: the surface's, uv: (shine, darkening), uv3: where in the atlas, uv2 + uv4.x: the source's colour,
//   colour: (Wet colour, strength now).
Shader "StringGoo/WetPatch"
{
    Properties { _MainTex ("Atlas", 2D) = "white" {} }
    CGINCLUDE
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
        float3 n : TEXCOORD1;
        float3 wp : TEXCOORD2;
        float4 col : TEXCOORD3;
        float2 look : TEXCOORD4;
        float3 src : TEXCOORD5;
    };

    v2f vert(appdata v)
    {
        v2f o;
        float3 p = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1)).xyz;
        o.pos = mul(UNITY_MATRIX_VP, float4(p, 1));
        o.wp = p;
        o.n = normalize(mul((float3x3)unity_ObjectToWorld, v.normal));
        o.uv = v.uv3;
        o.col = v.color;
        o.look = v.uv;
        o.src = float3(v.uv2.x, v.uv2.y, v.uv4.x);
        return o;
    }

    // the blot's own shading, a little (wetter in its darker parts), with a soft edge
    float Blot(v2f i) { float4 t = tex2D(_MainTex, i.uv); return smoothstep(0.1, 0.9, t.a) * i.col.a * (1.15 - 0.3 * t.r); }
    ENDCG

    SubShader
    {
        Tags { "Queue" = "Transparent-499" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        // what is there, darker (floors, items and clothes more, bare skin hardly) and tinted by Wet colour
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Blend DstColor Zero

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                float a = Blot(i);
                float3 m = lerp(float3(1, 1, 1), i.col.rgb, saturate(a)) * (1 - saturate(a * i.look.y));
                return float4(m, 1);
            }
            ENDCG
        }

        // its shine
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Blend One One

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                float a = Blot(i);
                float3 v = normalize(_WorldSpaceCameraPos - i.wp);
                float3 n = dot(i.n, v) < 0 ? -i.n : i.n;
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                float3 h = normalize(l + v);
                float spec = pow(saturate(dot(n, h)), 90.0);
                float3 sheen = (spec * _LightColor0.rgb * 0.6 + ShadeSH9(float4(reflect(-v, n), 1)) * 0.08) * i.look.x + i.src * 0.03;
                return float4(sheen * a, 0);
            }
            ENDCG
        }
    }
}
