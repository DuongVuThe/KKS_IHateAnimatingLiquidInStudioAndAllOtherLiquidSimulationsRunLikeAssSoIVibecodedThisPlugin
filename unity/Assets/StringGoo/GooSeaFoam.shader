// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
// 0.25.0: where the sea is white: a picture over the sea's grid, made new each frame. R: how much foam, G: breaking now.
// Foam stays with the water that rests at a place, so the picture is of resting water; for each place it is looked back
// over the last seconds when a crest broke there.
Shader "StringGoo/Sea Foam"
{
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "GooSea.cginc"
            #define BACK 24
            #define MOST 9

            float4 frag(v2f_img i) : SV_Target
            {
                float2 v = i.uv * 2 - 1;
                float2 p = float2(SeaWarp(v.x, _SeaGx), SeaWarp(v.y, _SeaGz)), q = p + _SeaP.xy;
                float fine = max(SeaStep(v.x, _SeaGx), SeaStep(v.y, _SeaGz)) / 256;
                float u = 0, lean = 0, breaks = 0;
                if (_SeaS.x > 0) { float s = _SeaGz.w - p.y; u = saturate(s / _SeaS.z); float4 r = SeaShore(s); breaks = r.y; lean = r.z; }
                float back = _SeaF.y / BACK, jit = SeaHash(i.uv * 517.3);
                float2 z[MOST], turn[MOST];
                float wt[MOST];
                for (int n = 0; n < MOST; n++)
                {
                    float4 A = _SeaA[n], B = _SeaB[n];
                    float ph = dot(A.xy, q) - B.x;
                    if (_SeaS.x > 0) ph += tex2Dlod(_SeaTab, float4(u, (n + 0.5) / (SEA_N + 1.0), 0, 0)).x;
                    ph += B.y * back * jit;         // a little further back at each place: no steps
                    float s0, c0;
                    sincos(ph - lean * cos(ph), s0, c0);
                    z[n] = float2(c0, s0);
                    sincos(B.y * back, s0, c0);
                    turn[n] = float2(c0, s0);
                    wt[n] = B.w;
                }
                // crests do not break along all of their length
                float uneven = SeaNoise(q * _SeaT.y) + 0.5 * SeaNoise(q * _SeaT.y * 2.7 + 7) - 0.75;
                float over = lerp(_SeaF.x, min(_SeaF.x, 0.75), breaks) + uneven * lerp(1.1, 0.5, breaks);
                float most = 0, now = 0;
                for (int j = 0; j < BACK; j++)
                {
                    float m = 0;
                    for (int k = 0; k < MOST; k++)
                    {
                        m += wt[k] * z[k].x;
                        z[k] = float2(z[k].x * turn[k].x - z[k].y * turn[k].y, z[k].y * turn[k].x + z[k].x * turn[k].y);
                    }
                    float age = (j + jit) / BACK;
                    float f = saturate((m - over) / 0.7);
                    if (j == 0) now = f;
                    most = max(most, f * pow(1 - age, 2));
                }
                return float4(most, now, 0, 1);
            }
            ENDCG
        }
    }
}
