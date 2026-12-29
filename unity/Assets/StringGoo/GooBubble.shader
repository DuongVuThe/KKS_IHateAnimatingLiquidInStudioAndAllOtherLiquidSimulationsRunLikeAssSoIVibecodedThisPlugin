// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
// 0.14.0: the bubbles of BUBBLES: each a quad that faces the camera, shaded as a ball of clear liquid as it is drawn in
// anime: nearly empty inside, a bright line along the edge, hard highlights, a soft dark line outside. A popping one is
// only its ring, which widens and breaks into dashes and droplets.
//   vertex: the middle, uv: the corner -1..1, times (1 + how much the scene's light tints it),
//   normal: (radius m, seconds since it popped or below 0, its random number),
//   uv2: (wobble, fill), uv3: (rim, glints), uv4: (contour, its colour as 24 bits), colour: the source's, a = opacity.
// 0.15.0, Use the goo's shader: uv4.x below 0 is -1 - the number of the source, whose look is in _BbLook0.._BbLook9, and
// uv3.x how clear thin goo of it is. The ball is then one round drop of goo: its field is worked out instead of read, and
// shaded by the same lines as in GooComposite.shader (keep the two alike).
// Drawn right after the goo, or by a renderer at the source's render queue; hidden by what is in front in the depth texture.
Shader "StringGoo/Bubble"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha

            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "GooDepth.cginc"

            #define POPTIME 0.13

            sampler2D_float _CameraDepthTexture;
            float3 _LightDirView;
            float4 _SceneLight;
            float _GooXray, _GooMask;
            float4 _GooLight;                             // the scene's light as the goo's shader gets it
            #define LOOKS 100
            float4 _BbLook0[LOOKS];                       // Iso, EdgeSoft, Relief, Fresnel
            float4 _BbLook1[LOOKS];                       // AlphaHead, AlphaTail, FresnelPow, Shade
            float4 _BbLook2[LOOKS];                       // Spec, SpecSize, Light, LineWidth
            float4 _BbLook3[LOOKS];                       // LineAlpha, Clarity, Rim, RimWidth
            float4 _BbLook4[LOOKS];                       // Glint, GlintSize, Glow, GlowWidth
            float4 _BbLook5[LOOKS];                       // Head, Contour
            float4 _BbLook6[LOOKS], _BbLook7[LOOKS], _BbLook8[LOOKS], _BbLook9[LOOKS];      // Tail, ShadeCol, Line, SpecCol

            int LookOf(float contour) { return clamp((int)(-contour - 0.5), 0, LOOKS - 1); }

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
                float cut : SV_ClipDistance0;
                float2 p : TEXCOORD0;                     // in radii
                float4 screen : TEXCOORD1;
                nointerpolation float4 a : TEXCOORD2;     // eye depth of the middle, radius, a pixel in radii, how far it has popped 0..1
                nointerpolation float4 b : TEXCOORD3;     // fill, rim, glints, contour
                nointerpolation float4 c : TEXCOORD4;     // contour's colour, random number
                nointerpolation float4 col : TEXCOORD5;
                nointerpolation float2 d : TEXCOORD6;     // wobble, light
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                float r = v.normal.x;
                if (r <= 0)
                {
                    o.pos = float4(2, 2, 2, 1);
                    return o;
                }
                float3 view = mul(UNITY_MATRIX_V, float4(v.vertex.xyz, 1)).xyz;
                float depth = -view.z;
                float px = unity_OrthoParams.w > 0.5 ? 2.0 * unity_OrthoParams.y / _ScreenParams.y : 2.0 * depth / (abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y);
                // far away: never smaller than a few pixels, fainter instead
                float shown = max(r, 1.6 * px);
                float popped = v.normal.y < 0 ? 0 : saturate(v.normal.y / POPTIME);
                float2 corner = float2(v.uv.x < 0 ? -1 : 1, v.uv.y < 0 ? -1 : 1);
                float ext = (v.normal.y < 0 ? 1.15 : 1.85) + 3 * px / shown;
                if (v.uv4.x < -0.5)
                {
                    // room for the goo's dark line and its glow
                    int k = LookOf(v.uv4.x);
                    float wide = max(_BbLook4[k].z > 0.001 ? _BbLook4[k].w : 0, 1.5 * _BbLook3[k].w) * _ScreenParams.y / 960;
                    ext = max(ext, 1.35 + (wide + 3) * px / shown);
                }
                o.p = corner * ext;
                view.xy += corner * ext * shown;
                o.pos = mul(UNITY_MATRIX_P, float4(view, 1));
                o.cut = GooCut(o.pos);
                o.screen = ComputeScreenPos(o.pos);
                o.a = float4(depth, shown, px / shown, v.normal.y < 0 ? -1 : popped);
                o.b = float4(v.uv2.y, v.uv3.x, v.uv3.y, v.uv4.x);
                float k = v.uv4.y;
                o.c = float4(floor(k / 65536.0) / 255.0, floor(fmod(k, 65536.0) / 256.0) / 255.0, fmod(k, 256.0) / 255.0, v.normal.z);
                o.col = float4(v.color.rgb, v.color.a * r / shown);
                o.d = float2(v.uv2.x, abs(v.uv.x) - 1);
                return o;
            }

            void over(inout float4 c, float3 col, float a)
            {
                a = saturate(a);
                c = float4(col * a + c.rgb * (1 - a), a + c.a * (1 - a));
            }

            // a highlight that lies along the edge: `at` its way from the middle, `wide` across, `longer` half its angle's width
            float crescent(float2 p, float rho, float2 dir, float at, float wide, float narrow, float pix)
            {
                float along = dot(p / max(rho, 1e-4), dir);
                float t = saturate((along - narrow) / (1 - narrow));
                float w = wide * sqrt(t);
                return (1 - smoothstep(w - pix, w + pix, abs(rho - at))) * step(1e-4, t);
            }

            // how dense goo is `rho` radii from the middle of a round drop of it; `edge`: how far out its splat's 1 is
            float Dens(float2 p, float edge)
            {
                float q = saturate(1 - dot(p, p) * edge * edge);
                return 1.05 * q * q;
            }

            // a ball of goo, premultiplied: GooComposite.shader's Goo() over that field
            float4 GooBall(float2 p, float pix, int k, float3 colour, float clear, float fill)
            {
                float4 k0 = _BbLook0[k], k1 = _BbLook1[k], k2 = _BbLook2[k], k3 = _BbLook3[k], k4 = _BbLook4[k];
                float3 head = _BbLook5[k].rgb, tail = _BbLook6[k].rgb, shade = _BbLook7[k].rgb, lineCol = _BbLook8[k].rgb, spec = _BbLook9[k].rgb;
                float contour = _BbLook5[k].a, scale = _ScreenParams.y / 960;
                float iso = clamp(k0.x, 0.01, 1), relief = k0.z * scale, rimWidth = k3.w * scale, lineWidth = k2.w * scale;
                float edge = sqrt(1 - sqrt(iso / 1.05));
                float d = Dens(p, edge);
                float l = Dens(p - float2(pix, 0), edge), r = Dens(p + float2(pix, 0), edge);
                float b = Dens(p - float2(0, pix), edge), t = Dens(p + float2(0, pix), edge);
                float l2 = Dens(p - float2(2.5 * pix, 0), edge), r2 = Dens(p + float2(2.5 * pix, 0), edge);
                float b2 = Dens(p - float2(0, 2.5 * pix), edge), t2 = Dens(p + float2(0, 2.5 * pix), edge);
                float2 g1 = float2(r - l, t - b) * 0.5;
                float2 g2 = float2(r2 - l2, t2 - b2) * 0.2;
                float2 g = lerp(g1, g2, 0.6);

                float w = max((abs(g1.x) + abs(g1.y)) * 0.75, 1e-4) + k0.y * iso;
                float cover = smoothstep(iso - w, iso + w, d);
                float halo = 0;
                if (k4.z > 0.001)
                {
                    static const float2 D[8] = { float2(1,0), float2(0.707,0.707), float2(0,1), float2(-0.707,0.707), float2(-1,0), float2(-0.707,-0.707), float2(0,-1), float2(0.707,-0.707) };
                    float s = 0;
                    for (int m = 0; m < 8; m++)
                        for (int j = 1; j <= 3; j++)
                            s += smoothstep(0.6 * iso, 1.2 * iso, Dens(p + D[m] * pix * (k4.w * scale * j / 3.0), edge)) * (1.2 - 0.3 * j);
                    halo = saturate(s / 9.0) * k4.z * 0.6 * (1 - cover);
                }
                float4 under = float4(spec * halo, halo);
                if (contour > 0.001 && d > 0.15 * iso)
                {
                    float outPx = (iso - d) / max(1e-4, length(g1));
                    float ct = (1 - smoothstep(0.6 * rimWidth, 1.5 * rimWidth, outPx)) * contour * 0.7;
                    ct *= lerp(1, 0.35, saturate(-outPx / (1.5 * rimWidth)));
                    under = float4(lineCol * ct, ct) + under * (1 - ct);
                }
                if (cover <= 0.001)
                    return under;

                float thick = saturate((d - iso) / (1.35 - iso));
                // the slope is per pixel, so big goo is flat: a bubble keeps its round shading and highlights at any size
                float2 slope = -g * relief * max(1, 1 / (28 * scale * pix));
                float steep = length(slope);
                float3 n = normalize(float3(slope, 1));
                float rim = 1 - n.z;
                float dense = saturate(0.63 + thick * 0.55);
                float alpha = lerp(k1.y, k1.x, smoothstep(0.1, 0.85, dense));
                alpha = saturate(alpha + k0.w * pow(saturate(rim), k1.z) + 0.25 * thick * (1 - alpha));
                alpha = lerp(1.0, alpha, saturate(clear));
                alpha *= 1 - 0.93 * k3.y;
                // a bubble: the goo is its skin, which one looks through longest at the edge
                float out_ = saturate(length(p));
                alpha *= lerp(lerp(0.06, 1, out_ * out_ * out_ * sqrt(out_)), 1, fill);
                float3 col = colour * lerp(tail, head, smoothstep(0.0, 0.8, dense));
                float3 L = normalize(_LightDirView);
                float sh = (1 - smoothstep(0.34, 0.56, dot(n, L) * 0.5 + 0.5)) * k1.w;
                sh += rim * rim * k1.w * 0.35;
                col = lerp(col, shade * col, saturate(sh));
                col *= lerp(float3(1, 1, 1), _GooLight.rgb, k2.z);

                float3 h = normalize(L + float3(0, 0, 1));
                float sp = smoothstep(1 - k2.y, 1 - k2.y * 0.55, dot(n, h)) * smoothstep(0.02, 0.15, steep) * smoothstep(0.0, 0.25, thick);
                sp *= k2.x;
                col = lerp(col, spec, saturate(sp));
                alpha = saturate(max(alpha, sp * 0.95));
                float inPx = (d - iso) / max(1e-4, length(g1));
                if (k3.x > 0.001)
                {
                    float ln = (1 - smoothstep(lineWidth * 0.6, lineWidth, inPx)) * k3.x;
                    col = lerp(col, lineCol, ln);
                    alpha = max(alpha, ln);
                }
                if (k3.z > 0.001)
                {
                    float lit = 0.45 + 0.55 * smoothstep(0.35, 0.75, dot(n, L) * 0.5 + 0.5);
                    float rm = (1 - smoothstep(rimWidth * 0.55, rimWidth, inPx)) * k3.z * lit;
                    col = lerp(col, spec, saturate(rm));
                    alpha = max(alpha, saturate(rm));
                }
                if (k4.x > 0.001)
                {
                    // (the goo has none where it is flat, its middle: a ball is nowhere flat)
                    float body = smoothstep(0.25, 0.5, thick);
                    float3 h2 = normalize(float3(-h.xy * 1.5, h.z));
                    float gl = smoothstep(1 - k4.y, 1 - k4.y * 0.8, dot(n, h));
                    gl = max(gl, 0.55 * smoothstep(1 - k4.y * 0.35, 1 - k4.y * 0.25, dot(n, h2)));
                    gl = saturate(gl * body * k4.x);
                    col = lerp(col, spec, gl);
                    alpha = max(alpha, gl);
                }
                float a = saturate(alpha * cover);
                return float4(col * a + under.rgb * (1 - a), a + under.a * (1 - a));
            }

            float4 frag(v2f i) : SV_Target
            {
                float2 p = i.p;
                float pix = i.a.z;
                float seed = i.c.w * 6.2831853;
                float ang = atan2(p.y, p.x);
                // it is not quite round, and wavers
                float bent = 1 + i.d.x * sin(2 * ang + seed) + 0.4 * i.d.x * sin(3 * ang - 2 * seed);
                p /= bent;
                float rho = length(p);

                // hidden by what is in front of the ball's near side
                float bulge = sqrt(saturate(1 - rho * rho));
                float there = 1;
                if (_GooXray < 0.5)
                {
                    float scene = GooEye(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(i.screen)), i.screen.xy / i.screen.w);
                    there = saturate((scene - (i.a.x - i.a.y * bulge)) / (0.22 * i.a.y) + 0.35);
                }

                float3 white = lerp(float3(1, 1, 1), saturate(_SceneLight.rgb), 0.6 * i.d.y);
                float3 body = i.col.rgb * lerp(float3(1, 1, 1), _SceneLight.rgb, i.d.y);
                float2 L = _LightDirView.xy;
                L = normalize(L + float2(-1e-3, 2e-3));
                float4 c = 0;
                float rimW = max(0.085, 1.15 * pix);
                // a burst bubble's ring: its colour and how strong, its dark line and how strong
                float3 ringCol = lerp(body, white, 0.8), darkCol = i.c.rgb;
                float ringA = max(i.b.y, i.b.z), darkA = i.b.w * 0.5;
                bool goo = i.b.w < -0.5;
                int look = LookOf(i.b.w);
                if (goo)
                {
                    float4 k3 = _BbLook3[look];
                    ringCol = lerp(i.col.rgb * _BbLook5[look].rgb * lerp(float3(1, 1, 1), _GooLight.rgb, _BbLook2[look].z), _BbLook9[look].rgb, k3.z);
                    ringA = max(_BbLook1[look].x * (1 - 0.93 * k3.y), k3.z);
                    darkCol = _BbLook8[look].rgb;
                    darkA = max(0.5 * _BbLook5[look].a, k3.x);
                }

                if (i.a.w < 0 && goo)
                    c = GooBall(p, pix, look, i.col.rgb, i.b.y, i.b.x);
                else if (i.a.w < 0)
                {
                    float3 n = float3(p, bulge);
                    float fres = pow(saturate(1 - bulge), 1.6);
                    float inside = 1 - smoothstep(1 - pix, 1 + pix, rho);
                    // the dark line outside, soft
                    float cw = max(0.11, 1.5 * pix);
                    float line_ = (1 - smoothstep(1, 1 + cw, rho)) * smoothstep(0.82, 1.0, rho);
                    over(c, i.c.rgb, line_ * i.b.w * 0.75);
                    // the inside: hardly any of its colour in the middle, more towards the edge and away from the light
                    float away = saturate(0.5 - 0.5 * dot(n, normalize(_LightDirView)));
                    over(c, body, inside * i.b.x * (0.3 + 1.1 * fres + 0.35 * away));
                    // the bright line inside the edge, wider and brighter on the side of the light
                    float side = dot(p / max(rho, 1e-4), L);
                    float lit = 0.5 + 0.5 * smoothstep(-0.1, 0.8, side) + 0.25 * smoothstep(0.4, 1, -side);
                    float rw = rimW * (0.75 + 0.6 * lit);
                    float rim = smoothstep(1 - rw - pix, 1 - rw + pix, rho) * inside;
                    over(c, lerp(body, white, 0.8), rim * i.b.y * saturate(lit));
                    // the highlights: a hard one on the light's side, a dot beside it, a weak one opposite
                    float g = crescent(p, rho, L, 0.66, 0.15, 0.72, pix);
                    float2 spot = float2(L.x * 0.36 - L.y * 0.46, L.y * 0.36 + L.x * 0.46);
                    g = max(g, 1 - smoothstep(0.075 - pix, 0.075 + pix, length(p - spot)));
                    g = max(g, 0.5 * crescent(p, rho, -L, 0.74, 0.07, 0.8, pix));
                    over(c, white, g * i.b.z);
                }
                else
                {
                    float t = i.a.w, grow = 1 - (1 - t) * (1 - t);
                    float at = 1 + 0.55 * grow;
                    float w = max(0.5 * pix, rimW * (1 - 0.6 * t));
                    // the ring, broken into dashes of uneven length
                    float wave = 0.5 + 0.5 * cos(ang * 7 + seed * 3) * (0.75 + 0.25 * cos(ang * 2 + seed));
                    float dash = smoothstep(t * 1.15 - 0.15, t * 1.15, wave);
                    float ring = (1 - smoothstep(w, w + pix, abs(rho - at))) * dash;
                    // droplets flung off between the dashes
                    float cellAt = (ang * 7 + seed * 3) / 6.2831853;
                    float turn = (floor(cellAt) + 0.5) * 6.2831853;
                    float a0 = (turn - seed * 3) / 7;
                    float far = 1.05 + 0.6 * grow * (0.7 + 0.3 * sin(turn * 2.3 + seed));
                    float drop = 0.1 * (1 - 0.6 * t);
                    float dots = (1 - smoothstep(drop - pix, drop + pix, length(p - float2(cos(a0), sin(a0)) * far))) * smoothstep(0.1, 0.35, t);
                    float fade = 1 - t * t;
                    over(c, darkCol, (1 - smoothstep(w + pix, 2.2 * w + 2 * pix, abs(rho - at))) * dash * darkA * fade);
                    over(c, ringCol, max(ring, dots) * ringA * fade);
                }

                c *= saturate(i.col.a) * there;
                // in Screencap's mask: how much it covers, in black
                c.rgb *= 1 - _GooMask;
                return c;
            }
            ENDCG
        }
    }
}
