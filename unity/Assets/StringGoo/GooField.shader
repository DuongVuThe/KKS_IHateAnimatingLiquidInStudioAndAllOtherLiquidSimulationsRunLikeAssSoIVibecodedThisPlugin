// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
// Draws the splats into the field the composite cuts.
//   pass 0  nearest goo per pixel (strings)      RFloat, min
//   pass 1  field of the strings                 ARGBHalf, add: density, density*white, density*depth, hole
//           and the same of what lies further behind the nearest goo (0.21.0): it is drawn first, so that no floor shows
//           round a drop, whose disc is wider than what is cut from it
//   pass 2  nearest goo per pixel (pools)
//   pass 3  field of the pools
Shader "StringGoo/Field"
{
    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        CGINCLUDE
        #pragma target 4.5
        #include "GooCommon.cginc"
        sampler2D_float _GooNear;
        float _GooRange, _GooDepthRef;

        float4 frag_near(v2f i) : SV_Target
        {
            float d2 = dot(i.uv, i.uv);
            // film is too thin to hide what is close behind it. A drop parts from that as far as its field reaches (0.21.0; it
            // was 0.6, and what little of it lay outside showed as a ring on the goo behind)
            if (d2 > (i.b.y > 0.5 ? 0.12 : 0.98) || i.a.w > 0 || GooVisible(i) < 0.5)
                discard;
            return i.b.x;
        }

        // f, c: the field and its colour; bf, bc: those of the goo behind. g, bg: how much of it is gone; only looked at
        // (and only then drawn into anything) when some of the goo is vanishing
        struct Out { float4 f : SV_Target0; float4 c : SV_Target1; float4 bf : SV_Target2; float4 bc : SV_Target3; float4 g : SV_Target4; float4 bg : SV_Target5; };

        Out frag_field(v2f i)
        {
            Out o;
            float d2 = dot(i.uv, i.uv);
            if (d2 >= 1)
                discard;
            float vis = GooVisible(i);
            if (vis <= 0)
                discard;
            // only goo close behind the nearest one belongs to the same drop
            float near = tex2D(_GooNear, i.screen.xy / i.screen.w).r;
            // the layers of a sheet are one mass: they are not cut off from each other
            float behind = i.b.x - near - i.a.x * 1.5 - 0.08 * i.b.y;
            float same = 1 - smoothstep(_GooRange, _GooRange * 2, behind);
            float q = 1 - d2;
            float k = q * q * vis * same;
            // all of it as soon as some is missing in front: two halves would both be too thin to be drawn
            float kb = q * q * vis * saturate((1 - same) * 4);
            if (i.a.w > 0)
            {
                o.f = float4(0, 0, 0, k * i.a.w);
                o.bf = float4(0, 0, 0, kb * i.a.w);
                o.c = o.g = o.bc = o.bg = 0;
                return o;
            }
            float w = k * i.a.z;
            o.f = float4(w, w * i.a.y, w * (i.b.x - _GooDepthRef), 0);
            o.c = i.col * w;
            o.g = saturate(-i.a.w) * w;
            float b = kb * i.a.z;
            o.bf = float4(b, b * i.a.y, b * (i.b.x - _GooDepthRef), 0);
            o.bc = i.col * b;
            o.bg = saturate(-i.a.w) * b;
            return o;
        }
        ENDCG

        Pass
        {
            BlendOp Min
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_near
            v2f vert(uint id : SV_VertexID) { return GooVert(id, 0); }
            ENDCG
        }
        Pass
        {
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_field
            v2f vert(uint id : SV_VertexID) { return GooVert(id, 0); }
            ENDCG
        }
        Pass
        {
            BlendOp Min
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_near
            v2f vert(uint id : SV_VertexID) { return GooVert(id, 1); }
            ENDCG
        }
        Pass
        {
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_field
            v2f vert(uint id : SV_VertexID) { return GooVert(id, 1); }
            ENDCG
        }
    }
}
