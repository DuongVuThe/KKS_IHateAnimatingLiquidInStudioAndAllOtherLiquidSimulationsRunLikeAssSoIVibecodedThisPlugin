// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
// 0.7.0: puts goo made earlier this render (an image of it and its depth) into the scene at a material's render
// queue, so it is sorted with everything else instead of drawn after it all.
//   pass 0  the goo image over what is there (premultiplied)
//   pass 1  its depth where it is solid, so what is drawn later behind it stays hidden (_GooDepthOn)
Shader "StringGoo/Place"
{
    Properties
    {
        _GooImage ("Image", 2D) = "black" {}
        _GooDepthImage ("Depth", 2D) = "white" {}
    }
    SubShader
    {
        Cull Off

        CGINCLUDE
        #pragma target 4.5
        #include "UnityCG.cginc"

        sampler2D _GooImage;
        sampler2D_float _GooDepthImage;
        float4 _GooRect;
        float _GooOn, _GooDepthOn;

        struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
        struct v2f { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; };

        // the same corners and flip the composite draws with, so the image lands where it was made
        v2f vert(appdata v)
        {
            v2f o;
            float2 p = lerp(_GooRect.xy, _GooRect.zw, v.uv);
            o.pos = float4(p * 2 - 1, 0.5, 1);
            o.pos.y *= _ProjectionParams.x;
            o.screen = ComputeScreenPos(o.pos);
            // not this camera, or nothing this render: nothing drawn
            if (_GooOn < 0.5)
                o.pos = float4(2, 2, 2, 1);
            return o;
        }

        float4 frag(v2f i) : SV_Target
        {
            float4 c = tex2D(_GooImage, i.screen.xy / i.screen.w);
            if (c.a <= 0.0005)
                discard;
            return c;
        }

        float4 frag_depth(v2f i, out float depth : SV_Depth) : SV_Target
        {
            float eye = tex2D(_GooDepthImage, i.screen.xy / i.screen.w).r;
            if (_GooDepthOn < 0.5 || eye > 1e5)
                discard;
            // eye distance to the depth buffer's own value (reversed or not, _ZBufferParams knows)
            depth = (1.0 / eye - _ZBufferParams.w) / _ZBufferParams.z;
            return 0;
        }
        ENDCG

        Pass
        {
            ZWrite Off
            ZTest Always
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            ENDCG
        }

        Pass
        {
            ZWrite On
            ZTest LEqual
            ColorMask 0
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_depth
            ENDCG
        }
    }
}
