// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
using UnityEngine;
using UnityEngine.UI;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// An invisible uGUI rectangle kept under our IMGUI window, so a click on the window stops there.
    ///
    /// The game's panels, lists and gizmos are uGUI and know nothing of IMGUI: without this, a click on
    /// the window also lands on whatever is under it. A screen-space overlay canvas drawn last wins the
    /// EventSystem's raycast, and the game's own checks for "pointer over UI" then see it too. IMGUI reads
    /// its events separately, so the window itself still works.
    /// </summary>
    internal static class WindowBlocker
    {
        private static GameObject _root;
        private static RectTransform _box;

        public static void Cover(Rect rect)
        {
            if (_root == null) Make();
            if (!_root.activeSelf) _root.SetActive(true);
            // IMGUI rects start top-left, the canvas bottom-left
            _box.anchoredPosition = new Vector2(rect.x, Screen.height - rect.yMax);
            _box.sizeDelta = new Vector2(rect.width, rect.height);
        }

        public static void Hide()
        {
            if (_root != null && _root.activeSelf) _root.SetActive(false);
        }

        private static void Make()
        {
            _root = new GameObject(typeof(WindowBlocker).FullName);
            Object.DontDestroyOnLoad(_root);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            _root.AddComponent<GraphicRaycaster>();

            var box = new GameObject("Blocker");
            box.transform.SetParent(_root.transform, false);
            _box = box.AddComponent<RectTransform>();
            _box.anchorMin = _box.anchorMax = _box.pivot = Vector2.zero;
            var image = box.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0f);
            image.raycastTarget = true;
        }
    }
}
