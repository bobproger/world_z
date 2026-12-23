using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>Место для касаний без картинки: ловит пальцы, но не рисует и не тратит ни одного пикселя.</summary>
    public sealed class TouchZone : Graphic
    {
        protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();
    }

    /// <summary>
    /// Левый джойстик. Появляется под пальцем внутри своей зоны, помнит только свой палец,
    /// поэтому камера и кнопки в это время работают от других.
    /// </summary>
    public sealed class Stick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IInitializePotentialDragHandler
    {
        const float SprintAt = 1.32f;
        public Controls Controls;
        public RectTransform Base, Knob;
        public Image Ring;
        public float Radius = 118f;
        /// <summary>Место, куда джойстик возвращается.</summary>
        public Vector2 Home;
        int _finger = int.MinValue;
        Vector2 _center;
        RectTransform _rect;

        void Awake() { _rect = (RectTransform)transform; }

        public void Rest() { _finger = int.MinValue; Base.anchoredPosition = Home; Knob.anchoredPosition = Vector2.zero; if (Controls != null) { Controls.Move = Vector2.zero; Controls.Sprint = false; } Tint(false, false); }
        void OnDisable() { if (Base != null) Rest(); }

        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;

        public void OnPointerDown(PointerEventData e)
        {
            if (_finger != int.MinValue || !Local(e, out var p)) return;
            _finger = e.pointerId;
            _center = p;
            Base.anchoredPosition = p;
            Track(p);
        }

        public void OnDrag(PointerEventData e) { if (e.pointerId == _finger && Local(e, out var p)) Track(p); }
        public void OnPointerUp(PointerEventData e) { if (e.pointerId == _finger) Rest(); }

        void Track(Vector2 p)
        {
            var d = (p - _center) / Radius;
            float length = d.magnitude;
            Controls.Move = length > 1f ? d / length : d;
            // Тянешь дальше края — герой бежит изо всех сил. Отдельная кнопка спринта не нужна.
            Controls.Sprint = length > SprintAt;
            Knob.anchoredPosition = Vector2.ClampMagnitude(p - _center, Radius * (Controls.Sprint ? 1.25f : 1f));
            Tint(true, Controls.Sprint);
        }

        void Tint(bool held, bool sprint) { if (Ring != null) Ring.color = sprint ? new Color(0.95f, 0.68f, 0.32f, 0.85f) : new Color(1f, 1f, 1f, held ? 0.5f : 0.28f); }

        /// <summary>Точка касания от левого нижнего угла зоны.</summary>
        bool Local(PointerEventData e, out Vector2 p)
        {
            bool ok = RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, e.position, e.pressEventCamera, out p);
            p -= _rect.rect.min;
            return ok;
        }
    }

    /// <summary>Поворот камеры: любое место экрана без кнопок.</summary>
    public sealed class LookPad : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler
    {
        public Action<Vector2> Look;
        /// <summary>Короткое нажатие без поворота камеры: точка экрана в пикселях.</summary>
        public Action<Vector2> Tapped;
        float _since;
        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;
        public void OnPointerDown(PointerEventData e) => _since = Time.unscaledTime;
        public void OnDrag(PointerEventData e) => Look?.Invoke(e.delta);
        public void OnPointerUp(PointerEventData e)
        {
            if (Time.unscaledTime - _since < 0.35f && (e.position - e.pressPosition).magnitude < Screen.height * 0.025f) Tapped?.Invoke(e.position);
        }
    }

    /// <summary>Игровая кнопка: действует в момент касания, а не отпускания, и позволяет тем же пальцем вести камеру.</summary>
    public sealed class ActionButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler
    {
        public Action Pressed, Released, Cancelled;
        public Action<bool> Holding;
        public Action<Vector2> Look;
        public bool Held { get; private set; }
        int _finger;
        float _scale = 1f;

        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;

        public void OnPointerDown(PointerEventData e)
        {
            if (Held) return;
            _finger = e.pointerId;
            Held = true;
            Pressed?.Invoke();
            Holding?.Invoke(true);
        }

        public void OnPointerUp(PointerEventData e) { if (Held && e.pointerId == _finger) Release(true); }
        public void OnDrag(PointerEventData e) { if (Held && e.pointerId == _finger) Look?.Invoke(e.delta); }
        void OnDisable() { if (Held) Release(false); }
        void Release(bool explicitUp) { Held = false; Holding?.Invoke(false); if (explicitUp) Released?.Invoke(); else Cancelled?.Invoke(); }

        void Update()
        {
            float want = Held ? 0.9f : 1f;
            if (Mathf.Approximately(_scale, want)) return;
            _scale = Mathf.MoveTowards(_scale, want, Time.unscaledDeltaTime * 2.4f);
            transform.localScale = Vector3.one * _scale;
        }
    }
}
