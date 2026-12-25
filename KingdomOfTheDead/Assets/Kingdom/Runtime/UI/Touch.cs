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
        // Звонок или шторка посреди жеста: отпускание пальца может не прийти.
        void OnApplicationFocus(bool on) { if (!on) OnDisable(); }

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
        public Action<float> Pinched;
        const int None = int.MinValue;
        int _a = None, _b = None;
        Vector2 _pa, _pb;
        float _since;
        bool _suppressTap;
        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;

        public void OnPointerDown(PointerEventData e)
        {
            if (_a == None) { _a = e.pointerId; _pa = e.position; _since = Time.unscaledTime; _suppressTap = false; }
            else if (_a >= 0 && e.pointerId >= 0 && e.pointerId != _a && _b == None)
            { _b = e.pointerId; _pb = e.position; _suppressTap = true; }
        }

        public void OnDrag(PointerEventData e)
        {
            if (e.pointerId != _a && e.pointerId != _b) return;
            if (_b == None)
            {
                // A drag may return to its starting pixel. Do not treat the entire orbit as a world tap.
                if (!WithinTapSlop(e)) _suppressTap = true;
                _pa = e.position; Look?.Invoke(e.delta); return;
            }
            float before = Vector2.Distance(_pa, _pb);
            if (e.pointerId == _a) _pa = e.position; else _pb = e.position;
            Pinched?.Invoke((Vector2.Distance(_pa, _pb) - before) / Mathf.Max(1f, Screen.height));
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.pointerId == _b) { _b = None; return; }
            if (e.pointerId != _a) return;
            bool tap = !_suppressTap && Time.unscaledTime - _since < .35f && WithinTapSlop(e);
            _a = _b; _pa = _pb; _b = None;
            if (tap) Tapped?.Invoke(e.position);
        }

        static bool WithinTapSlop(PointerEventData e)
        {
            float radius = Screen.height * .025f;
            return (e.position - e.pressPosition).sqrMagnitude < radius * radius;
        }

        void OnDisable() { _a = _b = None; _suppressTap = false; }
        void OnApplicationFocus(bool on) { if (!on) OnDisable(); }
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
        void OnApplicationFocus(bool on) { if (!on) OnDisable(); }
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
