// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
// Cuts the field into goo with crisp rounded edges and shades it. Premultiplied, so alpha is right for
// transparent captures. Draws only the part of the screen the goo is in (_GooRect, 0..1).
Shader "StringGoo/Composite"
{
    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

            CGINCLUDE
            #pragma target 4.5
            #include "UnityCG.cginc"

            sampler2D _GooField, _GooColour, _GooGone;
            sampler2D _GooBack, _GooBackCol, _GooBackGone;     // 0.21.0: of the goo behind the nearest one
            float _GooRange;
            float _GooHasGone, _Clarity, _Rim, _RimWidth, _Glint, _GlintSize, _Glow, _GlowWidth, _Contour, _Shine;
            float4 _GooFieldTexel;
            float4 _GooRect;
            float _GooFade, _GooMask;

            float _Iso, _EdgeSoft;
            float4 _ColHead, _ColTail, _ColShade, _ColLine, _ColSpec;
            float _AlphaHead, _AlphaTail, _Fresnel, _FresnelPow;
            float _Shade, _SpecAmount, _SpecSize, _LineWidth, _LineAlpha, _Relief, _Light, _DepthRelief, _GooDepthRef;
            float4 _LightDirView;     // towards the light, in view space
            float4 _SceneLight;       // colour the scene lights it with

            struct v2f { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; };
            static const float2 CORNER[6] = { float2(0,0), float2(1,0), float2(1,1), float2(0,0), float2(1,1), float2(0,1) };

            v2f vert(uint id : SV_VertexID)
            {
                v2f o;
                float2 p = lerp(_GooRect.xy, _GooRect.zw, CORNER[id]);
                o.pos = float4(p * 2 - 1, 0.5, 1);
                o.pos.y *= _ProjectionParams.x;      // the same flip the projection matrix has here
                o.screen = ComputeScreenPos(o.pos);  // the same lookup the field was drawn with
                return o;
            }

            // 0.21.0: beside the edge between a drop and the goo behind it, both fields are looked at: the one that is the
            // same goo as here (as far away, `_z`) counts, so what lies behind goes on under the drop without a seam
            static bool _two;
            static float _z;

            float2 Texel(float2 uv) { return (floor(uv * _GooFieldTexel.zw) + 0.5) * _GooFieldTexel.xy; }

            float4 Field(float2 uv)
            {
                // whole texels: between two, half of the goo would be in one field and half in the other
                float4 f = tex2Dlod(_GooField, float4(_two ? Texel(uv) : uv, 0, 0));
                if (!_two)
                    return f;
                uv = Texel(uv);
                float4 b = tex2Dlod(_GooBack, float4(uv, 0, 0));
                float df = f.r > 0.02 ? abs(f.b / f.r - _z) : 1e6, db = b.r > 0.02 ? abs(b.b / b.r - _z) : 1e6;
                if (min(df, db) > _GooRange)
                    return 0;
                return db < df ? b : f;
            }

            float Dens(float2 uv)
            {
                float4 f = Field(uv);
                return f.r - f.a * max(1.0, f.r);
            }

            // average distance of the goo here, in field heights (so it does not depend on resolution)
            float Depth(float2 uv, float keep)
            {
                float4 f = Field(uv);
                return f.r > 0.15 ? f.b / f.r : keep;
            }

            bool Behind(float2 uv)
            {
                float2 a = _GooFieldTexel.xy * 2.5, e = _GooFieldTexel.xy * 5;
                float m = tex2Dlod(_GooBack, float4(uv, 0, 0)).r;
                m = max(m, max(tex2Dlod(_GooBack, float4(uv + float2(a.x, 0), 0, 0)).r, tex2Dlod(_GooBack, float4(uv - float2(a.x, 0), 0, 0)).r));
                m = max(m, max(tex2Dlod(_GooBack, float4(uv + float2(0, a.y), 0, 0)).r, tex2Dlod(_GooBack, float4(uv - float2(0, a.y), 0, 0)).r));
                m = max(m, max(tex2Dlod(_GooBack, float4(uv + float2(e.x, 0), 0, 0)).r, tex2Dlod(_GooBack, float4(uv - float2(e.x, 0), 0, 0)).r));
                m = max(m, max(tex2Dlod(_GooBack, float4(uv + float2(0, e.y), 0, 0)).r, tex2Dlod(_GooBack, float4(uv - float2(0, e.y), 0, 0)).r));
                return m > 0.02;
            }

            // 0.13.0: how much of the goo here is still there (a fade burst and juice turn see-through)
            float There(float2 uv, float dens)
            {
                return _GooHasGone > 0.5 ? 1 - saturate(tex2Dlod(_GooGone, float4(uv, 0, 0)).r / max(1e-4, dens)) : 1;
            }

            float ThereOf(float2 uv, float dens, bool back)
            {
                return back ? (_GooHasGone > 0.5 ? 1 - saturate(tex2Dlod(_GooBackGone, float4(uv, 0, 0)).r / max(1e-4, dens)) : 1) : There(uv, dens);
            }

            // the faint light round clear liquid: how near the goo is, outside it
            float Halo(float2 uv)
            {
                static const float2 D[8] = { float2(1,0), float2(0.707,0.707), float2(0,1), float2(-0.707,0.707), float2(-1,0), float2(-0.707,-0.707), float2(0,-1), float2(0.707,-0.707) };
                float s = 0;
                for (int k = 0; k < 8; k++)
                {
                    for (int j = 1; j <= 3; j++)
                    {
                        float2 at = uv + D[k] * _GooFieldTexel.xy * (_GlowWidth * j / 3.0);
                        float4 q = tex2Dlod(_GooField, float4(at, 0, 0));
                        s += smoothstep(0.6 * _Iso, 1.2 * _Iso, q.r) * There(at, q.r) * (1.2 - 0.3 * j);
                    }
                }
                return saturate(s / 9.0);
            }

            // the goo here, premultiplied; eye: its distance from the camera; back: the goo behind the nearest one
            float4 Goo(v2f i, out float eye, bool back)
            {
                eye = 1e6;
                float2 uv = i.screen.xy / i.screen.w;
                float4 f = back ? tex2D(_GooBack, uv) : tex2D(_GooField, uv);
                if (back && f.r <= 0.02)
                    discard;
                _z = f.b / max(1e-4, f.r);
                _two = f.r > 0.02 && Behind(uv);
                float2 own1 = uv;
                if (_two)
                {
                    // a field coarser than the screen: a pixel between two texels, the same goo in one field there and in the
                    // other here, has half of it in each. It is what the nearer texel is
                    float4 q = back ? tex2Dlod(_GooField, float4(uv, 0, 0)) : tex2Dlod(_GooBack, float4(uv, 0, 0));
                    if (q.r > 0.02 && abs(q.b / q.r - _z) < _GooRange)
                    {
                        float2 at = Texel(uv);
                        float4 m = back ? tex2Dlod(_GooBack, float4(at, 0, 0)) : tex2Dlod(_GooField, float4(at, 0, 0));
                        if (m.r > f.r) { f = m; own1 = at; }
                    }
                }
                float d = f.r - f.a * max(1.0, f.r);
                float2 px = _GooFieldTexel.xy;

                float l = Dens(uv - float2(px.x, 0)), r = Dens(uv + float2(px.x, 0));
                float b = Dens(uv - float2(0, px.y)), t = Dens(uv + float2(0, px.y));
                float l2 = Dens(uv - float2(2.5 * px.x, 0)), r2 = Dens(uv + float2(2.5 * px.x, 0));
                float b2 = Dens(uv - float2(0, 2.5 * px.y)), t2 = Dens(uv + float2(0, 2.5 * px.y));
                float2 g1 = float2(r - l, t - b) * 0.5;
                float2 g2 = float2(r2 - l2, t2 - b2) * 0.2;
                float2 g = lerp(g1, g2, 0.6);          // per texel

                float wide = fwidth(d);
                // where one goo ends in front of another its field ends at once: not an edge of the goo itself
                if (_two) wide = min(wide, abs(g1.x) + abs(g1.y));
                float w = max(wide * 0.75, 1e-4) + _EdgeSoft * _Iso;
                float cover = smoothstep(_Iso - w, _Iso + w, d);
                float halo = 0;
                if (_Glow > 0.001 && !back)
                    halo = Halo(uv) * _Glow * 0.6 * (1 - cover) * _GooFade;
                float4 under = float4(_ColSpec.rgb * halo, halo);
                // and a thin dark line right outside the edge, over that light: pale skin shows the rest badly
                if (_Contour > 0.001 && d > 0.15 * _Iso)
                {
                    float outPx = (_Iso - d) / max(1e-4, length(g1));
                    float ct = (1 - smoothstep(0.6 * _RimWidth, 1.5 * _RimWidth, outPx)) * _Contour * 0.7 * ThereOf(uv, f.r, back) * _GooFade;
                    // inside only a trace of it: it is clear
                    ct *= lerp(1, 0.35, saturate(-outPx / (1.5 * _RimWidth)));
                    under = float4(_ColLine.rgb * ct, ct) + under * (1 - ct);
                }
                if (cover <= 0.001)
                {
                    if (under.a <= 0.002)
                        discard;
                    return float4(under.rgb * (1 - _GooMask), under.a);
                }

                // 0.17.0: a fade burst's strands say so by a white no other goo has (GooSystem, `flying`)
                float raw = f.g / max(1e-4, f.r);
                float flying = _Shine > 0.001 ? smoothstep(1.1, 1.6, raw) : 0;
                float white = lerp(saturate(raw), 0.6, flying);
                float thick = saturate((d - _Iso) / (1.35 - _Iso));
                // the shape of it: domes from the field, the pile from its depth
                float zc = f.b / max(1e-4, f.r);
                eye = zc + _GooDepthRef;
                float2 e = px * 5;
                float2 dz = float2(Depth(uv + float2(e.x, 0), zc) - Depth(uv - float2(e.x, 0), zc), Depth(uv + float2(0, e.y), zc) - Depth(uv - float2(0, e.y), zc));
                // world size of those 10 texels at this distance
                float span = 10 * px.y * 2 * (zc + _GooDepthRef) / abs(unity_CameraProjection._m11);
                float2 gz = clamp(dz / max(1e-6, span), -2.5, 2.5) * _DepthRelief;
                float2 slope = -g * _Relief + gz;
                float steep = length(slope);
                float3 n = normalize(float3(slope, 1));
                float rim = 1 - n.z;

                float dense = saturate(white * 0.75 + thick * 0.55 - 0.12);
                float alpha = lerp(_AlphaTail, _AlphaHead, smoothstep(0.1, 0.85, dense));
                alpha = saturate(alpha + _Fresnel * pow(saturate(rim), _FresnelPow) + 0.25 * thick * (1 - alpha));

                float4 own = (back ? tex2D(_GooBackCol, own1) : tex2D(_GooColour, own1)) / max(1e-4, f.r);
                alpha = lerp(1.0, alpha, saturate(own.a));
                // clear liquid: what is behind it shows nearly unchanged
                alpha *= 1 - 0.93 * _Clarity;
                float3 col = own.rgb * lerp(_ColTail.rgb, _ColHead.rgb, smoothstep(0.0, 0.8, dense));
                float3 L = normalize(_LightDirView.xyz);
                float nl = dot(n, L) * 0.5 + 0.5;
                // anime shading: one soft step, only where it faces away
                float sh = (1 - smoothstep(0.34, 0.56, nl)) * _Shade;
                sh += rim * rim * _Shade * 0.35;
                col = lerp(col, _ColShade.rgb * col, saturate(sh));
                col *= lerp(float3(1, 1, 1), _SceneLight.rgb, _Light);

                // small sharp highlight
                float3 h = normalize(L + float3(0, 0, 1));
                float sp = smoothstep(1 - _SpecSize, 1 - _SpecSize * 0.55, dot(n, h)) * smoothstep(0.02, 0.15, steep) * smoothstep(0.0, 0.25, thick);
                sp *= _SpecAmount;
                col = lerp(col, _ColSpec.rgb, saturate(sp));
                alpha = saturate(max(alpha, sp * 0.95));

                // outline, in texels of the field
                if (_LineAlpha > 0.001)
                {
                    float distPx = (d - _Iso) / max(1e-4, length(g1));
                    float ln = (1 - smoothstep(_LineWidth * 0.6, _LineWidth, distPx)) * _LineAlpha;
                    col = lerp(col, _ColLine.rgb, ln);
                    alpha = max(alpha, ln);
                }

                // clear liquid: what one sees of it is the light on it, hard-edged like drawn
                if (_Rim > 0.001)
                {
                    float inPx = (d - _Iso) / max(1e-4, length(g1));
                    float lit = 0.45 + 0.55 * smoothstep(0.35, 0.75, dot(n, L) * 0.5 + 0.5);
                    float rm = (1 - smoothstep(_RimWidth * 0.55, _RimWidth, inPx)) * _Rim * lit;
                    col = lerp(col, _ColSpec.rgb, saturate(rm));
                    alpha = max(alpha, saturate(rm));
                }
                if (_Glint > 0.001)
                {
                    float body = smoothstep(0.25, 0.5, thick) * smoothstep(0.02, 0.12, steep);
                    float3 h2 = normalize(float3(-h.xy * 1.5, h.z));
                    float gl = smoothstep(1 - _GlintSize, 1 - _GlintSize * 0.8, dot(n, h));
                    gl = max(gl, 0.55 * smoothstep(1 - _GlintSize * 0.35, 1 - _GlintSize * 0.25, dot(n, h2)));
                    gl = saturate(gl * body * _Glint);
                    col = lerp(col, _ColSpec.rgb, gl);
                    alpha = max(alpha, gl);
                }
                // 0.17.0: a hard light along the middle of a flying strand where it is thickest. Bubbles have none (GooBubble)
                if (flying > 0.001)
                {
                    float2 o = px * _RimWidth * 1.25;
                    float ridge = d - 0.25 * (Dens(uv + float2(o.x, 0)) + Dens(uv - float2(o.x, 0)) + Dens(uv + float2(0, o.y)) + Dens(uv - float2(0, o.y)));
                    float sl = smoothstep(0.05, 0.12, ridge) * smoothstep(0.12, 0.3, thick) * _Shine * flying;
                    col = lerp(col, _ColSpec.rgb, sl);
                    alpha = max(alpha, sl);
                }

                float there = ThereOf(own1, f.r, back);
                float a = saturate(alpha * cover * _GooFade * there);
                // over the halo and the dark line, which show where the edge is soft
                // in Screencap's mask: how much it covers, in black
                return float4((col * a + under.rgb * (1 - a)) * (1 - _GooMask), a + under.a * (1 - a));
            }

            float4 frag(v2f i) : SV_Target
            {
                float eye;
                return Goo(i, eye, false);
            }

            float4 frag_back(v2f i) : SV_Target
            {
                float eye;
                return Goo(i, eye, true);
            }

            // 0.7.0: how far the solid goo is, for a goo drawn at a render queue (nearest wins)
            float4 frag_depth(v2f i) : SV_Target
            {
                float eye;
                float4 c = Goo(i, eye, false);
                if (c.a < 0.5)
                    discard;
                return eye;
            }

            float4 frag_back_depth(v2f i) : SV_Target
            {
                float eye;
                float4 c = Goo(i, eye, true);
                if (c.a < 0.5)
                    discard;
                return eye;
            }
            ENDCG

        // 0: the goo, over what is there
        Pass
        {
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            ENDCG
        }

        // 1: its depth, where it is solid; RFloat, min
        Pass
        {
            BlendOp Min
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_depth
            ENDCG
        }

        // 2, 3 (0.21.0): the same of the goo behind the nearest one; drawn before 0 and 1
        Pass
        {
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_back
            ENDCG
        }
        Pass
        {
            BlendOp Min
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag_back_depth
            ENDCG
        }
    }
}
