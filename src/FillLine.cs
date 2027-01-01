// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 1.0.4: the middle line of a balloon that tips over at its neck: it bends along the first part of its length, and the
    /// rest stays straight, so the body keeps its shape. Where it bends it gets longer on the outer side instead of folding
    /// over itself on the inner one, and past a right angle the bow is wide enough for the body to hang beside the opening.
    ///
    /// Places are told as sideways / along, as in the shape standing straight.
    /// </summary>
    internal sealed class FillLine
    {
        private const int K = 96;
        public const int Halves = 65;
        private readonly float[] _cx = new float[K + 1], _cy = new float[K + 1], _dx = new float[K + 1], _dy = new float[K + 1];
        /// <summary>Half its width, from the opening to the far end.</summary>
        public readonly float[] Half = new float[Halves];
        private float _len = 1f, _hang, _wide = 1f;
        public float Len => _len;

        /// <summary>`Half` is filled in already.</summary>
        public void Make(ref FillCfg c)
        {
            _len = c.Length;
            _hang = c.Hang * c.Length;
            _wide = Mathf.Max(0.002f, 0.5f * Mathf.Max(Mathf.Max(c.W1, c.W2), Mathf.Max(c.W3, c.W4)));
            float tip = c.Tip * Mathf.Deg2Rad, bend = c.Bend * Mathf.Deg2Rad, part = Mathf.Clamp(c.Neck, 0.08f, 1f), h = 1f / K, most = 0f;
            for (int i = 0; i < Halves; i++) most = Mathf.Max(most, Half[i]);
            float x = 0f, y = 0f, turned = 0f;
            _cx[0] = _cy[0] = 0f; _dx[0] = 0f; _dy[0] = 1f;
            for (int k = 1; k <= K; k++)
            {
                float t = (k - 0.5f) * h, q = 2f * t / part - 1f, bow = q < 1f ? tip * 1.25f / part * (1f - q * q * q * q) : 0f;     // rad per length
                float mid = turned + 0.5f * bow * h, far = Mathf.Clamp01((Mathf.Abs(mid) - 1.05f) / 1.05f);
                far = far * far * (3f - 2f * far);
                float w = Mathf.Lerp(Wide(t), most, far) * 1.05f / _len, longer = Mathf.Sqrt(1f + bow * bow * w * w);
                float a = bend * t + mid, step = _len * h * longer;
                x += Mathf.Sin(a) * step; y += Mathf.Cos(a) * step;
                turned += bow * h;
                a = bend * k * h + turned;
                _cx[k] = x; _cy[k] = y; _dx[k] = Mathf.Sin(a); _dy[k] = Mathf.Cos(a);
            }
        }

        /// <summary>Half its width at this part of its length, 0..1.</summary>
        public float Wide(float t)
        {
            float at = Mathf.Clamp01(t) * (Halves - 1);
            int k = Mathf.Min(Halves - 2, (int)at);
            return Half[k] + (Half[k + 1] - Half[k]) * (at - k);
        }

        /// <summary>From the shape standing straight to where that is.</summary>
        public Vector2 Out(float x, float y)
        {
            float w = x / _wide;
            y -= _hang * w * w;
            if (y <= 0f) return new Vector2(x, y);
            float at = y / _len * K;
            if (at >= K) { y -= _len; return new Vector2(_cx[K] + _dx[K] * y + _dy[K] * x, _cy[K] + _dy[K] * y - _dx[K] * x); }
            int k = (int)at;
            at -= k;
            float dx = _dx[k] + (_dx[k + 1] - _dx[k]) * at, dy = _dy[k] + (_dy[k + 1] - _dy[k]) * at;
            return new Vector2(_cx[k] + (_cx[k + 1] - _cx[k]) * at + dy * x, _cy[k] + (_cy[k + 1] - _cy[k]) * at - dx * x);
        }

        private float Along(int k, Vector2 p) => (p.x - _cx[k]) * _dx[k] + (p.y - _cy[k]) * _dy[k];
        private float Side(int k, Vector2 p) => (p.x - _cx[k]) * _dy[k] - (p.y - _cy[k]) * _dx[k];

        /// <summary>The way back. Where two parts lie beside each other: the one it is nearer to the middle of.</summary>
        public Vector2 In(Vector2 p)
        {
            const int Leap = 6;
            float best = 1e9f, x = 0f, y = 0f, f0 = Along(0, p);
            if (f0 <= 0f) { x = p.x; y = p.y; best = Mathf.Abs(x) / (Wide(0f) + 1e-4f) - y / _len * 8f; }
            for (int k = 0; k < K; k += Leap)
            {
                float f1 = Along(k + Leap, p);
                if (f0 > 0f && f1 <= 0f)
                {
                    float far = Mathf.Abs(Side(k + Leap / 2, p)) / (Wide((k + 0.5f * Leap) / K) + 1e-4f);
                    if (far < best)
                    {
                        best = far;
                        int i = k; float a = f0, b = f1;
                        for (int j = k + 1; j <= k + Leap; j++) { b = j == k + Leap ? f1 : Along(j, p); if (b <= 0f) { i = j - 1; break; } a = b; }
                        float u = a / Mathf.Max(1e-12f, a - b), dx = 0f, dy = 1f, ex = 0f, ey = 0f;
                        for (int turn = 0; turn < 2; turn++)
                        {
                            dx = _dx[i] + (_dx[i + 1] - _dx[i]) * u; dy = _dy[i] + (_dy[i + 1] - _dy[i]) * u;
                            ex = p.x - _cx[i] - (_cx[i + 1] - _cx[i]) * u; ey = p.y - _cy[i] - (_cy[i + 1] - _cy[i]) * u;
                            if (turn == 0) u = Mathf.Clamp01(u + (ex * dx + ey * dy) / Mathf.Max(1e-9f, a - b));
                        }
                        x = (ex * dy - ey * dx) / Mathf.Max(1e-6f, dx * dx + dy * dy); y = (i + u) / K * _len;
                    }
                }
                f0 = f1;
            }
            if (f0 > 0f)
            {
                float side = Side(K, p), far = Mathf.Max(Mathf.Abs(side) / _wide, 0.5f) + f0 / _len * 4f;
                if (far < best) { x = side; y = _len + f0; }
            }
            float w = x / _wide;
            return new Vector2(x, y + _hang * w * w);
        }
    }
}
