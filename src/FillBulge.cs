// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 1.0.4: how far a balloon's skin bulges out over any outline, however it is dented: like a film over a frame with air
    /// under it. On a grid of its own; at its nodes the height (squared: that is even right up to the outline) and its lean.
    /// </summary>
    internal sealed class FillBulge
    {
        public const int Across = 30;
        public int Nx, Ny;
        public float Cell;
        public Vector2 Lo;
        private const int Most = (Across + 6) * (Across + 6);
        /// <summary>Height squared; how far inside the outline (below 0: outside).</summary>
        public readonly float[] U = new float[Most], In = new float[Most];
        public readonly Vector2[] Lean = new Vector2[Most];
        private readonly float[] _diag = new float[Most];
        private readonly int[] _turns = new int[(Across + 7) * (Across + 6)];
        private readonly Vector2[] _tmp = new Vector2[Most];
        private bool _has;

        public unsafe void Make(Vector2[] p, Vector2 min, Vector2 max)
        {
            int n = p.Length, nx0 = Nx, ny0 = Ny;
            float big = Mathf.Max(1e-4f, Mathf.Max(max.x - min.x, max.y - min.y)), h = Cell = big / Across, near = 2.2f * h, one = 1f / h;
            Nx = Mathf.Min(Across + 6, Mathf.CeilToInt((max.x - min.x) * one) + 5); Ny = Mathf.Min(Across + 6, Mathf.CeilToInt((max.y - min.y) * one) + 5);
            Lo = 0.5f * (min + max) - 0.5f * h * new Vector2(Nx - 1, Ny - 1);
            int all = Nx * Ny;
            if (nx0 != Nx || ny0 != Ny) _has = false;
            for (int k = 0; k < all; k++) In[k] = near * near;
            float area = 0f;
            for (int i = 0; i < n; i++) { Vector2 a = p[i], b = p[i + 1 < n ? i + 1 : 0]; area += a.x * b.y - b.x * a.y; }
            int right = area >= 0f ? 1 : -1;
            // how near each node is to the outline
            for (int i = 0; i < n; i++)
            {
                Vector2 a = (p[i] - Lo) * one, b = (p[i + 1 < n ? i + 1 : 0] - Lo) * one, e = b - a;
                float l = e.sqrMagnitude, ax = a.x, ay = a.y, ex = e.x, ey = e.y, per = l > 1e-12f ? 1f / l : 0f, hh = h * h;
                int x0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.x, b.x) - 2.2f)), x1 = Mathf.Min(Nx - 1, Mathf.FloorToInt(Mathf.Max(a.x, b.x) + 2.2f));
                int y0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.y, b.y) - 2.2f)), y1 = Mathf.Min(Ny - 1, Mathf.FloorToInt(Mathf.Max(a.y, b.y) + 2.2f));
                fixed (float* to = In)
                    for (int y = y0; y <= y1; y++)
                    {
                        float* o = to + y * Nx;
                        for (int x = x0; x <= x1; x++)
                        {
                            float dx = x - ax, dy = y - ay, t = (dx * ex + dy * ey) * per;
                            t = t < 0f ? 0f : t > 1f ? 1f : t;
                            dx -= ex * t; dy -= ey * t;
                            float d = (dx * dx + dy * dy) * hh;
                            if (d < o[x]) o[x] = d;
                        }
                    }
            }
            // which of them are inside: how often the outline goes round them
            int row = Nx + 1;
            System.Array.Clear(_turns, 0, row * Ny);
            for (int i = 0; i < n; i++)
            {
                Vector2 a = p[i], b = p[i + 1 < n ? i + 1 : 0];
                float ay = (a.y - Lo.y) * one, by = (b.y - Lo.y) * one;
                int y0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(ay, by))), y1 = Mathf.Min(Ny - 1, Mathf.CeilToInt(Mathf.Max(ay, by)) - 1), way = by > ay ? -1 : 1;
                for (int y = y0; y <= y1; y++)
                    _turns[y * row + Mathf.Clamp(Mathf.CeilToInt((a.x + (b.x - a.x) * ((y - ay) / (by - ay)) - Lo.x) * one), 0, Nx)] += way;
            }
            for (int y = 0; y < Ny; y++)
                for (int x = 0, w = 0; x < Nx; x++) { w += _turns[y * row + x]; int k = y * Nx + x; In[k] = (float)System.Math.Sqrt(In[k]) * (w * right > 0 ? 1f : -1f); }
            // the film
            for (int y = 1; y < Ny - 1; y++)
                for (int x = 1; x < Nx - 1; x++)
                {
                    int k = y * Nx + x;
                    if (In[k] <= 0f) { _diag[k] = 0f; U[k] = 0f; continue; }
                    float d = 4f, own = Mathf.Max(In[k], 0.12f * h);
                    if (In[k - 1] <= 0f) d -= In[k - 1] / own;
                    if (In[k + 1] <= 0f) d -= In[k + 1] / own;
                    if (In[k - Nx] <= 0f) d -= In[k - Nx] / own;
                    if (In[k + Nx] <= 0f) d -= In[k + Nx] / own;
                    _diag[k] = 1f / d;
                    if (!_has) U[k] = 0f;
                }
            for (int x = 0; x < Nx; x++) U[x] = U[(Ny - 1) * Nx + x] = _diag[x] = _diag[(Ny - 1) * Nx + x] = 0f;
            for (int y = 0; y < Ny; y++) U[y * Nx] = U[y * Nx + Nx - 1] = _diag[y * Nx] = _diag[y * Nx + Nx - 1] = 0f;
            float air = 4f * h * h;
            for (int pass = _has ? 14 : 60; pass > 0; pass--) Pass(air);
            _has = true;
            // a little past the outline it goes on as it went
            for (int y = 0; y < Ny; y++)
                for (int x = 0; x < Nx; x++)
                {
                    int k = y * Nx + x;
                    if (In[k] > 0f) continue;
                    float sum = 0f; int c = 0;
                    for (int q = 0; q < 8; q++)
                    {
                        int x1 = x + Sx[q], y1 = y + Sy[q];
                        if (x1 < 0 || y1 < 0 || x1 >= Nx || y1 >= Ny) continue;
                        int k1 = y1 * Nx + x1;
                        if (In[k1] <= 0f) continue;
                        sum += U[k1] * In[k] / Mathf.Max(In[k1], 0.12f * h); c++;
                    }
                    _tmp[k] = new Vector2(c > 0 ? sum / c : -air, 0f);
                }
            for (int k = 0; k < all; k++) if (In[k] <= 0f) U[k] = _tmp[k].x;
            for (int y = 0; y < Ny; y++)
                for (int x = 0; x < Nx; x++)
                {
                    int k = y * Nx + x;
                    if (In[k] <= 0f) { Lean[k] = Vector2.zero; continue; }
                    Lean[k] = new Vector2(U[k + 1] - U[k - 1], U[k + Nx] - U[k - Nx]) * (0.5f * one);
                }
            for (int y = 0; y < Ny; y++)
                for (int x = 0; x < Nx; x++)
                {
                    int k = y * Nx + x;
                    if (In[k] > 0f) continue;
                    Vector2 sum = Vector2.zero; int c = 0;
                    for (int q = 0; q < 8; q++)
                    {
                        int x1 = x + Sx[q], y1 = y + Sy[q];
                        if (x1 < 0 || y1 < 0 || x1 >= Nx || y1 >= Ny || In[y1 * Nx + x1] <= 0f) continue;
                        sum += Lean[y1 * Nx + x1]; c++;
                    }
                    _tmp[k] = c > 0 ? sum / c : Vector2.zero;
                }
            for (int k = 0; k < all; k++) if (In[k] <= 0f) Lean[k] = _tmp[k];
        }

        private static readonly int[] Sx = { -1, 1, 0, 0, -1, 1, -1, 1 }, Sy = { 0, 0, -1, 1, -1, -1, 1, 1 };

        private unsafe void Pass(float air)
        {
            fixed (float* u = U, g = _diag)
                for (int y = 1; y < Ny - 1; y++)
                {
                    int k = y * Nx + 1;
                    for (int x = 1; x < Nx - 1; x++, k++)
                    {
                        if (g[k] == 0f) continue;
                        u[k] += 1.75f * ((u[k - 1] + u[k + 1] + u[k - Nx] + u[k + Nx] + air) * g[k] - u[k]);
                    }
                }
        }
    }
}
