using UnityEngine;

namespace HitBoss.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform), typeof(CanvasGroup))]
    public sealed class UIEntrance : MonoBehaviour
    {
        public float duration = .28f, delay;
        public float startScale = .96f;
        public Vector2 slideOffset = new Vector2(0, -18);
        RectTransform rect;
        CanvasGroup group;
        Vector3 normalScale;
        Vector2 normalPosition;
        float normalAlpha, started;
        bool cached, playing;

        void Awake() { Cache(); }
        void Cache()
        {
            if (cached) return;
            rect = (RectTransform)transform;
            group = GetComponent<CanvasGroup>();
            normalScale = rect.localScale;
            normalPosition = rect.anchoredPosition;
            normalAlpha = group.alpha;
            cached = true;
        }
        void OnEnable() { if (Application.isPlaying) Replay(); }
        public void Replay()
        {
            if (!Application.isPlaying) return;
            Cache();
            started = Time.unscaledTime;
            playing = true;
            group.alpha = 0;
            rect.localScale = normalScale * startScale;
            rect.anchoredPosition = normalPosition + slideOffset;
        }
        void LateUpdate()
        {
            if (!playing) return;
            float t = Mathf.Clamp01((Time.unscaledTime - started - delay) / Mathf.Max(.05f, duration));
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            group.alpha = normalAlpha * Mathf.SmoothStep(0, 1, t);
            rect.localScale = normalScale * Mathf.Lerp(startScale, 1, ease);
            rect.anchoredPosition = normalPosition + slideOffset * (1 - ease);
            if (t >= 1)
            {
                playing = false; Restore();
                GetComponentInParent<PhoneSafeArea>()?.Apply();
            }
        }
        void Restore()
        {
            if (!cached) return;
            rect.localScale = normalScale;
            rect.anchoredPosition = normalPosition;
            group.alpha = normalAlpha;
        }
        void OnDisable() { playing = false; Restore(); }
    }
}
