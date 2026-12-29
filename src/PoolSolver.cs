// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>One piece of a heap.</summary>
    internal struct Piece
    {
        public bool Alive, Paint;
        public sbyte Em;
        public Vector3 P, N;               // on the surface
        public int Surf, Plane;            // item mesh or plane it lies on
        public Anchor At;
        public float Vol, Age, Life, Seed, Fade;
        public int Mate, MateOrder;        // the piece next to it in its string, -1 = none
        public int Order;                  // later pieces lie on earlier ones
        public float Height, Below;        // of the heap here; of what lies under this piece
        public float Rd;                   // the radius it is drawn with: follows R
        public float R, Speed, Put;        // Put: where it is drawn, over the surface
        public float BubMax, BubT, Pop;
        public Vector3 BubAt;
        public Vector3 Off;                // where it is drawn, off from where it is: what a sudden move leaves, fading
        public Vector3 Nd;                 // its normal, eased
        public Vector3 Push;               // still being splashed outward
        public float Out;                  // vanishing after a Clear with a fade, per second
        public bool OwnCol;                // its emitter is gone (Em = -1): it keeps this colour
        public Vector4 Col;
        public int Stroke;                 // the brush stroke that painted it, 0 = none (0.19.0)
        public bool Wide;                  // too big for the grid: on the list of wide ones (0.20.2)
    }

    /// <summary>
    /// Heaps of goo on anything level.
    ///
    /// Paste, not water: a landed piece lies on top of what is there. The heap holds its shape while it is no
    /// steeper than Stack height; where it is steeper, pieces creep outward, slower the thinner they get, so the
    /// edge stays thick. Pieces sink in over a few seconds, and merge only after that.
    /// </summary>
    internal class PoolSolver
    {
        public Piece[] A = new Piece[256];
        public int Count, Alive;
        private int _order;
        private readonly StrandSolver _s;

        public const float K = 0.030f;                 // kernel radius
        private const int Buckets = 1 << 12, Mask = Buckets - 1;
        private readonly int[] _head = new int[Buckets];
        private int[] _next = new int[256];
        private Vector3[] _vel = new Vector3[256];

        public PoolSolver(StrandSolver s)
        {
            _s = s;
            // no pieces yet: every list ends at once
            for (int b = 0; b < Buckets; b++) _head[b] = -1;
        }

        private static int Fl(float v) { int i = (int)v; return v < i ? i - 1 : i; }
        private static int Hash(int x, int y, int z) { unchecked { return ((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)) & Mask; } }

        public void Clear(bool keepPaint)
        {
            for (int i = 0; i < Count; i++)
                if (A[i].Alive && !(keepPaint && A[i].Paint)) Kill(i);
            if (Alive == 0) { Count = 0; _free.Clear(); }
            Build();
        }

        public void ClearEmitter(int em, bool keepPaint = true)
        {
            for (int i = 0; i < Count; i++)
                if (A[i].Alive && A[i].Em == em && !(keepPaint && A[i].Paint)) Kill(i);
        }

        /// <summary>What is there now starts to vanish; what comes later does not. em -1 = of every emitter, -2 = goo without one.</summary>
        public void StartFade(int em, float perSecond, bool keepPaint)
        {
            for (int i = 0; i < Count; i++)
                if (A[i].Alive && !(keepPaint && A[i].Paint) && (em == -1 || A[i].Em == (em == -2 ? -1 : em))) A[i].Out = Mathf.Max(A[i].Out, perSecond);
        }

        /// <summary>The eraser: pieces within r of `at`, of one emitter or (em &lt; 0) of all. How many went.</summary>
        public int Erase(Vector3 at, float r, int em, System.Action<int> before = null)
        {
            int n = 0;
            for (int i = 0; i < Count; i++)
                if (A[i].Alive && (em < 0 || A[i].Em == em) && (A[i].P - at).sqrMagnitude < r * r) { if (before != null) before(i); Kill(i); n++; }
            return n;
        }

        /// <summary>A piece that was rubbed out returns as it was, of the source at `em` (0.19.0).</summary>
        public void PutBack(Piece p, int em)
        {
            int i = Add(p.P, p.N, p.Surf, p.Plane, p.At, p.Vol, em, p.Life, p.Paint);
            if (i < 0) return;
            int order = A[i].Order;
            A[i] = p;
            A[i].Alive = true; A[i].Em = (sbyte)em; A[i].Mate = -1; A[i].Order = order;
        }

        internal void Kill(int i)
        {
            A[i].Alive = false;
            Alive--;
            if (A[i].Em >= 0) _mine[A[i].Em]--;
            _free.Push(i);
        }

        private readonly int[] _mine = new int[128];
        private readonly System.Collections.Generic.Stack<int> _free = new System.Collections.Generic.Stack<int>();

        /// <summary>After emitters were renumbered.</summary>
        public void Recount()
        {
            System.Array.Clear(_mine, 0, _mine.Length);
            for (int i = 0; i < Count; i++) if (A[i].Alive && A[i].Em >= 0) _mine[A[i].Em]++;
        }

        /// <summary>A piece was put back with this order: new ones lie on top of it.</summary>
        public void Seen(int order) { if (order > _order) _order = order; }

        /// <summary>The goo in the pieces of one emitter, without what was painted.</summary>
        public float VolumeOf(int em)
        {
            float v = 0f;
            for (int i = 0; i < Count; i++) if (A[i].Alive && A[i].Em == em && !A[i].Paint) v += A[i].Vol;
            return v;
        }

        public float TotalVolume()
        {
            float v = 0f;
            for (int i = 0; i < Count; i++) if (A[i].Alive) v += A[i].Vol;
            return v;
        }

        public int Add(Vector3 p, Vector3 n, int surf, int plane, Anchor at, float vol, int em, float life, bool paint)
        {
            int i = _free.Count > 0 ? _free.Pop() : -1;
            if (em >= 0) _mine[em]++;
            if (i < 0)
            {
                if (Count >= A.Length)
                {
                    System.Array.Resize(ref A, A.Length * 2);
                    System.Array.Resize(ref _next, A.Length);
                    System.Array.Resize(ref _vel, A.Length);
                }
                i = Count++;
            }
            A[i] = new Piece { Alive = true, P = p, N = n, Surf = surf, Plane = plane, At = at, Vol = vol, Em = (sbyte)em, Life = life, Seed = _s.Rnd(), Fade = 1f, Order = ++_order, Mate = -1, Paint = paint, Nd = n };
            A[i].R = A[i].Rd = Radius(vol);
            float h = HeightAt(p, n, out _, out _);
            A[i].Put = h;
            Alive++;
            return i;
        }

        /// <summary>The way the heap grows: mostly up. Along the normals of thin layers it would jump with every step.</summary>
        public static Vector3 Up(ref Piece a) => (0.45f * (a.Nd.sqrMagnitude > 0.1f ? a.Nd : a.N) + 0.55f * Vector3.up).normalized;

        public static Vector3 Drawn(ref Piece a) => a.P + Up(ref a) * a.Put + a.Off;

        private static float Radius(float vol) => 1.95f * Mathf.Pow(vol * 0.2387324f, 0.3333333f);

        /// <summary>A blob of a string came to rest on something level: its goo goes onto the heap, a thread of it stays as the end of the string.</summary>
        public void Land(int i)
        {
            ref Node n = ref _s.N[i];
            var p = _s.ParamsOf(n.Em);
            if (n.Em >= 0 && _mine[n.Em] >= (int)p[(int)Pm.PoolLimit]) { MergeOne(n.Em); if (_mine[n.Em] >= (int)p[(int)Pm.PoolLimit]) Squeeze(n.Em); }
            Vector3 at = n.P - StrandSolver.Rise(ref n);
            float coil = p[(int)Pm.Coil] * Mathf.Min(0.014f, 1.6f * n.R + 0.004f);
            float ang = n.Seed * 6.283f * 0.15f + n.Age * 9f + _order * 0.9f;
            Vector3 t1 = Vector3.Cross(n.N, Mathf.Abs(n.N.x) < 0.8f ? Vector3.right : Vector3.forward).normalized, t2 = Vector3.Cross(n.N, t1);
            Vector3 off = n.StuckT > 1f ? Vector3.zero : (t1 * Mathf.Cos(ang) + t2 * Mathf.Sin(ang)) * coil;
            float give = n.Vol;
            bool strung = false;
            for (int e = _s.AdjHead[i]; e >= 0; e = _s.AdjNext[e])
            {
                if (!_s.L[e >> 1].Alive) continue;
                int o = _s.OtherEnd(e);
                if (_s.N[o].St == Ns.Free || _s.N[o].St == Ns.Held) strung = true;
            }
            if (strung)
            {
                // the end stays tied to the heap until the string snaps or the rest comes down, and sinks with it
                float top0 = 0.85f * HeightAt(at, n.N, out _, out _);
                n.Lift += (Mathf.Max(0.3f * n.R, top0) - n.Lift) * 0.15f;
                n.P = at + StrandSolver.Rise(ref n);
                n.O = n.P;
                if (n.Vol < 2.2f * Thread(p)) return;
                give = n.Vol - Thread(p);
                n.Vol = Thread(p);
            }
            if (!strung && give < 0.35e-6f)
            {
                // a droplet joins the piece it fell on
                int near; float nd;
                HeightAt(at, n.N, out near, out nd);
                if (near >= 0 && nd < 0.010f * 0.010f && A[near].Vol < 4e-6f && A[near].Out == n.Out && A[near].Em == n.Em && A[near].Col == n.Col)
                {
                    A[near].Vol += give;
                    A[near].R = Radius(A[near].Vol);
                    _s.KillNode(i);
                    return;
                }
            }
            Vector3 q = at + off;
            int surf = n.Surf, plane = surf >= 0 ? -1 : _s.Skin.PlaneAt(at, n.Em);
            Anchor an = n.At;
            Vector3 nn = n.N;
            if (surf >= 0)
            {
                GooHit hit;
                if (_s.Skin.ClosestOn(surf, q, 0.02f, n.N, out hit) || _s.Skin.Closest(q, 0.02f, 0.02f, out hit, n.Em)) { q = hit.Point; surf = hit.Surf; plane = hit.Plane; an = hit.At; nn = hit.Normal; }
                else q = at;
            }
            else an.P = q;
            int mate = n.Mate, mateOrder = n.MateOrder;
            int piece = Add(q, nn, surf, plane, an, give, n.Em, n.Life, n.Paint);
            A[piece].Off = Vector3.ClampMagnitude(n.P + n.Off - Drawn(ref A[piece]), 0.02f);
            Splash(piece, ref n, p, at);
            A[piece].Out = n.Out; A[piece].Fade = n.Fade; A[piece].OwnCol = n.OwnCol; A[piece].Col = n.Col; A[piece].Stroke = n.Stroke;
            if (mate >= 0 && mate < Count && A[mate].Alive && A[mate].Order == mateOrder) { A[piece].Mate = mate; A[piece].MateOrder = mateOrder; }
            for (int e = _s.AdjHead[i]; e >= 0; e = _s.AdjNext[e])
            {
                if (!_s.L[e >> 1].Alive) continue;
                int o = _s.OtherEnd(e);
                _s.N[o].Mate = piece;
                _s.N[o].MateOrder = A[piece].Order;
            }
            if (!strung) _s.KillNode(i);
            else
            {
                float top = HeightAt(at, n.N, out _, out _);
                _s.N[i].Lift = Mathf.Max(_s.N[i].Lift, 0.9f * top);
                Vector3 was = n.P;
                _s.N[i].P = at + StrandSolver.Rise(ref n);
                StrandSolver.Moved(ref n, was);
            }
        }

        /// <summary>Fast goo is driven outward along a few directions, the same ones for every piece: that makes the arms of a star.</summary>
        private void Splash(int i, ref Node n, float[] p, Vector3 at)
        {
            float lobes = p[(int)Pm.Lobes], hit = n.Hit.magnitude;
            if (lobes <= 0f || hit < 0.4f || n.StuckT > 0.5f) return;
            // seen from the middle of what lies here
            Vector3 c = Vector3.zero;
            float v = 0f;
            for (int j = 0; j < Count; j++)
            {
                if (!A[j].Alive || j == i || A[j].Em != A[i].Em || (A[j].P - at).sqrMagnitude > 0.10f * 0.10f) continue;
                c += A[j].P * A[j].Vol; v += A[j].Vol;
            }
            c = v > 0f ? c / v : at;
            Vector3 nn = A[i].N, t1 = Vector3.Cross(nn, Mathf.Abs(nn.x) < 0.8f ? Vector3.right : Vector3.forward).normalized, t2 = Vector3.Cross(nn, t1);
            Vector3 d = at - c;
            const int arms = 9;
            float ang = d.sqrMagnitude > 0.004f * 0.004f && _s.Rnd() < 0.6f ? Mathf.Atan2(Vector3.Dot(d, t2), Vector3.Dot(d, t1)) : _s.Rnd() * 6.2832f;
            int k = Mathf.RoundToInt(ang / 6.2832f * arms);
            k = ((k % arms) + arms) % arms;
            // arms are not evenly spaced nor equally strong
            float off = Mathf.Repeat(Mathf.Sin(k * 12.9898f + A[i].Em * 7.1f) * 43758.5453f, 1f), far = Mathf.Repeat(Mathf.Sin(k * 78.233f + A[i].Em * 3.7f) * 12543.123f, 1f);
            ang = (k + 0.55f * (off - 0.5f)) * 6.2832f / arms + 0.16f * (_s.Rnd() - 0.5f);
            Vector3 dir = t1 * Mathf.Cos(ang) + t2 * Mathf.Sin(ang);
            // where it came from counts too
            Vector3 side = n.Hit - nn * Vector3.Dot(n.Hit, nn);
            if (_s.Rnd() < 0.55f && far > 0.15f)
            {
                // into an arm: over the rim of the heap and beyond, some far, most not
                float rim = Mathf.Sqrt(v / (3.1416f * 0.013f)), way = rim * (0.35f + 0.75f * _s.Rnd()) + 0.05f * far * _s.Rnd();
                A[i].Push = dir * (way * Brake * lobes * Mathf.Min(1f, hit / 1.2f));
            }
            A[i].Push += side * (0.06f * lobes);
            if (_s.Rnd() < 0.03f * lobes * Mathf.Min(hit, 4f) && A[i].Vol > 0.3e-6f)
            {
                // a drop beside it
                float take = Mathf.Min(0.15e-6f + 0.2e-6f * _s.Rnd(), 0.3f * A[i].Vol);
                int m = _s.NewNode(A[i].P + nn * 0.004f, dir * (0.25f + 0.5f * _s.Rnd()) + nn * (0.35f + 0.3f * _s.Rnd()), take, A[i].Em, A[i].Life);
                if (m >= 0) { A[i].Vol -= take; Like(m, i); _s.N[m].Webbed = true; _s.N[m].Ignore = 0.05f; }
            }
        }

        private static float Thread(float[] p)
        {
            float r = 0.45f * p[(int)Pm.Thickness];
            return 3.14159f * r * r * 0.012f;
        }

        public void Rebuild() { Build(); }

        private void Build()
        {
            if (_nWide > 0) System.Array.Clear(_wideHead, 0, WideBuckets);
            _nWide = _nOnes = 0;
            float big = 0f;
            for (int i = 0; i < Count; i++) if (A[i].Alive && A[i].Vol > big) big = A[i].Vol;
            // few cells for each, however big it is
            _wideInv = 1f / (big > WideVol ? Mathf.Max(WideCell, 0.5f * Reach(big)) : WideCell);
            for (int b = 0; b < Buckets; b++) _head[b] = -1;
            float inv = 1f / K;
            for (int i = 0; i < Count; i++)
            {
                if (!A[i].Alive) continue;
                int h = Hash(Fl(A[i].P.x * inv), Fl(A[i].P.y * inv), Fl(A[i].P.z * inv));
                _next[i] = _head[h];
                _head[h] = i;
                A[i].Wide = A[i].Vol > WideVol;
                if (!A[i].Wide) continue;
                Spread(i);
            }
        }

        private const float Norm = 4f / (3.1415927f * K * K);

        // 0.20.2: a piece that took in a lot of goo is drawn wider than K. Its goo counts over that width: within K it would
        // stand as a tower that is not there. Up to WideVol nothing changes, and there the two are the same. They reach
        // further than the grid looks, so they have one of their own, where each is noted in every cell it reaches; one that
        // got this big since that was made waits for the next
        private const float WideVol = 2.98e-5f;
        private const float WideCell = 0.06f;
        private const int WideBuckets = 1024;
        private struct WideAtCell { public int Of, Next, X, Y, Z; }
        private struct WideOne { public int Piece; public float X, Y, Z, Nx, Ny, Nz, R2, Most, High; }     // as it was when the grid was made
        private readonly int[] _wideHead = new int[WideBuckets];        // entry + 1, 0 = none
        private WideAtCell[] _wide = new WideAtCell[256];
        private WideOne[] _ones = new WideOne[64];
        private int _nWide, _nOnes;         // cells noted, pieces
        private float _wideInv = 1f / WideCell;

        private static int WideHash(int x, int y, int z) { unchecked { return ((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)) & (WideBuckets - 1); } }

        private void Spread(int i)
        {
            ref Piece a = ref A[i];
            float reach = Reach(a.Vol), most = Mathf.Max(2f * K, reach), inv = _wideInv;
            // the box round a disc of that reach, so thick both ways
            Vector3 n = a.Nd;
            if (_nOnes >= _ones.Length) System.Array.Resize(ref _ones, _ones.Length * 2);
            _ones[_nOnes++] = new WideOne { Piece = i, X = a.P.x, Y = a.P.y, Z = a.P.z, Nx = n.x, Ny = n.y, Nz = n.z, R2 = reach * reach, Most = most, High = a.Vol * 4f / (3.1415927f * reach * reach) };
            float ex = most * Mathf.Abs(n.x) + reach * Mathf.Sqrt(Mathf.Max(0f, 1f - n.x * n.x)), ey = most * Mathf.Abs(n.y) + reach * Mathf.Sqrt(Mathf.Max(0f, 1f - n.y * n.y)), ez = most * Mathf.Abs(n.z) + reach * Mathf.Sqrt(Mathf.Max(0f, 1f - n.z * n.z));
            int x0 = Fl((a.P.x - ex) * inv), x1 = Fl((a.P.x + ex) * inv), y0 = Fl((a.P.y - ey) * inv), y1 = Fl((a.P.y + ey) * inv), z0 = Fl((a.P.z - ez) * inv), z1 = Fl((a.P.z + ez) * inv);
            for (int z = z0; z <= z1; z++)
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                if (_nWide >= _wide.Length) System.Array.Resize(ref _wide, _wide.Length * 2);
                int h = WideHash(x, y, z);
                _wide[_nWide] = new WideAtCell { Of = _nOnes - 1, Next = _wideHead[h], X = x, Y = y, Z = z };
                _wideHead[h] = ++_nWide;
            }
        }

        /// <summary>Are there pieces that took in a lot of goo.</summary>
        public bool AnyWide => _nWide > 0;

        /// <summary>The width a wide piece's goo counts over.</summary>
        private static float Reach(float vol) => Mathf.Max(K, 0.8f * Radius(vol));

        /// <summary>What the wide pieces add to the height at p.</summary>
        private float WideAt(Vector3 p, ref int nearest, ref float nd)
        {
            float h = 0f;
            float inv = _wideInv;
            int cx = Fl(p.x * inv), cy = Fl(p.y * inv), cz = Fl(p.z * inv);
            for (int k = _wideHead[WideHash(cx, cy, cz)]; k > 0; k = _wide[k - 1].Next)
            {
                ref WideAtCell c = ref _wide[k - 1];
                if (c.X != cx || c.Y != cy || c.Z != cz) continue;
                ref WideOne w = ref _ones[c.Of];
                float dx = w.X - p.x, dy = w.Y - p.y, dz = w.Z - p.z;
                float up = dx * w.Nx + dy * w.Ny + dz * w.Nz;
                if (up > w.Most || up < -w.Most) continue;
                float d2 = dx * dx + dy * dy + dz * dz - up * up;
                if (d2 >= w.R2 || !A[w.Piece].Wide || !A[w.Piece].Alive) continue;
                if (d2 < 0f) d2 = 0f;
                float q = 1f - d2 / w.R2;
                h += w.High * q * q * q;
                if (d2 < nd) { nd = d2; nearest = w.Piece; }
            }
            return h;
        }

        /// <summary>How high the heap stands here.</summary>
        /// <remarks>`enough`: 0.18.0: once it is higher than this the rest is not added up.</remarks>
        public float HeightAt(Vector3 p, Vector3 n, out int nearest, out float nd, float enough = float.MaxValue)
        {
            nearest = -1; nd = float.MaxValue;
            if (Alive == 0) return 0f;
            float inv = 1f / K, h = 0f;
            int cx = Fl(p.x * inv), cy = Fl(p.y * inv), cz = Fl(p.z * inv);
            for (int z = cz - 1; z <= cz + 1; z++)
            for (int y = cy - 1; y <= cy + 1; y++)
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int j = _head[Hash(x, y, z)]; j >= 0; j = _next[j])
                {
                    // each number rounded where the vectors' own arithmetic would: the same heights to the last bit
                    ref Piece a = ref A[j];
                    if (a.Wide) continue;
                    if (!a.Alive || Fl(a.P.x * inv) != x || Fl(a.P.y * inv) != y || Fl(a.P.z * inv) != z) continue;
                    float dx = (float)(a.P.x - p.x), dy = (float)(a.P.y - p.y), dz = (float)(a.P.z - p.z);
                    float up = (float)(dx * a.Nd.x + dy * a.Nd.y + dz * a.Nd.z);
                    dx = (float)(dx - (float)(a.Nd.x * up)); dy = (float)(dy - (float)(a.Nd.y * up)); dz = (float)(dz - (float)(a.Nd.z * up));
                    float d2 = (float)(dx * dx + dy * dy + dz * dz);
                    if (d2 >= K * K) continue;
                    float q = 1f - d2 / (K * K);
                    h += Mathf.Min(a.Vol, WideVol) * Norm * q * q * q;
                    if (d2 < nd) { nd = d2; nearest = j; }
                    if (h > enough) return h;
                }
            if (_nWide > 0) h += WideAt(p, ref nearest, ref nd);
            return h;
        }

        /// <summary>Something falling meets the top of a heap.</summary>
        public bool Top(Vector3 p, float r, out GooHit hit)
        {
            hit = new GooHit { Surf = -1, Plane = -1 };
            if (Alive == 0) return false;
            // the heap is at most a few centimetres high: look for it at the height it stands on
            for (int s = 0; s < 4; s++)
            {
                int near; float nd;
                Vector3 q = p - Vector3.up * (s * K);
                float h = HeightAt(q, Vector3.up, out near, out nd);
                if (near < 0) continue;
                float over = Vector3.Dot(p - A[near].P, A[near].N);
                if (over < -0.01f || over > 0.8f * h + r) continue;
                Vector3 foot = p - A[near].N * over;
                // it comes to lie on that piece, and is drawn going there; not if that is far off
                _topN = A[near].N;
                _topH = 0.85f * h;
                if ((A[near].P + Grown(A[near].N, _topN, _topH) - p).sqrMagnitude > MostOff * MostOff) continue;
                hit.Surf = A[near].Surf; hit.Plane = A[near].Plane; hit.Normal = A[near].N;
                hit.At = A[near].At;
                if (A[near].Surf < 0) hit.At.P = foot;
                hit.Point = A[near].Surf < 0 ? foot : A[near].P; hit.Dist = over;
                return true;
            }
            return false;
        }

        private const float MostOff = 0.05f;

        private static Vector3 Grown(Vector3 n, Vector3 nd, float lift)
        {
            var o = new Node { N = n, Nd = nd, Lift = lift };
            return StrandSolver.Rise(ref o);
        }

        private float _topH;
        private Vector3 _topN;
        public Vector3 TopNormal => _topN;
        public float TopHeight => _topH;

        public void Extent(SkinSet skin, ref Vector3 min, ref Vector3 max, ref bool any)
        {
            Vector3 e = Vector3.one * 0.05f;
            for (int i = 0; i < Count; i++)
            {
                if (!A[i].Alive) continue;
                if (A[i].Surf >= 0 && A[i].Surf < skin.Meshes.Count) skin.Meshes[A[i].Surf].Users++;
                any = true;
                min = Vector3.Min(min, A[i].P - e);
                max = Vector3.Max(max, A[i].P + e);
            }
        }

        public void FollowSkin(SkinSet skin, bool shown = false)
        {
            // each piece from its own anchor: on worker threads
            _skin = skin;
            ParallelFor.Run(Count, _follow ?? (_follow = Follow), 128);
            for (int i = 0; i < Count; i++)
            {
                if (!A[i].Alive || A[i].Surf < 0) continue;
                if (A[i].Surf >= skin.Meshes.Count || !skin.Meshes[A[i].Surf].Alive) { Kill(i); continue; }
                if (!skin.Meshes[A[i].Surf].Holds)
                {
                    // what it lay on was taken off: it falls
                    Fall(i, shown);
                }
            }
        }

        private void Fall(int i, bool shown)
        {
            int m = shown ? -1 : _s.NewNode(A[i].P + A[i].N * A[i].Put, Vector3.zero, A[i].Vol, A[i].Em, A[i].Life);
            if (m >= 0) { Like(m, i); _s.N[m].Webbed = true; _s.N[m].Age = A[i].Age; }
            Kill(i);
        }

        /// <summary>The mesh `surf` stands for was swapped for another: each piece on it is tied to the new one where it is.</summary>
        public int Reanchor(SkinSet skin, int surf, float reach)
        {
            int fell = 0;
            for (int i = 0; i < Count; i++)
            {
                if (!A[i].Alive || A[i].Surf != surf) continue;
                GooHit hit;
                if (skin.Carry(surf, ref A[i].At)) continue;
                if (skin.ClosestOn(surf, A[i].P, reach, A[i].N, out hit)) { A[i].At = hit.At; A[i].N = hit.Normal; }
                else { Fall(i, false); fell++; }
            }
            return fell;
        }

        private SkinSet _skin;
        private System.Action<int, int> _follow;

        private void Follow(int from, int to)
        {
            var meshes = _skin.Meshes;
            for (int i = from; i < to; i++)
            {
                if (!A[i].Alive || A[i].Surf < 0 || A[i].Surf >= meshes.Count || !meshes[A[i].Surf].Alive || !meshes[A[i].Surf].Holds) continue;
                Vector3 p, n;
                if (!meshes[A[i].Surf].Where(ref A[i].At, out p, out n)) continue;
                A[i].P = p;
                A[i].N = n;
                if (A[i].Nd.sqrMagnitude < 0.1f) A[i].Nd = n;
            }
        }

        public void Step(float dt)
        {
            if (Alive == 0)
            {
                if (Count > 0) { Count = 0; _free.Clear(); Build(); }
                return;
            }
            Build();
            _dt = dt;
            Drain(dt);
            // each piece adds up its neighbours and keeps the sum itself: on worker threads
            ParallelFor.Run(Count, _dense ?? (_dense = Dense), 32);
            Rest(dt);
        }

        private float _dt;
        private System.Action<int, int> _dense;

        /// <summary>By emitter: how much goo its pieces may be together, m3; 0 = no limit.</summary>
        public readonly float[] Keep = new float[128];
        private readonly float[] _sum = new float[128], _share = new float[128];

        /// <summary>
        /// Piles that keep their size: what is over it is taken from pieces that have settled, most from those covered by
        /// others, so nothing seen goes away and the rim stays as it is.
        /// </summary>
        private void Drain(float dt)
        {
            bool any = false;
            for (int e = 0; e < 128; e++) { _sum[e] = _share[e] = 0f; any |= Keep[e] > 0f; }
            if (!any) return;
            for (int i = 0; i < Count; i++)
            {
                int e = A[i].Em;
                if (!A[i].Alive || e < 0 || Keep[e] <= 0f || A[i].Paint) continue;
                _sum[e] += A[i].Vol;
                _share[e] += A[i].Vol * Covered(i);
            }
            for (int i = 0; i < Count; i++)
            {
                int e = A[i].Em;
                if (!A[i].Alive || e < 0 || Keep[e] <= 0f || A[i].Paint) continue;
                float over = _sum[e] - Keep[e];
                if (over <= 0f || _share[e] <= 1e-12f) continue;
                float part = Mathf.Min(0.1f, over * Mathf.Min(1f, dt / 0.35f) / _share[e] * Covered(i));
                A[i].Vol *= 1f - part;
                A[i].R = Radius(A[i].Vol);
                if (A[i].Vol < 0.03e-6f && A[i].Age > 1f && A[i].Out <= 0f) A[i].Out = 3f;
            }
        }

        /// <summary>How much of a piece may go: 0 = it has just landed, about 1 = old and deep under others.</summary>
        private float Covered(int i)
        {
            float over = Mathf.Clamp01((A[i].Height - A[i].Below) / Mathf.Max(0.004f, 0.6f * A[i].Height));
            return Mathf.Clamp01((A[i].Age - 0.4f) / 1.5f) * (0.02f + over * over);
        }

        /// <summary>Height and the way downhill of pieces from..to, from the pieces around them.</summary>
        private void Dense(int from, int to)
        {
            float dt = _dt;
            float inv = 1f / K;
            for (int i = from; i < to; i++)
            {
                if (!A[i].Alive) continue;
                // a piece that has lain still a while keeps its height for 3 steps, on screen
                if (Lod && A[i].Age > 2f && A[i].Speed < 2e-5f && ((i + _tick) & 3) != 0) continue;
                ref Piece a = ref A[i];
                Vector3 g = Vector3.zero;
                float h = 0f, below = 0f;
                float nx = a.Nd.x, ny = a.Nd.y, nz = a.Nd.z;
                int cx = Fl(a.P.x * inv), cy = Fl(a.P.y * inv), cz = Fl(a.P.z * inv);
                for (int z = cz - 1; z <= cz + 1; z++)
                for (int y = cy - 1; y <= cy + 1; y++)
                for (int x = cx - 1; x <= cx + 1; x++)
                    for (int j = _head[Hash(x, y, z)]; j >= 0; j = _next[j])
                    {
                        ref Piece b = ref A[j];
                        if (b.Wide) continue;
                        if (!b.Alive || Fl(b.P.x * inv) != x || Fl(b.P.y * inv) != y || Fl(b.P.z * inv) != z) continue;
                        float dx = (float)(a.P.x - b.P.x), dy = (float)(a.P.y - b.P.y), dz = (float)(a.P.z - b.P.z);
                        float up = (float)(dx * nx + dy * ny + dz * nz);
                        dx = (float)(dx - (float)(nx * up)); dy = (float)(dy - (float)(ny * up)); dz = (float)(dz - (float)(nz * up));
                        float d2 = (float)(dx * dx + dy * dy + dz * dz);
                        if (d2 >= K * K) continue;
                        float q = 1f - d2 / (K * K);
                        float w = b.Vol * Norm * q * q * q;
                        h += w;
                        if (b.Order < a.Order) below += w;
                        if (j != i)
                        {
                            if (d2 < 1e-10f) { Vector3 any = new Vector3(Mathf.Cos(a.Seed * 99f), 0f, Mathf.Sin(a.Seed * 99f)) * 1e-4f; dx = any.x; dy = any.y; dz = any.z; }
                            float k = (float)(-6f * b.Vol * Norm * q * q / (K * K));
                            g.x += (float)(dx * k); g.y += (float)(dy * k); g.z += (float)(dz * k);
                        }
                    }
                int ux = Fl(a.P.x * _wideInv), uy = Fl(a.P.y * _wideInv), uz = Fl(a.P.z * _wideInv);
                for (int e = _nWide > 0 ? _wideHead[WideHash(ux, uy, uz)] : 0; e > 0; e = _wide[e - 1].Next)
                {
                    // as above, over the width of each
                    if (_wide[e - 1].X != ux || _wide[e - 1].Y != uy || _wide[e - 1].Z != uz) continue;
                    ref WideOne b = ref _ones[_wide[e - 1].Of];
                    int j = b.Piece;
                    if (!A[j].Alive || !A[j].Wide) continue;
                    float dx = a.P.x - b.X, dy = a.P.y - b.Y, dz = a.P.z - b.Z;
                    float up = dx * nx + dy * ny + dz * nz;
                    if (up > b.Most || up < -b.Most) continue;
                    dx -= nx * up; dy -= ny * up; dz -= nz * up;
                    float d2 = dx * dx + dy * dy + dz * dz;
                    if (d2 >= b.R2) continue;
                    float q = 1f - d2 / b.R2;
                    float w = b.High * q * q * q;
                    h += w;
                    if (A[j].Order < a.Order) below += w;
                    if (j == i) continue;
                    if (d2 < 1e-10f) { dx = Mathf.Cos(a.Seed * 99f) * 1e-4f; dz = Mathf.Sin(a.Seed * 99f) * 1e-4f; }
                    float k = -6f * b.High * q * q / b.R2;
                    g.x += dx * k; g.y += dy * k; g.z += dz * k;
                }
                a.Height = h;
                a.Below = below;
                var p = _s.ParamsOf(a.Em);
                float slope = g.magnitude;
                float yield = p[(int)Pm.StackHeight];
                Vector3 v = Vector3.zero;
                if (slope > yield)
                {
                    float edge = 0.007f * p[(int)Pm.EdgeThick];
                    float thick = Mathf.Min(1f, h / edge);
                    // a tall heap presses harder at its foot
                    float sp = 0.0085f * p[(int)Pm.SpreadSpeed] * (slope - yield) * thick * thick * (1f + 2f * Mathf.Max(0f, h / 0.03f - 1f));
                    v = -g / slope * Mathf.Min(sp, 0.06f);
                }
                if (a.Push.sqrMagnitude > 1e-6f)
                {
                    v += a.Push;
                    a.Push *= Mathf.Exp(-Brake * dt);
                }
                // a little downhill on a leaning surface
                if (a.Nd.y < 0.995f)
                {
                    Vector3 dn = Vector3.down - a.Nd * Vector3.Dot(Vector3.down, a.Nd);
                    v += dn * (0.02f * p[(int)Pm.SpreadSpeed] * Mathf.Min(1f, h / 0.01f));
                }
                _vel[i] = v;
            }
        }

        private void Rest(float dt)
        {
            for (int i = 0; i < Count; i++)
            {
                if (!A[i].Alive) continue;
                ref Piece a = ref A[i];
                var p = _s.ParamsOf(a.Em);
                a.Age += dt;
                if (a.Out > 0f)
                {
                    a.Fade -= a.Out * dt;
                    if (a.Fade <= 0f) { Kill(i); continue; }
                }
                if (!a.Paint && a.Life > 0f && a.Age > a.Life && !(a.Em >= 0 && Keep[a.Em] > 0f))
                {
                    a.Fade -= dt * 0.5f;
                    if (a.Fade <= 0f) { Kill(i); continue; }
                }
                a.Rd += (a.R - a.Rd) * 0.12f;
                a.Nd = Vector3.Lerp(a.Nd, a.N, 0.04f).normalized;
                if (a.Off.sqrMagnitude > 1e-10f) a.Off *= 0.8f; else a.Off = Vector3.zero;
                if (a.Surf >= 0 && a.Nd.y < 0.4f && Steep(i)) continue;
                a.Speed = _vel[i].magnitude;
                int every = a.Speed < 0.002f ? 4 : a.Speed < 0.006f ? 2 : 1;
                if (a.Speed > 2e-5f && (i + _tick) % every == 0) Move(i, _vel[i] * (dt * every));
                if (!A[i].Alive) continue;
                float sink = Mathf.Max(0.1f, p[(int)Pm.SinkTime]);
                float u = Mathf.Clamp01(a.Age / sink);
                // it lies on the pieces under it, and settles into them
                float want = a.Below * Mathf.Lerp(1f, 0.8f, u) + 0.28f * a.Rd;
                a.Put += (want - a.Put) * Mathf.Clamp01(dt * (a.Age < 0.2f ? 12f : 2.5f / sink));
                // far over what is under it (it slid off the heap, or the heap went from under it): it does not hang there (0.20.2)
                float hangs = a.Put - want - 0.01f - 0.3f * a.Rd;
                if (hangs > 0f) a.Put -= hangs * Mathf.Min(1f, 5f * dt);
                Bubble(i, p, dt);
            }
            _tick++;
            if (Alive > 60 && _tick % 3 == 0) MergeOne(-1);
        }

        private int _tick;
        public bool Lod;                            // on screen only: settled pieces are worked out less often
        private const float Brake = 9f;          // per second, of what is splashed outward

        /// <summary>What it lies on has turned: it runs on as a string.</summary>
        private bool Steep(int i)
        {
            int m = _s.NewNode(A[i].P, Vector3.zero, A[i].Vol, A[i].Em, A[i].Life);
            if (m < 0) return false;
            Like(m, i);
            var hit = new GooHit { Surf = A[i].Surf, Plane = A[i].Plane, At = A[i].At, Point = A[i].P, Normal = A[i].N };
            _s.N[m].Webbed = true; _s.N[m].Age = A[i].Age;
            _s.N[m].R = Mathf.Pow(A[i].Vol * 0.2387f, 0.3333f);
            Vector3 drawn = Drawn(ref A[i]);
            _s.Stick(m, ref hit);
            // not new goo that came down: it does not go back into the heap at once
            _s.N[m].StuckT = 1f; _s.N[m].Lay = 1f; _s.N[m].Nd = A[i].Nd;
            _s.N[m].Off = Vector3.ClampMagnitude(drawn - _s.N[m].P, 0.02f);
            // it was one mass with those beside it, and stays that
            _s.Tie2(m, 2.2f * A[i].R + 0.004f);
            Kill(i);
            return true;
        }

        /// <summary>A blob made out of a piece.</summary>
        private void Like(int m, int i)
        {
            _s.N[m].Paint = A[i].Paint; _s.N[m].Fade = A[i].Fade; _s.N[m].Out = A[i].Out;
            _s.N[m].OwnCol = A[i].OwnCol; _s.N[m].Col = A[i].Col; _s.N[m].Stroke = A[i].Stroke;
        }

        private void Move(int i, Vector3 d)
        {
            ref Piece a = ref A[i];
            Vector3 to = a.P + d;
            if (a.Surf >= 0)
            {
                GooHit hit;
                bool own = _s.Skin.ClosestOn(a.Surf, to, 0.012f, a.Nd, out hit, d.magnitude + 1e-4f);
                if (!own && !_s.Skin.Closest(to, 0.014f, 0.014f, out hit, a.Em)) return;
                // one steep triangle is not yet an edge: what it lies on in the mean decides (Steep)
                if (!own && hit.Normal.y < 0.45f)
                {
                    // over the edge: it runs on as a string
                    int m = _s.NewNode(hit.Point, Vector3.zero, a.Vol, a.Em, a.Life);
                    if (m >= 0)
                    {
                        Like(m, i);
                        _s.N[m].Webbed = true; _s.N[m].Age = a.Age;
                        _s.N[m].R = Mathf.Pow(a.Vol * 0.2387f, 0.3333f);
                        Vector3 drawn = Drawn(ref a);
                        _s.Stick(m, ref hit);
                        _s.N[m].StuckT = 1f; _s.N[m].Lay = 1f;
                        _s.N[m].Off = Vector3.ClampMagnitude(drawn - _s.N[m].P, 0.02f);
                        _s.Tie2(m, 1.5f * a.R + 0.004f);
                        Kill(i);
                    }
                    return;
                }
                // a jump is drawn as a way; being held back at an edge is none
                if (StrandSolver.Jump(hit.Point - a.P, d)) a.Off = Vector3.ClampMagnitude(a.Off + to - hit.Point, 0.02f);
                a.P = hit.Point; a.N = hit.Normal; a.Surf = hit.Surf; a.Plane = hit.Plane; a.At = hit.At;
                return;
            }
            if (a.Plane >= 0 && a.Plane < _s.Skin.Planes.Count)
            {
                var pl = _s.Skin.Planes[a.Plane];
                float dist = pl.Distance(to);
                if (dist == float.MaxValue)
                {
                    int m = _s.NewNode(a.P + d.normalized * 0.004f, d.normalized * 0.02f, a.Vol, a.Em, a.Life);
                    if (m >= 0) { Like(m, i); _s.N[m].Webbed = true; _s.N[m].Hang = 0.3f; Kill(i); }
                    return;
                }
                a.P = to - pl.Normal * dist;
                a.At.P = a.P;
            }
        }

        private void Bubble(int i, float[] p, float dt)
        {
            ref Piece a = ref A[i];
            if (a.Pop > 0f) a.Pop = Mathf.Max(0f, a.Pop - dt / 0.35f);
            if (a.BubMax > 0f)
            {
                a.BubT += dt / Mathf.Max(0.1f, p[(int)Pm.PopTime] * (0.7f + 0.8f * a.Seed));
                if (a.BubT >= 1f) { a.Pop = 1f; a.BubT = 0f; a.BubMax = -a.BubMax; }
                return;
            }
            if (a.Pop > 0f) return;
            a.BubMax = 0f;
            float bub = p[(int)Pm.Bubbles];
            if (bub <= 0f || a.Height < 0.004f) return;
            // it bubbles while it is young or still moving, and more under a fresh landing
            float life = Mathf.Max(Mathf.Clamp01(a.Speed / 0.0015f), Mathf.Clamp01(1.4f - a.Age / (2.5f * Mathf.Max(0.5f, p[(int)Pm.SinkTime]))));
            float rate = bub * 0.55f * life;
            bool rim = a.Height < 0.010f;
            if (rim) rate *= 1f + 2f * p[(int)Pm.Froth];
            if (_s.Rnd() < rate * dt)
            {
                a.BubMax = (rim ? 0.0028f + 0.002f * _s.Rnd() : 0.004f + 0.007f * _s.Rnd() * _s.Rnd()) * p[(int)Pm.BubbleSize];
                a.BubT = 0f;
                a.BubAt = new Vector3(_s.Rnd() - 0.5f, 0f, _s.Rnd() - 0.5f) * a.R;
            }
        }

        private int _mergeAt;

        /// <summary>
        /// The limit is reached and nothing has sunk in yet: the piece that shows least goes into the one nearest to it,
        /// ripe or not. Without this a fast pour goes past the limit and the simulation stands still.
        /// </summary>
        private void Squeeze(int em)
        {
            int best = -1;
            float bs = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                if (!A[i].Alive || A[i].Em != em || A[i].Paint) continue;
                // small, old and covered ones first
                float s = A[i].Vol * 1e6f - 0.2f * A[i].Age - 60f * Mathf.Max(0f, A[i].Height - A[i].Below);
                if (s < bs) { bs = s; best = i; }
            }
            if (best < 0) return;
            int with = -1;
            float bd = float.MaxValue;
            for (int j = 0; j < Count; j++)
            {
                if (j == best || !A[j].Alive || A[j].Em != em || A[j].Surf != A[best].Surf || A[j].Paint || A[j].Out != A[best].Out) continue;
                float d = (A[j].P - A[best].P).sqrMagnitude * (1f + A[j].Vol * 4e5f);
                if (d < bd) { bd = d; with = j; }
            }
            if (with < 0) return;
            float v = A[with].Vol + A[best].Vol;
            A[with].Vol = v;
            A[with].R = Radius(v);
            Kill(best);
        }

        private bool Buried(int i) => A[i].Height - A[i].Below > 0.022f;

        /// <summary>Sunk pieces close together become one, so a long spill does not get slower. A few per call, found through the grid.</summary>
        private void MergeOne(int em)
        {
            float inv = 1f / K;
            int looked = 0, merged = 0;
            while (looked++ < 96 && merged < 8 && Count > 0)
            {
                int i = _mergeAt++ % Count;
                if (!A[i].Alive || (em >= 0 && A[i].Em != em)) continue;
                float ripe = 1.5f * _s.ParamsOf(A[i].Em)[(int)Pm.SinkTime];
                // a piece that is still part of a string line keeps its place
                if (A[i].Mate >= 0 && A[i].Age < 4f * _s.ParamsOf(A[i].Em)[(int)Pm.SinkTime] && A[i].Height < 0.012f) continue;
                bool crumb = A[i].Vol < 0.3e-6f;
                // deep under others it cannot be seen: it may merge at once, and into bigger pieces
                bool buried = Buried(i);
                float big = buried ? 14e-6f : 5e-6f;
                if ((A[i].Age < ripe && !crumb && !buried) || A[i].Vol > big) continue;
                float reach = buried ? 0.016f : crumb ? 0.011f : 0.0085f;
                int with = -1;
                float bd = reach * reach;
                int cx = Fl(A[i].P.x * inv), cy = Fl(A[i].P.y * inv), cz = Fl(A[i].P.z * inv);
                for (int z = cz - 1; z <= cz + 1; z++)
                for (int y = cy - 1; y <= cy + 1; y++)
                for (int x = cx - 1; x <= cx + 1; x++)
                    for (int j = _head[Hash(x, y, z)]; j >= 0; j = _next[j])
                    {
                        if (j == i || !A[j].Alive || A[j].Em != A[i].Em || A[j].Surf != A[i].Surf || A[j].Vol > big || A[j].Paint != A[i].Paint || A[j].Out != A[i].Out || A[j].Col != A[i].Col) continue;
                        if (buried ? !Buried(j) : A[j].Age < ripe && !(crumb && A[j].Age > 0.3f)) continue;
                        float d2 = (A[j].P - A[i].P).sqrMagnitude;
                        if (d2 < bd) { bd = d2; with = j; }
                    }
                if (with < 0) continue;
                int keep = A[with].Vol > A[i].Vol ? with : i, gone = keep == i ? with : i;
                A[keep].Vol += A[gone].Vol;
                A[keep].R = Radius(A[keep].Vol);
                A[keep].Order = Mathf.Min(A[keep].Order, A[gone].Order);
                Kill(gone);
                merged++;
            }
        }
    }
}