// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.10.0: a puddle or bath: a thin plane of liquid at a source's item, which ripples.
    ///
    /// The ripples are a height field (the wave equation on a grid). What stirs it: drops of goo or rain that fall
    /// into its area (they vanish into it), the meshes on its own Surfaces list where they cross its surface, and,
    /// drawn on top and not simulated, a few gentle idle waves. Plane colliders and the floor never stir it.
    /// </summary>
    internal sealed partial class Puddle
    {
        public readonly Emitter E;
        public int Nx, Nz;
        public float Hx, Hz;                    // half sizes, m
        public Vector3 C, Right, Fwd, Up;       // middle, its axes and its normal
        public bool Round;                      // 0.12.0: a puddle (an oval, its edge uneven), else a rectangle
        public float Corner;                    // a rectangle's rounded corners, m
        public bool Painted;                    // 0.20.0: its shape is painted by hand (then Round is on too: its rim is shallow)
        private float _boxX, _boxZ;                 // painted: where the box's middle is, from the source
        private const int RadN = 512;
        // a puddle's outline: its radius (1 = the oval of its sizes) at RadN + 1 angles round it
        private readonly float[] _rad = new float[RadN + 1];
        // the same for the shader: (amount, phase) of the waves on the outline, 2nd to 6th, and its scale
        private Vector4 _h0, _h1, _h2 = new Vector4(0, 0, 1, 0);
        private int[] _outside = new int[0];
        private int _nOutside;
        private bool _oval = true;
        private Vector4 _shapeWas = new Vector4(-1, -1, -1, -1);
        private float _shapeWas2 = -1;
        public float[] H = new float[0], Hp = new float[0];
        private float[] _occ = new float[0], _occWas = new float[0];
        private bool _hadOcc;
        private float _dx, _dz;

        private GameObject _go;
        private Mesh _mesh;
        private Material _mat;
        private Texture2D _tex;
        private byte[] _raw = new byte[0];
        private int _meshNx = -1, _meshNz = -1;

        // for the tests
        public int Caught, Touching;
        public float LastStir;
        public bool Asleep => !_awake;
        // 0.18.0: a still puddle sleeps: its waves are not worked out and not sent to the graphics card
        private bool _awake = true, _sent;
        private float[] _rowMost = new float[0];
        private const float Nothing = 1e-6f;       // m: a wave nobody can see

        public Puddle(Emitter e) { E = e; }

        private static readonly int TexId = Shader.PropertyToID("_PudTex"), MaskId = Shader.PropertyToID("_PudMask"), SizeId = Shader.PropertyToID("_PudSize"), ColId = Shader.PropertyToID("_PudCol"),
            ParId = Shader.PropertyToID("_PudPar"), ShapeId = Shader.PropertyToID("_PudShape"), H0 = Shader.PropertyToID("_PudH0"), H1 = Shader.PropertyToID("_PudH1"), H2 = Shader.PropertyToID("_PudH2"), W0 = Shader.PropertyToID("_PudW0"), W1 = Shader.PropertyToID("_PudW1"), W2 = Shader.PropertyToID("_PudW2"),
            IdleId = Shader.PropertyToID("_PudIdle"), DeepId = Shader.PropertyToID("_PudDeep"), TimeId = Shader.PropertyToID("_PudTime");
        private float _boxFor;
        private int _queue = 3000;

        /// <summary>Where it is and how fine: from the source's item and its settings. False: nowhere this frame.</summary>
        public bool Place()
        {
            if (!E.Src.Ok) return false;
            Vector3 r, f;
            E.Src.Frame(out r, out f);
            Right = r; Fwd = f; Up = -E.Src.Dir;
            C = E.Src.Pos;
            bool was = Painted;
            Painted = E.IsPainted;
            if (Painted)
            {
                var s = E.Shape;
                if (!s.Fit(E[Pm.PudUneven], Mathf.RoundToInt(E[Pm.PudSeed]))) return false;
                // the box moved or grew: the waves stay where they are
                if (was && !Patch && _shapeOf == s && _shapeVer != -1 && Nx > 0 && (s.Hx != Hx || s.Hz != Hz || s.Cx != _boxX || s.Cz != _boxZ)) Move(s);
                Hx = s.Hx; Hz = s.Hz; _boxX = s.Cx; _boxZ = s.Cz;
                C += Right * _boxX + Fwd * _boxZ;
                Round = true;
            }
            else
            {
            Hx = 0.5f * E[Pm.PudX]; Hz = 0.5f * E[Pm.PudZ];
            _boxX = _boxZ = 0f;
            Round = E[Pm.PudRound] > 0.5f;
            }
            Corner = Round ? 0f : Mathf.Clamp01(E[Pm.PudCorner]) * Mathf.Min(Hx, Hz);
            // 0.25.0: the ripples of a big sea lie in a patch round the bodies, else they are as wide as the water
            bool patch = Sea && Mathf.Max(Hx, Hz) > 1.05f * PatchM;
            Wx = patch ? Mathf.Min(Hx, PatchM) : Hx; Wz = patch ? Mathf.Min(Hz, PatchM) : Hz;
            if (patch) PatchIn(); else Ox = Oz = 0f;
            if (patch != Patch) { Patch = patch; Nx = 0; _shapeWas = new Vector4(-1, -1, -1, -1); _shapeVer = -1; }
            int nx, nz;
            Cells(Wx, Wz, out nx, out nz);
            if (nx != Nx || nz != Nz)
            {
                Nx = nx; Nz = nz;
                H = new float[Nx * Nz]; Hp = new float[Nx * Nz];
                _occ = new float[Nx * Nz]; _occWas = new float[Nx * Nz];
                _hadOcc = false;
                _awake = true; _sent = false;
            }
            _dx = 2f * Wx / Nx; _dz = 2f * Wz / Nz;
            if (Painted) PaintedOutline(); else { _shapeVer = -1; Outline(); }
            return true;
        }

        /// <summary>How many cells it has each way.</summary>
        private void Cells(float hx, float hz, out int nx, out int nz)
        {
            int most = Mathf.Clamp(Mathf.RoundToInt(E[Pm.PudDetail]), 32, 256);
#if !KKS
            // a mesh in KK (Unity 5.6) has 65,535 corners at most: 254 x 254, a square puddle of 253 cells a side
            most = Mathf.Min(most, 253);
#endif
            nx = hx >= hz ? most : Mathf.Max(8, Mathf.RoundToInt(most * hx / hz));
            nz = hz >= hx ? most : Mathf.Max(8, Mathf.RoundToInt(most * hz / hx));
        }

        // ------------------------------------------------------------------ painted (0.20.0)

        private PuddleShape _shapeOf;
        private int _shapeVer = -1;
        private float _shapeUneven, _shapeHx, _shapeHz, _shapeCx, _shapeCz;
        private int _shapeSeed, _shapeN;
        private Texture2D _mask;
        private byte[] _maskRaw = new byte[0];
        private bool _maskSent;
        private float _shoreWide = 0.05f;

        /// <summary>The cells outside a painted shape, made again when it or the grid changed.</summary>
        private void PaintedOutline()
        {
            var s = E.Shape;
            int seed = Mathf.RoundToInt(E[Pm.PudSeed]), n = Nx * 7919 + Nz;
            float un = E[Pm.PudUneven];
            if (_shapeOf == s && _shapeVer == s.Version && _shapeUneven == un && _shapeSeed == seed && _shapeN == n && _shapeHx == Hx && _shapeHz == Hz && _shapeCx == _boxX && _shapeCz == _boxZ) return;
            bool moved = _shapeOf != s || _shapeN != n || _shapeHx != Hx || _shapeHz != Hz || _shapeCx != _boxX || _shapeCz != _boxZ;
            _shapeOf = s; _shapeVer = s.Version; _shapeUneven = un; _shapeSeed = seed; _shapeN = n;
            _shapeHx = Hx; _shapeHz = Hz; _shapeCx = _boxX; _shapeCz = _boxZ;
            Settle(moved);
            // the oval or rectangle is worked out anew when it is that again
            _shapeWas = new Vector4(-1, -1, -1, -1);
            Outside();
            _maskSent = false;
        }

        /// <summary>The waves that run now, put into the grid of a new box.</summary>
        private void Move(PuddleShape s)
        {
            int nx, nz;
            Cells(s.Hx, s.Hz, out nx, out nz);
            var h = new float[nx * nz]; var p = new float[nx * nz];
            if (_awake)
            {
                float dx = 2f * s.Hx / nx, dz = 2f * s.Hz / nz;
                for (int j = 1; j < nz - 1; j++)
                    for (int i = 1; i < nx - 1; i++)
                    {
                        float x = (s.Cx - s.Hx + (i + 0.5f) * dx - _boxX + Hx) * Nx / (2f * Hx) - 0.5f, z = (s.Cz - s.Hz + (j + 0.5f) * dz - _boxZ + Hz) * Nz / (2f * Hz) - 0.5f;
                        if (!(x >= 0f && z >= 0f && x < Nx - 1 && z < Nz - 1)) continue;
                        int a = (int)x, b = (int)z, k = b * Nx + a;
                        x -= a; z -= b;
                        h[j * nx + i] = (H[k] * (1f - x) + H[k + 1] * x) * (1f - z) + (H[k + Nx] * (1f - x) + H[k + Nx + 1] * x) * z;
                        p[j * nx + i] = (Hp[k] * (1f - x) + Hp[k + 1] * x) * (1f - z) + (Hp[k + Nx] * (1f - x) + Hp[k + Nx + 1] * x) * z;
                    }
            }
            Nx = nx; Nz = nz;
            H = h; Hp = p;
            _occ = new float[nx * nz]; _occWas = new float[nx * nz];
            _hadOcc = false;
            _sent = false;
        }

        /// <summary>The shape for the shader: how far inside each place is, and how deep.</summary>
        private void Mask()
        {
            var s = E.Shape;
            if (_maskSent && _mask != null) return;
            if (_mask == null || _mask.width != s.Nx || _mask.height != s.Nz)
            {
                if (_mask != null) Object.Destroy(_mask);
                _mask = new Texture2D(s.Nx, s.Nz, TextureFormat.RGFloat, false, true) { name = "StringGooPuddleShape", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                _maskRaw = new byte[8 * s.Nx * s.Nz];
            }
            unsafe
            {
                int n = s.Nx * s.Nz;
                fixed (float* d = s.D, w = s.Bowl)
                fixed (byte* raw = _maskRaw)
                {
                    float* o = (float*)raw;
                    for (int k = 0; k < n; k++) { o[2 * k] = d[k]; o[2 * k + 1] = w[k]; }
                }
            }
            _mask.LoadRawTextureData(_maskRaw);
            _mask.Apply(false, false);
            _maskSent = true;
        }

        /// <summary>
        /// 0.12.0: its shape, made again only when something it depends on changed: a puddle's outline (an oval whose
        /// radius wanders a little round it, from Uneven edge and Outline, scaled so its widest point touches the sizes)
        /// and the cells outside it, which the waves never reach.
        /// </summary>
        private void Outline()
        {
            float uneven = Round ? Mathf.Clamp01(E[Pm.PudUneven]) : 0f;
            int seed = Mathf.RoundToInt(E[Pm.PudSeed]);
            var key = new Vector4(Round ? 1f : 0f, Hx, Hz, Corner);
            float key2 = uneven * 1000f + seed + (Nx * 7919f + Nz) * 1e4f;
            if (key == _shapeWas && key2 == _shapeWas2) return;
            _shapeWas = key; _shapeWas2 = key2;
            // the waves on the outline: from the seed, smaller the more of them round it
            float[] amp = new float[7], ph = new float[7];
            uint st = (uint)(seed * 2654435761u) ^ 0x9e3779b9u;
            System.Func<float> rnd = () => { st ^= st << 13; st ^= st >> 17; st ^= st << 5; return (st & 0xffffff) / 16777216f; };
            for (int k = 0; k < 4; k++) rnd();
            for (int k = 2; k <= 6; k++) { amp[k] = (0.6f + 0.4f * rnd()) / k; ph[k] = 6.2831853f * rnd(); }
            float most = 0f;
            for (int i = 0; i < RadN; i++)
            {
                float a = 6.2831853f * i / RadN, f = 0f;
                for (int k = 2; k <= 6; k++) f += amp[k] * Mathf.Cos(k * a + ph[k]);
                most = Mathf.Max(most, Mathf.Abs(f));
            }
            float b = uneven > 0f && most > 1e-6f ? 0.45f * uneven / most : 0f;
            // the outline as wide as the sizes at its widest
            float top = 0f;
            for (int i = 0; i < RadN; i++)
            {
                float a = 6.2831853f * i / RadN, r = 1f;
                for (int k = 2; k <= 6; k++) r += b * amp[k] * Mathf.Cos(k * a + ph[k]);
                _rad[i] = r;
                top = Mathf.Max(top, r);
            }
            float scale = b > 0f ? 1f / top : 1f;
            for (int i = 0; i < RadN; i++) _rad[i] = b > 0f ? _rad[i] * scale : 1f;
            _rad[RadN] = _rad[0];
            _oval = b <= 0f;
            float m = b * scale;
            _h0 = new Vector4(m * amp[2], ph[2], m * amp[3], ph[3]);
            _h1 = new Vector4(m * amp[4], ph[4], m * amp[5], ph[5]);
            _h2 = new Vector4(m * amp[6], ph[6], scale, 0f);
            Outside();
        }

        /// <summary>The cells outside its shape, and those of its shallow rim.</summary>
        private void Outside()
        {
            if (_outside.Length < Nx * Nz) _outside = new int[Nx * Nz];
            _nOutside = 0;
            for (int j = 0; j < Nz; j++)
            {
                float z = (j + 0.5f) * _dz - Wz + Oz;
                for (int i = 0; i < Nx; i++) if (!Inside((i + 0.5f) * _dx - Wx + Ox, z)) _outside[_nOutside++] = j * Nx + i;
            }
            Shore();
            _sent = false;
            if (_nOutside > 0) for (int c = 0; c < _nOutside; c++) { H[_outside[c]] = 0f; Hp[_outside[c]] = 0f; }
        }

        /// <summary>For the tests: cells outside the shape, and the largest wave height there.</summary>
        public int OutsideCells => _nOutside;
        public float MostOutside()
        {
            float m = 0f;
            for (int c = 0; c < _nOutside; c++) m = Mathf.Max(m, Mathf.Abs(H[_outside[c]]));
            return m;
        }

        public void Calm()
        {
            System.Array.Clear(H, 0, H.Length);
            System.Array.Clear(Hp, 0, Hp.Length);
            _sent = false;
        }

        /// <summary>Is this point (on the plane, its own coordinates) inside the puddle?</summary>
        public bool Inside(float x, float z)
        {
            if (Painted) return E.Shape.At(x, z) > 0f;
            if (Round)
            {
                float u = x / Hx, v = z / Hz, rr = u * u + v * v;
                if (_oval) return rr <= 1f;
                if (rr <= 0.14f) return true;       // well inside any outline (its radius is never under 0.55 / 1.45)
                float a = Mathf.Atan2(v, u);
                if (a < 0f) a += 6.2831853f;
                float t = a * (RadN / 6.2831853f);
                int i = Mathf.Min((int)t, RadN - 1);
                float r = _rad[i] + (_rad[i + 1] - _rad[i]) * (t - i);
                return rr <= r * r;
            }
            if (Mathf.Abs(x) > Hx || Mathf.Abs(z) > Hz) return false;
            if (Corner <= 0f) return true;
            float qx = Mathf.Abs(x) - (Hx - Corner), qz = Mathf.Abs(z) - (Hz - Corner);
            return qx <= 0f || qz <= 0f || qx * qx + qz * qz <= Corner * Corner;
        }

        /// <summary>Is there water of a painted shape within r of this point?</summary>
        public bool Near(float x, float z, float r)
        {
            if (Inside(x, z)) return true;
            for (int k = 0; k < 16; k++)
                for (float f = 0.5f; f < 1.1f; f += 0.5f)
                    if (Inside(x + f * r * Mathf.Cos(0.3926991f * k), z + f * r * Mathf.Sin(0.3926991f * k))) return true;
            return false;
        }

        /// <summary>A push down (or up, below 0) of `amount` m of water at a point, spread over about `radius` m.</summary>
        public void Stir(float x, float z, float amount, float radius)
        {
            float cx = (x - Ox + Wx) / _dx - 0.5f, cz = (z - Oz + Wz) / _dz - 0.5f;
            int rx = Mathf.Clamp(Mathf.CeilToInt(radius / _dx), 1, 6), rz = Mathf.Clamp(Mathf.CeilToInt(radius / _dz), 1, 6);
            int ix = Mathf.RoundToInt(cx), iz = Mathf.RoundToInt(cz);
            float sum = 0f;
            for (int pass = 0; pass < 2; pass++)
                for (int j = iz - rz; j <= iz + rz; j++)
                {
                    if (j < 1 || j >= Nz - 1) continue;
                    for (int i = ix - rx; i <= ix + rx; i++)
                    {
                        if (i < 1 || i >= Nx - 1) continue;
                        float u = (i - cx) / rx, v = (j - cz) / rz, w = 1f - (u * u + v * v);
                        if (w <= 0f) continue;
                        w *= w;
                        if (pass == 0) sum += w;
                        else H[j * Nx + i] -= amount * w / sum;
                    }
                    if (pass == 0 && j == iz + rz && sum <= 0f) return;
                }
            LastStir += Mathf.Abs(amount);
            _awake = true;
        }

        /// <summary>Its own coordinates of a world point: across, along, and how far over it.</summary>
        public void Local(Vector3 p, out float x, out float z, out float y)
        {
            Vector3 d = p - C;
            x = Vector3.Dot(d, Right); z = Vector3.Dot(d, Fwd); y = Vector3.Dot(d, Up);
        }

        /// <summary>
        /// Where the meshes on its Surfaces list cross its surface: water rises where a body comes in and falls where
        /// it leaves, so a moving leg leaves a wake behind it.
        /// </summary>
        public void Bodies(SkinSet skin, int em, bool stir)
        {
            System.Array.Clear(_occ, 0, _occ.Length);
            Touching = 0;
            float reach = Mathf.Max(Hx, Hz) * 1.5f + Band;
            Vector3 lo = C - Vector3.one * reach, hi = C + Vector3.one * reach;
            // the meshes that may cross it; their points looked at on worker threads, each part into a list of its own
            _cand.Clear();
            int total = 0;
            for (int m = 0; m < skin.Meshes.Count; m++)
            {
                var s = skin.Meshes[m];
                if (!s.Alive || !s.Ready || !s.Shown || s.For == null || em >= s.For.Length || !s.For[em]) continue;
                if (s.BMax.x < lo.x || s.BMax.y < lo.y || s.BMax.z < lo.z || s.BMin.x > hi.x || s.BMin.y > hi.y || s.BMin.z > hi.z) continue;
                _cand.Add(s);
                total += s.Shape.V.Length;
                _upTo.Add(total);
            }
            _parts = 0;
            if (total > 0) ParallelFor.Run(total, _scan ?? (_scan = Scan), 2048);
            float spread = 0.012f;
            int rx = Mathf.Clamp(Mathf.CeilToInt(spread / _dx), 1, 4), rz = Mathf.Clamp(Mathf.CeilToInt(spread / _dz), 1, 4);
            for (int p = 0; p < _parts; p++)
            {
                var l = _hitsOf[p];
                for (int h = 0; h < l.Count; h++)
                {
                    Vector3 q = l[h];
                    Touching++;
                    float cx = (q.x + Hx) / _dx - 0.5f, cz = (q.z + Hz) / _dz - 0.5f;
                    int ix = Mathf.RoundToInt(cx), iz = Mathf.RoundToInt(cz);
                    for (int j = iz - rz; j <= iz + rz; j++)
                    {
                        if (j < 0 || j >= Nz) continue;
                        for (int i = ix - rx; i <= ix + rx; i++)
                        {
                            if (i < 0 || i >= Nx) continue;
                            float u = (i - cx) / rx, v = (j - cz) / rz, f = 1f - (u * u + v * v);
                            if (f > 0f) _occ[j * Nx + i] += q.y * f;
                        }
                    }
                }
            }
            _upTo.Clear();
            if (stir && _hadOcc)
            {
                // water rises by what came in, ~1 mm a vertex that came through, times the strength
                float k = 0.0006f * E[Pm.RippleStrength];
                for (int i = 0; i < _occ.Length; i++)
                {
                    float d = _occ[i] - _occWas[i];
                    if (d != 0f) { H[i] += k * d; LastStir += Mathf.Abs(k * d); _awake = true; }
                }
            }
            var t = _occWas; _occWas = _occ; _occ = t;
            _hadOcc = true;
        }

        private const float Band = 0.012f;
        private readonly List<SkinMesh> _cand = new List<SkinMesh>();
        private readonly List<int> _upTo = new List<int>();
        private readonly List<Vector3>[] _hitsOf = new List<Vector3>[64];
        private int _parts;
        private System.Action<int, int> _scan;

        /// <summary>Points from..to of the meshes that may cross it, counted one mesh after the other: those in its band.</summary>
        private void Scan(int from, int to)
        {
            int at = System.Threading.Interlocked.Increment(ref _parts) - 1;
            var o = _hitsOf[at] ?? (_hitsOf[at] = new List<Vector3>());
            o.Clear();
            int k = 0;
            while (_upTo[k] <= from) k++;
            for (int i = from; i < to;)
            {
                while (_upTo[k] <= i) k++;
                var s = _cand[k];
                int start = k == 0 ? 0 : _upTo[k - 1], end = System.Math.Min(to, _upTo[k]);
                var v = s.Shape.V;
                Vector3 pos = s.Pos;
                Quaternion rot = s.Rot;
                for (int j = i; j < end; j++)
                {
                    Vector3 d = pos + rot * v[j - start] - C;
                    float y = Vector3.Dot(d, Up);
                    if (y > Band || y < -Band) continue;
                    float x = Vector3.Dot(d, Right), z = Vector3.Dot(d, Fwd);
                    if (!Inside(x, z)) continue;
                    // across, weight, along
                    o.Add(new Vector3(x, 1f - Mathf.Abs(y) / Band, z));
                }
                i = end;
            }
        }

        /// <summary>The waves run on for dt seconds.</summary>
        public void Run(float dt)
        {
            if (dt <= 0f || Nx < 3 || Nz < 3 || !_awake) return;
            _sent = false;
            if (Deep) { RunDeep(dt); Rest(); return; }
            if (_rowMost.Length != Nz) _rowMost = new float[Nz];
            float c = E[Pm.WaveSpeed], d = Mathf.Min(_dx, _dz);
            int subs = Mathf.Clamp(Mathf.CeilToInt(c * dt / d / 0.5f), 1, 16);
            float h = dt / subs;
            float cx = (c * h / _dx) * (c * h / _dx), cz = (c * h / _dz) * (c * h / _dz);
            float damp = Mathf.Exp(-E[Pm.RippleFade] * h);
            for (int s = 0; s < subs; s++)
            {
                _cx = cx; _cz = cz; _damp = damp;
                // each row reads the old heights only: rows on worker threads
                ParallelFor.Run(Nz - 2, _rows ?? (_rows = Rows), 16);
                for (int o = 0; o < _nOutside; o++) Hp[_outside[o]] = 0f;
                var t = H; H = Hp; Hp = t;
            }
            Rest();
        }

        /// <summary>Two steps' heights too small to see: it sleeps until something stirs it.</summary>
        private void Rest()
        {
            for (int j = 1; j < Nz - 1; j++) if (_rowMost[j] > Nothing) return;
            // and the step before: a wave that swings through 0 just now is not still
            for (int i = 0; i < Hp.Length; i++) if (Hp[i] > Nothing || Hp[i] < -Nothing) return;
            System.Array.Clear(H, 0, H.Length);
            System.Array.Clear(Hp, 0, Hp.Length);
            _awake = false;
        }

        private float _cx, _cz, _damp;
        private System.Action<int, int> _rows;

        private unsafe void Rows(int from, int to)
        {
            float cx = _cx, cz = _cz, damp = _damp;
            int nx = Nx;
            fixed (float* h = H, was = Hp)
                for (int j = from + 1; j < to + 1; j++)
                {
                    float* a = h + j * nx, b = was + j * nx;
                    float most = 0f;
                    for (int i = 1; i < nx - 1; i++)
                    {
                        float now = a[i];
                        float lap = cx * (a[i - 1] + a[i + 1] - 2f * now) + cz * (a[i - nx] + a[i + nx] - 2f * now);
                        // the new height goes where the old one was: the two grids swap
                        float r = (2f * now - b[i] + lap) * damp;
                        b[i] = r;
                        if (r < 0f) r = -r;
                        if (r > most) most = r;
                    }
                    _rowMost[j] = most;
                }
        }

        /// <summary>The few gentle waves drawn over it: direction, wave number, phase now.</summary>
        private Vector4 Idle(int n, float clock, float loop)
        {
            float[] ang = { 0.4f, 2.3f, 4.1f }, len = { 1f, 0.73f, 1.37f }, ph = { 0f, 1.9f, 4.2f };
            float l = Mathf.Max(0.02f, E[Pm.IdleSize]) * len[n];
            float k = 6.2831853f / l;
            // deep-water speed, slowed down: these are small, slow waves
            float w = Mathf.Sqrt(9.81f * k) * 0.35f;
            if (loop > 0.5f)
            {
                // a whole number of waves in a loop: a recorded loop has no seam
                float per = 6.2831853f / w;
                per = loop / Mathf.Max(1f, Mathf.Round(loop / per));
                w = 6.2831853f / per;
            }
            // painted: the waves stand still over the ground when its box grows
            float at = Painted ? (Mathf.Cos(ang[n]) * _boxX + Mathf.Sin(ang[n]) * _boxZ) * k : 0f;
            return new Vector4(Mathf.Cos(ang[n]), Mathf.Sin(ang[n]), k, w * clock + ph[n] - at);
        }

        private PuddleMirror _mirror;
        public PuddleMirror Mirror => _mirror;

        /// <summary>Its mesh, its material and this frame's heights.</summary>
        public void Show(GooRenderer draw, float clock, float loop)
        {
            bool sea = Sea && draw.SeaShader != null;
            Shader shader = sea ? draw.SeaShader : draw.PuddleShader, late = sea ? draw.SeaLate : draw.PuddleLate;
            if (shader == null) return;
            // 0.20.0: drawn elsewhere than at 3000 it looks at the screen as it is then, not as the puddles at 3000 saw it
            int queue = Mathf.Clamp(Mathf.RoundToInt(E[Pm.PudQueue]), 2001, 5000);
            if (queue != 3000 && late != null) shader = late;
            if (_go == null)
            {
                _go = new GameObject("stringgoo_puddle") { layer = 10 };
                Object.DontDestroyOnLoad(_go);
                _mesh = new Mesh { name = "StringGooPuddle" };
                _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var r = _go.AddComponent<MeshRenderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                _mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, name = "StringGooPuddle" };
                r.sharedMaterial = _mat;
                _mirror = _go.AddComponent<PuddleMirror>();
                _mirror.Mat = _mat;
            }
            if (!_go.activeSelf) _go.SetActive(true);
            if (_mat.shader != shader) _mat.shader = shader;
            if (_queue != queue) { _queue = queue; _mat.renderQueue = queue == 3000 ? -1 : queue; }
            int gnx = sea ? SeaCells : Nx, gnz = sea ? SeaCells : Nz;
            if (_meshNx != gnx || _meshNz != gnz) Grid(gnx, gnz);
            _go.transform.position = C;
            _go.transform.rotation = Quaternion.LookRotation(Fwd, Up);
            _go.transform.localScale = new Vector3(Hx, 1f, Hz);
            if (_tex == null || _tex.width != Nx || _tex.height != Nz)
            {
                if (_tex != null) Object.Destroy(_tex);
                _tex = new Texture2D(Nx, Nz, TextureFormat.RFloat, false, true) { name = "StringGooPuddle", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                _raw = new byte[Nx * Nz * 4];
                _sent = false;
            }
            if (!_sent)
            {
                System.Buffer.BlockCopy(H, 0, _raw, 0, _raw.Length);
                _tex.LoadRawTextureData(_raw);
                _tex.Apply(false, false);
                _sent = true;
            }
            _mat.SetTexture(TexId, _tex);
            if (Painted) { Mask(); _mat.SetTexture(MaskId, _mask); }
            _mat.SetVector(SizeId, new Vector4(Hx, Hz, E[Pm.PudEdge], Painted ? 2f : Round ? 1f : 0f));
            _mat.SetVector(ShapeId, new Vector4(Corner, E[Pm.PudReflect], E[Pm.PudSpec], Painted && E[Pm.PudBottom] <= 0.5f ? 0.0025f : 0f));
            _mat.SetVector(H0, _h0); _mat.SetVector(H1, _h1); _mat.SetVector(H2, _h2);
            _mat.SetVector(ColId, new Vector4(E[Pm.ColR], E[Pm.ColG], E[Pm.ColB], E[Pm.Clear]));
            _mat.SetVector(ParId, new Vector4(E[Pm.RippleHeight], E[Pm.Refraction], 1f / Nx, 1f / Nz));
            _mat.SetVector(IdleId, new Vector4(E[Pm.IdleWaves] * 0.002f, 0f, 0f, 0f));
            _mat.SetVector(DeepId, new Vector4(Depth, E[Pm.PudFoam], E[Pm.PudBottom] > 0.5f ? 1f : 0f, Deep ? 0.03f * Mathf.Clamp01(Depth / 0.1f) : 0f));
            _mat.SetFloat(TimeId, clock);
            // 0.21.0: the scene mirrored in it
            _mirror.At = C; _mirror.Up = Up;
            float mirror = E[Pm.PudMirror] > 0.5f ? Mathf.Clamp01(E[Pm.PudMirrorA]) : 0f;
            if (E[Pm.PudMirror] > 0.5f) _mirror.Strength = mirror; else if (_mirror.Strength != 0f) _mirror.Off();
            if (Depth != _boxFor) { _boxFor = Depth; _mesh.bounds = new Bounds(Vector3.zero, new Vector3(2f, 0.1f + 6f * Depth, 2f)); }
            if (sea)
            {
                _mat.SetVector(DeepId, new Vector4(Mathf.Max(0.02f, Depth), E[Pm.PudFoam], E[Pm.PudBottom] > 0.5f ? 1f : 0f, 0f));
                SeaShow(draw.SeaFoam, draw.SeaLace);
                // crests lean out over the edge
                _boxFor = -1f;
                _mesh.bounds = new Bounds(Vector3.zero, new Vector3(2f + 6f * _sigma / Hx, 2f * SeaMost + 6f * Depth, 2f + 6f * _sigma / Hz));
            }
            _mat.SetVector(W0, Idle(0, clock, loop));
            _mat.SetVector(W1, Idle(1, clock, loop));
            _mat.SetVector(W2, Idle(2, clock, loop));
        }

        private static readonly List<Vector3> _gv = new List<Vector3>();
        private static readonly List<Vector2> _guv = new List<Vector2>();
        private static readonly List<int> _gt = new List<int>();

        /// <summary>A grid over -1..1 (scaled to its size by the transform), its corners on the cells' middles.</summary>
        private void Grid(int Nx, int Nz)
        {
            _meshNx = Nx; _meshNz = Nz;
            int vx = Nx + 1, vz = Nz + 1;
            // 0.20.1: the same lists each time: a painted puddle's grid changes whenever its box grows, some 3 MB each
            _gv.Clear(); _guv.Clear(); _gt.Clear();
            for (int j = 0; j < vz; j++)
                for (int i = 0; i < vx; i++)
                {
                    float u = (float)i / Nx, w = (float)j / Nz;
                    _gv.Add(new Vector3(u * 2f - 1f, 0f, w * 2f - 1f));
                    _guv.Add(new Vector2(u, w));
                }
            for (int j = 0; j < Nz; j++)
                for (int i = 0; i < Nx; i++)
                {
                    int a = j * vx + i;
                    _gt.Add(a); _gt.Add(a + vx); _gt.Add(a + 1);
                    _gt.Add(a + 1); _gt.Add(a + vx); _gt.Add(a + vx + 1);
                }
            _mesh.Clear();
#if KKS
            _mesh.indexFormat = vx * vz > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
#endif
            _mesh.SetVertices(_gv);
            _mesh.SetUVs(0, _guv);
            _mesh.SetTriangles(_gt, 0);
            // waves are drawn up and down from it
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(2f, 0.1f, 2f));
            _boxFor = 0f;
        }

        public void Hide() { if (_go != null && _go.activeSelf) _go.SetActive(false); }

        public void Dispose()
        {
            if (_go != null) Object.Destroy(_go);
            if (_mesh != null) Object.Destroy(_mesh);
            if (_mat != null) Object.Destroy(_mat);
            if (_tex != null) Object.Destroy(_tex);
            if (_mask != null) Object.Destroy(_mask);
            SeaGone();
            _go = null; _mesh = null; _mat = null; _tex = null; _mask = null;
        }
    }

    /// <summary>The puddles of all puddle sources.</summary>
    internal sealed class PuddleSet
    {
        public readonly List<Puddle> List = new List<Puddle>();
        public float MsLast;
        private readonly System.Diagnostics.Stopwatch _sw = new System.Diagnostics.Stopwatch();

        /// <summary>One puddle for each puddle source, in place; those of sources gone or changed are taken away.</summary>
        public void Sync(List<Emitter> emitters)
        {
            for (int i = List.Count - 1; i >= 0; i--)
                if (!emitters.Contains(List[i].E) || !List[i].E.IsPuddle) { List[i].Dispose(); List.RemoveAt(i); }
            foreach (var e in emitters)
            {
                if (!e.IsPuddle) continue;
                bool have = false;
                foreach (var p in List) if (p.E == e) { have = true; break; }
                if (!have) List.Add(new Puddle(e));
            }
        }

        /// <summary>Any puddle stirred by meshes: their shapes are kept up to date near it (GooSystem.PlaceSurfaces).</summary>
        public bool Extent(ref Vector3 min, ref Vector3 max, ref bool any)
        {
            bool bodies = false;
            foreach (var p in List)
            {
                if (!p.Place() || p.E.Surfaces.Count == 0) continue;
                // 0.18.0: with depth a flat box round the water and 20 cm over and under it, not one as high as it is wide.
                // Without, the old one: with fewer meshes posed the waves came out a little different (1 %, tub1)
                Vector3 r = p.Deep ? Side(p.Right) * p.Hx + Side(p.Fwd) * p.Hz + Side(p.Up) * (p.Sea ? Mathf.Max(0.15f, p.SeaMost) : 0.15f) + Vector3.one * 0.05f : Vector3.one * (Mathf.Max(p.Hx, p.Hz) + 0.05f);
                min = Vector3.Min(min, p.C - r);
                max = Vector3.Max(max, p.C + r);
                any = true;
                bodies = true;
            }
            return bodies;
        }

        private static Vector3 Side(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>
        /// After a step: free goo and rain of sources with Falls into puddles that went down through a puddle (or landed
        /// just under it) vanish into it with a ring.
        /// </summary>
        public void Catch(GooSystem sys, StrandSolver s, List<Emitter> emitters, float step)
        {
            if (List.Count == 0) return;
            foreach (var p in List)
            {
                if (!p.Place()) continue;
                float strength = p.E[Pm.RippleStrength];
                for (int i = 0; i < s.NCount; i++)
                {
                    ref Node n = ref s.N[i];
                    if (n.St == Ns.Dead || n.St == Ns.Held || n.Through || n.Paint || n.Streak || n.Pair != 0) continue;
                    int em = n.Em;
                    if (em < 0 || em >= emitters.Count || emitters[em].IsPuddle || emitters[em][Pm.FallIn] < 0.5f) continue;
                    float x, z, y;
                    p.Local(n.P, out x, out z, out y);
                    // 0.25.0: the sea stands higher or lower than its plane there
                    float sea = 0f, past = 0.002f;
                    if (p.Sea)
                    {
                        if (y > p.SeaMost || !p.Inside(x, z)) continue;
                        sea = p.SeaHeight(x, z);
                        if (y > sea + 0.002f || !p.SeaWet(x, z)) continue;
                        // it may have come up over it, too
                        y -= sea; past = 0.2f;
                    }
                    else if (y > 0.002f) continue;
                    Vector3 v;
                    if (n.St == Ns.Free)
                    {
                        // came down through it in this step: where it crossed (0.11.0: however far it went, not only
                        // up to 6 cm under it, which fast goo and rain went past)
                        float x0, z0, y0;
                        p.Local(n.P - n.V * step, out x0, out z0, out y0);
                        y0 -= sea;
                        if (y0 < -past) continue;
                        float f = y0 - y > 1e-6f ? Mathf.Clamp01(y0 / (y0 - y)) : 1f;
                        x = x0 + (x - x0) * f; z = z0 + (z - z0) * f;
                        v = n.V;
                    }
                    else
                    {
                        // landed under it in this step (on the floor under a puddle, a body in a bath)
                        if (y < -0.06f || n.StuckT > 1.5f * step) continue;
                        v = n.Hit;
                    }
                    if (!p.Inside(x, z)) continue;
                    float speed = Mathf.Max(0.3f, Mathf.Abs(Vector3.Dot(v, p.Up)));
                    float r = Mathf.Pow(n.Vol * 0.2387f, 0.3333f);
                    // the water it pushes down: its volume over the cells it falls into, more the faster it comes
                    p.Stir(x, z, strength * Mathf.Min(0.004f, n.Vol * speed * 0.25f / (4f * r * r + 1e-7f)), Mathf.Max(0.006f, 3f * r));
                    if (p.Deep) p.Plop(sys, x, z, r, speed);
                    p.Caught++;
                    s.KillNode(i);
                }
            }
        }

        /// <summary>Once a frame: bodies, waves and what is drawn. `dt`: how far the goo's time went (0: still).
        /// `jumped`: Timeline started, looped or was moved: where bodies were before is no movement.</summary>
        public void Frame(GooSystem sys, float dt, GooRenderer draw, bool jumped)
        {
            bool playing = TimelineClock.IsPlaying;
            _sw.Reset(); _sw.Start();
            float loop = TimelineClock.Installed ? TimelineClock.Duration : 0f;
            foreach (var p in List)
            {
                if (!p.Place()) { p.Hide(); continue; }
                p.LastStir = 0f;
                if (p.E.Calmed) { p.E.Calmed = false; p.Calm(); }
                if (p.Sea) p.SeaFrame(sys, dt, playing);
                if (p.Deep)
                {
                    if (jumped) p.Forget();
                    if (playing) p.Seed(TimelineClock.PlaybackTime);
                    if (p.E.Surfaces.Count > 0) p.Hits(sys, dt);
                }
                else if (p.E.Surfaces.Count > 0) p.Bodies(sys.Strands.Skin, p.E.Index, dt > 0f);
                p.Run(dt);
                p.Show(draw, p.E.Clock, loop);
            }
            MsLast = (float)_sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>0.25.0: a queue after every sea (-1: there is none).</summary>
        public int SeaQueue()
        {
            int q = -1;
            foreach (var p in List) if (p.Sea) q = Mathf.Max(q, Mathf.Clamp(Mathf.RoundToInt(p.E[Pm.PudQueue]), 2001, 4999) + 1);
            return q;
        }

        /// <summary>A camera is about to draw: each puddle shows what is mirrored in it for that camera, or nothing.</summary>
        public void Before(Camera cam) { for (int i = 0; i < List.Count; i++) if (List[i].Mirror != null) List[i].Mirror.Before(cam); }

        public void Dispose()
        {
            foreach (var p in List) p.Dispose();
            List.Clear();
        }
    }
}
