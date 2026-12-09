using System.Collections.Generic;
using UnityEngine;

namespace HitBoss.UI
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-1000)]
    public sealed class PhoneSafeArea : MonoBehaviour
    {
        [Tooltip("Only these controls move away from cutouts. Backgrounds and this container always fill the screen.")]
        public RectTransform[] safeControls = new RectTransform[0];
        RectTransform rectTransform;
        Rect lastSafeArea;
        Vector2Int lastScreenSize;
        readonly Dictionary<RectTransform, Vector2> corrections = new Dictionary<RectTransform, Vector2>();
        readonly HashSet<RectTransform> visibleControls = new HashSet<RectTransform>();
        readonly Vector3[] corners = new Vector3[4];
        bool refreshControls;

        void OnEnable()
        {
            rectTransform = transform as RectTransform;
            FillScreen();
            refreshControls = true;
        }

        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            var screenSize = new Vector2Int(Screen.width, Screen.height);
            bool changed = refreshControls || Screen.safeArea != lastSafeArea || screenSize != lastScreenSize;
            foreach (var control in safeControls)
            {
                if (control == null) continue;
                if (control.gameObject.activeInHierarchy)
                    changed |= visibleControls.Add(control);
                else
                    visibleControls.Remove(control);
            }
            if (changed) Apply();
        }

        void FillScreen()
        {
            if (rectTransform == null)
                rectTransform = transform as RectTransform;
            if (rectTransform == null) return;
            rectTransform.anchorMin = Vector2.zero;
            rectTransform.anchorMax = Vector2.one;
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;
        }

        public void Apply()
        {
            FillScreen();
            if (!Application.isPlaying || Screen.width <= 0 || Screen.height <= 0) return;
            refreshControls = false;
            lastSafeArea = Screen.safeArea;
            lastScreenSize = new Vector2Int(Screen.width, Screen.height);
            if (lastSafeArea.width <= 0 || lastSafeArea.height <= 0)
                lastSafeArea = new Rect(0, 0, Screen.width, Screen.height);
            Canvas.ForceUpdateCanvases();
            foreach (var control in safeControls)
            {
                if (control == null || !control.gameObject.activeInHierarchy) continue;
                if (corrections.TryGetValue(control, out var previous))
                    control.anchoredPosition -= previous;
                var canvas = control.GetComponentInParent<Canvas>();
                var camera = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                control.GetWorldCorners(corners);
                Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]), max = min;
                for (int i = 1; i < corners.Length; i++)
                {
                    var point = RectTransformUtility.WorldToScreenPoint(camera, corners[i]);
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                }
                // Move only at an inset edge; keep the authored layout on ordinary screens.
                var shift = Vector2.zero;
                if (lastSafeArea.xMin > 0 && min.x < lastSafeArea.xMin) shift.x = lastSafeArea.xMin - min.x;
                if (lastSafeArea.xMax < Screen.width && max.x + shift.x > lastSafeArea.xMax) shift.x = lastSafeArea.xMax - max.x;
                if (lastSafeArea.yMin > 0 && min.y < lastSafeArea.yMin) shift.y = lastSafeArea.yMin - min.y;
                if (lastSafeArea.yMax < Screen.height && max.y + shift.y > lastSafeArea.yMax) shift.y = lastSafeArea.yMax - max.y;
                var parent = control.parent as RectTransform;
                var correction = Vector2.zero;
                if (parent != null && shift != Vector2.zero &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, min, camera, out var from) &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, min + shift, camera, out var to))
                    correction = to - from;
                control.anchoredPosition += correction;
                corrections[control] = correction;
            }
        }

        void OnDisable()
        {
            foreach (var entry in corrections)
                if (entry.Key != null) entry.Key.anchoredPosition -= entry.Value;
            corrections.Clear();
            visibleControls.Clear();
        }
    }
}
