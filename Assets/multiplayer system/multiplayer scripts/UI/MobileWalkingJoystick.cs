using UnityEngine;
using UnityEngine.EventSystems;

namespace HitBoss.Multiplayer.Skate
{
    public sealed class MobileWalkingJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IInitializePotentialDragHandler
    {
        public RectTransform knob;
        int pointer = int.MinValue;
        RectTransform track;

        void Awake() => track = (RectTransform)transform;
        public void OnInitializePotentialDrag(PointerEventData input) => input.useDragThreshold = false;

        public void OnPointerDown(PointerEventData input)
        {
            if (pointer != int.MinValue) return;
            pointer = input.pointerId;
            OnDrag(input);
        }

        public void OnDrag(PointerEventData input)
        {
            if (pointer != input.pointerId ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(track, input.position, input.pressEventCamera, out var point)) return;
            float radius = Mathf.Max(1, Mathf.Min(track.rect.width, track.rect.height) * .31f);
            Vector2 move = Vector2.ClampMagnitude((point - track.rect.center) / radius, 1);
            if (knob != null) knob.anchoredPosition = move * radius;
            float strength = Mathf.InverseLerp(.12f, 1f, move.magnitude);
            MobileRaceControls.WalkingStick = move.normalized * strength;
        }

        public void OnPointerUp(PointerEventData input)
        {
            if (input.pointerId == pointer) ResetStick();
        }

        void ResetStick()
        {
            pointer = int.MinValue;
            MobileRaceControls.WalkingStick = Vector2.zero;
            if (knob != null) knob.anchoredPosition = Vector2.zero;
        }

        void OnDisable() => ResetStick();

    }
}
