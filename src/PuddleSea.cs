// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.25.0: the ocean of a puddle (Sea waves above 0).
    ///
    /// Sixteen waves of different lengths and directions are added up, each moving water to and fro as well as up and
    /// down, which makes crests sharp. They depend on nothing but the time, so a loop has no seam and a jump in Timeline
    /// shows what playing up to there would. The beach lies on the item's front side (+Z): a table over the distance to it
    /// says how each wave turns, shortens, rises and breaks there; the wash that runs up is one line along the beach.
    /// GooSea.cginc draws the same surface as SeaHeight works out here: change one, change the other.
    /// </summary>
    internal sealed partial class Puddle
    {
        public const int SeaN = 16, SeaSmallN = 10;
        private const int FoamN = 9, TabN = 256, WashN = 512, WashBack = 1, DampN = 48, DampMost = 300;
        private const int SeaCells = 250;           // of the drawn grid each way

        public bool Sea => E[Pm.SeaHigh] > 0f;

        private struct Wave { public float Kx, Kz, K, A, W, Ph, To, Break; public float Now; }
        private readonly Wave[] _w = new Wave[SeaN], _r = new Wave[SeaSmallN];
        private float _sigma, _seaLift, _seaUnder, _seaRim;
        private bool _shoreOn;
        private float _washM, _spanM, _slopeM, _filmM;

        // what the waves and the tables were made from
        private readonly float[] _seaWas = new float[16], _tabWas = new float[8];
        private float[] _tab = new float[0];        // (SeaN + 1) rows of TabN, 4 numbers each
        private float[] _wash = new float[0];
        private bool _tabSent;
        private Texture2D _tabTex, _washTex;
        private byte[] _tabRaw = new byte[0], _washRaw = new byte[0];

        // ------------------------------------------------------------------ ready-made seas

        public static readonly string[] SeaNames = { "Calm", "Rough", "Storm", "Beach", "Lagoon" };
        private static readonly Pm[] SeaSets = { Pm.SeaHigh, Pm.SeaLong, Pm.SeaMix, Pm.SeaSharp, Pm.SeaSmall, Pm.SeaWhite, Pm.SeaTrail, Pm.SeaLace, Pm.SeaBody, Pm.SeaShore, Pm.SeaBreak, Pm.SeaWash, Pm.PudDepth, Pm.PudSplashSize, Pm.ColR, Pm.ColG, Pm.ColB, Pm.Clear, Pm.SeaClear, Pm.SeaDry };
        private static readonly float[][] SeaValues =
        {
            new[] { 0.15f, 4f, 0.4f, 0.3f, 0.8f, 0.004f, 2f, 0.25f, 0.6f, 0f, 0.7f, 1.5f, 4f, 3f, 0.011f, 0.119f, 0.178f, 0.2f, 4f, 10f },
            new[] { 0.7f, 9f, 0.35f, 0.6f, 1.2f, 0.25f, 4f, 0.35f, 0.8f, 0f, 0.7f, 1.5f, 4f, 4f, 0.013f, 0.102f, 0.164f, 0.12f, 1.5f, 10f },
            new[] { 1.8f, 16f, 0.45f, 0.8f, 1.6f, 0.45f, 6f, 0.55f, 1f, 0f, 0.7f, 1.5f, 4f, 5f, 0.016f, 0.094f, 0.122f, 0.05f, 1f, 10f },
            new[] { 0.35f, 6f, 0.25f, 0.5f, 1f, 0.08f, 4f, 0.3f, 0.7f, 10f, 0.8f, 2.5f, 2f, 3.5f, 0.012f, 0.15f, 0.18f, 0.5f, 3f, 10f },
            new[] { 0.16f, 5f, 0.35f, 0.3f, 0.8f, 0.002f, 2f, 0.25f, 0.4f, 0f, 0.7f, 1.5f, 2f, 3f, 0.05f, 0.42f, 0.46f, 0.6f, 9f, 10f },
        };

        /// <summary>
        /// One of the seas of SeaNames for a puddle: its waves, foam, depth and colour, as big as its water has room for
        /// (its size stays). Beach: a rectangle on a floor.
        /// </summary>
        public static void PutSea(Emitter e, int which)
        {
            var v = SeaValues[which];
            float room = e.IsPainted ? 2f * Mathf.Min(e.Shape.Hx, e.Shape.Hz) : Mathf.Min(e[Pm.PudX], e[Pm.PudZ]);
            float by = Mathf.Clamp(room / ((which == 3 ? 3.5f : 2.5f) * v[1]), 0.02f, 1f);
            for (int i = 0; i < SeaSets.Length; i++)
            {
                Pm id = SeaSets[i];
                float to = v[i];
                if (id == Pm.SeaHigh || id == Pm.SeaLong || id == Pm.SeaLace || id == Pm.SeaShore || id == Pm.SeaWash || id == Pm.PudDepth || id == Pm.SeaClear) to *= by;
                else if (id == Pm.SeaTrail || id == Pm.SeaDry) to *= Mathf.Sqrt(by);
                else if (id == Pm.PudSplashSize) to = Mathf.Max(1.6f, to * Mathf.Sqrt(by));
                var d = Params.All[(int)id];
                e.P[(int)id] = Mathf.Clamp(to, d.Least, d.Most);
            }
            if (which == 3) { e.P[(int)Pm.PudRound] = 0f; e.P[(int)Pm.PudPaint] = 0f; e.P[(int)Pm.PudBottom] = 0f; }
        }

        // ------------------------------------------------------------------ time

        private double _seaT;
        private float _seaLoop, _cursorWas = -1f;

        /// <summary>The sea's time: Timeline's while it plays or its cursor is moved, else its own.</summary>
        private void SeaTime(GooSystem sys, float dt, bool playing)
        {
            float speed = Mathf.Max(0.01f, sys.SimSpeed);
            _seaLoop = TimelineClock.Installed ? TimelineClock.Duration * speed : 0f;
            bool first = sys.Capturing && !_captured;
            _captured = sys.Capturing;
            if (sys.Frozen && playing) return;
            if (TimelineClock.Installed)
            {
                float at = TimelineClock.PlaybackTime;
                bool moved = _cursorWas >= 0f && Mathf.Abs(at - _cursorWas) > 1e-5f;
                _cursorWas = at;
                // an export's first picture is taken before Timeline runs: from its cursor on, or it would not fit the loop
                if (playing || moved || first) { _seaT = (double)at * speed; return; }
            }
            if (!sys.Frozen) _seaT += dt;
        }

        private bool _captured;

        public void SeaFrame(GooSystem sys, float dt, bool playing) { SeaTime(sys, dt, playing); SeaSet(); FoamOn(dt); }

        /// <summary>For the tests: the time its waves are drawn for.</summary>
        public float SeaClock => (float)_seaT;

        // ------------------------------------------------------------------ the waves

        private bool _same;
        /// <summary>Notes one setting; _same is off once any of them is another than last time.</summary>
        private void Note(float[] was, int i, float now) { if (was[i] != now) { was[i] = now; _same = false; } }

        private static float Frac(double v) => (float)(v - System.Math.Floor(v));

        /// <summary>This frame's sea: the waves from the settings, where each is now, the beach.</summary>
        private void SeaSet()
        {
            float high = E[Pm.SeaHigh], len = Mathf.Max(0.05f, E[Pm.SeaLong]), shore = Mathf.Max(0f, E[Pm.SeaShore]), wash = Mathf.Max(0f, E[Pm.SeaWash]);
            shore = Mathf.Min(shore, 1.9f * Hz);
            wash = Mathf.Min(wash, 0.8f * Hz);
            _shoreOn = shore > 0f;
            float back = Mathf.Clamp01(shore / (0.5f * len));      // with a beach no waves run away from it
            _same = _seaMade > 0;
            Note(_seaWas, 1, len); Note(_seaWas, 2, E[Pm.SeaDir]); Note(_seaWas, 3, E[Pm.SeaMix]); Note(_seaWas, 6, E[Pm.SeaSpeed]); Note(_seaWas, 7, E[Pm.PudSeed]); Note(_seaWas, 8, back);
            if (!_same) _wayMade++;             // higher waves go the same way: the beach need not be worked out anew for them
            Note(_seaWas, 0, high); Note(_seaWas, 4, E[Pm.SeaSharp]); Note(_seaWas, 5, E[Pm.SeaSmall]);
            if (!_same) { Waves(high, len, back); _seaMade++; }
            for (int n = 0; n < SeaN; n++) _w[n].Now = Phase(ref _w[n]);
            for (int n = 0; n < SeaSmallN; n++) _r[n].Now = Phase(ref _r[n]);
            bool bottom = E[Pm.PudBottom] > 0.5f;
            _seaLift = bottom ? 0f : 2f;
            _seaUnder = bottom ? 0f : 0.0025f;
            float least = Mathf.Min(Hx, Hz);
            _seaRim = Painted ? Mathf.Min(0.07f, 0.9f * E.Shape.Wide) : Round ? Mathf.Min(0.75f * len, 0.4f * least) : bottom ? 0f : Mathf.Min(0.5f * len, 0.3f * least);
            _washM = wash; _spanM = wash + shore;
            _slopeM = Mathf.Tan(Mathf.Clamp(E[Pm.SeaSlope], 0f, 60f) * Mathf.Deg2Rad);
            _filmM = Mathf.Clamp(0.12f * _sigma, 0.003f, 0.03f);
            if (_shoreOn) { Beach(len, shore); Wash(len); }
        }

        private float Phase(ref Wave w)
        {
            // a whole number of times into a loop: no seam
            double turns = _seaLoop > 0.5f ? System.Math.Max(1.0, System.Math.Round(w.W * _seaLoop / 6.283185307)) * (_seaT / _seaLoop) : w.W * _seaT / 6.283185307;
            return 6.2831853f * Frac(turns) + w.Ph;
        }

        private float Turn(ref Wave w) => _seaLoop > 0.5f ? 6.2831853f * Mathf.Max(1f, Mathf.Round(w.W * _seaLoop / 6.2831853f)) / _seaLoop : w.W;

        private void Waves(float high, float len, float back)
        {
            uint st = (uint)(Mathf.RoundToInt(E[Pm.PudSeed]) * 2654435761u) ^ 0x7f4a7c15u;
            System.Func<float> rnd = () => { st ^= st << 13; st ^= st >> 17; st ^= st << 5; return (st & 0xffffff) / 16777216f; };
            for (int k = 0; k < 6; k++) rnd();
            float dir = E[Pm.SeaDir] * Mathf.Deg2Rad, mix = Mathf.Clamp01(E[Pm.SeaMix]), speed = Mathf.Max(0f, E[Pm.SeaSpeed]);
            float sa = 0f;
            for (int n = 0; n < SeaN; n++)
            {
                float r = 1.5f * Mathf.Pow(0.86f, n) * (1f + 0.06f * (rnd() - 0.5f)), l = len * r;
                // both sides in turn, the short ones further aside
                float side = ((n & 1) == 0 ? 1f : -1f) * (0.25f + 0.75f * rnd()) * Mathf.Lerp(0.55f, 1f, n / (SeaN - 1f));
                float a = dir + mix * side * 1.9f;
                float kx = Mathf.Sin(a), kz = Mathf.Cos(a);
                float amp = Mathf.Pow(r, 1.25f) * Mathf.Exp(-0.6f * r * r);
                if (kz < 0.15f) { amp *= 1f - back; }
                float k = 6.2831853f / l;
                _w[n] = new Wave { K = k, Kx = k * kx, Kz = k * kz, A = amp, W = speed * Mathf.Sqrt(G * k), Ph = 6.2831853f * rnd() };
                sa += 0.5f * amp * amp;
            }
            // Sea waves is the usual height from trough to crest: four standard deviations
            _sigma = 0.25f * high;
            float sk = 0f;
            if (sa <= 0f)
            {
                // all of them would run away from the beach: straight at it then
                for (int n = 0; n < SeaN; n++) { float r = 6.2831853f / (_w[n].K * len); _w[n].Kx = 0f; _w[n].Kz = _w[n].K; _w[n].A = Mathf.Pow(r, 1.25f) * Mathf.Exp(-0.6f * r * r); sa += 0.5f * _w[n].A * _w[n].A; }
            }
            float s = _sigma / Mathf.Sqrt(sa);
            for (int n = 0; n < SeaN; n++) { _w[n].A *= s; sk += 0.5f * _w[n].A * _w[n].A * _w[n].K * _w[n].K; }
            sk = Mathf.Sqrt(sk);
            // to and fro: crests at the point of folding over at Sharp crests 1, however low the waves are
            float q = Mathf.Clamp01(E[Pm.SeaSharp]) * Mathf.Min(6f, 0.3f / Mathf.Max(1e-5f, sk));
            float ba = 0f, bk = 0f, all = 0f;
            for (int n = 0; n < FoamN; n++) { ba += _w[n].A * _w[n].A; bk += _w[n].A * _w[n].A * _w[n].K * _w[n].K; }
            for (int n = 0; n < SeaN; n++)
            {
                _w[n].To = q * _w[n].A;
                _w[n].Break = n < FoamN ? 0.5f * _w[n].A / Mathf.Sqrt(ba) + 0.5f * _w[n].A * _w[n].K / Mathf.Sqrt(bk) : 0f;
                all += 0.5f * _w[n].Break * _w[n].Break;
            }
            for (int n = 0; n < FoamN; n++) _w[n].Break /= Mathf.Sqrt(all);
            // the small ones: only shaded
            float l0 = Mathf.Clamp(0.12f * len, 0.05f, 0.9f), slope = Mathf.Max(0f, E[Pm.SeaSmall]) * 0.054f;
            for (int n = 0; n < SeaSmallN; n++)
            {
                float k = 6.2831853f / (l0 * Mathf.Pow(0.74f, n) * (1f + 0.1f * (rnd() - 0.5f))), a = dir + (((n * 7) % SeaSmallN + rnd()) / SeaSmallN - 0.5f) * 3.6f;
                _r[n] = new Wave { K = k, Kx = k * Mathf.Sin(a), Kz = k * Mathf.Cos(a), A = slope, W = speed * Mathf.Sqrt(G * k), Ph = 6.2831853f * rnd() };
            }
        }

        // ------------------------------------------------------------------ the beach

        /// <summary>
        /// For each distance from the dry side: how a wave's phase, direction and height change over the shallows (its way
        /// along the beach stays, the way towards it gets shorter: so it turns to face the beach), and where the sea breaks.
        /// </summary>
        private void Beach(float len, float shore)
        {
            float strong = Mathf.Max(0f, E[Pm.SeaBreak]);
            _same = _tabWay == _wayMade;
            Note(_tabWas, 0, shore); Note(_tabWas, 1, _washM); Note(_tabWas, 3, len);
            bool way = !_same;
            _same &= _tabOf == _seaMade;
            Note(_tabWas, 2, strong);
            if (_same) return;
            _tabOf = _seaMade; _tabWay = _wayMade;
            int stride = TabN * 4;
            if (_tab.Length == 0) { _tab = new float[(SeaN + 1) * stride]; _tabOff = new float[SeaN * TabN * 2]; }
            float deep = 0.5f * len, ds = _spanM / TabN;
            if (way) _tabMade++;
            for (int n = 0; way && n < SeaN; n++)
            {
                float k0 = _w[n].K, kx = _w[n].Kx, kz0 = _w[n].Kz, ph = 0f, was = 0f;
                // from the sea in: outside, nothing changes
                for (int c = TabN - 1; c >= 0; c--)
                {
                    float d = Mathf.Max(0.004f * len, BeachDepth((c + 0.5f) * ds, shore, deep));
                    float kd = Mathf.Pow(k0 * d, 0.75f), th = (float)System.Math.Tanh(kd), k = k0 * Mathf.Pow(1f / th, 0.6666667f);
                    float to = BeachDepth(_spanM, shore, deep);
                    float kEnd = k0 * Mathf.Pow(1f / (float)System.Math.Tanh(Mathf.Pow(k0 * to, 0.75f)), 0.6666667f);
                    k *= k0 / kEnd;                 // exactly as outside where the shallows begin
                    float kz = Mathf.Sqrt(Mathf.Max(0.02f * k * k, k * k - kx * kx));
                    if (c == TabN - 1) was = kz0;
                    ph += (0.5f * (kz + was) - kz0) * (c == TabN - 1 ? 0.5f * ds : ds);
                    was = kz;
                    float x2 = 2f * k * d, half = 0.5f * (1f + x2 / (x2 > 40f ? 1e9f : (float)System.Math.Sinh(x2)));
                    float ks = Mathf.Sqrt(k / k0 / (2f * half));
                    int o = n * stride + c * 4;
                    // the last place stands for all of the open sea
                    bool sea = c == TabN - 1;
                    _tab[o] = sea ? 0f : ph; _tab[o + 1] = sea ? kz0 : kz;
                    int w = (n * TabN + c) * 2;
                    _tabOff[w] = sea ? 1f : ks; _tabOff[w + 1] = sea ? 1f : k0 / k;
                }
            }
            int last = SeaN * stride;
            for (int c = 0; c < TabN; c++)
            {
                float d = BeachDepth((c + 0.5f) * ds, shore, deep), v = 0f;
                for (int n = 0; n < SeaN; n++) { float a = _w[n].A * _tabOff[(n * TabN + c) * 2]; v += 0.5f * a * a; }
                // the higher Breakers, the higher waves rise before they break, and the harder they lean forward
                float h = 4f * Mathf.Sqrt(v), can = Mathf.Max(1e-5f, (0.5f + 0.35f * strong) * d);
                float full = h / can, rise = 1f + 0.45f * strong * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 1f, full));
                float by = rise / Mathf.Pow(1f + Mathf.Pow(full, 4f), 0.25f);
                float fade = Mathf.Clamp01((c + 0.5f - _washM / ds) / 6f);
                by *= fade;
                if (c == TabN - 1) by = 1f;
                float breaks = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.05f, full)) * Mathf.Clamp01(2f * strong);
                for (int n = 0; n < SeaN; n++)
                {
                    int o = n * stride + c * 4, w = (n * TabN + c) * 2;
                    _tab[o + 2] = _tabOff[w] * by;
                    _tab[o + 3] = Mathf.Min(_tab[o + 2], _tabOff[w + 1] * Mathf.Min(1f, by));
                }
                int q = last + c * 4;
                _tab[q] = h / (4f * _sigma) * by;
                _tab[q + 1] = breaks;
                _tab[q + 2] = Mathf.Min(0.75f, 0.7f * strong) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.9f, full));
                _tab[q + 3] = d;
            }
            _tabSent = false;
        }

        private int _seaMade, _wayMade, _tabOf = -1, _tabWay = -1;
        private float[] _tabOff;            // each wave's height and to and fro there, before any of them breaks

        /// <summary>How deep the shallows are for the waves, m: half a wave's length where they begin.</summary>
        private float BeachDepth(float s, float shore, float deep) => s <= _washM ? 0f : deep * Mathf.Pow(Mathf.Min(1f, (s - _washM) / shore), 1.4f);

        private static float Hash(float x, float s) { double v = System.Math.Sin(x * 127.1 + s * 311.7) * 43758.5453; return Frac(v); }
        private static float Noise(float x, float s)
        {
            float i = Mathf.Floor(x), f = x - i;
            f = f * f * (3f - 2f * f);
            return Mathf.Lerp(Hash(i, s), Hash(i + 1f, s), f);
        }

        // the wash's unevenness along the beach: how late a wave comes and how far it runs, and how each wave lies there
        private float[] _wLate = new float[0], _wMuch, _wPh;
        private int _washOf = -1, _washTab = -1, _tabMade;
        private float _washHx = -1f, _washBx, _washBz;
        private static float[] _runUp;            // how far up a wave is in the course of its way: 0 as its crest comes in

        /// <summary>
        /// How far up the beach the water is along it, now and over the last seconds: each long wave that comes in runs
        /// up fast and drains slowly.
        /// </summary>
        private void Wash(float len)
        {
            const int Many = 6;
            if (_wash.Length == 0)
            {
                _wash = new float[WashN * 4]; _wLate = new float[WashN]; _wMuch = new float[WashN]; _wPh = new float[WashN * Many];
            }
            if (_runUp == null)
            {
                var run = new float[1025];
                for (int i = 0; i <= 1024; i++) { float t = i / 1024f; run[i] = t < 0.34f ? Mathf.Sin(1.5707963f * t / 0.34f) : 0.5f + 0.5f * Mathf.Cos(3.1415927f * (t - 0.34f) / 0.66f); }
                _runUp = run;
            }
            if (_washOf != _wayMade || _washTab != _tabMade || _washHx != Hx || _washBx != _boxX || _washBz != _boxZ)
            {
                _washOf = _wayMade; _washTab = _tabMade; _washHx = Hx; _washBx = _boxX; _washBz = _boxZ; _dampTo = long.MinValue;
                int col = Mathf.Clamp((int)(_washM / _spanM * TabN), 0, TabN - 1);
                float z = Hz - _washM + _boxZ;
                for (int i = 0; i < WashN; i++)
                {
                    float x = ((i + 0.5f) / WashN * 2f - 1f) * Hx + _boxX;
                    _wLate[i] = 2.2f * Noise(x / (0.9f * len), 3f) + 0.9f * Noise(x / (0.27f * len), 5f);
                    _wMuch[i] = 0.7f + 0.3f * Noise(x / (0.6f * len), 9f) + 0.12f * Noise(x / (0.12f * len), 11f);
                    for (int n = 0; n < Many; n++) _wPh[i * Many + n] = Frac(-(_w[n].Kx * x + _w[n].Kz * z + _tab[n * TabN * 4 + col * 4] + _wLate[i]) / 6.2831853f);
                }
            }
            float all = 0f, dt = 0.34f * Mathf.Max(0.6f, 6.2831853f / Mathf.Max(0.05f, _w[2].W));
            for (int n = 0; n < Many; n++) all += _w[n].A;
            // for each step back: the place of every wave in its course, and its share
            for (int j = 0; j <= WashBack; j++)
            {
                float back = j == 0 ? 0f : (j - 0.9f) * dt;
                for (int n = 0; n < Many; n++) { _wAt[j * Many + n] = Frac((_w[n].Now - Turn(ref _w[n]) * back) / 6.2831853f); _wBy[n] = _w[n].A / all; }
            }
            Damp();
            ParallelFor.Run(WashN, _washing ?? (_washing = Washing), 64);
        }

        // The sand the water leaves dries where it lies. How high the water stood along the beach is kept for fixed moments
        // of the sea's time (so a place's edge never wanders), over as long as sand stays wet; a place is as wet as the
        // youngest of them that reached it. All of it is worked out from the time, the kept heights only save doing it again.
        private float[] _sandHigh = new float[0];
        private byte[] _dampRaw = new byte[0];
        private Texture2D _dampTex;
        private readonly float[] _dampAt = new float[DampMost * 6], _dampLeft = new float[DampMost];
        private long _dampTo = long.MinValue, _dampFrom;
        private int _dampCount, _dampNew;
        private double _dampStep;

        private void Damp()
        {
            const int Many = 6;
            float dry = Mathf.Max(0.05f, E[Pm.SeaDry]), beat = 6.2831853f / Mathf.Max(0.05f, _w[2].W);
            double step = System.Math.Max(System.Math.Min(0.1, beat / 16.0), dry / (DampMost - 2.0));
            if (_seaLoop > 0.5f) step = _seaLoop / System.Math.Max(1.0, System.Math.Floor(_seaLoop / step));      // the loop's end is its start here too
            int count = Mathf.Clamp((int)(dry / step) + 1, 1, DampMost);
            if (_sandHigh.Length == 0) { _sandHigh = new float[WashN * DampMost]; _dampRaw = new byte[WashN * DampN]; }
            if (step != _dampStep || count != _dampCount) { _dampStep = step; _dampCount = count; _dampTo = long.MinValue; }
            long at = (long)System.Math.Floor(_seaT / step);
            _dampNew = at >= _dampTo && at - _dampTo < count && _dampTo != long.MinValue ? (int)(at - _dampTo) : count;
            _dampTo = at;
            for (int j = 0; j < count; j++)
            {
                float age = (float)(_seaT - (at - j) * step);
                _dampLeft[j] = Mathf.Pow(Mathf.Clamp01(1f - age / dry), 1.3f);
                if (j < _dampNew) for (int n = 0; n < Many; n++) _dampAt[j * Many + n] = Frac((_w[n].Now - Turn(ref _w[n]) * age) / 6.2831853f);
            }
        }

        private System.Action<int, int> _washing;

        private unsafe void Washing(int from, int to)
        {
            const int Many = 6;
            fixed (float* run = _runUp, phs = _wPh, ats = _wAt, by = _wBy, o0 = _wash, kept = _sandHigh, olds = _dampAt, lefts = _dampLeft)
            fixed (byte* raw = _dampRaw)
            {
                float* wet = stackalloc float[DampN + 1];
                for (int i = from; i < to; i++)
                {
                    float* ph = phs + i * Many, o = o0 + i * 4;
                    float now = 0f, before = 0f, much = _wMuch[i];
                    for (int j = 0; j <= WashBack; j++)
                    {
                        float* at = ats + j * Many;
                        float v = 0f;
                        for (int n = 0; n < Many; n++) { float t = ph[n] + at[n]; if (t >= 1f) t -= 1f; v += by[n] * run[(int)(t * 1024f)]; }
                        v = (v - 0.22f) / 0.62f * much;
                        v = 0.04f + 0.96f * (v < 0f ? 0f : v > 1f ? 1f : v);
                        if (j == 0) now = v; else if (j == 1) before = v;
                    }
                    o[0] = o[1] = now * _washM;
                    o[2] = Mathf.Clamp01(0.35f + 2.2f * (now - before)); o[3] = 0f;

                    float* mine = kept + i * DampMost;
                    for (int j = 0; j < _dampNew; j++)
                    {
                        float* at = olds + j * Many;
                        float v = 0f;
                        for (int n = 0; n < Many; n++) { float t = ph[n] + at[n]; if (t >= 1f) t -= 1f; v += by[n] * run[(int)(t * 1024f)]; }
                        v = (v - 0.22f) / 0.62f * much;
                        long k = (_dampTo - j) % DampMost; if (k < 0) k += DampMost;
                        mine[k] = 0.04f + 0.96f * (v < 0f ? 0f : v > 1f ? 1f : v);
                    }
                    for (int r = 0; r <= DampN; r++) wet[r] = 0f;
                    // from now back: only what stood higher than all since then left sand that has been drying longer
                    float top = 0f;
                    long slot = _dampTo % DampMost; if (slot < 0) slot += DampMost;
                    for (int j = -1; j < _dampCount; j++)
                    {
                        float v = (j < 0 ? now : mine[slot]) * DampN, left = j < 0 ? 1f : lefts[j];
                        if (j >= 0 && --slot < 0) slot += DampMost;
                        if (v <= top) continue;
                        for (int r = (int)top; r < v && r < DampN; r++)
                        {
                            float c = v - r;
                            c = (c < 1f ? c : 1f) * left;
                            if (c > wet[r]) wet[r] = c;
                        }
                        top = v;
                        if (top >= DampN) break;
                    }
                    for (int r = 0; r < DampN; r++) raw[r * WashN + i] = (byte)(wet[r] * 255f + 0.5f);
                }
            }
        }

        private readonly float[] _wAt = new float[(WashBack + 1) * 6], _wBy = new float[6];

        // ------------------------------------------------------------------ the surface at a point

        /// <summary>How far inside its edge a place is, m, as SeaIn in GooPuddle.cginc.</summary>
        private float SeaIn(float x, float z)
        {
            if (Painted) return E.Shape.At(x, z);
            if (Round)
            {
                float u = x / Hx, v = z / Hz, a = Mathf.Atan2(v, u), r = 1f;
                if (!_oval) { if (a < 0f) a += 6.2831853f; float t = a * (RadN / 6.2831853f); int i = Mathf.Min((int)t, RadN - 1); r = _rad[i] + (_rad[i + 1] - _rad[i]) * (t - i); }
                return (r - Mathf.Sqrt(u * u + v * v)) * Mathf.Min(Hx, Hz);
            }
            return Mathf.Min(Hx - Mathf.Abs(x), _shoreOn && z > 0f ? 1e3f : Hz - Mathf.Abs(z));
        }

        private float SeaRimAt(float x, float z)
        {
            if (_seaRim <= 0f) return 1f;
            float d = Mathf.Clamp01(SeaIn(x, z) / _seaRim);
            return d * d * (3f - 2f * d);
        }

        private float Tab(int row, float s, int ch)
        {
            float u = Mathf.Clamp(s / _spanM * TabN - 0.5f, 0f, TabN - 1.001f);
            int i = (int)u, o = row * TabN * 4 + i * 4 + ch;
            u -= i;
            return _tab[o] + (_tab[o + 4] - _tab[o]) * u;
        }

        private float WashAt(float x, int ch)
        {
            float u = Mathf.Clamp((x / Hx * 0.5f + 0.5f) * WashN - 0.5f, 0f, WashN - 1.001f);
            int i = (int)u, o = i * 4 + ch;
            u -= i;
            return _wash[o] + (_wash[o + 4] - _wash[o]) * u;
        }

        private static float[] _sine;

        private static float[] Sine()
        {
            if (_sine != null) return _sine;
            var s = new float[1024 + 256 + 2];
            for (int i = 0; i < s.Length; i++) s[i] = (float)System.Math.Sin(i * (6.283185307179586 / 1024));
            return _sine = s;
        }

        /// <summary>Water that rests at (x, z): how far it is moved aside, how high, and how fast it goes aside (m/s).</summary>
        private unsafe void SeaAt(float x, float z, out float dx, out float dz, out float h, out float vx, out float vz)
        {
            float ax = 0f, az = 0f, ah = 0f, bx = 0f, bz = 0f, qx = x + _boxX, qz = z + _boxZ, lean = 0f, u = 0f;
            int col = 0;
            bool shore = _shoreOn;
            if (shore)
            {
                u = (Hz - z) / _spanM * TabN - 0.5f;
                u = u < 0f ? 0f : u > TabN - 1.001f ? TabN - 1.001f : u;
                col = (int)u; u -= col;
                lean = Tab(SeaN, Hz - z, 2);
            }
            fixed (float* sine = Sine(), tab = _tab)
            fixed (Wave* ws = _w)
                for (int n = 0; n < SeaN; n++)
                {
                    Wave* w = ws + n;
                    float ph = w->Kx * qx + w->Kz * qz - w->Now, a = w->A, b = w->To, kz = w->Kz, m = w->K;
                    if (shore)
                    {
                        float* t = tab + (n * TabN + col) * 4;
                        ph += t[0] + (t[4] - t[0]) * u; kz = t[1] + (t[5] - t[1]) * u; a *= t[2] + (t[6] - t[2]) * u; b *= t[3] + (t[7] - t[3]) * u;
                        m = (float)System.Math.Sqrt(w->Kx * w->Kx + kz * kz);
                    }
                    float c = ph * (1024f / 6.2831853f);
                    int i;
                    if (lean != 0f)
                    {
                        i = (int)c; if (c < i) i--;
                        float g = c - i; i = (i & 1023) + 256;
                        c -= lean * (1024f / 6.2831853f) * (sine[i] + (sine[i + 1] - sine[i]) * g);
                    }
                    i = (int)c; if (c < i) i--;
                    float f = c - i; i &= 1023;
                    float sn = sine[i] + (sine[i + 1] - sine[i]) * f, cs = sine[i + 256] + (sine[i + 257] - sine[i + 256]) * f, ex = w->Kx / m, ez = kz / m;
                    ah += a * cs;
                    ax -= ex * b * sn; az -= ez * b * sn;
                    // the water under a crest goes with the wave, whatever Sharp crests draws
                    float v = a * w->W * cs;
                    bx += ex * v; bz += ez * v;
                }
            float rim = SeaRimAt(x, z);
            dx = ax * rim; dz = az * rim; h = ah; vx = bx * rim; vz = bz * rim;
        }

        /// <summary>How high the sea stands over the item's plane at a place of it, as drawn; and how fast its water goes aside.</summary>
        public float SeaHeight(float x, float z, out float vx, out float vz) { float gx = 0f, gz = 0f; return SeaHeight(x, z, out vx, out vz, ref gx, ref gz, 1e-8f); }

        /// <summary>gx, gz: a first guess how far aside the water there was moved, and then how far it was.</summary>
        private float SeaHeight(float x, float z, out float vx, out float vz, ref float gx, ref float gz, float close)
        {
            // where the water rests that is there now
            float px = x - gx, pz = z - gz, dx, dz, h;
            SeaAt(px, pz, out dx, out dz, out h, out vx, out vz);
            for (int k = 0; k < 14; k++)
            {
                float ex = x - (px + dx), ez = z - (pz + dz);
                if (ex * ex + ez * ez < close) break;
                float f = k < 5 ? 1f : 0.6f;
                px += f * ex; pz += f * ez;
                SeaAt(px, pz, out dx, out dz, out h, out vx, out vz);
            }
            gx = dx; gz = dz;
            float s = Hz - z, rim = SeaRimAt(px, pz), part = _shoreOn ? Tab(SeaN, s, 0) : 1f;
            float y = (h + _seaLift * _sigma * part) * rim;
            if (_seaUnder > 0f && y < 0f) y = -_seaUnder * (1f - Mathf.Exp(y / _seaUnder));
            if (_shoreOn && s < _washM + 0.35f * (_spanM - _washM))
            {
                float behind = s - (_washM - WashAt(x, 0)), sand = (_washM - s) * _slopeM, film = _filmM * (1f - Mathf.Exp(-Mathf.Max(0f, behind) / 0.2f));
                if (s < _washM) y = sand + Mathf.Max(0.0015f, film);
                else y = Mathf.Max(y, Mathf.Min(0f, sand) + film * Mathf.Exp(-(s - _washM) / 0.3f));
            }
            return y;
        }

        /// <summary>Is there water there now: not on the dry part of a beach.</summary>
        public bool SeaWet(float x, float z) => !_shoreOn || Hz - z > _washM - WashAt(x, 0);

        /// <summary>The highest its water may come over the item's plane, m, and the lowest.</summary>
        public float SeaMost => 1.45f * (4.5f + _seaLift) * _sigma + (_shoreOn ? _washM * _slopeM : 0f) + 0.05f;

        public float SeaHeight(float x, float z) { float a, b; return SeaHeight(x, z, out a, out b); }

        // ------------------------------------------------------------------ bodies in it

        private const float PatchM = 3f, PatchRim = 0.8f;       // half as wide as the ripples' patch, and its rim where they die down, m
        /// <summary>The ripples lie in a patch of the sea: its middle and half sizes (the whole water without one).</summary>
        public bool Patch;
        public float Ox, Oz, Wx, Wz;
        private float _wantX, _wantZ;

        /// <summary>How deep the water is for ripples, m: those a body makes are short, and run slowly on the deepest sea.</summary>
        private float WaveDepth => Sea ? Mathf.Clamp(Depth, 0.03f, 0.15f) : Depth;

        /// <summary>The patch goes along with the bodies, by whole cells, and stays within the water.</summary>
        private void PatchIn()
        {
            float x = Mathf.Clamp(Mathf.Abs(_wantX - Ox) > 0.6f ? _wantX : Ox, Wx - Hx, Hx - Wx), z = Mathf.Clamp(Mathf.Abs(_wantZ - Oz) > 0.6f ? _wantZ : Oz, Wz - Hz, Hz - Wz);
            if (Nx < 3 || !Patch) { Ox = x; Oz = z; return; }
            float dx = 2f * Wx / Nx, dz = 2f * Wz / Nz;
            int i = Mathf.RoundToInt((x - Ox) / dx), j = Mathf.RoundToInt((z - Oz) / dz);
            if (i == 0 && j == 0) return;
            Ox += i * dx; Oz += j * dz;
            H = Shifted(H, i, j); Hp = Shifted(Hp, i, j);
            if (_fo.Length == Nx * Nz) _fo = Shifted(_fo, i, j);
            for (int n = 0; n < _nWas; n++) if (_cellsWas[n] < _covWas.Length) _covWas[_cellsWas[n]] = 0f;
            _nWas = 0; _quiet = true; _sent = false;
            _shapeWas = new Vector4(-1, -1, -1, -1); _shapeVer = -1;
        }

        private float[] Shifted(float[] a, int di, int dj)
        {
            var o = new float[a.Length];
            for (int j = Mathf.Max(0, -dj); j < Mathf.Min(Nz, Nz - dj); j++)
                for (int i = Mathf.Max(0, -di); i < Mathf.Min(Nx, Nx - di); i++) o[j * Nx + i] = a[(j + dj) * Nx + i + di];
            return o;
        }

        private void PatchShore()
        {
            for (int j = 0; j < Nz; j++)
                for (int i = 0; i < Nx; i++)
                {
                    float d = Mathf.Min(Mathf.Min(i, Nx - 1 - i) * _dx, Mathf.Min(j, Nz - 1 - j) * _dz);
                    if (d >= PatchRim) continue;
                    if (_nShore >= _shore.Length) { System.Array.Resize(ref _shore, _nShore * 2 + 256); System.Array.Resize(ref _shoreBy, _shore.Length); }
                    float by = 1f - d / PatchRim;
                    _shore[_nShore] = j * Nx + i; _shoreBy[_nShore++] = by * by;
                }
        }

        // the sea's height and its water's speed round the bodies that cross it, on a grid of a few cm
        private float[] _uh = new float[0], _uvx, _uvz;
        private float _ux, _uz, _uc = 1f;
        private int _unx, _unz;
        private System.Action<int, int> _under;

        /// <summary>For the tests: places of that grid worked out in the last frame.</summary>
        public int SeaPlaces;

        private void SeaUnder(bool any)
        {
            _unx = _unz = 0; SeaPlaces = 0;
            if (!any) return;
            float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f, most = SeaMost + 0.1f;
            bool first = true;
            float fx = 0f, fz = 0f;
            for (int k = 0; k < _cand.Count; k++)
            {
                Vector3 lo = _cand[k].BMin, hi = _cand[k].BMax, half = 0.5f * (hi - lo);
                float x, z, y;
                Local(0.5f * (lo + hi), out x, out z, out y);
                float rx = Mathf.Abs(Right.x) * half.x + Mathf.Abs(Right.y) * half.y + Mathf.Abs(Right.z) * half.z, rz = Mathf.Abs(Fwd.x) * half.x + Mathf.Abs(Fwd.y) * half.y + Mathf.Abs(Fwd.z) * half.z,
                    ry = Mathf.Abs(Up.x) * half.x + Mathf.Abs(Up.y) * half.y + Mathf.Abs(Up.z) * half.z;
                if (y - ry > most || y + ry < -most || Mathf.Abs(x) - rx > Hx || Mathf.Abs(z) - rz > Hz) continue;
                // the patch looks after the first body and what is near it
                if (first) { first = false; fx = x; fz = z; }
                else if (Mathf.Abs(x - fx) > 1.5f * PatchM || Mathf.Abs(z - fz) > 1.5f * PatchM) continue;
                x0 = Mathf.Min(x0, x - rx); x1 = Mathf.Max(x1, x + rx); z0 = Mathf.Min(z0, z - rz); z1 = Mathf.Max(z1, z + rz);
            }
            if (first) return;
            _wantX = 0.5f * (x0 + x1); _wantZ = 0.5f * (z0 + z1);
            x0 = Mathf.Max(x0 - 0.1f, Ox - Wx); x1 = Mathf.Min(x1 + 0.1f, Ox + Wx); z0 = Mathf.Max(z0 - 0.1f, Oz - Wz); z1 = Mathf.Min(z1 + 0.1f, Oz + Wz);
            if (x1 <= x0 || z1 <= z0) return;
            _uc = Mathf.Max(0.04f, Mathf.Max(x1 - x0, z1 - z0) / 60f);
            _ux = x0; _uz = z0;
            _unx = Mathf.CeilToInt((x1 - x0) / _uc) + 1; _unz = Mathf.CeilToInt((z1 - z0) / _uc) + 1;
            int n = _unx * _unz;
            if (_uh.Length < n) { _uh = new float[n + 256]; _uvx = new float[n + 256]; _uvz = new float[n + 256]; }
            SeaPlaces = n;
            ParallelFor.Run(n, _under ?? (_under = Under), 32);
        }

        private void Under(int from, int to)
        {
            float gx = 0f, gz = 0f;
            // there and back, so that the place before is always a neighbour
            for (int k = from; k < to; k++)
            {
                int j = k / _unx, i = k % _unx, at = (j & 1) == 0 ? k : j * _unx + _unx - 1 - i;
                _uh[at] = SeaHeight(_ux + (at - j * _unx) * _uc, _uz + j * _uc, out _uvx[at], out _uvz[at], ref gx, ref gz, 2.5e-7f);
            }
        }

        /// <summary>The sea's height at a place: from the grid round the bodies, or worked out.</summary>
        private float SeaQuick(float x, float z) { float h; return SeaNear(x, z, out h) ? h : SeaHeight(x, z); }

        /// <summary>The same from the grid alone. False: the place is not on it.</summary>
        private bool SeaNear(float x, float z, out float h)
        {
            float u = (x - _ux) / _uc, v = (z - _uz) / _uc;
            h = 0f;
            if (!(u >= 0f && v >= 0f && u < _unx - 1 && v < _unz - 1)) return false;
            int i = (int)u, j = (int)v, k = j * _unx + i;
            u -= i; v -= j;
            h = (_uh[k] * (1f - u) + _uh[k + 1] * u) * (1f - v) + (_uh[k + _unx] * (1f - u) + _uh[k + _unx + 1] * u) * v;
            return true;
        }

        // foam round bodies, over the ripples' cells, 0 to 1
        private float[] _fo = new float[0], _foNew = new float[0];
        private bool _foamy, _foSent;
        private Texture2D _foTex;
        private byte[] _foRaw = new byte[0];

        /// <summary>
        /// Water that runs past a body, or a body through it: white round it, and a wave's crest that hits it splashes.
        /// `now`: how much of the cell the body covers.
        /// </summary>
        private void Washed(GooSystem sys, int cell, float now, float vx, float vz, float v0, float area, float amount, float dt, ref int room)
        {
            if (now <= 0f || _unx < 2) return;
            float x = (cell % Nx + 0.5f) * _dx - Wx + Ox, z = (cell / Nx + 0.5f) * _dz - Wz + Oz;
            int i = Mathf.Clamp(Mathf.RoundToInt((x - _ux) / _uc), 0, _unx - 1), j = Mathf.Clamp(Mathf.RoundToInt((z - _uz) / _uc), 0, _unz - 1), k = j * _unx + i;
            float hard = _shoreOn ? 1f + 0.8f * Tab(SeaN, Hz - z, 1) : 1f;      // broken water comes faster
            float wx = _uvx[k] * hard, wz = _uvz[k] * hard, rx = wx - vx, rz = wz - vz, rel = Mathf.Sqrt(rx * rx + rz * rz);
            float much = E[Pm.SeaBody];
            if (much > 0f)
            {
                float f = Mathf.Clamp01((rel - 0.08f) / 0.6f) * now * much;
                if (_fo.Length == H.Length && f > 0f) { _fo[cell] = Mathf.Min(1f, _fo[cell] + 9f * f * dt); _foamy = true; }
            }
            float over = rel - 0.6f * v0;
            // only the crest: the water that draws back from a trough does not splash
            if (amount <= 0f || over <= 0f || _uh[k] < 0.4f * _sigma + _seaLift * _sigma * 0.5f) return;
            Splash(sys, cell, -rx * 0.4f, over * 0.55f, -rz * 0.4f, Mathf.Min(0.3f + 1.9f * rel, 4.5f), over * now * area * amount * 12f * dt, ref room);
        }

        /// <summary>That foam spreads a little and dies down.</summary>
        private void FoamOn(float dt)
        {
            int n = Nx * Nz;
            if (_fo.Length != n) { _fo = new float[n]; _foNew = new float[n]; _foamy = false; _foSent = false; }
            if (!_foamy || dt <= 0f) return;
            float keep = Mathf.Exp(-dt / Mathf.Max(0.1f, 0.4f * E[Pm.SeaTrail])), mix = Mathf.Min(0.2f, 0.004f * dt / Mathf.Min(_dx * _dx, _dz * _dz)), most = 0f;
            for (int j = 1; j < Nz - 1; j++)
                for (int k = j * Nx + 1; k < j * Nx + Nx - 1; k++)
                {
                    float a = _fo[k], b = (a + mix * (_fo[k - 1] + _fo[k + 1] + _fo[k - Nx] + _fo[k + Nx] - 4f * a)) * keep;
                    if (b < 0.002f) b = 0f;
                    _foNew[k] = b;
                    if (b > most) most = b;
                }
            var t = _fo; _fo = _foNew; _foNew = t;
            _foamy = most > 0f; _foSent = false;
        }

        // ------------------------------------------------------------------ drawing

        private static readonly int SeaAId = Shader.PropertyToID("_SeaA"), SeaBId = Shader.PropertyToID("_SeaB"), SeaRId = Shader.PropertyToID("_SeaR"), SeaPId = Shader.PropertyToID("_SeaP"), SeaHId = Shader.PropertyToID("_SeaH"),
            SeaFId = Shader.PropertyToID("_SeaF"), SeaSId = Shader.PropertyToID("_SeaS"), SeaTId = Shader.PropertyToID("_SeaT"), SeaGxId = Shader.PropertyToID("_SeaGx"), SeaGzId = Shader.PropertyToID("_SeaGz"), SeaOId = Shader.PropertyToID("_SeaO"),
            SeaTabId = Shader.PropertyToID("_SeaTab"), SeaWashId = Shader.PropertyToID("_SeaWash"), SeaMapId = Shader.PropertyToID("_SeaMap"), SeaBodyId = Shader.PropertyToID("_SeaBody"), SeaLaceId = Shader.PropertyToID("_SeaLace"), SeaDampId = Shader.PropertyToID("_SeaDamp");
        private readonly Vector4[] _va = new Vector4[SeaN], _vb = new Vector4[SeaN], _vr = new Vector4[SeaSmallN];
        private Material _foamMat;
        private RenderTexture _foamMap;

        /// <summary>
        /// One axis of the grid: v from -1 to 1 goes to half * v, or drawn together round c: x = c + A sinh(B (v - v0)), with
        /// cells of about `fine` m there. Its ends stay the ends.
        /// </summary>
        private static Vector4 Warp(float half, float c, float fine)
        {
            float dv = 2f / SeaCells;
            c = Mathf.Clamp(c, -0.999f * half, 0.999f * half);
            if (half * dv <= fine) return new Vector4(half, 0f, 0f, half);
            float lo = 1e-3f, hi = 12f, a = half, v0 = 0f;
            for (int i = 0; i < 26; i++)
            {
                float b = 0.5f * (lo + hi);
                double t = System.Math.Tanh(b) * c / half;
                v0 = (float)(0.5 * System.Math.Log((1.0 + t) / (1.0 - t)) / b);
                a = (float)(half / (0.5 * (System.Math.Sinh(b * (1f - v0)) + System.Math.Sinh(b * (1f + v0)))));
                if (a * b * dv > fine) lo = b; else hi = b;
            }
            // the middle of the sinh shifted so that both ends fit
            float bb = 0.5f * (lo + hi);
            return new Vector4((half - c) / (float)System.Math.Sinh(bb * (1f - v0)), bb, v0, half);
        }

        private void SeaShow(Shader foam, Texture lace)
        {
            float len = Mathf.Max(0.05f, E[Pm.SeaLong]);
            for (int n = 0; n < SeaN; n++)
            {
                var w = _w[n];
                _va[n] = new Vector4(w.Kx, w.Kz, w.K, w.A);
                _vb[n] = new Vector4(w.Now, Turn(ref w), w.To, w.Break);
            }
            for (int n = 0; n < SeaSmallN; n++) _vr[n] = new Vector4(_r[n].Kx, _r[n].Kz, _r[n].A, _r[n].Now);
            // the grid: fine under the camera, or at the edge next to it
            float cx = 0f, cz = 0f, cy = 3f;
            var cam = GooSystem.SceneCamera();
            if (cam != null) Local(cam.transform.position, out cx, out cz, out cy);
            float ox = Mathf.Max(0f, Mathf.Abs(cx) - Hx), oz = Mathf.Max(0f, Mathf.Abs(cz) - Hz);
            float fine = 0.012f + 0.012f * Mathf.Sqrt(cy * cy + ox * ox + oz * oz);
            Vector4 gx = Warp(Hx, cx, fine), gz = Warp(Hz, cz, fine);
            float white = Mathf.Max(0f, E[Pm.SeaWhite]);
            var p = new Vector4(_boxX, _boxZ, _seaLift, _seaUnder);
            var h = new Vector4(_sigma, _seaRim, Mathf.Max(0.02f, Depth), E[Pm.SeaSmall]);
            var f = new Vector4(white <= 0f ? 9f : Mathf.Lerp(3.1f, 0.4f, Mathf.Sqrt(Mathf.Min(1f, white))), Mathf.Max(0.05f, E[Pm.SeaTrail]), 1f / (6f * Mathf.Max(0.02f, E[Pm.SeaLace])), E[Pm.SeaBody]);
            var s = new Vector4(_shoreOn ? 1f : 0f, _washM, Mathf.Max(0.01f, _spanM), _slopeM);
            var t = new Vector4(_filmM, 0.45f / len, 2f / SeaCells, Mathf.Max(0.02f, E[Pm.SeaClear]));
            if (_shoreOn)
            {
                Put(ref _tabTex, _tab, ref _tabRaw, TabN, SeaN + 1, !_tabSent);
                Put(ref _washTex, _wash, ref _washRaw, WashN, 1, true);
                if (_dampTex == null) _dampTex = new Texture2D(WashN, DampN, TextureFormat.Alpha8, false, true) { name = "StringGooSeaDamp", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                if (_dampRaw.Length > 0) { _dampTex.LoadRawTextureData(_dampRaw); _dampTex.Apply(false, false); }
                _tabSent = true;
            }
            for (int k = 0; k < 2; k++)
            {
                var m = k == 0 ? _mat : _foamMat;
                if (k == 1)
                {
                    if (foam == null) break;
                    if (m == null) m = _foamMat = new Material(foam) { hideFlags = HideFlags.HideAndDontSave };
                }
                m.SetVectorArray(SeaAId, _va); m.SetVectorArray(SeaBId, _vb); m.SetVectorArray(SeaRId, _vr);
                m.SetVector(SeaPId, p); m.SetVector(SeaHId, h); m.SetVector(SeaFId, f); m.SetVector(SeaSId, s); m.SetVector(SeaTId, t);
                m.SetVector(SeaGxId, gx); m.SetVector(SeaGzId, gz);
                if (_shoreOn) { m.SetTexture(SeaTabId, _tabTex); m.SetTexture(SeaWashId, _washTex); }
            }
            if (_shoreOn) _mat.SetTexture(SeaDampId, _dampTex);
            _mat.SetVector(SeaOId, new Vector4(Ox, Oz, Wx, Wz));
            if (_fo.Length == Nx * Nz)
            {
                if (_foTex == null || _foTex.width != Nx || _foTex.height != Nz)
                {
                    if (_foTex != null) Object.Destroy(_foTex);
                    _foTex = new Texture2D(Nx, Nz, TextureFormat.RFloat, false, true) { name = "StringGooSeaBody", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                    _foRaw = new byte[Nx * Nz * 4];
                    _foSent = false;
                }
                if (!_foSent) { System.Buffer.BlockCopy(_fo, 0, _foRaw, 0, _foRaw.Length); _foTex.LoadRawTextureData(_foRaw); _foTex.Apply(false, false); _foSent = true; }
                _mat.SetTexture(SeaBodyId, _foTex);
            }
            _mat.SetTexture(SeaLaceId, lace);
            if (_foamMat == null) return;
            if (_foamMap == null) _foamMap = new RenderTexture(512, 512, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { name = "StringGooSeaFoam", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, useMipMap = false };
            if (!_foamMap.IsCreated()) _foamMap.Create();
            var was = RenderTexture.active;
            Graphics.Blit(null, _foamMap, _foamMat, 0);
            RenderTexture.active = was;
            _mat.SetTexture(SeaMapId, _foamMap);
        }

        private static void Put(ref Texture2D tex, float[] from, ref byte[] raw, int w, int h, bool now)
        {
            if (tex == null)
            {
                tex = new Texture2D(w, h, TextureFormat.RGBAFloat, false, true) { name = "StringGooSea", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                now = true;
            }
            if (!now) return;
            if (raw.Length != w * h * 16) raw = new byte[w * h * 16];
            System.Buffer.BlockCopy(from, 0, raw, 0, raw.Length);
            tex.LoadRawTextureData(raw);
            tex.Apply(false, false);
        }

        private void SeaGone()
        {
            if (_tabTex != null) Object.Destroy(_tabTex);
            if (_washTex != null) Object.Destroy(_washTex);
            if (_dampTex != null) Object.Destroy(_dampTex);
            _dampTex = null;
            if (_foTex != null) Object.Destroy(_foTex);
            _foTex = null;
            if (_foamMat != null) Object.Destroy(_foamMat);
            if (_foamMap != null) { _foamMap.Release(); Object.Destroy(_foamMap); }
            _tabTex = _washTex = null; _foamMat = null; _foamMap = null;
        }
    }
}
