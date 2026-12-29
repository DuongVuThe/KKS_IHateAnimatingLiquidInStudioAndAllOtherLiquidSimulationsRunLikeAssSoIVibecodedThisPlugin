// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.24.0: thin threads and drips in a fill with depth. A drip comes out of the goo's lower edge and falls; where it
    /// meets goo it stays as a thread between the two, that thins out and snaps. Only to be seen: no goo is taken for them.
    /// </summary>
    internal sealed partial class FillSim
    {
        public struct Thread
        {
            public Vector2 A, B, V;      // its upper end, its lower one, and how fast that falls
            public float R, Age, Life, Most, Tone, Cut, Lone;
            public byte Kind;            // 0 a drip, 1 between two places, 2 torn, 3 a drop that fell off
        }

        public const int MostTh = 14;
        public readonly Thread[] Th = new Thread[MostTh];
        public int ThN;
        private float _thNext;
        private int _thRnd, _jets;
        private Vector2 _lastHit;

        private float ThRnd() => Hash(++_thRnd, (int)(1000f * _s2) + 3);

        /// <summary>The goo on the wall that is nearest to p, not further than r (up to a square of the grid); -1: bare.</summary>
        private int NearGoo(Vector2 p, float r)
        {
            if (_gx == 0) return -1;
            int cx = (int)((p.x - _g0.x) / _h), cy = (int)((p.y - _g0.y) / _h), best = -1;
            r *= r;
            for (int y = Mathf.Max(0, cy - 1); y <= cy + 1 && y < _gy; y++)
                for (int x = Mathf.Max(0, cx - 1); x <= cx + 1 && x < _gx; x++)
                {
                    int k = y * _gx + x;
                    for (int j = _start[k]; j < _start[k + 1] && j < Count; j++)
                    {
                        if (A[j].Jet != 0) continue;
                        float d = (A[j].P - p).sqrMagnitude;
                        if (d < r) { r = d; best = j; }
                    }
                }
            return best;
        }

        private void AddTh(Vector2 a, float len, Vector2 dir, float thick, float speed, float most, byte kind)
        {
            if (ThN >= MostTh) return;
            Th[ThN++] = new Thread { A = a, B = a + dir * len, V = dir * speed, R = thick * S, Life = 0.35f + 0.8f * ThRnd(), Most = most, Tone = 0.45f + 0.5f * ThRnd(), Kind = kind };
        }

        private void Threads(float dt)
        {
            float much = Now.Threads;
            Vector2 g = Now.Down * (9.81f * Now.Gravity);
            float gl = g.magnitude;
            int jets = 0; Vector2 tip = Vector2.zero;
            for (int i = 0; i < Count; i++) if (A[i].Jet == 1 && A[i].Loose == 0) { if (jets++ == 0 || A[i].Born > _tipBorn) { _tipBorn = A[i].Born; tip = A[i].P; } }
            // the jet stops: its end hangs from where it hit, and draws back
            if (jets == 0 && _jets > 0 && much > 0f && _since < 0.6f && gl > 0.2f)
            {
                AddTh(_lastHit, (5f + 5f * ThRnd()) * S, g / gl, 0.4f, 0.05f, 9f * S, 0);
                if (ThN > 0) Th[ThN - 1].Kind = 2;
                AddTh(_lastHit + g * (9f * S / gl), 0f, g / gl, 0.6f, 0.2f, 0f, 3);
            }
            if (jets > 0) _lastHit = tip;
            _jets = jets;

            // new drips while the goo is fresh
            if (much > 0f && gl > 0.2f && Count > 60 && _since < 1.2f)
            {
                _thNext += much * 13f * dt * (1f - 0.7f * _since / 1.2f);
                Vector2 down = g / gl;
                for (int tries = 0; _thNext >= 1f && tries < 6; tries++)
                {
                    int i = Mathf.Min(Count - 1, (int)(ThRnd() * Count));
                    if (A[i].Jet != 0 || A[i].Age < 0.08f || _load[i] < 0.35f) continue;
                    // it has to lie at the lower edge, with room below
                    Vector2 p = A[i].P; bool edge = true;
                    for (int k = 2; k <= 5 && edge; k++) edge = NearGoo(p + down * (k * S), 1.15f * S) < 0;
                    float d; Vector2 n, at;
                    Shape.Nearest(p + down * (5f * S), -1, out d, out n, out at);
                    if (!edge || d < 1.5f * S) continue;
                    bool close = false;
                    for (int k = 0; k < ThN; k++) close |= (Th[k].A - p).sqrMagnitude < 9f * S * S;
                    if (close) continue;
                    _thNext -= 1f;
                    float a = (ThRnd() - 0.5f) * 0.5f;
                    AddTh(p + down * (0.6f * S), 0.2f * S, new Vector2(down.x - a * down.y, down.y + a * down.x).normalized, 0.2f + 0.2f * ThRnd(), 0.1f + 0.2f * ThRnd(), (4f + 9f * ThRnd()) * S, 0);
                }
                _thNext = Mathf.Min(_thNext, 2f);
            }

            int keep = 0;
            for (int i = 0; i < ThN; i++)
            {
                Thread t = Th[i];
                t.Age += dt;
                bool gone = t.Age > 6f;
                if (t.Kind != 3)
                {
                    // its upper end goes along with the goo
                    int at = NearGoo(t.A, 2.5f * S);
                    if (at >= 0 && A[at].V.sqrMagnitude > 1f) gone = true;
                    if (at >= 0) { t.A += A[at].V * dt; t.B += A[at].V * (t.Kind == 1 ? 0f : dt); t.Lone = 0f; } else if ((t.Lone += dt) > 0.15f && t.Kind != 2) { t.Kind = 2; }
                }
                Vector2 w = t.B - t.A;
                float l = w.magnitude;
                if (t.Kind == 0)
                {
                    t.V += g * (0.35f * dt);
                    t.V *= Mathf.Exp(-3f * dt * (0.3f + Now.Thick));
                    t.B += t.V * dt;
                    t.R *= Mathf.Exp(-0.5f * dt);
                    if (l > 3f * S && NearGoo(t.B, 1.1f * S) >= 0) { t.Kind = 1; t.Age = 0f; }
                    else if (l > t.Most)
                    {
                        // its end is too heavy: a drop falls off
                        Vector2 end = t.B, v = t.V; float r = t.R, tone = t.Tone;
                        t.Kind = 2;
                        Th[i] = t;
                        if (ThN < MostTh) { AddTh(end, 0f, Vector2.zero, 0.55f, 0f, 0f, 3); Th[ThN - 1].V = v; Th[ThN - 1].Tone = tone; }
                    }
                }
                else if (t.Kind == 1)
                {
                    int at = NearGoo(t.B, 2.5f * S);
                    if (at >= 0) t.B += A[at].V * dt; else t.Kind = 2;
                    bool under = NearGoo(t.A + 0.5f * w, 1.1f * S) >= 0;
                    t.R *= Mathf.Exp(-(under ? 9f : 1.1f) * dt);
                    if (t.Age > t.Life || l > 22f * S) { t.Cut += 5f * dt; if (t.Cut >= 1f) gone = true; }
                }
                else if (t.Kind == 2)
                {
                    // draws back into the goo it hangs from
                    t.B -= w * (1f - Mathf.Exp(-7f * dt)) + w / Mathf.Max(1e-5f, l) * (0.02f * dt);
                    gone |= l < 0.8f * S;
                }
                else
                {
                    t.V += g * dt;
                    t.A += t.V * dt; t.B = t.A;
                    float d; Vector2 n, near;
                    Shape.Nearest(t.A, -1, out d, out n, out near);
                    gone |= d < 0.6f * S || (t.Age > 0.03f && NearGoo(t.A, 0.8f * S) >= 0);
                }
                // neither end leaves the shape; goo that shoots along tears it off
                if (t.Kind != 3 && (Inside(ref t.A) | Inside(ref t.B)) && t.Kind == 0) t.V *= 0.8f;
                gone |= t.R < 0.1f * S || (t.B - t.A).sqrMagnitude > 900f * S * S;
                if (!gone) Th[keep++] = t;
            }
            ThN = keep;
        }

        private float _tipBorn;

        private bool Inside(ref Vector2 p)
        {
            float d; Vector2 n, at;
            Shape.Nearest(p, -1, out d, out n, out at);
            if (d >= 0.9f * S) return false;
            p += n * (0.9f * S - d);
            return true;
        }

        private void ThreadDabs()
        {
            for (int i = 0; i < ThN; i++)
            {
                Thread t = Th[i];
                const float seen = 1f / 0.62f;       // an oval is seen to this part of its width
                if (t.Kind == 3)
                {
                    float v = t.V.magnitude, r = t.R * seen;
                    Dab(t.A, v > 0.01f ? t.V / v : new Vector2(0f, 1f), r * (1f + Mathf.Min(1f, v)), r, 1f, t.Tone, 0f);
                    continue;
                }
                Vector2 w = t.B - t.A;
                float l = w.magnitude;
                if (l < 0.3f * S) continue;
                Vector2 side = new Vector2(-w.y, w.x) * (0.16f * (t.Tone - 0.7f));
                int n = Mathf.Clamp((int)(l / (0.9f * S)) + 3, 4, 18);
                float step = l / n;
                for (int k = 0; k <= n; k++)
                {
                    float u = k / (float)n, a = 1f - u, r;
                    if (t.Kind == 1)
                    {
                        if (t.Cut > 0f && Mathf.Abs(u - 0.55f) < 0.5f * t.Cut) continue;
                        // thick where it is tied to the goo
                        float e = Mathf.Abs(2f * u - 1f);
                        r = t.R * (0.75f + 1.9f * e * e * e * e * e);
                    }
                    else r = t.R * (0.8f + 1.6f * a * a * a * a + 1.25f * Mathf.Exp(-(a * l) * (a * l) / (1.2f * S * S)));
                    // runs out thin where it lies on the goo
                    r *= Mathf.Clamp01(0.3f + u * l / (1.8f * S)); if (t.Kind == 1) r *= Mathf.Clamp01(0.3f + a * l / (1.8f * S));
                    Vector2 d = (w + side * (4f * (1f - 2f * u))) / l;
                    Dab(t.A + w * u + side * (4f * u * a), d, Mathf.Max(1.5f * step, r * seen), r * seen, 1f, t.Tone, 0f);
                }
            }
        }
    }
}
