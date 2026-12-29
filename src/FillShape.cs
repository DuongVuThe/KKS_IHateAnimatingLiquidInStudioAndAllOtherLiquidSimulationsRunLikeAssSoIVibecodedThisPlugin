// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>What a fill's shape and its goo are set to, in one frame.</summary>
    internal struct FillCfg
    {
        // the shape, m and degrees
        public float Length, W0, W1, W2, W3, W4;    // full widths, from the opening to the far end
        public float Bend, Hang, Round;             // Round: how round the far end is, up to 1; at 2 all of it is, as a ball; Hang: how far the sides hang down, times the length
        public float Open, Stretch, Wobble;
        // the goo
        public float Speed, Jet, First, Cling, Thick, Gravity;
        public float Surges, Ragged, Splash, Threads;  // 0.24.0: how uneven the jet is; how it bursts apart where it lands; threads and drips
        public float Depth, Aim, Layer;             // 0.24.0: half a balloon instead of a slice; how far the jet goes to the back; how thick goo lies there before it slides
        public Vector2 Down;                        // which way is down in the shape's plane; shorter when the plane leans
        public Vector2 Push;                        // what the source's own movement adds, m/s2
        public float Turn;                          // the same for its turning, rad/s2

        /// <summary>As good as the same: goo that lay still in the one lies still in the other.</summary>
        public bool Near(ref FillCfg o)
        {
            const float e = 1e-5f;
            return Same(Length, o.Length, e) && Same(W0, o.W0, e) && Same(W1, o.W1, e) && Same(W2, o.W2, e) && Same(W3, o.W3, e) && Same(W4, o.W4, e)
                && Same(Bend, o.Bend, 0.01f) && Same(Hang, o.Hang, 1e-4f) && Same(Round, o.Round, 1e-4f) && Same(Open, o.Open, 1e-4f) && Same(Stretch, o.Stretch, 1e-3f)
                && Same(Thick, o.Thick, 1e-3f) && Same(Cling, o.Cling, 1e-3f) && Same(First, o.First, 1e-3f) && Same(Gravity, o.Gravity, 1e-3f) && Same(Layer, o.Layer, 1e-3f)
                && (Down - o.Down).sqrMagnitude < 1e-5f && Push.sqrMagnitude < 0.0025f && Turn * Turn < 0.01f;
        }

        private static bool Same(float a, float b, float e) => a - b < e && b - a < e;

        public static FillCfg Mix(ref FillCfg a, ref FillCfg b, float t)
        {
            var c = b;
            c.Length = Mathf.Lerp(a.Length, b.Length, t);
            c.W0 = Mathf.Lerp(a.W0, b.W0, t); c.W1 = Mathf.Lerp(a.W1, b.W1, t); c.W2 = Mathf.Lerp(a.W2, b.W2, t);
            c.W3 = Mathf.Lerp(a.W3, b.W3, t); c.W4 = Mathf.Lerp(a.W4, b.W4, t);
            c.Bend = Mathf.Lerp(a.Bend, b.Bend, t); c.Hang = Mathf.Lerp(a.Hang, b.Hang, t); c.Round = Mathf.Lerp(a.Round, b.Round, t);
            return c;
        }
    }

    /// <summary>
    /// 0.23.0: the outline goo is pumped into: flat, as if a bottle or balloon was cut open. In its own plane: the opening's
    /// middle is at 0, y runs along the source's aim into it. The points go round from the opening's right end to its left one.
    ///
    /// Each point can give way outwards (Stretch) and swings back (Wobble), and knows how thick the goo on it is.
    /// </summary>
    internal sealed class FillShape
    {
        public const int N = 112;                           // points
        public readonly Vector2[] P = new Vector2[N];       // where the wall is now
        public readonly Vector2[] Nrm = new Vector2[N];     // inwards
        public readonly Vector2[] V = new Vector2[N];       // how fast it moves, m/s
        public readonly float[] Out = new float[N];         // how far it gives way, m
        public readonly float[] OutV = new float[N];
        public readonly float[] Hit = new float[N];         // how hard goo pushed it in this step
        public readonly float[] Wet = new float[N];         // goo on it, in layers of blobs
        public float Swell;                                 // all of it: as a part of its size
        public float Area, Bare;                            // now, and as it is set (without Stretch)
        public float Gap;                                   // half the opening's hole
        public Vector2 Min, Max;

        private readonly Vector2[] _rest = new Vector2[N], _rn = new Vector2[N], _was = new Vector2[N], _tmp = new Vector2[N];
        private const int Fine = 240;
        private readonly Vector2[] _fine = new Vector2[Fine + 1];
        private readonly float[] _run = new float[Fine + 1];
        private bool _made;

        /// <summary>A smooth curve through the five half widths, that never swings past them.</summary>
        private static float Width(ref FillCfg c, float t)
        {
            t = Mathf.Clamp01(t) * 4f;
            int k = Mathf.Min(3, (int)t);
            float a = At(ref c, k), b = At(ref c, k + 1), f = t - k;
            float ma = k > 0 ? Slope(a - At(ref c, k - 1), b - a) : b - a, mb = k < 3 ? Slope(b - a, At(ref c, k + 2) - b) : b - a;
            float f2 = f * f, f3 = f2 * f;
            return Mathf.Max(0.0005f, (2f * f3 - 3f * f2 + 1f) * a + (f3 - 2f * f2 + f) * ma + (3f * f2 - 2f * f3) * b + (f3 - f2) * mb);
        }

        private static float At(ref FillCfg c, int k) => 0.5f * (k == 0 ? c.W0 : k == 1 ? c.W1 : k == 2 ? c.W2 : k == 3 ? c.W3 : c.W4);
        private static float Slope(float l, float r) => l * r <= 0f ? 0f : 2f * l * r / (l + r);

        /// <summary>One point of the outline as it is set: s from 0 (right end of the opening) to 1 (its left end).</summary>
        private static Vector2 Point(ref FillCfg c, float s, float widest, float cap)
        {
            float side = s < 0.5f ? 1f : -1f, u = s < 0.5f ? 2f * s : 2f - 2f * s;       // 0 at the opening, 1 at the far end
            float x, y;
            const float Straight = 0.62f;
            if (u < Straight)
            {
                // closer together at the opening, where the wall may run off to the side
                float t = u / Straight;
                t = t * (0.45f + 0.55f * t);
                y = t * (c.Length - cap);
                x = Width(ref c, t);
            }
            else
            {
                float a = (u - Straight) / (1f - Straight) * 1.5707963f;
                y = c.Length - cap + cap * Mathf.Sin(a);
                x = Width(ref c, 1f) * Mathf.Cos(a);
            }
            return Lay(ref c, x * side, y, widest);
        }

        /// <summary>A point of the shape standing straight, where the sides that hang and the bend put it.</summary>
        private static Vector2 Lay(ref FillCfg c, float x, float y, float widest)
        {
            // the sides hang down, back towards the opening and past it
            float w = x / Mathf.Max(0.002f, widest);
            y -= c.Hang * c.Length * w * w;
            if (Mathf.Abs(c.Bend) > 0.1f)
            {
                float th = c.Bend * Mathf.Deg2Rad, r = c.Length / th, a = y / r;
                return new Vector2(r - (r - x) * Mathf.Cos(a), (r - x) * Mathf.Sin(a));
            }
            return new Vector2(x, y);
        }

        // ------------------------------------------------------------------ 1.0.0: round all over (Round above 1)

        // A ball (or an egg, longer than wide) cut off flat at its opening. The five widths say how much wider or narrower than
        // that it is on its way up, so with a ball's own widths it is a true circle, and each slider still does its part.
        private const float Station = 0.23f;                // the widths lie this far apart, as a part of the length
        private readonly float[] _ratio = new float[5];
        private float _low;                                 // where the opening is on a circle of 1 around 0

        private void Ball(ref FillCfg c)
        {
            float m = Mathf.Clamp(c.W0 / Mathf.Max(1e-5f, c.W2), 0.02f, 0.95f);
            _low = Mathf.Sqrt(1f - m * m);
            for (int k = 0; k < 5; k++) _ratio[k] = At(ref c, k) / Round1(k * Station);
        }

        /// <summary>Half the width of the circle, at this part of the way from the opening to the far end.</summary>
        private float Round1(float t) { float y = t * (1f + _low) - _low; return Mathf.Sqrt(Mathf.Max(0f, 1f - y * y)); }

        private float BallWidth(float t)
        {
            float q = Mathf.Clamp(t / Station, 0f, 4f);
            int k = Mathf.Min(3, (int)q);
            var r = _ratio;
            float a = r[k], b = r[k + 1], f = q - k, f2 = f * f, f3 = f2 * f;
            float ma = k > 0 ? Slope(a - r[k - 1], b - a) : b - a, mb = k < 3 ? Slope(b - a, r[k + 2] - b) : 0f;
            return Round1(t) * ((2f * f3 - 3f * f2 + 1f) * a + (f3 - 2f * f2 + f) * ma + (3f * f2 - 2f * f3) * b + (f3 - f2) * mb);
        }

        private Vector2 BallPoint(ref FillCfg c, float s, float widest)
        {
            float side = s < 0.5f ? 1f : -1f, u = s < 0.5f ? 2f * s : 2f - 2f * s;
            // the same way round the circle from point to point
            float from = Mathf.Acos(_low), a = from + (Mathf.PI - from) * u;
            float t = Mathf.Clamp01((_low - Mathf.Cos(a)) / (1f + _low));
            return Lay(ref c, side * BallWidth(t), t * c.Length, widest);
        }

        /// <summary>The outline for these settings; `h` seconds since the last one (0: it is just there).</summary>
        public void Make(ref FillCfg c, float h, float goo)
        {
            c.Length = Mathf.Max(0.005f, c.Length);
            if (!_drawn || c.Length != _of.Length || c.W0 != _of.W0 || c.W1 != _of.W1 || c.W2 != _of.W2 || c.W3 != _of.W3 || c.W4 != _of.W4 || c.Bend != _of.Bend || c.Hang != _of.Hang || c.Round != _of.Round) Draw(ref c);
            Grown(ref c, h, goo);
        }

        private FillCfg _of;
        private bool _drawn;
        private readonly float[] _fx = new float[Fine + 1], _fy = new float[Fine + 1];
        /// <summary>The longest piece of it.</summary>
        private float _piece = 1f;

        /// <summary>The outline as set, before anything pushes at it.</summary>
        private unsafe void Draw(ref FillCfg c)
        {
            _of = c; _drawn = true;
            float widest = 0.5f * Mathf.Max(Mathf.Max(c.W1, c.W2), Mathf.Max(c.W3, c.W4));
            float cap = Mathf.Min(0.45f * c.Length, 0.5f * c.W4 * (0.08f + 0.92f * Mathf.Clamp01(c.Round)));
            for (int i = 0; i <= Fine; i++) { Vector2 q = Point(ref c, (float)i / Fine, widest, cap); _fx[i] = q.x; _fy[i] = q.y; }
            _widest = widest;
            for (int i = 0; i < Halves; i++)
            {
                float y = c.Length * i / (Halves - 1f), t = (y - (c.Length - cap)) / cap;
                _half[i] = t <= 0f ? Width(ref c, y / (c.Length - cap)) : Width(ref c, 1f) * Mathf.Sqrt(Mathf.Max(0f, 1f - t * t));
            }
            // no sharp corners anywhere, but the opening's ends stay
            fixed (float* fx = _fx, fy = _fy)
                for (int pass = 0; pass < 40; pass++)
                {
                    float bx = fx[0], by = fy[0];
                    for (int i = 1; i < Fine; i++)
                    {
                        float x = fx[i], y = fy[i];
                        fx[i] = 0.5f * x + 0.25f * (bx + fx[i + 1]); fy[i] = 0.5f * y + 0.25f * (by + fy[i + 1]);
                        bx = x; by = y;
                    }
                }
            for (int i = 0; i <= Fine; i++) _fine[i] = new Vector2(_fx[i], _fy[i]);
            float ball = Mathf.Clamp01(c.Round - 1f);
            if (ball > 0f)
            {
                Ball(ref c);
                for (int i = 0; i <= Fine; i++) _fine[i] = Vector2.Lerp(_fine[i], BallPoint(ref c, (float)i / Fine, widest), ball);
                for (int i = 0; i < Halves; i++) _half[i] = Mathf.Lerp(_half[i], BallWidth(i / (Halves - 1f)), ball);
            }
            _run[0] = 0f;
            for (int i = 1; i <= Fine; i++) _run[i] = _run[i - 1] + (_fine[i] - _fine[i - 1]).magnitude;
            // the same way from point to point
            int k = 0;
            for (int i = 0; i < N; i++)
            {
                float at = _run[Fine] * i / (N - 1);
                while (k < Fine - 1 && _run[k + 1] < at) k++;
                _rest[i] = Vector2.Lerp(_fine[k], _fine[k + 1], (at - _run[k]) / Mathf.Max(1e-7f, _run[k + 1] - _run[k]));
            }
            Normals(_rest, _rn);
            Bare = Size(_rest);
        }

        private void Grown(ref FillCfg c, float h, float goo)
        {
            // never smaller than what is in it
            float need = goo * 1.04f, grow = Swell;
            if (need > Bare * (1f + grow) * (1f + grow)) grow = Mathf.Sqrt(need / Mathf.Max(1e-8f, Bare)) - 1f;
            Forced = grow > Swell + 0.002f;
            for (int i = 0; i < N; i++) _was[i] = P[i];
            for (int i = 0; i < N; i++)
            {
                // the opening stays where it is
                float e = Mathf.Clamp01(Mathf.Min(i, N - 1 - i) / 8f);
                e = e * e * (3f - 2f * e);
                P[i] = _rest[i] * (1f + e * grow) - _rn[i] * (e * Out[i]);
            }
            Normals(P, Nrm);
            Area = Size(P);
            Gap = 0.5f * c.W0 * Mathf.Clamp01(c.Open);
            Min = Max = P[0];
            for (int i = 0; i < N; i++)
            {
                V[i] = _made && h > 0f ? Vector2.ClampMagnitude((P[i] - _was[i]) / h, 1.5f) : Vector2.zero;
                Min = Vector2.Min(Min, P[i]); Max = Vector2.Max(Max, P[i]);
            }
            _made = true;
            _piece = 0f;
            for (int i = 1; i < N; i++) _piece = Mathf.Max(_piece, (P[i] - P[i - 1]).sqrMagnitude);
            _piece = Mathf.Max(1e-6f, Mathf.Sqrt(_piece));
            Fast = 0f;
            for (int i = 0; i < N; i++) Fast = Mathf.Max(Fast, V[i].sqrMagnitude);
            Fast = Mathf.Sqrt(Fast);
        }

        /// <summary>
        /// How far back the wall is behind this place, if the shape is half of something round: bottle or balloon turned round
        /// its middle line and cut in half. 0 at the outline and outside.
        /// </summary>
        public float Back(Vector2 p)
        {
            float grow = 1f + Swell;
            p /= grow;
            float x = p.x, y = p.y;
            if (Mathf.Abs(_of.Bend) > 0.1f)
            {
                float r = _of.Length / (_of.Bend * Mathf.Deg2Rad), s = r < 0f ? -1f : 1f;
                float dx = (r - p.x) * s, dy = p.y * s;
                x = r - s * Mathf.Sqrt(dx * dx + dy * dy);
                y = Mathf.Atan2(dy, dx) * r * s * s;
            }
            float w = x / Mathf.Max(0.002f, _widest);
            y += _of.Hang * _of.Length * w * w;
            float at = y / _of.Length * (Halves - 1);
            if (at <= -1f || at >= Halves - 1) return 0f;
            int k = Mathf.Max(0, (int)at);
            float half = Mathf.Lerp(_half[k], _half[Mathf.Min(Halves - 1, k + 1)], Mathf.Clamp01(at - k));
            float q = half * half - x * x;
            return q > 0f ? grow * Mathf.Sqrt(q) : 0f;
        }

        private const int Halves = 65;
        private readonly float[] _half = new float[Halves];     // half its width, from the opening to the far end
        private float _widest = 1f;

        /// <summary>The points were put in from a recording.</summary>
        public void Given()
        {
            Normals(P, Nrm);
            Area = Size(P);
            Min = Max = P[0];
            for (int i = 1; i < N; i++) { Min = Vector2.Min(Min, P[i]); Max = Vector2.Max(Max, P[i]); }
            _made = false;
        }

        /// <summary>How fast its fastest point moves.</summary>
        public float Fast;

        /// <summary>It was squeezed smaller than the goo in it, and is kept just big enough.</summary>
        public bool Forced;

        private static void Normals(Vector2[] p, Vector2[] n)
        {
            for (int i = 0; i < N; i++)
            {
                Vector2 d = p[Mathf.Min(N - 1, i + 1)] - p[Mathf.Max(0, i - 1)];
                float m = d.magnitude;
                n[i] = m > 1e-9f ? new Vector2(-d.y / m, d.x / m) : new Vector2(-1f, 0f);
            }
        }

        private static float Size(Vector2[] p)
        {
            float a = 0f;
            for (int i = 0; i < N; i++) { Vector2 u = p[i], v = p[i + 1 < N ? i + 1 : 0]; a += u.x * v.y - v.x * u.y; }
            return Mathf.Abs(0.5f * a);
        }

        /// <summary>The wall gives way where it was hit, pulls its neighbours along, and swings back.</summary>
        public void Give(ref FillCfg c, float h, float goo)
        {
            float s = Mathf.Clamp(c.Stretch, 0f, 4f);
            // once it is full, more goo makes all of it bigger
            float full = goo / Mathf.Max(1e-8f, Bare);
            float want = s > 0f ? Mathf.Max(0f, Mathf.Sqrt(Mathf.Max(1f, full * 1.12f)) - 1f) : 0f;
            Swell += (want - Swell) * (1f - Mathf.Exp(-h * 14f));
            if (s <= 0f)
            {
                float e = Mathf.Exp(-h * 30f);
                for (int i = 0; i < N; i++) { Out[i] = Mathf.Abs(Out[i]) < 1e-6f ? 0f : Out[i] * e; OutV[i] = 0f; Hit[i] = 0f; }
                return;
            }
            float loose = Mathf.Clamp01(c.Wobble);
            // a hit is felt some way round it
            for (int pass = 0; pass < 24; pass++)
            {
                float before = 0f;
                for (int i = 0; i < N; i++) { float q = Hit[i]; Hit[i] = 0.5f * q + 0.25f * (before + (i + 1 < N ? Hit[i + 1] : 0f)); before = q; }
            }
            float w = 34f / Mathf.Sqrt(0.6f + s), damp = 2f * w * (0.9f - 0.82f * loose), most = 0.3f * c.Length * Mathf.Min(2f, s);
            const int Sm = 4;
            h /= Sm;
            for (int k = 0; k < Sm; k++)
            {
                for (int i = 0; i < N; i++) _tmp[i] = new Vector2(Out[i], OutV[i]);
                for (int i = 1; i < N - 1; i++)
                {
                    float lap = _tmp[i - 1].x + _tmp[i + 1].x - 2f * _tmp[i].x, lav = _tmp[i - 1].y + _tmp[i + 1].y - 2f * _tmp[i].y;
                    float a = -w * w * _tmp[i].x - damp * _tmp[i].y + 26000f * lap + 30f * lav + Hit[i] * s;
                    OutV[i] = _tmp[i].y + a * h;
                    Out[i] = Mathf.Clamp(_tmp[i].x + OutV[i] * h, -0.5f * most, most);
                }
            }
            Out[0] = Out[N - 1] = OutV[0] = OutV[N - 1] = 0f;
            System.Array.Clear(Hit, 0, N);
        }

        /// <summary>
        /// The nearest place of the wall, looked for from piece `hint` on (below 0: everywhere). `d`: how far inside, below 0
        /// outside. The opening counts as piece N - 1.
        /// </summary>
        public int Nearest(Vector2 p, int hint, out float d, out Vector2 n, out Vector2 at, bool all = false)
        {
            int best = -1;
            float bd = 1e9f; at = Vector2.zero;
            if (hint < 0 || all)
            {
                if (hint >= 0) Try(p, hint, ref best, ref bd, ref at);
                Try(p, N - 1, ref best, ref bd, ref at);
                // the further off a point is, the more pieces after it cannot be nearer than what was found
                float one = 1f / _piece, b0 = (float)System.Math.Sqrt(bd);
                for (int i = 0; i < N - 1;)
                {
                    int was = best;
                    Try(p, i, ref best, ref bd, ref at);
                    if (best != was) b0 = (float)System.Math.Sqrt(bd);
                    float dx = p.x - P[i].x, dy = p.y - P[i].y;
                    int leap = (int)(((float)System.Math.Sqrt(dx * dx + dy * dy) - b0) * one);
                    i += leap > 1 ? leap : 1;
                }
            }
            else
            {
                Try(p, hint, ref best, ref bd, ref at);
                // downhill both ways, over small bumps
                for (int way = -1; way <= 1; way += 2)
                {
                    int i = hint, since = 0;
                    while (since < 4)
                    {
                        i += way; if (i < 0) i = N - 1; else if (i >= N) i = 0;
                        if (i == hint) break;
                        int was = best;
                        Try(p, i, ref best, ref bd, ref at);
                        since = best != was ? 0 : since + 1;
                    }
                }
            }
            Vector2 a = P[best], b = P[best + 1 < N ? best + 1 : 0], e = b - a;
            float m = e.magnitude;
            Vector2 flat = m > 1e-9f ? new Vector2(-e.y / m, e.x / m) : Vector2.up;
            Vector2 off = p - at;
            d = Mathf.Sqrt(bd);
            if (Vector2.Dot(off, flat) < 0f) d = -d;
            n = flat;
            if (best < N - 1 && m > 1e-9f)
            {
                // rounded between the points, so goo slides over them
                float t = Mathf.Clamp01(Vector2.Dot(p - a, e) / (m * m));
                n = Vector2.Lerp(Nrm[best], Nrm[best + 1], t).normalized;
            }
            return best;
        }

        private void Try(Vector2 p, int i, ref int best, ref float bd, ref Vector2 at)
        {
            Vector2 a = P[i], b = P[i + 1 < N ? i + 1 : 0];
            float ex = b.x - a.x, ey = b.y - a.y, px = p.x - a.x, py = p.y - a.y;
            float l = ex * ex + ey * ey, t = l > 1e-14f ? (px * ex + py * ey) / l : 0f;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            float qx = ex * t, qy = ey * t, dx = px - qx, dy = py - qy, d = dx * dx + dy * dy;
            if (d < bd) { bd = d; best = i; at = new Vector2(a.x + qx, a.y + qy); }
        }

        /// <summary>Forgets how it swung.</summary>
        public void Rest()
        {
            for (int i = 0; i < N; i++) Out[i] = OutV[i] = Hit[i] = Wet[i] = 0f;
            Swell = 0f;
            _made = false;
        }
    }
}
