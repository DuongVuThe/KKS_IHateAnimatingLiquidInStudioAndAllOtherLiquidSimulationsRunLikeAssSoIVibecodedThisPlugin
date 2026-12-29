// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using System.Reflection;
using UnityEngine;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// 0.21.0: the scene mirrored in a puddle. Made as the game's own mirrors are: when a camera is about to draw the
    /// puddle, a second camera behind the water draws the scene once more. Its picture is laid over the water by
    /// GooPuddle.cginc. Goo is in it because that camera is a mirror's (GooSystem.IsMirror).
    ///
    /// The puddle's material is one for all cameras, so what each of them sees is set right before it draws (Before).
    /// </summary>
    internal sealed class PuddleMirror : MonoBehaviour
    {
        /// <summary>The picture is being made: not once more in a mirror inside it.</summary>
        public static bool Inside { get; private set; }
        /// <summary>For the tests: pictures made, and textures made for them.</summary>
        public static int Made, Allocations;

        private static readonly int MirrorId = Shader.PropertyToID("_PudMirror"), OnId = Shader.PropertyToID("_PudMirrorOn");
        // the game's mirrors do not draw while one of them does: nor while a puddle does
        private static readonly FieldInfo Theirs = typeof(MirrorReflection).GetField("s_InsideRendering", BindingFlags.Static | BindingFlags.NonPublic);

        public Material Mat;
        public float Strength;
        public Vector3 At, Up;

        private Camera _cam;
        private Skybox _sky;
        // two sizes kept: the screen and a capture of another size, rendered in turn
        private readonly RenderTexture[] _tex = new RenderTexture[2];
        private readonly int[] _used = new int[2];
        private int _tick;
        private Camera _for;
        private RenderTexture _shown;

        private void OnWillRenderObject()
        {
            var cam = Camera.current;
            if (Inside || cam == null || Strength <= 0.001f || Mat == null || GooSystem.Mirrored(cam)) return;
            // only the studio's camera, on screen and in captures: others that look at the scene get plain water
            if (cam != GooSystem.SceneCamera()) return;
            // from below there is nothing to mirror
            if (Vector3.Dot(cam.transform.position - At, Up) < 0.005f) { _for = null; return; }
            if (Theirs != null && (bool)Theirs.GetValue(null)) return;
            Inside = true;
            if (Theirs != null) Theirs.SetValue(null, true);
            bool was = GL.invertCulling;
            try { Draw(cam); }
            catch (System.Exception e) { _for = null; GooPlugin.Log.LogError(e); Strength = 0f; }
            finally
            {
                GL.invertCulling = was;
                if (Theirs != null) Theirs.SetValue(null, false);
                Inside = false;
            }
        }

        private void Draw(Camera cam)
        {
            if (_cam == null)
            {
                var go = new GameObject("stringgoo_puddlemirror") { hideFlags = HideFlags.HideAndDontSave };
                _cam = go.AddComponent<Camera>();
                _sky = go.AddComponent<Skybox>();
                _cam.enabled = false;
            }
            // half as fine as the screen, but pictures and exports whole
            bool whole = cam.targetTexture != null || Time.captureFramerate > 0;
            _shown = Pick(Mathf.Max(16, whole ? cam.pixelWidth : cam.pixelWidth / 2), Mathf.Max(16, whole ? cam.pixelHeight : cam.pixelHeight / 2), cam);

            _cam.CopyFrom(cam);
            _cam.enabled = false;
            _cam.rect = new Rect(0f, 0f, 1f, 1f);
            _cam.targetTexture = _shown;
            _cam.depthTextureMode = DepthTextureMode.None;
            _cam.useOcclusionCulling = false;       // worked out for places a camera can be in, not behind the floor
            _cam.renderingPath = RenderingPath.Forward;
            _cam.cullingMask = cam.cullingMask & ~(1 << 4);
            var sky = cam.GetComponent<Skybox>();
            _sky.enabled = sky != null && sky.enabled;
            _sky.material = sky != null ? sky.material : null;

            // points mirrored at the water: p - 2 (p.Up - d) Up
            Vector3 n = Up;
            float d = Vector3.Dot(n, At);
            Matrix4x4 r = Matrix4x4.identity;
            r.m00 = 1f - 2f * n.x * n.x; r.m01 = -2f * n.x * n.y; r.m02 = -2f * n.x * n.z; r.m03 = 2f * d * n.x;
            r.m10 = -2f * n.y * n.x; r.m11 = 1f - 2f * n.y * n.y; r.m12 = -2f * n.y * n.z; r.m13 = 2f * d * n.y;
            r.m20 = -2f * n.z * n.x; r.m21 = -2f * n.z * n.y; r.m22 = 1f - 2f * n.z * n.z; r.m23 = 2f * d * n.z;
            Matrix4x4 view = cam.worldToCameraMatrix * r;
            _cam.transform.position = r.MultiplyPoint3x4(cam.transform.position);
            _cam.transform.rotation = Quaternion.LookRotation(r.MultiplyVector(cam.transform.forward), r.MultiplyVector(cam.transform.up));
            _cam.worldToCameraMatrix = view;
            // nothing below the water is in it
            Vector3 cn = view.MultiplyVector(n).normalized;
            _cam.projectionMatrix = cam.projectionMatrix;
            _cam.projectionMatrix = cam.CalculateObliqueMatrix(new Vector4(cn.x, cn.y, cn.z, -Vector3.Dot(view.MultiplyPoint3x4(At + n * 0.001f), cn)));
            GL.invertCulling = true;
            _cam.Render();
            _cam.targetTexture = null;
            _for = cam;
            Made++;
        }

        private RenderTexture Pick(int w, int h, Camera cam)
        {
            int s = -1;
            for (int i = 0; i < 2; i++) if (_tex[i] != null && _tex[i].width == w && _tex[i].height == h && _tex[i].IsCreated()) s = i;
            if (s < 0)
            {
                s = _tex[0] == null ? 0 : _tex[1] == null ? 1 : _used[0] <= _used[1] ? 0 : 1;
                Free(s);
                _tex[s] = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf) { name = "StringGooPuddleMirror", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                _tex[s].Create();
                Allocations++;
            }
            _used[s] = ++_tick;
            return _tex[s];
        }

        private void Free(int s)
        {
            if (_tex[s] == null) return;
            _tex[s].Release();
            Destroy(_tex[s]);
            _tex[s] = null;
        }

        /// <summary>Right before a camera draws: what of this it sees.</summary>
        public void Before(Camera cam)
        {
            if (Mat == null) return;
            if (_cam != null && cam == _cam) { Mat.SetFloat(OnId, -1f); return; }
            bool on = Strength > 0.001f && _for != null && cam == _for && _shown != null;
            if (on) Mat.SetTexture(MirrorId, _shown);
            Mat.SetFloat(OnId, on ? Strength : 0f);
        }

        /// <summary>Mirrors nothing any more: the pictures and the camera go.</summary>
        public void Off()
        {
            Strength = 0f;
            _for = null; _shown = null;
            Free(0); Free(1);
            if (_cam != null) { Destroy(_cam.gameObject); _cam = null; _sky = null; }
        }

        private void OnDestroy() { Off(); }
    }
}
