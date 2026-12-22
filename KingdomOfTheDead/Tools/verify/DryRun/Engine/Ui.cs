using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine.EventSystems;

namespace UnityEngine
{
    public enum TextAnchor { UpperLeft, UpperCenter, UpperRight, MiddleLeft, MiddleCenter, MiddleRight, LowerLeft, LowerCenter, LowerRight }
    public enum HorizontalWrapMode { Wrap, Overflow }
    public enum VerticalWrapMode { Truncate, Overflow }
    public enum RenderMode { ScreenSpaceOverlay, ScreenSpaceCamera, WorldSpace }

    /// <summary>Прямоугольник интерфейса: размер и место считаются от родителя по якорям, как в Unity.</summary>
    public sealed class RectTransform : Transform
    {
        Vector2 _min = new Vector2(0.5f, 0.5f), _max = new Vector2(0.5f, 0.5f), _pivot = new Vector2(0.5f, 0.5f), _size = new Vector2(100f, 100f), _at;
        static void Sane(Vector2 v) { if (!float.IsFinite(v.x + v.y)) throw new ArgumentException("RectTransform: не число"); }
        public Vector2 anchorMin { get => _min; set { Alive(); Sane(value); _min = value; } }
        public Vector2 anchorMax { get => _max; set { Alive(); Sane(value); _max = value; } }
        public Vector2 pivot { get => _pivot; set { Alive(); Sane(value); _pivot = value; } }
        public Vector2 sizeDelta { get => _size; set { Alive(); Sane(value); _size = value; } }
        public Vector2 anchoredPosition { get => _at; set { Alive(); Sane(value); _at = value; } }
        static Vector2 Mul(Vector2 a, Vector2 b) => new Vector2(a.x * b.x, a.y * b.y);
        public Vector2 offsetMin
        {
            get => _at - Mul(_size, _pivot);
            set { Alive(); Sane(value); var d = value - offsetMin; _size -= d; _at += Mul(d, Vector2.one - _pivot); }
        }
        public Vector2 offsetMax
        {
            get => _at + Mul(_size, Vector2.one - _pivot);
            set { Alive(); Sane(value); var d = value - offsetMax; _size += d; _at += Mul(d, _pivot); }
        }
        Canvas Root => Up == null ? Owner.GetComponent<Canvas>() : null;
        public Rect rect
        {
            get
            {
                Alive();
                Vector2 size;
                if (Root is { } c && c != null) size = new Vector2(Screen.width, Screen.height) / c.scaleFactor;
                else size = _size + (Up is RectTransform p ? Mul(_max - _min, p.rect.size) : Vector2.zero);
                return new Rect(-_pivot.x * size.x, -_pivot.y * size.y, size.x, size.y);
            }
        }
        public override Vector3 localPosition
        {
            get
            {
                if (Up is not RectTransform p) return base.localPosition;
                var r = p.rect;
                var anchor = r.min + Mul(_min + Mul(_max - _min, _pivot), r.size);
                return anchor + _at;
            }
            set { if (Up is RectTransform) { var d = (Vector2)(value - localPosition); _at += d; } else base.localPosition = value; }
        }
        /// <summary>Углы на экране: левый нижний и правый верхний.</summary>
        internal Rect OnScreen
        {
            get
            {
                var r = rect;
                var m = localToWorldMatrix;
                Vector3 a = m.MultiplyPoint3x4(r.min), b = m.MultiplyPoint3x4(r.max);
                return new Rect(MathF.Min(a.x, b.x), MathF.Min(a.y, b.y), MathF.Abs(b.x - a.x), MathF.Abs(b.y - a.y));
            }
        }
        internal bool Holds(Vector2 screen) => rect.Contains(InverseTransformPoint(screen));
    }

    public static class RectTransformUtility
    {
        public static bool ScreenPointToLocalPointInRectangle(RectTransform r, Vector2 screen, Camera camera, out Vector2 local) { local = r.InverseTransformPoint(screen); return true; }
    }

