// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
// 0.10.0: the water of a puddle or bath source. A grid over -1..1 in X and Z, scaled to the puddle's half sizes by
// its transform; the ripples come in as a height texture (metres), the idle waves are three sines worked out here.
// What is under it is bent by the waves (a grab of the screen), tinted by the source's colour, with a sky-ish
// reflection at grazing angles and the main light's highlight.
// 0.18.0: with depth its colour grows with the way the look goes through it: to what is really there (a bath), or to
// a painted bowl (a puddle on a flat floor); high waves have sharper crests, steep ones foam.
// 0.20.0: a shape painted by hand comes in as a second texture (_PudSize.w = 2).
Shader "StringGoo/Puddle"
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
            #include "GooDepth.cginc"

            #define PUDDLE_GRAB _PudGrab
            #include "GooPuddle.cginc"
            ENDCG
        }
    }
}
