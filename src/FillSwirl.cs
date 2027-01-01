// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 1.0.4: whirls in the goo of a fill with depth (Swirl). Some lie beside each other and turn against each other, wander,
    /// die down and come up elsewhere. What stirs them: the pump, the swinging of the shape, dents.
    ///
    /// All of them together are one flow without sources, on a small grid, that is 0 where the goo ends and at the wall:
    /// it stirs goo, but piles none up and pushes none out. It carries the blobs along without being a speed of theirs, so
    /// goo that sticks swirls too.
    /// </summary>
    internal sealed partial class FillSim
    {
        /// <summary>S: how much of it is to be seen; Turn: how far it has turned, rad; Wound: how far its arms are wound up, 1 = as a snail's shell.</summary>
        public struct Whirl { public Vector2 P; public float R, Way, Age, Life, Turn, S, Wound; }
        private const int MostWhirls = 24;
        private readonly Whirl[] _wh = new Whirl[MostWhirls];
        private int _whN;
        private float _zeal;                         // how much they were stirred up
        private float _stirs;                        // by what happened since the last step

        /// <summary>For the tests: how strong they are now.</summary>
        public float Zeal => _zeal;
        public int Whirls => _whN;
        public Whirl[] Wh => _wh;

        private const int Sq = 34;
        private int _qw, _qh;
        private float _qk;
        private Vector2 _q0;
        private float[] _qc = new float[0], _qm = new float[0], _qp = new float[0];
        private Vector2[] _qv = new Vector2[0];
        private bool _swirls;
        private float _runs = 1f;                    // how easily it is stirred: 1 = like water, thick goo less

        /// <summary>Something stirred it: `much` 0..1.</summary>
        private void Stirred(float much) { _stirs = Mathf.Max(_stirs, much); }

        private void Whirling(ref FillCfg c, float dt)
        {
            _swirls = false;
            if (c.Swirl <= 0f) { _whN = 0; _zeal = _stirs = 0f; return; }
            float thick = Mathf.Clamp01(c.Thick);
            _runs = 1f / (1f + 3f * thick * thick * thick);
            float keep = 0.45f * Mathf.Clamp01(c.Keep), want = Mathf.Max(keep, Mathf.Clamp01(_stirs));
            _stirs = 0f;
            _zeal += (want - _zeal) * (1f - Mathf.Exp(-dt * (want > _zeal ? 6f : 0.9f * (1f + 1.5f * thick * thick))));
            // calmed down: what was stirred in stays to be seen
            if (_zeal < 0.012f && keep <= 0f) { _zeal = 0f; return; }
            if (Count < 40) { _whN = 0; return; }
            _still = 0;
            float body = Mathf.Sqrt(Mathf.Min(Goo, Shape.Area)), r0 = body * Mathf.Lerp(0.15f, 0.45f, Mathf.Clamp01(c.Whirl)) * (1f + 0.3f * thick * thick);
            Cover();
            // as many as there is room for
            int most = Mathf.Clamp(Mathf.RoundToInt(0.62f * body * body / (r0 * r0)), 2, MostWhirls);
            for (int i = 0; i < _whN; i++)
            {
                // the slower it turns, the longer it lasts
                _wh[i].Age += dt * Mathf.Clamp01(0.15f + 3f * _zeal) * Mathf.Lerp(0.5f, 1f, _runs);
                if (_wh[i].Age >= _wh[i].Life) { _wh[i--] = _wh[--_whN]; }
            }
            if (_whN < most) Rise(r0, true);
            // the first ones come all at once, some of them younger than others
            if (_whN < most / 2) for (int k = 0; k < most && _whN < most; k++) Rise(r0, false);
            Flow(c.Swirl * _zeal * _runs, dt);
            for (int i = 0; i < _whN; i++)
            {
                // the others carry it along
                Vector2 to = _wh[i].P + 0.6f * Swirl(_wh[i].P) * dt;
                if (Covered(to) > 0.5f) _wh[i].P = to; else _wh[i].Age += 2f * dt;
            }
            _swirls = true;
        }

        /// <summary>A new one where there is most room, turning against those beside it.</summary>
        private void Rise(float r0, bool young)
        {
            if (_whN >= MostWhirls) return;
            float best = -1f; Vector2 at = Vector2.zero;
            for (int k = 0; k < 14; k++)
            {
                int j = Mathf.Min(Count - 1, (int)(Rnd() * Count));
                if (A[j].Jet != 0 || A[j].D < 0.45f * r0) continue;
                Vector2 p = A[j].P;
                float near = 9f * r0;
                for (int i = 0; i < _whN; i++) near = Mathf.Min(near, (_wh[i].P - p).magnitude);
                near *= Covered(p);
                if (near > best) { best = near; at = p; }
            }
            if (best < 0.75f * r0) return;
            float sum = 0f;
            for (int i = 0; i < _whN; i++) sum += _wh[i].Way / (0.1f * r0 * r0 + (_wh[i].P - at).sqrMagnitude);
            float life = 4f + 4f * Rnd();
            _wh[_whN++] = new Whirl { P = at, R = r0 * (0.6f + 0.8f * Rnd()), Way = sum == 0f ? (Rnd() < 0.5f ? -1f : 1f) : -Mathf.Sign(sum), Life = life, Turn = 6.2831853f * Rnd(), Age = young ? 0f : life * 0.6f * Rnd(), Wound = 0.3f + 0.15f * Rnd() };
        }

        /// <summary>Where there is goo, evened out: 0 at its edges and at the wall.</summary>
        private void Cover()
        {
            Vector2 lo = Shape.Min, hi = Shape.Max;
            float cell = Mathf.Max(hi.x - lo.x, hi.y - lo.y) / Sq;
            _qk = 1f / cell; _q0 = lo - new Vector2(2f * cell, 2f * cell);
            _qw = Mathf.CeilToInt((hi.x - lo.x) * _qk) + 5; _qh = Mathf.CeilToInt((hi.y - lo.y) * _qk) + 5;
            int n = _qw * _qh;
            if (_qc.Length < n) { _qc = new float[n]; _qm = new float[n]; _qp = new float[n]; _qv = new Vector2[n]; }
            System.Array.Clear(_qc, 0, n);
            // a layer as the wall holds it is goo enough
            float one = Each * _qk * _qk / Mathf.Max(0.05f, 0.6f * Mathf.Min(1f, Mathf.Clamp(Now.Layer, 0.05f, 1.5f)));
            for (int i = 0; i < Count; i++)
            {
                if (A[i].Jet != 0) continue;
                float fx = Mathf.Clamp((A[i].P.x - _q0.x) * _qk, 0f, _qw - 1.01f), fy = Mathf.Clamp((A[i].P.y - _q0.y) * _qk, 0f, _qh - 1.01f);
                int x = (int)fx, y = (int)fy, k = y * _qw + x;
                fx -= x; fy -= y;
                _qc[k] += one * (1f - fx) * (1f - fy); _qc[k + 1] += one * fx * (1f - fy); _qc[k + _qw] += one * (1f - fx) * fy; _qc[k + _qw + 1] += one * fx * fy;
            }
            for (int k = 0; k < n; k++) _qc[k] = Mathf.Min(1.2f, _qc[k]);
            for (int pass = 0; pass < 2; pass++)
            {
                System.Array.Clear(_qm, 0, n);
                for (int y = 1; y < _qh - 1; y++)
                    for (int x = 1; x < _qw - 1; x++)
                    {
                        int k = y * _qw + x;
                        _qm[k] = 0.25f * _qc[k] + 0.125f * (_qc[k - 1] + _qc[k + 1] + _qc[k - _qw] + _qc[k + _qw]) + 0.0625f * (_qc[k - _qw - 1] + _qc[k - _qw + 1] + _qc[k + _qw - 1] + _qc[k + _qw + 1]);
                    }
                var t = _qc; _qc = _qm; _qm = t;
            }
            for (int k = 0; k < n; k++) { float q = Mathf.Clamp01((_qc[k] - 0.5f) / 0.42f); _qc[k] = q * q * (3f - 2f * q); }
        }

        private float Covered(Vector2 p)
        {
            int x = Mathf.Clamp((int)((p.x - _q0.x) * _qk + 0.5f), 0, _qw - 1), y = Mathf.Clamp((int)((p.y - _q0.y) * _qk + 0.5f), 0, _qh - 1);
            return _qc[y * _qw + x];
        }

        internal static float Spin = 5.5f;           // rad/s in the middle of one, at full strength

        private void Flow(float strong, float dt)
        {
            int n = _qw * _qh;
            System.Array.Clear(_qp, 0, n);
            for (int i = 0; i < _whN; i++)
            {
                Whirl h = _wh[i];
                // comes up and dies down
                float u = h.Age / h.Life, s = Mathf.Clamp01(4f * u) * Mathf.Clamp01(3f * (1f - u)), far = 1.5f * h.R, one = 1f / (far * far);
                // its arms turn as the goo does half way out
                _wh[i].S = s * s * (3f - 2f * s);
                _wh[i].Turn = Mathf.Repeat(h.Turn + h.Way * strong * Spin * 0.75f * s * dt, 6.2831853f);
                // the middle turns faster than the rim: so it is wound up, thick goo less far
                _wh[i].Wound += (Mathf.Lerp(0.72f, 1.3f, _runs) * (0.7f + 0.6f * Mathf.Repeat(h.R * 7919f, 1f)) - h.Wound) * (1f - Mathf.Exp(-0.3f * strong * Spin * s * dt));
                s *= 0.5f * h.R * h.R * h.Way * strong * Spin;
                float cx = (h.P.x - _q0.x) * _qk, cy = (h.P.y - _q0.y) * _qk, rk = far * _qk, cell2 = one / (_qk * _qk);
                int x0 = Mathf.Max(1, (int)(cx - rk)), x1 = Mathf.Min(_qw - 2, (int)(cx + rk) + 1), y0 = Mathf.Max(1, (int)(cy - rk)), y1 = Mathf.Min(_qh - 2, (int)(cy + rk) + 1);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float q = 1f - ((x - cx) * (x - cx) + (y - cy) * (y - cy)) * cell2;
                        if (q > 0f) _qp[y * _qw + x] += s * q * q * q;
                    }
            }
            for (int k = 0; k < n; k++) _qp[k] *= _qc[k];
            float half = 0.5f * _qk;
            System.Array.Clear(_qv, 0, n);
            for (int y = 1; y < _qh - 1; y++)
                for (int x = 1; x < _qw - 1; x++)
                {
                    int k = y * _qw + x;
                    _qv[k] = new Vector2(_qp[k + _qw] - _qp[k - _qw], _qp[k - 1] - _qp[k + 1]) * half;
                }
        }

        /// <summary>How fast it is stirred there, m/s.</summary>
        internal Vector2 Swirl(Vector2 p)
        {
            float fx = (p.x - _q0.x) * _qk, fy = (p.y - _q0.y) * _qk;
            if (!(fx > 0f && fy > 0f && fx < _qw - 1.01f && fy < _qh - 1.01f)) return Vector2.zero;
            int x = (int)fx, y = (int)fy, k = y * _qw + x;
            fx -= x; fy -= y;
            Vector2 a = _qv[k], b = _qv[k + 1], c = _qv[k + _qw], d = _qv[k + _qw + 1];
            float u = (1f - fx) * (1f - fy), v = fx * (1f - fy), w = (1f - fx) * fy, z = fx * fy;
            return new Vector2(a.x * u + b.x * v + c.x * w + d.x * z, a.y * u + b.y * v + c.y * w + d.y * z);
        }

        private void MoveWhirls() { for (int i = 0; i < _whN; i++) _wh[i].P = Shape.Moved(_wh[i].P); }

        private void WriteWhirlFrame(System.IO.BinaryWriter w)
        {
            w.Write((byte)_whN);
            for (int i = 0; i < _whN; i++) { W(w, _wh[i].P); w.Write(_wh[i].R); w.Write(_wh[i].Way > 0f); w.Write(_wh[i].Turn); w.Write(Byte(_wh[i].S)); w.Write(Byte(0.5f * _wh[i].Wound)); }
        }

        private void ReadWhirlFrame(System.IO.BinaryReader r)
        {
            int n = r.ReadByte();
            _whN = 0;
            for (int i = 0; i < n; i++)
            {
                var h = new Whirl { P = V2(r), R = r.ReadSingle(), Way = r.ReadBoolean() ? 1f : -1f, Turn = r.ReadSingle(), S = r.ReadByte() / 255f, Wound = r.ReadByte() / 127.5f, Life = 5f, Age = 1.5f };
                if (_whN < MostWhirls) _wh[_whN++] = h;
            }
        }

        public void WriteWhirls(System.IO.BinaryWriter w)
        {
            w.Write(_zeal); w.Write(_whN);
            for (int i = 0; i < _whN; i++) { W(w, _wh[i].P); w.Write(_wh[i].R); w.Write(_wh[i].Way); w.Write(_wh[i].Age); w.Write(_wh[i].Life); w.Write(_wh[i].Turn); w.Write(_wh[i].S); w.Write(_wh[i].Wound); }
        }

        public void ReadWhirls(System.IO.BinaryReader r)
        {
            _zeal = r.ReadSingle();
            int n = r.ReadInt32();
            _whN = 0;
            for (int i = 0; i < n; i++)
            {
                var h = new Whirl { P = V2(r), R = r.ReadSingle(), Way = r.ReadSingle(), Age = r.ReadSingle(), Life = r.ReadSingle(), Turn = r.ReadSingle(), S = r.ReadSingle(), Wound = r.ReadSingle() };
                if (_whN < MostWhirls) _wh[_whN++] = h;
            }
        }
    }
}