    [RequireComponent(typeof(RectTransform))]
    public sealed class Canvas : Behaviour
    {
        float _scale = 1f;
        public RenderMode renderMode { get; set; }
        public int sortingOrder { get; set; }
        public float scaleFactor { get => _scale; set { Alive(); _scale = value; Drive(); } }
        internal override void Attached() => Drive();
        /// <summary>Корневой холст сам держит свой прямоугольник по экрану.</summary>
        internal void Drive()
        {
            var t = Owner.transform;
            if (t.parent != null) return;
            t.localScale = Vector3.one * _scale;
            t.localPosition = new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f);
        }
        public static void ForceUpdateCanvases() { foreach (var g in UI.Graphic.All) g.Shown = g.isActiveAndEnabled; }
    }
    [RequireComponent(typeof(RectTransform))]
    public sealed class CanvasRenderer : Component { }

    /// <summary>Настоящие ширины букв из TTF: по ним видно, помещаются ли надписи.</summary>
    public sealed class Font : Object
    {
        readonly Dictionary<int, ushort> _glyphs = new Dictionary<int, ushort>();
        ushort[] _advance = Array.Empty<ushort>();
        float _em = 1000f;
        internal float Line = 1.28f;
        internal HashSet<char> Missing = new HashSet<char>();

        internal static Font Read(byte[] d)
        {
            var f = new Font();
            int U16(int p) => d[p] << 8 | d[p + 1];
            int S16(int p) => (short)U16(p);
            int U32(int p) => U16(p) << 16 | U16(p + 2);
            var tables = new Dictionary<string, int>();
            for (int i = 0; i < U16(4); i++) tables[Encoding.ASCII.GetString(d, 12 + i * 16, 4)] = U32(12 + i * 16 + 8);
            int head = tables["head"], hhea = tables["hhea"], hmtx = tables["hmtx"], cmap = tables["cmap"];
            f._em = U16(head + 18);
            f.Line = (S16(hhea + 4) - S16(hhea + 6) + S16(hhea + 8)) / f._em;
            f._advance = new ushort[U16(hhea + 34)];
            for (int i = 0; i < f._advance.Length; i++) f._advance[i] = (ushort)U16(hmtx + i * 4);
            for (int k = 0; k < U16(cmap + 2); k++)
            {
                int t = cmap + U32(cmap + 4 + k * 8 + 4);
                if (U16(t) != 4) continue;
                int n = U16(t + 6) / 2;
                for (int s = 0; s < n; s++)
                {
                    int end = U16(t + 14 + s * 2), start = U16(t + 16 + n * 2 + s * 2), delta = U16(t + 16 + n * 4 + s * 2), at = t + 16 + n * 6 + s * 2, offset = U16(at);
                    for (int c = start; c <= end && c < 0xffff; c++)
                    {
                        int g = offset == 0 ? c + delta & 0xffff : U16(at + offset + (c - start) * 2);
                        if (offset != 0 && g != 0) g = g + delta & 0xffff;
                        if (g != 0) f._glyphs[c] = (ushort)g;
                    }
                }
            }
            return f;
        }
        internal float Width(char c)
        {
            if (!_glyphs.TryGetValue(c, out var g)) { if (c > ' ') Missing.Add(c); g = 0; }
            return _advance.Length == 0 ? 0.5f : _advance[Math.Min(g, _advance.Length - 1)] / _em;
        }
    }
}

namespace UnityEngine.Events
{
    public delegate void UnityAction();
    public class UnityEvent
    {
        readonly List<UnityAction> _calls = new List<UnityAction>();
        public void AddListener(UnityAction a) => _calls.Add(a);
        public void Invoke() { foreach (var a in _calls.ToArray()) { try { a(); } catch (Exception e) { Debug.LogException(e); } } }
    }
}

namespace UnityEngine.EventSystems
{
    public interface IEventSystemHandler { }
    public interface IPointerDownHandler : IEventSystemHandler { void OnPointerDown(PointerEventData e); }
    public interface IPointerUpHandler : IEventSystemHandler { void OnPointerUp(PointerEventData e); }
    public interface IPointerClickHandler : IEventSystemHandler { void OnPointerClick(PointerEventData e); }
    public interface IDragHandler : IEventSystemHandler { void OnDrag(PointerEventData e); }
    public interface IInitializePotentialDragHandler : IEventSystemHandler { void OnInitializePotentialDrag(PointerEventData e); }

    public class BaseEventData { }
    public sealed class PointerEventData : BaseEventData
    {
        public PointerEventData(EventSystem s) { }
        public Vector2 position { get; set; }
        public Vector2 pressPosition { get; set; }
        public Vector2 delta { get; set; }
        public int pointerId { get; set; } = -1;
        public bool useDragThreshold { get; set; } = true;
        public Camera pressEventCamera => null;
    }
    public struct RaycastResult { public GameObject gameObject { get; set; } internal int Depth; }

    public abstract class UIBehaviour : MonoBehaviour
    {
        protected virtual void Awake() { }
        protected virtual void OnEnable() { }
        protected virtual void Start() { }
        protected virtual void OnDisable() { }
        protected virtual void OnDestroy() { }
    }

