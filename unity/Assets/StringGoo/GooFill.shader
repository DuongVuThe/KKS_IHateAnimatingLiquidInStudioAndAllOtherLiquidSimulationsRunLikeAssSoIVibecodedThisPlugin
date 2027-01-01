// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
// 0.23.0: goo pumped into a flat shape (FILL). Everything of it is in the shape's own plane, so it looks the same to
// every camera.
//   pass 0  the blobs, into a texture of that plane: density, -, density * gone     (add)
//   pass 1  how far outside the wall a place is: 0 well inside, 0.5 on the wall, 1 outside     (max, alpha only)
//   pass 2  the plane in the scene: the field cut into goo, shaded with the lines of GooComposite.shader
//           (keep the two alike)
// 0.24.0, a shape with depth, half a balloon open to the front:
//   pass 3  the blobs into two textures of that plane: how thick goo lies on the wall, goo in the air, density * gone;
//           and tone, when it came in, their weight, tone in the air
//   pass 4  the plane in the scene, shaded in tones with folds
// 1.0.4, a balloon's skin (BALLOON SKIN), on a piece of its own that knows how the skin bulges:
//   pass 5  what is behind takes on its colour, as behind coloured film     (multiply)
//   pass 6  its own colour, denser towards the outline, and the light on it
//   pass 7  whirls in the goo, into a texture of the shape's plane: tone of their arms, how much of it is to be seen     (add)
Shader "StringGoo/Fill"
{
    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        CGINCLUDE
        #pragma target 4.5
        #include "UnityCG.cginc"
        #include "GooDepth.cginc"

        struct flat_in { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
        struct flat_out { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 a : TEXCOORD1; };

        flat_out vert_flat(flat_in v)
        {
            flat_out o;
            o.pos = float4(v.vertex.xy, 0.5, 1);
#if UNITY_UV_STARTS_AT_TOP
            o.pos.y = -o.pos.y;
#endif
            o.uv = v.uv;
            o.a = v.uv2;
            return o;
        }

        float4 frag_blob(flat_out i) : SV_Target
        {
            float q = 1 - dot(i.uv, i.uv);
            if (q <= 0)
                discard;
            q *= q * i.a.x;
            return float4(q, 0, q * i.a.y, 0);
        }

        float4 frag_wall(flat_out i) : SV_Target { return float4(0, 0, 0, i.a.x); }

        // ---------------------------------------------------------------- in the scene

        sampler2D _FillTex;
        float4 _FillTexel;                 // 1/w, 1/h, w, h
        float4 _FillX, _FillY, _FillOwn;   // the plane's axes in the world; the source's colour, a = how see-through
        float _FillWall;                   // texels from the wall to where its value is 0 or 1
        float _FillOver, _FillBias;
        sampler2D_float _CameraDepthTexture;
        float _GooFade, _GooMask;
        float _Clarity, _Rim, _RimWidth, _Glint, _GlintSize, _Glow, _GlowWidth, _Contour;
        float _Iso, _EdgeSoft;
        float4 _ColHead, _ColTail, _ColShade, _ColLine, _ColSpec;
        float _AlphaHead, _AlphaTail, _Fresnel, _FresnelPow;
        float _Shade, _SpecAmount, _SpecSize, _LineWidth, _LineAlpha, _Relief, _Light;
        float4 _LightDirView, _SceneLight;

        struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 screen : TEXCOORD1; float eye : TEXCOORD2; float cut : SV_ClipDistance0; };

        v2f vert(flat_in v)
        {
            v2f o;
            float3 view = mul(UNITY_MATRIX_V, mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1))).xyz;
            o.pos = mul(UNITY_MATRIX_P, float4(view, 1));
            o.cut = GooCut(o.pos);
            o.uv = v.uv;
            o.screen = ComputeScreenPos(o.pos);
            o.eye = -view.z;
            return o;
        }

        float Dens(float2 uv) { return min(tex2Dlod(_FillTex, float4(uv, 0, 0)).r, 1.3); }
        float Wide(float2 uv, float lod) { return min(tex2Dlod(_FillTex, float4(uv, 0, lod)).r, 1.3); }

        float Halo(float2 uv, float wide)
        {
            static const float2 D[8] = { float2(1,0), float2(0.707,0.707), float2(0,1), float2(-0.707,0.707), float2(-1,0), float2(-0.707,-0.707), float2(0,-1), float2(0.707,-0.707) };
            float s = 0;
            for (int k = 0; k < 8; k++)
                for (int j = 1; j <= 3; j++)
                {
                    float4 q = tex2Dlod(_FillTex, float4(uv + D[k] * _FillTexel.xy * (wide * j / 3.0), 0, 0));
                    s += smoothstep(0.6 * _Iso, 1.2 * _Iso, q.r) * (1 - saturate(q.b / max(1e-4, q.r))) * (q.a < 0.5 ? 1 : 0) * (1.2 - 0.3 * j);
                }
            return saturate(s / 9.0);
        }

        float4 frag(v2f i) : SV_Target
        {
            float2 uv = i.uv, px = _FillTexel.xy;
            // texels in one pixel of a picture 960 high: widths and slopes are in those, as the goo's are
            float tpp = max(1e-3, 0.5 * (length(ddx(uv * _FillTexel.zw)) + length(ddy(uv * _FillTexel.zw)))) * _ScreenParams.y / 960;
            float4 f = tex2D(_FillTex, uv);
            float wallAt = f.a, wallW = clamp(fwidth(wallAt), 1e-4, 0.2);
            float vis = 1;
            if (_FillOver < 0.5)
            {
                float2 at = i.screen.xy / i.screen.w;
                float scene = GooEye(tex2Dlod(_CameraDepthTexture, float4(at, 0, 0)).r, at);
                vis = saturate((scene + _FillBias - i.eye) / max(1e-5, 0.5 * _FillBias));
                if (vis <= 0)
                    discard;
            }
            float d = min(f.r, 1.3);
            float l = Dens(uv - float2(px.x, 0)), r = Dens(uv + float2(px.x, 0));
            float b = Dens(uv - float2(0, px.y)), t = Dens(uv + float2(0, px.y));
            float l2 = Dens(uv - float2(2.5 * px.x, 0)), r2 = Dens(uv + float2(2.5 * px.x, 0));
            float b2 = Dens(uv - float2(0, 2.5 * px.y)), t2 = Dens(uv + float2(0, 2.5 * px.y));
            float2 g1 = float2(r - l, t - b) * 0.5;
            float2 g = lerp(g1, float2(r2 - l2, t2 - b2) * 0.2, 0.6);

            float w = max(fwidth(f.r) * 0.75, 1e-4) + _EdgeSoft * _Iso;
            float cut = 1 - smoothstep(0.5 - wallW, 0.5 + wallW, wallAt);
            float cover = smoothstep(_Iso - w, _Iso + w, f.r) * cut;
            // how far from the nearest edge, goo's or wall's
            float inTx = min((f.r - _Iso) / max(1e-4, length(g1)), wallAt > 0.001 ? (0.5 - wallAt) * 2 * _FillWall : 1e4);
            float inPx = inTx / tpp;

            float there = 1 - saturate(f.b / max(1e-4, f.r)), fade = _GooFade * vis;
            float halo = 0;
            if (_Glow > 0.001)
                halo = Halo(uv, _GlowWidth * tpp) * _Glow * 0.6 * (1 - cover) * fade;
            float4 under = float4(_ColSpec.rgb * halo, halo);
            if (_Contour > 0.001 && f.r > 0.15 * _Iso)
            {
                float ct = (1 - smoothstep(0.6 * _RimWidth, 1.5 * _RimWidth, -inPx)) * _Contour * 0.7 * there * fade;
                ct *= lerp(1, 0.35, saturate(inPx / (1.5 * _RimWidth)));
                under = float4(_ColLine.rgb * ct, ct) + under * (1 - ct);
            }
            if (cover <= 0.001)
            {
                if (under.a <= 0.002)
                    discard;
                return float4(under.rgb * (1 - _GooMask), under.a);
            }

            float thick = saturate((d - _Iso) / (1.35 - _Iso));
            float white = 0.55 + 0.4 * thick;
            // big soft domes: a pool swells towards its middle, a sheet over its width
            float2 e3 = px * 8, e4 = px * 20;
            float2 soft = float2(Wide(uv + float2(e3.x, 0), 3) - Wide(uv - float2(e3.x, 0), 3), Wide(uv + float2(0, e3.y), 3) - Wide(uv - float2(0, e3.y), 3)) * 0.55;
            soft += float2(Wide(uv + float2(e4.x, 0), 4.3) - Wide(uv - float2(e4.x, 0), 4.3), Wide(uv + float2(0, e4.y), 4.3) - Wide(uv - float2(0, e4.y), 4.3)) * 0.5;
            // deep inside, the blobs' own unevenness is not to be seen: only the domes
            float deep = smoothstep(0.75, 1.1, f.r);
            float2 sp2 = -g * tpp * _Relief * 0.6 * (1 - 0.9 * deep) - soft * (2.1 + 0.9 * deep);
            // the plane's axes as the camera sees them: the light is in its space
            float3 ax = mul((float3x3)UNITY_MATRIX_V, _FillX.xyz), ay = mul((float3x3)UNITY_MATRIX_V, _FillY.xyz);
            float2 slope = sp2.x * ax.xy + sp2.y * ay.xy;
            float steep = length(slope);
            float3 n = normalize(float3(slope, 1));
            float rim = 1 - n.z;

            float dense = saturate(white * 0.75 + thick * 0.55 - 0.12);
            float alpha = lerp(_AlphaTail, _AlphaHead, smoothstep(0.1, 0.85, dense));
            alpha = saturate(alpha + _Fresnel * pow(saturate(rim), _FresnelPow) + 0.25 * thick * (1 - alpha));
            alpha = lerp(1.0, alpha, saturate(_FillOwn.a));
            alpha *= 1 - 0.93 * _Clarity;
            float3 col = _FillOwn.rgb * lerp(_ColTail.rgb, _ColHead.rgb, smoothstep(0.0, 0.8, dense));
            float3 L = normalize(_LightDirView.xyz);
            float nl = dot(n, L) * 0.5 + 0.5;
            float sh = (1 - smoothstep(0.34, 0.56, nl)) * _Shade;
            sh += rim * rim * _Shade * 0.35;
            col = lerp(col, _ColShade.rgb * col, saturate(sh));
            col *= lerp(float3(1, 1, 1), _SceneLight.rgb, _Light);

            float3 h = normalize(L + float3(0, 0, 1));
            float sp = smoothstep(1 - _SpecSize, 1 - _SpecSize * 0.55, dot(n, h)) * smoothstep(0.02, 0.15, steep) * smoothstep(0.0, 0.25, thick);
            sp *= _SpecAmount;
            col = lerp(col, _ColSpec.rgb, saturate(sp));
            alpha = saturate(max(alpha, sp * 0.95));

            if (_LineAlpha > 0.001)
            {
                float ln = (1 - smoothstep(_LineWidth * 0.6, _LineWidth, inPx)) * _LineAlpha;
                col = lerp(col, _ColLine.rgb, ln);
                alpha = max(alpha, ln);
            }
            if (_Rim > 0.001)
            {
                float lit = 0.45 + 0.55 * smoothstep(0.35, 0.75, nl);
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

            float a = saturate(alpha * cover * fade * there);
            return float4((col * a + under.rgb * (1 - a)) * (1 - _GooMask), a + under.a * (1 - a));
        }

        // ---------------------------------------------------------------- 0.24.0: with depth

        struct deep_in { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; float2 uv3 : TEXCOORD2; float2 uv4 : TEXCOORD3; };
        struct deep_out { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 a : TEXCOORD1; float4 t : TEXCOORD2; };
        struct two { float4 a : SV_Target0; float4 b : SV_Target1; };

        deep_out vert_deep(deep_in v)
        {
            deep_out o;
            o.pos = float4(v.vertex.xy, 0.5, 1);
#if UNITY_UV_STARTS_AT_TOP
            o.pos.y = -o.pos.y;
#endif
            o.uv = v.uv;
            o.a = v.uv2;
            o.t = float4(v.uv3, v.uv4);
            return o;
        }

        // t: tone, seconds since the newest came in (below 0), weight (what is newer lies on top; below 0: in the air), its own ridge
        two frag_deep(deep_out i)
        {
            two o;
            float air = step(i.t.z, 0);
            float2 p = i.uv;
            // how much goo: an oval that is as long as the quad only in the air; its streak is longer and narrower
            float2 e = air > 0.5 ? p : float2(p.x * 2, p.y);
            float q = saturate(1 - dot(e, e));
            q *= q * i.a.x;
            float2 s = float2(p.x, p.y / 0.8);
            float k = saturate(1 - dot(s, s));
            k = k * k * i.t.z * i.a.x;
            o.a = float4(air > 0.5 ? 0 : q, air > 0.5 ? q : 0, q * i.a.y, 0);
            o.b = air > 0.5 ? float4(0, 0, 0, q * i.t.x) : float4(k * (i.t.x + i.t.w * cos(4.4 * s.y)), k * i.t.y, k, 0);
            return o;
        }

        sampler2D _FillTone;
        float4 _FillDeep;        // texels in one 300th of the shape's size; folds; flat tones; the layer the wall holds

        struct v2d { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 screen : TEXCOORD1; float eye : TEXCOORD2; float2 lean : TEXCOORD3; float cut : SV_ClipDistance0; };

        v2d vert_half(flat_in v)
        {
            v2d o;
            float3 view = mul(UNITY_MATRIX_V, mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1))).xyz;
            o.pos = mul(UNITY_MATRIX_P, float4(view, 1));
            o.cut = GooCut(o.pos);
            o.uv = v.uv;
            o.lean = v.uv2;
            o.screen = ComputeScreenPos(o.pos);
            o.eye = -view.z;
            return o;
        }

        float Iso() { return 0.2 / 0.45 * _FillDeep.w; }
        float High(float d, float iso) { return sqrt(saturate((d - iso) / 0.55)) + 0.35 * clamp(d - iso - 0.55, 0, 2); }
        float4 Tx(float2 uv, float lod) { return tex2Dlod(_FillTex, float4(uv, 0, lod)); }
        float2 Own(float2 uv) { float4 t = tex2Dlod(_FillTone, float4(uv, 0, 0)); return t.rg / max(1e-5, t.b); }

        // 1.0.4: whirls: two light arms and two dark ones, that wind inwards and are bent by the goo's own streaks
        sampler2D _FillWhirl;
        float _FillStir;
        float2 Stir(float2 uv) { float2 w = tex2Dlod(_FillWhirl, float4(uv, 0, 0)).rg; return float2(w.r / max(1e-4, w.g), saturate(w.g) * _FillStir); }
        float2 Tone(float2 uv) { float2 t = Own(uv), w = Stir(uv); t.x = lerp(t.x, w.x, 0.85 * w.y); return t; }

        float4 frag_whirl(deep_out i) : SV_Target
        {
            float d = dot(i.uv, i.uv);
            if (d >= 1)
                discard;
            float m = i.a.x * smoothstep(0, 0.5, 1 - d), own = Own(i.pos.xy * _FillTexel.xy).x;
            float turn = atan2(i.uv.y, i.uv.x + 1e-6) - i.t.x + i.a.y * 1.15 * i.t.y * log(d + 0.015);
            // not wound up yet: no sharp point in the middle, where all arms meet
            float amp = lerp(smoothstep(0.0, 0.12, d), 1, smoothstep(0.35, 0.85, i.t.y));
            return float4((0.5 + 0.5 * amp * sin(2 * turn + 3.4 * (own - 0.5))) * m, m, 0, 0);
        }

        // four tones, soft or hard beside each other
        float3 Tones(float v, float3 base)
        {
            float w = lerp(0.17, 0.028, _FillDeep.z);
            float3 dark = base * lerp(float3(1, 1, 1), _ColShade.rgb, saturate(_Shade)), mid = lerp(base, dark, 0.36), lit = lerp(base, _ColSpec.rgb, 0.55 * saturate(_SpecAmount));
            float3 c = lerp(dark, mid, smoothstep(0.36 - w, 0.36 + w, v));
            c = lerp(c, base, smoothstep(0.55 - w, 0.55 + w, v));
            return lerp(c, lit, smoothstep(0.76 - w, 0.76 + w, v));
        }

        float4 frag_half(v2d i) : SV_Target
        {
            float2 uv = i.uv, px = _FillTexel.xy;
            float unit = _FillDeep.x, folds = _FillDeep.y, iso = Iso();
            float vis = 1;
            if (_FillOver < 0.5)
            {
                float2 at = i.screen.xy / i.screen.w;
                float scene = GooEye(tex2Dlod(_CameraDepthTexture, float4(at, 0, 0)).r, at);
                vis = saturate((scene + _FillBias - i.eye) / max(1e-5, 0.5 * _FillBias));
                if (vis <= 0)
                    discard;
            }
            float tpp = max(1e-3, 0.5 * (length(ddx(uv * _FillTexel.zw)) + length(ddy(uv * _FillTexel.zw)))) * _ScreenParams.y / 960;
            float4 f = Tx(uv, 0);
            float wallW = clamp(fwidth(f.a), 1e-4, 0.2), cut = 1 - smoothstep(0.5 - wallW, 0.5 + wallW, f.a);
            // a little smoother than the blobs are
            float2 e = px * 1.2;
            float d = 0.4 * f.r + 0.15 * (Tx(uv + float2(e.x, 0), 0).r + Tx(uv - float2(e.x, 0), 0).r + Tx(uv + float2(0, e.y), 0).r + Tx(uv - float2(0, e.y), 0).r);
            float w = max(fwidth(d) * 0.75, 0.012 + 0.1 * _EdgeSoft * iso);
            float wet = smoothstep(iso - w, iso + w, d) * cut;
            float aw = max(fwidth(f.g) * 0.75, 0.02), fly = smoothstep(0.35 - aw, 0.35 + aw, f.g) * cut;
            if (wet + fly <= 0.002)
                discard;

            float3 ax = mul((float3x3)UNITY_MATRIX_V, _FillX.xyz), ay = mul((float3x3)UNITY_MATRIX_V, _FillY.xyz);
            // light from the side brings the folds out: straight from the front it is moved up to the left
            float3 L = normalize(_LightDirView.xyz);
            L = normalize(float3(L.xy + float2(-0.55, 0.62) * saturate(1 - length(L.xy) / 0.8), max(0.5, L.z)));
            float3 base = _FillOwn.rgb * _ColHead.rgb;
            float3 col = base;
            float thick = saturate((d - iso) / (1.1 - iso));
            if (wet > 0.002)
            {
                // how high it lies: fine, broad, and its strands
                float2 s1 = px * 1.5, s2 = px * 7;
                float2 g1 = float2(High(Tx(uv + float2(s1.x, 0), 0.7).r, iso) - High(Tx(uv - float2(s1.x, 0), 0.7).r, iso), High(Tx(uv + float2(0, s1.y), 0.7).r, iso) - High(Tx(uv - float2(0, s1.y), 0.7).r, iso)) / 3;
                float2 g2 = float2(High(Tx(uv + float2(s2.x, 0), 3.2).r, iso) - High(Tx(uv - float2(s2.x, 0), 3.2).r, iso), High(Tx(uv + float2(0, s2.y), 3.2).r, iso) - High(Tx(uv - float2(0, s2.y), 3.2).r, iso)) / 14;
                float2 t0 = Tone(uv), tl = Tone(uv - float2(s1.x, 0)), tr = Tone(uv + float2(s1.x, 0)), tb = Tone(uv - float2(0, s1.y)), tt = Tone(uv + float2(0, s1.y));
                float2 gt = float2(tr.x - tl.x, tt.x - tb.x) / 3, gb = float2(tr.y - tl.y, tt.y - tb.y) / 3;
                float2 sp = -(g1 * 2.2 + g2 * 7 + gt * 7 * folds) * unit - i.lean * 0.16;
                float3 n = normalize(float3(sp.x * ax.xy + sp.y * ay.xy, 1));
                float v = dot(n, L) - L.z + 0.56 + (0.5 + 0.35 * Stir(uv).y) * folds * (t0.x - 0.5);
                // newer goo over older: a crease beside it
                v -= 0.16 * folds * saturate(length(gb) * unit * 14 - 0.25);
                col = Tones(v, base) * (1 - 0.1 * (1 - smoothstep(0, 0.12, d - iso)));
                // whirls: the dark arms are deeper
                col *= 1 - 0.2 * Stir(uv).y * min(folds, 1) * smoothstep(0.58, 0.3, t0.x) * float3(0.75, 1, 0.9);
                // the jet in front of it
                col *= 1 - 0.13 * smoothstep(0.02, 0.4, Tx(uv, 2.6).g) * (1 - fly);
            }
            if (fly > 0.002)
            {
                // round as a rope
                float2 s = px * 5;
                float2 g = float2(Tx(uv + float2(s.x, 0), 2).g - Tx(uv - float2(s.x, 0), 2).g, Tx(uv + float2(0, s.y), 2).g - Tx(uv - float2(0, s.y), 2).g) / (Tx(uv, 2).g + 0.3);
                float2 sp = -g * 0.75;
                float3 n = normalize(float3(sp.x * ax.xy + sp.y * ay.xy, 1));
                float v = dot(n, L) - L.z + 0.62 + 0.35 * folds * (tex2Dlod(_FillTone, float4(uv, 0, 0)).a / max(1e-4, f.g) - 0.5);
                col = lerp(col, Tones(v, base), fly);
                thick = lerp(thick, 1, fly);
            }
            float cover = saturate(wet + fly);
            float alpha = lerp(_AlphaTail, _AlphaHead, smoothstep(0, 0.35, thick));
            alpha = lerp(1, alpha, saturate(_FillOwn.a)) * (1 - 0.93 * _Clarity);
            col *= lerp(float3(1, 1, 1), _SceneLight.rgb, _Light);
            // an outline, for the looks that have one
            if (_LineAlpha > 0.001 || _Rim > 0.001)
            {
                float2 g = float2(Tx(uv + float2(px.x, 0), 0).r - Tx(uv - float2(px.x, 0), 0).r, Tx(uv + float2(0, px.y), 0).r - Tx(uv - float2(0, px.y), 0).r) * 0.5;
                float inTx = min((d - iso) / max(1e-4, length(g)), f.a > 0.001 ? (0.5 - f.a) * 2 * _FillWall : 1e4), inPx = inTx / tpp + 1e3 * fly;
                float ln = (1 - smoothstep(_LineWidth * 0.6, _LineWidth, inPx)) * _LineAlpha, rm = (1 - smoothstep(_RimWidth * 0.55, _RimWidth, inPx)) * _Rim * 0.8;
                col = lerp(col, _ColLine.rgb, ln);
                col = lerp(col, _ColSpec.rgb, saturate(rm));
                alpha = max(alpha, max(ln, saturate(rm)));
            }
            float there = 1 - saturate(f.b / max(1e-4, f.r + f.g));
            float a = saturate(alpha * cover * there * _GooFade * vis);
            return float4(col * a * (1 - _GooMask), a);
        }

        // ---------------------------------------------------------------- 1.0.4: the skin

        float4 _Skin, _Skin2;       // its colour, how see-through; edge, shine, what is left of it when stretched

        struct skin_in { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; float2 uv3 : TEXCOORD2; };
        struct v2s { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 screen : TEXCOORD1; float4 r : TEXCOORD2; float ends : TEXCOORD3; float cut : SV_ClipDistance0; };

        v2s vert_skin(skin_in v)
        {
            v2s o;
            float3 view = mul(UNITY_MATRIX_V, mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1))).xyz;
            o.pos = mul(UNITY_MATRIX_P, float4(view, 1));
            o.cut = GooCut(o.pos);
            o.uv = v.uv;
            o.screen = ComputeScreenPos(o.pos);
            o.r = float4(v.uv2.x, v.uv3, -view.z);
            o.ends = v.uv2.y;
            return o;
        }

        // how much of a pixel is skin; `n`: its lean in the plane, and towards the front
        float SkinAt(v2s i, out float3 n, out float rim)
        {
            float w = tex2Dlod(_FillTex, float4(i.uv, 0, 0)).a, ww = clamp(fwidth(w), 1e-4, 0.2);
            float there = (1 - smoothstep(0.5 - ww, 0.5 + ww, w)) * saturate(i.ends / max(fwidth(i.ends), 1e-5) + 0.5);
            if (_FillOver < 0.5)
            {
                float2 at = i.screen.xy / i.screen.w;
                float scene = GooEye(tex2Dlod(_CameraDepthTexture, float4(at, 0, 0)).r, at);
                there *= saturate((scene + _FillBias - i.r.w) / max(1e-5, 0.5 * _FillBias));
            }
            // a wall pushed out of its round shape still has its edge at the outline
            float e = saturate(w * 2), z = sqrt(max(i.r.x, 0));
            n = float3(-i.r.yz, z);
            n /= max(1e-4, length(n));
            n.z = min(n.z, sqrt(saturate(1.02 - e * e)));
            n = normalize(n);
            rim = 1 - n.z;
            return there;
        }

        // the way through it is longer where it is seen at a slant
        float SkinWay(float3 n) { return lerp(1, min(1 / max(n.z, 0.14), 7), _Skin2.x); }

        float4 frag_film(v2s i) : SV_Target
        {
            float3 n; float rim, there = SkinAt(i, n, rim);
            if (there <= 0.002)
                discard;
            float k = lerp(1.5, 0.16, _Skin.a) * _Skin2.z * lerp(1, SkinWay(n), 0.6);
            return float4(lerp(float3(1, 1, 1), pow(max(_Skin.rgb, 0.03), k), there * (1 - _GooMask)), 1);
        }

        float4 frag_skin(v2s i) : SV_Target
        {
            float3 n; float rim, there = SkinAt(i, n, rim);
            if (there <= 0.002)
                discard;
            float3 ax = mul((float3x3)UNITY_MATRIX_V, _FillX.xyz), ay = mul((float3x3)UNITY_MATRIX_V, _FillY.xyz);
            float3 nv = normalize(float3(n.x * ax.xy + n.y * ay.xy, max(n.z, 0.02)));
            float3 L = normalize(_LightDirView.xyz);
            L = normalize(float3(L.xy + float2(-0.55, 0.62) * saturate(1 - length(L.xy) / 0.8), max(0.5, L.z)));
            float k = lerp(2.6, 0.13, sqrt(_Skin.a)) * _Skin2.z;
            float a = _Skin.a <= 0.001 ? 1 : 1 - exp(-k * SkinWay(n));
            float nl = saturate(dot(nv, L) * 0.5 + 0.5);
            // deeper in colour where it is dense and turned away
            float3 col = _Skin.rgb * lerp(1.08, 0.72, saturate(rim * 0.9 * _Skin2.x + 0.5 * (1 - nl)));
            col = lerp(col, col * _Skin.rgb, 0.35 * saturate(rim * 1.2) * _Skin2.x);
            float3 lit = lerp(float3(1, 1, 1), _SceneLight.rgb, _Light);
            col *= lit;
            float shine = _Skin2.y;
            float3 h = normalize(L + float3(0, 0, 1));
            float nh = saturate(dot(nv, h));
            float spot = smoothstep(0.968, 0.994, nh) * 0.75 + pow(nh, 22) * 0.25;
            // a small one below it, and light that comes through at the far side
            float3 h2 = normalize(float3(-h.xy * 1.35 , h.z));
            spot += 0.3 * smoothstep(0.985, 0.995, saturate(dot(nv, h2)));
            float back = smoothstep(0.25, 0.75, rim) * (1 - smoothstep(0.86, 1, rim)) * saturate(dot(normalize(nv.xy + 1e-4), -normalize(L.xy + 1e-4))) * 0.35;
            float s = saturate((spot + back) * shine);
            float3 white = lerp(float3(1, 1, 1), _Skin.rgb, 0.12) * lit;
            col = lerp(col * a, white, s);
            a = a + s - a * s;
            col = min(col, a * max(1, lit));
            return float4(col * there * (1 - _GooMask), a * there);
        }
        ENDCG

        Pass
        {
            Blend One One
            CGPROGRAM
            #pragma vertex vert_flat
            #pragma fragment frag_blob
            ENDCG
        }
        Pass
        {
            BlendOp Max
            Blend One One
            ColorMask A
            CGPROGRAM
            #pragma vertex vert_flat
            #pragma fragment frag_wall
            ENDCG
        }
        Pass
        {
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            ENDCG
        }
        Pass
        {
            Blend One One
            CGPROGRAM
            #pragma vertex vert_deep
            #pragma fragment frag_deep
            ENDCG
        }
        Pass
        {
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert_half
            #pragma fragment frag_half
            ENDCG
        }
        Pass
        {
            Blend DstColor Zero, Zero One
            CGPROGRAM
            #pragma vertex vert_skin
            #pragma fragment frag_film
            ENDCG
        }
        Pass
        {
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert_skin
            #pragma fragment frag_skin
            ENDCG
        }
        Pass
        {
            Blend One One
            CGPROGRAM
            #pragma vertex vert_deep
            #pragma fragment frag_whirl
            ENDCG
        }
    }
}
