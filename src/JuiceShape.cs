// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.14.0: how a strand of juice swings from side to side: smooth, with turning points at uneven distances, each
    /// more or less opposite to the one before. Asked for in order along the strand; -1..1 in both directions.
    /// </summary>
    internal struct JuiceSway
    {
        private float _a, _b, _shortest, _longest, _turn;
        private Vector2 _from, _to;

        /// <summary>`shortest`, `longest`: between two turning points, m.</summary>
        public void Start(StrandSolver s, float shortest, float longest)
        {
            _shortest = shortest; _longest = longest;
            _turn = s.Rnd() * 6.2831853f;
            _from = Vector2.zero;
            _a = 0f; _b = 0f;
            _to = Vector2.zero;
            Next(s);
            // the first swing is half of one
            _b *= 0.6f;
        }

        private void Next(StrandSolver s)
        {
            _from = _to;
            _a = _b;
            _b = _a + Mathf.Max(1e-4f, Mathf.Lerp(_shortest, _longest, s.Rnd()));
            _turn += 3.1415927f + 1.6f * (s.Rnd() - 0.5f);
            _to = new Vector2(Mathf.Cos(_turn), Mathf.Sin(_turn)) * (0.6f + 0.4f * s.Rnd());
        }

        public Vector2 At(StrandSolver s, float at)
        {
            while (at > _b) Next(s);
            return Vector2.Lerp(_from, _to, Mathf.SmoothStep(0f, 1f, (at - _a) / (_b - _a)));
        }
    }

    /// <summary>
    /// 0.14.0: how thick a strand of juice is along its way, times its thickness: necks and bellies at uneven distances,
    /// each belly a drawn-out drop (slowly fatter, quickly thin again). Asked for in order along the strand.
    /// </summary>
    internal struct JuiceWidth
    {
        private float _a, _b, _from, _to, _unit, _vary;
        private bool _belly;         // going towards one

        /// <summary>`thick`: the strand's radius, which the distances go by; `vary` 0..1.</summary>
        public void Start(StrandSolver s, float thick, float vary)
        {
            _unit = Mathf.Max(1e-4f, thick);
            _vary = Mathf.Clamp01(vary);
            _a = 0f;
            _belly = s.Rnd() < 0.5f;
            _from = _to = 1f;
            _b = 0f;
            Next(s);
            _b *= 0.3f + 0.7f * s.Rnd();
        }

        private void Next(StrandSolver s)
        {
            _from = _to;
            _a = _b;
            _belly = !_belly;
            // mostly short ones, now and then a long one; no two alike, or it looks like beads on a string
            float q = s.Rnd();
            _b = _a + (_belly ? Mathf.Lerp(2.4f, 9f, q * q) : Mathf.Lerp(1.7f, 5.5f, q * q)) * _unit;
            q = s.Rnd();
            // these are the widths at the default, 0.7
            _to = Mathf.Pow(_belly ? 1.05f + 0.85f * q : 0.3f + 0.45f * q * q, _vary / 0.7f);
        }

        public float At(StrandSolver s, float at)
        {
            while (at > _b) Next(s);
            return Mathf.Lerp(_from, _to, Mathf.SmoothStep(0f, 1f, (at - _a) / (_b - _a)));
        }

        /// <summary>The last bit of a strand: a neck, then the fat drop at its tip. `w`: its width there, `left`: how far
        /// it still goes to its end; both in strand thicknesses.</summary>
        public static float Tip(float w, float left, float vary)
        {
            vary = Mathf.Clamp01(vary);
            float neck = Mathf.Pow(0.42f, vary / 0.7f), drop = Mathf.Lerp(1.25f, 1.75f, vary);
            float t = Mathf.Lerp(neck, w, Mathf.SmoothStep(0f, 1f, (left - 4f) / 3.5f));
            return Mathf.Lerp(drop, t, Mathf.SmoothStep(0f, 1f, (left - 0.7f) / 2.8f));
        }
    }

    /// <summary>0.14.0: the shape of juice strands, the same for a burst and for drawn ones.</summary>
    internal static class JuiceShape
    {
        /// <summary>How far apart a strand's blobs are.</summary>
        public static float Gap(float thick) => Mathf.Clamp(1.25f * thick, 0.0025f, 0.012f);

        /// <summary>The distance between two bends.</summary>
        public const float BendShort = 0.025f, BendLong = 0.05f;

        /// <summary>The direction `d` turned towards `want`, over `step`, no sharper than a strand `r` in radius can bend.</summary>
        public static Vector3 Turn(Vector3 d, Vector3 want, float step, float r)
        {
            return Vector3.RotateTowards(d, want, step / Mathf.Max(0.004f, 5f * r), 0f).normalized;
        }
    }
}