    public sealed class EventSystem : UIBehaviour
    {
        public static EventSystem current { get; private set; }
        protected override void OnEnable() => current = this;
        protected override void OnDisable() { if (ReferenceEquals(current, this)) current = null; }
        public void RaycastAll(PointerEventData e, List<RaycastResult> list)
        {
            list.Clear();
            if (UI.Graphic.All.Count > 0) foreach (var r in Engine.Behaviours.OfType<UI.GraphicRaycaster>()) if (r.isActiveAndEnabled) r.Cast(e.position, list);
        }
    }
    public sealed class StandaloneInputModule : UIBehaviour { }

    public static class ExecuteEvents
    {
        public delegate void EventFunction<T1>(T1 handler, BaseEventData e);
        public static EventFunction<IPointerDownHandler> pointerDownHandler { get; } = (h, e) => h.OnPointerDown((PointerEventData)e);
        public static EventFunction<IPointerUpHandler> pointerUpHandler { get; } = (h, e) => h.OnPointerUp((PointerEventData)e);
        public static EventFunction<IPointerClickHandler> pointerClickHandler { get; } = (h, e) => h.OnPointerClick((PointerEventData)e);
        public static EventFunction<IDragHandler> dragHandler { get; } = (h, e) => h.OnDrag((PointerEventData)e);
        public static EventFunction<IInitializePotentialDragHandler> initializePotentialDrag { get; } = (h, e) => h.OnInitializePotentialDrag((PointerEventData)e);

        public static bool Execute<T>(GameObject target, BaseEventData e, EventFunction<T> call) where T : IEventSystemHandler
        {
            if (target == null || !target.activeInHierarchy) return false;
            bool any = false;
            foreach (var p in target.Parts.ToArray())
            {
                if (p is not T h || p is Behaviour { isActiveAndEnabled: false }) continue;
                any = true;
                try { call(h, e); } catch (Exception x) { Debug.LogException(x); }
            }
            return any;
        }
        internal static GameObject HandlerOf<T>(GameObject from) where T : IEventSystemHandler
        {
            for (var t = from != null ? from.transform : null; t != null; t = t.parent) if (t.gameObject.Parts.Any(p => p is T && p is not Behaviour { isActiveAndEnabled: false })) return t.gameObject;
            return null;
        }
    }

    /// <summary>Палец на экране. Делает то же, что StandaloneInputModule: ищет верхнюю картинку, отдаёт нажатие, перетаскивание и щелчок.</summary>
    sealed class Finger
    {
        static int _next;
        readonly PointerEventData _e = new PointerEventData(null) { pointerId = _next++ % 5 };
        GameObject _press, _click, _drag;
        bool _dragging;
        public string Hit = "ничего";

        static GameObject Top(Vector2 at) { var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(new PointerEventData(null) { position = at }, hits); return hits.Count > 0 ? hits[0].gameObject : null; }

        public Finger(Vector2 at)
        {
            _e.position = _e.pressPosition = at;
            var over = Top(at);
            Hit = over != null ? Path(over.transform) : "ничего";
            _click = ExecuteEvents.HandlerOf<IPointerClickHandler>(over);
            _press = ExecuteEvents.HandlerOf<IPointerDownHandler>(over);
            if (_press != null) ExecuteEvents.Execute(_press, _e, ExecuteEvents.pointerDownHandler); else _press = _click;
            _drag = ExecuteEvents.HandlerOf<IDragHandler>(over);
            if (_drag != null) ExecuteEvents.Execute(_drag, _e, ExecuteEvents.initializePotentialDrag);
        }
        public void Move(Vector2 to)
        {
            _e.delta = to - _e.position;
            _e.position = to;
            if (_drag == null) return;
            if (!_dragging && (!_e.useDragThreshold || (to - _e.pressPosition).magnitude > 10f)) _dragging = true;
            if (!_dragging) return;
            // Начатое перетаскивание отменяет нажатие, если его ведёт другой объект: список прокручивается, а кнопка под пальцем не срабатывает.
            if (_press != _drag) { if (_press != null) ExecuteEvents.Execute(_press, _e, ExecuteEvents.pointerUpHandler); _press = _click = null; }
            ExecuteEvents.Execute(_drag, _e, ExecuteEvents.dragHandler);
        }
        public void Up()
        {
            if (_press != null) ExecuteEvents.Execute(_press, _e, ExecuteEvents.pointerUpHandler);
            if (_click != null && ExecuteEvents.HandlerOf<IPointerClickHandler>(Top(_e.position)) == _click) ExecuteEvents.Execute(_click, _e, ExecuteEvents.pointerClickHandler);
        }
        public static string Path(Transform t) { string s = t.name; for (t = t.parent; t != null; t = t.parent) s = t.name + "/" + s; return s; }
    }
}

