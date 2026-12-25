// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// One cell of the sheet between two fingers of a burst: a patch between two blobs of one finger (A0, A1, outwards)
    /// and two of the other (B0, B1).
    /// </summary>
    internal struct Film
    {
        public bool Alive;
        public int A0, A1, B0, B1;
        public float Sa, Sb, Sc, Sd;      // random numbers of the four blobs: tells whether a place was given to another one
        public sbyte Em;
        public Vector3 From;              // where the burst left
        public float Tear;                // metres from there at which it opens
        public float Wide;                // and how wide it may get before
        public float Hole;                // 0 = whole, 1 = all of it is in the strings round it
        public float Grow;                // how fast the hole grows, per second
        public float Vol, Age;
        public bool Front;                // at the tips
        public float Cu, Cv;              // where in the cell it opens
        public int Link;                  // the tie across its outer edge, -1 = none
    }

    /// <summary>
    /// The sheet of a burst. It stays whole until it has travelled its distance, however fast; then a hole opens in the
    /// middle of each cell and its goo goes into the strings round it. The tips are there first, so it tears from the
    /// tips towards the root.
    /// </summary>
    internal class FilmSet
    {
        public Film[] F = new Film[128];
        public int Count, Alive;
        private readonly StrandSolver _s;

        public FilmSet(StrandSolver s) { _s = s; }

        public void Clear() { Count = Alive = 0; }

        public float TotalVolume()
        {
            float v = 0f;
            for (int i = 0; i < Count; i++) if (F[i].Alive) v += F[i].Vol;
            return v;
        }

        public int Add(Film f)
        {
            int i = -1;
            if (Alive < Count) for (int k = 0; k < Count; k++) if (!F[k].Alive) { i = k; break; }
            if (i < 0)
            {
                if (Count >= F.Length) System.Array.Resize(ref F, F.Length * 2);
                i = Count++;
            }
            f.Alive = true;
            f.Cu = 0.38f + 0.24f * Mathf.Repeat(_s.N[f.A1].Seed * 7.3f, 1f); f.Cv = 0.35f + 0.3f * Mathf.Repeat(_s.N[f.B1].Seed * 9.1f, 1f);
            f.Sa = _s.N[f.A0].Seed; f.Sb = _s.N[f.A1].Seed; f.Sc = _s.N[f.B0].Seed; f.Sd = _s.N[f.B1].Seed;
            F[i] = f;
            Alive++;
            return i;
        }

        private bool Is(int n, float seed) => n >= 0 && n < _s.NCount && _s.N[n].St != Ns.Dead && _s.N[n].Seed == seed;

        /// <summary>Are its four corners still the blobs it was made for?</summary>
        public bool Whole(int i) => Is(F[i].A0, F[i].Sa) && Is(F[i].A1, F[i].Sb) && Is(F[i].B0, F[i].Sc) && Is(F[i].B1, F[i].Sd);

        private void Give(int n, float seed, float v)
        {
            if (Is(n, seed)) _s.N[n].Vol += v;
        }

        private void Share(int i, float v)
        {
            int n = (Is(F[i].A0, F[i].Sa) ? 1 : 0) + (Is(F[i].A1, F[i].Sb) ? 1 : 0) + (Is(F[i].B0, F[i].Sc) ? 1 : 0) + (Is(F[i].B1, F[i].Sd) ? 1 : 0);
            if (n == 0) return;
            v /= n;
            Give(F[i].A0, F[i].Sa, v); Give(F[i].A1, F[i].Sb, v); Give(F[i].B0, F[i].Sc, v); Give(F[i].B1, F[i].Sd, v);
        }

        private void Kill(int i)
        {
            Share(i, F[i].Vol);
            F[i].Vol = 0f;
            F[i].Alive = false;
            Alive--;
            Loose(i);
        }

        // the tie across its outer edge holds only while it is whole
        private void Loose(int i)
        {
            int l = F[i].Link;
            F[i].Link = -1;
            if (l >= 0 && l < _s.LCount && _s.L[l].Alive && _s.L[l].Sheet && _s.L[l].Hold > 50f) _s.L[l].Hold = 0f;
        }

        public void Step(float dt)
        {
            if (Alive == 0) { Count = 0; return; }
            for (int i = 0; i < Count; i++)
            {
                if (!F[i].Alive) continue;
                if (!Whole(i)) { Kill(i); continue; }
                ref Film f = ref F[i];
                f.Age += dt;
                if (_s.N[f.A0].Fade <= 0.05f && _s.N[f.B0].Fade <= 0.05f) { Kill(i); continue; }
                if (f.Hole <= 0f)
                {
                    Vector3 mid = 0.25f * (_s.N[f.A0].P + _s.N[f.A1].P + _s.N[f.B0].P + _s.N[f.B1].P);
                    bool landed = _s.N[f.A1].St == Ns.Stuck || _s.N[f.B1].St == Ns.Stuck;
                    // far enough, or it has come down, or it hangs in the air for long
                    bool wide = (_s.N[f.A1].P - _s.N[f.B1].P).sqrMagnitude > f.Wide * f.Wide;
                    if ((mid - f.From).magnitude < f.Tear && !wide && !landed && f.Age < 1.5f) continue;
                    f.Hole = 1e-3f;
                    Loose(i);
                    if (f.Front && _s.Rnd() < 0.3f)
                    {
                        // the edge throws a drop
                        float v = 0.25f * f.Vol;
                        int d = _s.NewNode(mid, 0.25f * (_s.N[f.A0].V + _s.N[f.A1].V + _s.N[f.B0].V + _s.N[f.B1].V) * (1.1f + 0.3f * _s.Rnd()), v, f.Em, _s.N[f.A0].Life);
                        if (d >= 0) { F[i].Vol -= v; _s.N[d].Ignore = 0.02f; _s.N[d].Webbed = true; _s.N[d].FadeAt = _s.N[f.A0].FadeAt; _s.N[d].Through = _s.N[f.A0].Through; _s.N[d].Out = _s.N[f.A0].Out; _s.N[d].Rain = _s.N[f.A0].Rain; }
                        if (!F[i].Alive || !Whole(i)) continue;
                    }
                    continue;
                }
                float was = f.Hole;
                // pulled far apart it is gone in a moment
                float apart = (_s.N[f.A1].P - _s.N[f.B1].P).magnitude / Mathf.Max(0.01f, f.Wide);
                f.Hole = Mathf.Min(1f, f.Hole + f.Grow * dt * Mathf.Clamp(apart, 1f, 6f));
                float give = f.Vol * Mathf.Clamp01((f.Hole - was) / Mathf.Max(1e-4f, 1f - was));
                f.Vol -= give;
                Share(i, give);
                if (f.Hole >= 1f) Kill(i);
            }
        }

        public void Follow(int from, int to)
        {
            for (int i = 0; i < Count; i++) if (F[i].Em > from) F[i].Em += (sbyte)to;
        }
    }
}
