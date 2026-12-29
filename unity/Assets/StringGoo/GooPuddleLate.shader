// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
// 0.20.0: GooPuddle for a puddle with a Draw order of its own: it takes its picture of the screen itself, as what is
// drawn between queue 3000 and its own is not in the one the others share.
Shader "StringGoo/Puddle Late"
{
    Properties
    {
        _PudTex ("Heights", 2D) = "black" {}
        _PudMask ("Painted shape", 2D) = "black" {}
        _PudMirror ("Mirrored scene", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        GrabPass { }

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
            #include "GooDepth.cginc"

            #define PUDDLE_GRAB _GrabTexture
            #include "GooPuddle.cginc"
            ENDCG
        }
    }
}