namespace UnityEngine.UI
{
    using Events;

    public sealed class VertexHelper { internal bool Empty; public void Clear() => Empty = true; }

    public sealed class CanvasScaler : UIBehaviour
    {
        public enum ScaleMode { ConstantPixelSize, ScaleWithScreenSize, ConstantPhysicalSize }
        public enum ScreenMatchMode { MatchWidthOrHeight, Expand, Shrink }
        public ScaleMode uiScaleMode { get; set; }
        public ScreenMatchMode screenMatchMode { get; set; }
        public Vector2 referenceResolution { get; set; } = new Vector2(800f, 600f);
        public float matchWidthOrHeight { get; set; }
        protected override void OnEnable() => Handle();
        void Update() => Handle();
        void Handle()
        {
            var c = GetComponent<Canvas>();
            if (c == null) return;
            float w = MathF.Log2(Screen.width / referenceResolution.x), h = MathF.Log2(Screen.height / referenceResolution.y);
            c.scaleFactor = uiScaleMode == ScaleMode.ScaleWithScreenSize ? MathF.Pow(2f, Mathf.Lerp(w, h, matchWidthOrHeight)) : 1f;
        }
    }

    public sealed class GraphicRaycaster : UIBehaviour
    {
        internal void Cast(Vector2 at, List<RaycastResult> list)
        {
            int depth = 0;
            void Visit(Transform t)
            {
                if (!t.gameObject.activeInHierarchy) return;
                foreach (var p in t.gameObject.Parts)
                    if (p is Graphic g)
                    {
                        depth++;
                        if (g.isActiveAndEnabled && g.Shown && g.raycastTarget && g.rectTransform.Holds(at) && !Hidden(g.transform, at)) list.Add(new RaycastResult { gameObject = g.gameObject, Depth = depth });
                    }
                foreach (Transform c in t) Visit(c);
            }
            Visit(transform);
            list.Sort((a, b) => b.Depth.CompareTo(a.Depth));
        }
        /// <summary>За краем прокручиваемой области кнопка не ловит палец.</summary>
        internal static bool Hidden(Transform t, Vector2 at) { for (; t != null; t = t.parent) if (t.GetComponent<RectMask2D>() is { } m && m != null && m.isActiveAndEnabled && !((RectTransform)t).Holds(at)) return true; return false; }
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    [RequireComponent(typeof(RectTransform))]
    public abstract class Graphic : UIBehaviour
    {
        internal static readonly HashSet<Graphic> All = new HashSet<Graphic>();
        /// <summary>Касания работают только у того, что уже попало на холст.</summary>
        internal bool Shown;
        internal bool Empty;
        Color _color = Color.white;
        public virtual Color color { get { Alive(); return _color; } set { Alive(); if (!float.IsFinite(value.r + value.g + value.b + value.a)) Debug.LogError("Цвет — не число: " + name); _color = value; } }
        public bool raycastTarget { get; set; } = true;
        public RectTransform rectTransform => (RectTransform)transform;
        protected virtual void OnPopulateMesh(VertexHelper vh) { }
        protected override void OnEnable() { All.Add(this); var vh = new VertexHelper(); OnPopulateMesh(vh); Empty = vh.Empty; }
        protected override void OnDisable() { All.Remove(this); Shown = false; }
    }
    public abstract class MaskableGraphic : Graphic { }

    public sealed class Image : MaskableGraphic
    {
        public enum Type { Simple, Sliced, Tiled, Filled }
        public Sprite sprite { get; set; }
        public Type type { get; set; }
        public bool preserveAspect { get; set; }
    }
    public sealed class RawImage : MaskableGraphic { public Texture texture { get; set; } }

    public sealed class Text : MaskableGraphic
    {
        string _text = "";
        public string text { get => _text; set { Alive(); _text = value ?? ""; } }
        public Font font { get; set; }
        public int fontSize { get; set; } = 14;
        public TextAnchor alignment { get; set; }
        public HorizontalWrapMode horizontalOverflow { get; set; }
        public VerticalWrapMode verticalOverflow { get; set; }
        public float lineSpacing { get; set; } = 1f;
        public bool resizeTextForBestFit { get; set; }
        public int resizeTextMinSize { get; set; } = 10;
        public int resizeTextMaxSize { get; set; } = 40;

