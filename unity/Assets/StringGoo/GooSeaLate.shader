// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
// 0.25.0: GooSea with a Draw order of its own (see GooPuddleLate).
Shader "StringGoo/Sea Late"
{
    Properties
    {
        _PudTex ("Heights", 2D) = "black" {}
        _PudMask ("Painted shape", 2D) = "black" {}
        _PudMirror ("Mirrored scene", 2D) = "black" {}
        _SeaTab ("Beach", 2D) = "black" {}
        _SeaWash ("Wash", 2D) = "black" {}
        _SeaMap ("Foam", 2D) = "black" {}
        _SeaBody ("Foam on bodies", 2D) = "black" {}
        _SeaLace ("Lace", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        GrabPass { }

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            Cull Off
            ZWrite On
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "GooDepth.cginc"

            #define SEA
            #define PUDDLE_GRAB _GrabTexture
            #include "GooPuddle.cginc"
            ENDCG
        }
    }
}
