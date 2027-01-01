// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.IO;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>0.24.0: a fill with depth in scenes, undo and recordings.</summary>
    internal sealed partial class FillSim
    {
        /// <summary>Nothing in it, before the next frame of a recording is shown.</summary>
        public void Empty() { _whN = 0; Count = AirN = ThN = 0; Given = false; Seen++; }

        private static void W(BinaryWriter w, Vector2 v) { w.Write(v.x); w.Write(v.y); }
        private static Vector2 V2(BinaryReader r) { float x = r.ReadSingle(); return new Vector2(x, r.ReadSingle()); }

        // ------------------------------------------------------------------ scenes, undo

        /// <summary>All of it as it is, so that it goes on as if nothing had been.</summary>
        public void WriteDeep(BinaryWriter w)
        {
            w.Write(Depth);
            Write(w);
            for (int i = 0; i < Count; i++)
            {
                w.Write(A[i].Age); w.Write(A[i].Z); w.Write(A[i].VZ); w.Write(A[i].Tone); w.Write(A[i].Ease); W(w, A[i].Dir);
                w.Write(A[i].Born); w.Write(A[i].Front); w.Write(A[i].Loose);
                w.Write(A[i].D); W(w, A[i].N); w.Write(A[i].Safe); w.Write(A[i].Hint);
            }
            w.Write(Clock); w.Write(_s1); w.Write(_s2); w.Write(_s3); w.Write(_round); w.Write(_pump); w.Write(_row); w.Write(_since);
            w.Write(Rand); w.Write(In); w.Write(Gone); w.Write(_quiet); w.Write(_calm); w.Write(_still);
            w.Write(_thNext); w.Write(_thRnd); w.Write(_jets); W(w, _lastHit); w.Write(_tipBorn);
            w.Write(ThN);
            for (int i = 0; i < ThN; i++)
            {
                Thread t = Th[i];
                W(w, t.A); W(w, t.B); W(w, t.V); w.Write(t.R); w.Write(t.Age); w.Write(t.Life); w.Write(t.Most); w.Write(t.Tone); w.Write(t.Cut); w.Write(t.Lone); w.Write(t.Kind);
            }
            for (int i = 0; i < FillShape.N; i++) w.Write(Shape.Hit[i]);
            W(w, _mlo); W(w, _mhi); w.Write(_stir); W(w, _pull0); w.Write(_pulled);
            w.Write(Given);
            if (Given) WriteAir(w);
        }

        public void ReadDeep(BinaryReader r, ref FillCfg c)
        {
            float depth = r.ReadSingle();
            Read(r, ref c);
            Depth = depth;
            Sized(Each);
            for (int i = 0; i < Count; i++)
            {
                ref Dot a = ref A[i];
                a.Age = r.ReadSingle(); a.Z = r.ReadSingle(); a.VZ = r.ReadSingle(); a.Tone = r.ReadSingle(); a.Ease = r.ReadSingle(); a.Dir = V2(r);
                a.Born = r.ReadSingle(); a.Front = r.ReadSingle(); a.Loose = r.ReadByte();
                a.D = r.ReadSingle(); a.N = V2(r); a.Safe = r.ReadSingle(); a.Hint = r.ReadInt16();
            }
            Clock = r.ReadSingle(); _s1 = r.ReadSingle(); _s2 = r.ReadSingle(); _s3 = r.ReadSingle(); _round = r.ReadSingle(); _pump = r.ReadSingle(); _row = r.ReadSingle(); _since = r.ReadSingle();
            Rand = r.ReadUInt32(); In = r.ReadInt32(); Gone = r.ReadInt32(); _quiet = r.ReadInt32(); _calm = r.ReadInt32(); _still = r.ReadInt32();
            _thNext = r.ReadSingle(); _thRnd = r.ReadInt32(); _jets = r.ReadInt32(); _lastHit = V2(r); _tipBorn = r.ReadSingle();
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                var t = new Thread { A = V2(r), B = V2(r), V = V2(r), R = r.ReadSingle(), Age = r.ReadSingle(), Life = r.ReadSingle(), Most = r.ReadSingle(), Tone = r.ReadSingle(), Cut = r.ReadSingle(), Lone = r.ReadSingle(), Kind = r.ReadByte() };
                if (ThN < MostTh) Th[ThN++] = t;
            }
            for (int i = 0; i < FillShape.N; i++) Shape.Hit[i] = r.ReadSingle();
            Vector2 lo = V2(r), hi = V2(r);
            _stir = r.ReadSingle(); _pull0 = V2(r); _pulled = r.ReadBoolean(); _wentOut = Gone;
            // it may be drawn before it goes on
            Now = _then = c;
            if ((hi - lo).sqrMagnitude > 1e-9f) Map(ref c, lo, hi); else Map(ref c);
            if (r.ReadBoolean()) { ReadAir(r); Given = true; }
        }

        // ------------------------------------------------------------------ recordings

        private const float MostDab = 64f;           // no bit of it is longer, in S

        private void WriteAir(BinaryWriter w)
        {
            w.Write((ushort)Mathf.Min(AirN, 65535));
            for (int i = 0; i < AirN && i < 65535; i++)
            {
                AirDab d = Air[i];
                float l = Mathf.Max(1e-6f, d.D.magnitude);
                W(w, d.P);
                w.Write((sbyte)(127f * d.D.x / l)); w.Write((sbyte)(127f * d.D.y / l));
                w.Write(Short(d.La / (MostDab * S))); w.Write(Short(d.Lb / (MostDab * S)));
                w.Write(Byte(d.W)); w.Write(Byte(d.Tone)); w.Write(Byte(d.Gone));
            }
        }

        private void ReadAir(BinaryReader r)
        {
            AirN = 0;
            int n = r.ReadUInt16();
            for (int i = 0; i < n; i++)
            {
                Vector2 p = V2(r), d = new Vector2(r.ReadSByte(), r.ReadSByte()) / 127f;
                float la = MostDab * S * (r.ReadUInt16() / 65535f), lb = MostDab * S * (r.ReadUInt16() / 65535f);
                Dab(p, d, la, lb, r.ReadByte() / 255f, r.ReadByte() / 255f, r.ReadByte() / 255f);
            }
        }

        private static byte Byte(float x) => (byte)(255f * Mathf.Clamp01(x) + 0.5f);
        private static ushort Short(float x) => (ushort)(65535f * Mathf.Clamp01(x) + 0.5f);

        /// <summary>Only what is to be seen: goo on the wall, what is in the air as it was drawn, and how the back wall leans.</summary>
        public void WriteFrameDeep(BinaryWriter w)
        {
            if (Tips) { w.Write(_mof.Tip); w.Write(_mof.Neck); w.Write(_mof.Drawn); WriteWhirlFrame(w); }
            Airs();
            FillCfg c = _mof;
            w.Write(Each); w.Write(Depth); w.Write(Shape.Gap); w.Write(_mswell);
            w.Write(c.Length); w.Write(c.W0); w.Write(c.W1); w.Write(c.W2); w.Write(c.W3); w.Write(c.W4); w.Write(c.Bend); w.Write(c.Hang); w.Write(c.Round);
            W(w, _mlo); W(w, _mhi);
            for (int i = 0; i < FillShape.N; i++) W(w, Shape.P[i]);
            float last = Given ? 0f : -1e9f;
            int n = 0;
            for (int i = 0; i < Count; i++) { if (!Given && A[i].Born > last) last = A[i].Born; if (A[i].Jet == 0) n++; }
            Vector2 lo = Shape.Min - Vector2.one * (4f * S), d = Shape.Max + Vector2.one * (4f * S) - lo;
            W(w, lo); W(w, d);
            w.Write((ushort)n);
            for (int i = 0; i < Count; i++)
            {
                if (A[i].Jet != 0) continue;
                w.Write(Short((A[i].P.x - lo.x) / d.x)); w.Write(Short((A[i].P.y - lo.y) / d.y));
                w.Write((sbyte)Mathf.RoundToInt(127f * Mathf.Clamp(A[i].Dir.x, -1f, 1f))); w.Write((sbyte)Mathf.RoundToInt(127f * Mathf.Clamp(A[i].Dir.y, -1f, 1f)));
                w.Write(Short(A[i].Tone)); w.Write(Short(1f + (A[i].Born - last) / 4f));
                w.Write(Byte(A[i].Fade)); w.Write(Byte(A[i].Seed));
            }
            WriteAir(w);
        }

        /// <summary>1.0.4: it has tipped over at its neck; such ones are kept apart in a frame.</summary>
        public bool Tips => _mof.Tip != 0f || _mof.Drawn != 0f || _whN > 0;

        public void ReadFrameDeep(BinaryReader r, bool tips = false)
        {
            float tip = tips ? r.ReadSingle() : 0f, neck = tips ? r.ReadSingle() : 0f, drawn = tips ? r.ReadSingle() : 0f;
            if (tips) ReadWhirlFrame(r); else _whN = 0;
            float each = r.ReadSingle(), depth = r.ReadSingle();
            if (Mathf.Abs(each - Each) > 1e-12f || Depth <= 0f) { Depth = depth; Sized(each); }
            Depth = depth;
            float gap = r.ReadSingle(), swell = r.ReadSingle();
            var c = new FillCfg { Length = r.ReadSingle(), W0 = r.ReadSingle(), W1 = r.ReadSingle(), W2 = r.ReadSingle(), W3 = r.ReadSingle(), W4 = r.ReadSingle(), Bend = r.ReadSingle(), Hang = r.ReadSingle(), Round = r.ReadSingle(), Tip = tip, Neck = neck, Drawn = drawn };
            Vector2 mlo = V2(r), mhi = V2(r);
            Shape.Swell = Mathf.Max(0f, swell); Shape.Puff = 0f; Shape.Dented = Shape.Touching = false;
            Shape.Make(ref c, 0f, 0f);
            if (_mswell != Shape.Grow || _mdepth != Depth || _mlo != mlo || _mhi != mhi || c.Length != _mof.Length || c.W0 != _mof.W0 || c.W1 != _mof.W1 || c.W2 != _mof.W2 || c.W3 != _mof.W3 || c.W4 != _mof.W4
                || c.Bend != _mof.Bend || c.Tip != _mof.Tip || c.Neck != _mof.Neck || c.Hang != _mof.Hang || c.Drawn != _mof.Drawn || c.Round != _mof.Round) Map(ref c, mlo, mhi);
            for (int i = 0; i < FillShape.N; i++) Shape.P[i] = V2(r);
            Shape.Given();
            Shape.Gap = gap;
            Vector2 lo = V2(r), d = V2(r);
            int n = r.ReadUInt16();
            if (A.Length < n) A = new Dot[n];
            for (int i = 0; i < n; i++)
            {
                A[i] = new Dot
                {
                    P = new Vector2(lo.x + d.x * (r.ReadUInt16() / 65535f), lo.y + d.y * (r.ReadUInt16() / 65535f)), Dir = new Vector2(r.ReadSByte(), r.ReadSByte()) / 127f,
                    Tone = r.ReadUInt16() / 65535f, Born = 4f * (r.ReadUInt16() / 65535f - 1f), Fade = r.ReadByte() / 255f, Seed = r.ReadByte() / 255f, Hint = -1, Age = 9f, Ease = 0.5f, Crowd = 1f
                };
                A[i].O = A[i].P;
            }
            Count = n;
            // should it go on from here, new goo is newer than this
            Clock = 0f; ThN = 0; _jets = 0;
            _still = 0; Resting = false; _gx = 0;
            ReadAir(r);
            Given = true;
            Seen++;
        }
    }
}