        /// <summary>Строки после переноса по словам и ширина самой длинной, в единицах холста.</summary>
        internal List<string> Lines(int size, float width, out float widest)
        {
            var lines = new List<string>();
            widest = 0f;
            foreach (string part in _text.Replace("<b>", "").Replace("</b>", "").Split('\n'))
            {
                string line = "";
                float at = 0f;
                foreach (string word in Words(part))
                {
                    float w = 0f, solid = 0f;
                    foreach (char c in word) { w += font.Width(c) * size; if (c != ' ') solid = w; }
                    if (horizontalOverflow == HorizontalWrapMode.Wrap && line.Length > 0 && at + solid > width) { lines.Add(line); line = ""; at = 0f; }
                    line += word;
                    widest = MathF.Max(widest, at + solid);
                    at += w;
                }
                lines.Add(line);
            }
            return lines;
        }
        static IEnumerable<string> Words(string s)
        {
            int from = 0;
            for (int i = 1; i <= s.Length; i++) if (i == s.Length || s[i - 1] == ' ' && s[i] != ' ') { yield return s.Substring(from, i - from); from = i; }
        }
        float High(int size, int lines) => size * font.Line * (1f + (lines - 1) * lineSpacing);
        public float preferredWidth { get { var keep = horizontalOverflow; horizontalOverflow = HorizontalWrapMode.Overflow; Lines(fontSize, 0f, out float wide); horizontalOverflow = keep; return wide; } }
        public float preferredHeight => High(fontSize, Lines(fontSize, rectTransform.rect.width, out _).Count);

        /// <summary>Размер, которым надпись встанет на экран. fits — помещается ли она в свою рамку.</summary>
        internal int Fitted(out bool fits, out float wide, out float high)
        {
            var r = rectTransform.rect;
            for (int size = resizeTextForBestFit ? resizeTextMaxSize : fontSize; ; size--)
            {
                high = High(size, Lines(size, r.width, out wide).Count);
                fits = wide <= r.width + 1f && high <= r.height + size * 0.3f;
                if (fits || !resizeTextForBestFit || size <= resizeTextMinSize) return size;
            }
        }
    }

    public class Shadow : UIBehaviour { public Color effectColor { get; set; } public Vector2 effectDistance { get; set; } }
    public sealed class RectMask2D : UIBehaviour { }

    public struct Navigation { public enum Mode { None, Horizontal, Vertical, Automatic = 3, Explicit } public Mode mode { get; set; } }
    public struct ColorBlock { public Color normalColor { get; set; } public Color highlightedColor { get; set; } public Color pressedColor { get; set; } public Color selectedColor { get; set; } public Color disabledColor { get; set; } public float fadeDuration { get; set; } }

    [DisallowMultipleComponent]
    public class Selectable : UIBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public bool interactable { get; set; } = true;
        public Graphic targetGraphic { get; set; }
        public ColorBlock colors { get; set; }
        public Navigation navigation { get; set; }
        public void OnPointerDown(PointerEventData e) { }
        public void OnPointerUp(PointerEventData e) { }
    }
    public sealed class Button : Selectable, IPointerClickHandler
    {
        public sealed class ButtonClickedEvent : UnityEvent { }
        public ButtonClickedEvent onClick { get; } = new ButtonClickedEvent();
        public void OnPointerClick(PointerEventData e) { if (interactable) onClick.Invoke(); }
    }

    [DisallowMultipleComponent]
    public sealed class ScrollRect : UIBehaviour, IDragHandler, IInitializePotentialDragHandler
    {
        public enum MovementType { Unrestricted, Elastic, Clamped }
        public RectTransform content { get; set; }
        public RectTransform viewport { get; set; }
        public bool horizontal { get; set; } = true;
        public bool vertical { get; set; } = true;
        public MovementType movementType { get; set; } = MovementType.Elastic;
        public float scrollSensitivity { get; set; } = 1f;
        public void OnInitializePotentialDrag(PointerEventData e) { }
        public void OnDrag(PointerEventData e)
        {
            float k = 1f / transform.lossyScale.x;
            var p = content.anchoredPosition + new Vector2(horizontal ? e.delta.x * k : 0f, vertical ? e.delta.y * k : 0f);
            Rect view = viewport.rect, body = content.rect;
            // Содержимое стоит от левого верхнего угла: край не отходит от края.
            p.x = Mathf.Clamp(p.x, MathF.Min(0f, view.width - body.width), 0f);
            p.y = Mathf.Clamp(p.y, 0f, MathF.Max(0f, body.height - view.height));
            content.anchoredPosition = p;
        }
    }
}
