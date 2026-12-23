using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>Детали интерфейса: картинки из общего атласа, подписи, кнопки, полосы. Единицы — 1080 на высоту экрана.</summary>
    public sealed class UiKit
    {
        public static readonly Color Ink = new Color32(242, 232, 212, 255), Dim = new Color32(196, 182, 158, 255), Amber = new Color32(232, 170, 88, 255),
            Red = new Color32(206, 74, 50, 255), Green = new Color32(132, 180, 98, 255), Shade = new Color(0.06f, 0.05f, 0.045f, 0.62f), Night = new Color(0.035f, 0.03f, 0.03f, 0.84f);

        readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();
        readonly Font _font, _bold;
        public readonly RectTransform Canvas;
        public readonly RectTransform Safe;
        readonly Canvas _canvas;
        Rect _safeArea;
        Vector2Int _screen;

        public UiKit(GameContent content)
        {
            _font = content.Font;
            _bold = content.FontBold;
            var table = new Csv(content.UiSprites.text);
            for (int i = 0; i < table.Rows.Count; i++)
            {
                var rect = new Rect(table.Float(i, "x"), table.Float(i, "y"), table.Float(i, "w"), table.Float(i, "h"));
                float b = table.Float(i, "border");
                _sprites[table.Str(i, "name")] = UnityEngine.Sprite.Create(content.UiAtlas, rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            }

            if (content.ArmoryIcons != null)
            {
                string[] names = { "Item_Bow", "Item_Crossbow", "Item_Arrow", "Item_Bolt" };
                for (int i = 0; i < names.Length; i++)
                    _sprites[names[i]] = UnityEngine.Sprite.Create(content.ArmoryIcons,
                        new Rect((i % 2) * 128, (1 - i / 2) * 128, 128, 128), new Vector2(.5f, .5f));
            }

            var g = new GameObject("Интерфейс", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvas = g.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = g.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, HudLayout.Height);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            Canvas = (RectTransform)g.transform;
            Safe = Rect(Canvas, "Безопасная область");
            Stretch(Safe);
            if (EventSystem.current == null) new GameObject("Ввод", typeof(EventSystem), typeof(StandaloneInputModule));
            Input.multiTouchEnabled = true;
            FitSafeArea();
        }

        public float Scale => _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;

        /// <summary>Вырезы камеры и скругления: кнопки остаются внутри безопасной области. true — размер изменился.</summary>
        public bool FitSafeArea()
        {
            var size = new Vector2Int(Screen.width, Screen.height);
            if (Screen.safeArea == _safeArea && size == _screen || size.x <= 0 || size.y <= 0) return false;
            _safeArea = Screen.safeArea;
            _screen = size;
            Safe.anchorMin = new Vector2(_safeArea.xMin / size.x, _safeArea.yMin / size.y);
            Safe.anchorMax = new Vector2(_safeArea.xMax / size.x, _safeArea.yMax / size.y);
            Safe.offsetMin = Safe.offsetMax = Vector2.zero;
            UnityEngine.Canvas.ForceUpdateCanvases();
            return true;
        }

        public Sprite Sprite(string name)
        {
            if (_sprites.TryGetValue(name, out var s)) return s;
            if (name == "Item_Bow" || name == "Item_Crossbow") return _sprites["I_Attack"];
            if (name == "Item_Arrow" || name == "Item_Bolt") return _sprites["Item_Wood"];
            throw new KeyNotFoundException("Нет картинки " + name);
        }

        // ---------------------------------------------------------------- размещение

        public static RectTransform Rect(Transform parent, string name)
        {
            var r = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            r.SetParent(parent, false);
            return r;
        }

        public static void Stretch(RectTransform r, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(left, bottom);
            r.offsetMax = new Vector2(-right, -top);
        }

        /// <summary>Прямоугольник от левого нижнего угла родителя.</summary>
        public static void Put(RectTransform r, in HudRect rect)
        {
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = new Vector2(rect.CenterX, rect.CenterY);
            r.sizeDelta = new Vector2(rect.W, rect.H);
        }

        /// <summary>Прямоугольник от левого верхнего угла родителя: так удобнее собирать экраны.</summary>
        public static T Top<T>(T c, float x, float y, float w, float h) where T : Component
        {
            var r = (RectTransform)c.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return c;
        }

        public static T Center<T>(T c, float x, float y, float w, float h) where T : Component
        {
            var r = (RectTransform)c.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = new Vector2(x, y);
            r.sizeDelta = new Vector2(w, h);
            return c;
        }

        // ---------------------------------------------------------------- детали

        public Image Picture(Transform parent, string sprite, Color color, bool touch = false)
        {
            var i = Rect(parent, sprite).gameObject.AddComponent<Image>();
            i.sprite = Sprite(sprite);
            i.color = color;
            i.raycastTarget = touch;
            i.type = i.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            return i;
        }

        public Text Label(Transform parent, string text, int size, TextAnchor align, Color color, bool bold = false, bool shadow = false)
        {
            var t = Rect(parent, "Текст").gameObject.AddComponent<Text>();
            t.font = bold ? _bold : _font;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.text = text;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.lineSpacing = 0.95f;
            if (!shadow) return t;
            var s = t.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0f, 0f, 0f, 0.8f);
            s.effectDistance = new Vector2(2f, -2f);
            return t;
        }

        /// <summary>Одна строка, которая на узком экране становится мельче, а не вылезает за рамку.</summary>
        public static Text Fit(Text t, int smallest)
        {
            t.resizeTextForBestFit = true;
            t.resizeTextMaxSize = t.fontSize;
            t.resizeTextMinSize = smallest;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        public static void Set(Text t, string text) { if (t.text != text) t.text = text; }
        public static void Show(Component c, bool on) { if (c.gameObject.activeSelf != on) c.gameObject.SetActive(on); }

        /// <summary>Кнопка меню: срабатывает на отпускание внутри себя.</summary>
        public Button TextButton(Transform parent, string text, Action click, string icon = null, int size = 38)
        {
            var back = Picture(parent, "P_Button", Color.white, true);
            var b = back.gameObject.AddComponent<Button>();
            b.targetGraphic = back;
            var colors = b.colors;
            colors.highlightedColor = colors.selectedColor = Color.white;
            colors.pressedColor = new Color(0.72f, 0.66f, 0.58f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.7f);
            colors.fadeDuration = 0.06f;
            b.colors = colors;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => click());
            if (icon != null)
            {
                var i = Picture(back.transform, icon, Amber);
                i.preserveAspect = true;
                var r = i.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 0.5f);
                r.anchoredPosition = new Vector2(22f, 0f);
                r.sizeDelta = new Vector2(48f, 48f);
            }
            var label = Label(back.transform, text, size, icon != null ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, Ink, true);
            Stretch(label.rectTransform, icon != null ? 88f : 12f, 0f, 12f);
            return b;
        }

        /// <summary>Подпись кнопки. Экраны собираются выключенными, а без true Unity на выключенных объектах ничего не находит.</summary>
        public static Text TextOf(Button b) => b.GetComponentInChildren<Text>(true);

        public Button IconButton(Transform parent, string icon, Action click, float iconSize = 56f)
        {
            var b = TextButton(parent, "", click);
            var i = Picture(b.transform, icon, Ink);
            i.preserveAspect = true;
            Center(i, 0f, 0f, iconSize, iconSize);
            return b;
        }

        public ProgressBar Bar(Transform parent, Color color)
        {
            var back = Picture(parent, "P_White", new Color(0.05f, 0.04f, 0.04f, 0.78f));
            var fill = Picture(back.transform, "P_White", color);
            return new ProgressBar(back, fill);
        }

        /// <summary>Прокручиваемая область; содержимое кладут в возвращённый прямоугольник.</summary>
        public RectTransform Scroll(Transform parent, bool horizontal, out RectTransform frame)
        {
            frame = Rect(parent, "Прокрутка");
            frame.gameObject.AddComponent<TouchZone>();
            frame.gameObject.AddComponent<RectMask2D>();
            var content = Rect(frame, "Содержимое");
            content.anchorMin = new Vector2(0f, horizontal ? 0f : 1f);
            content.anchorMax = new Vector2(horizontal ? 0f : 1f, 1f);
            content.pivot = new Vector2(0f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var s = frame.gameObject.AddComponent<ScrollRect>();
            s.content = content;
            s.viewport = frame;
            s.horizontal = horizontal;
            s.vertical = !horizontal;
            s.movementType = ScrollRect.MovementType.Clamped;
            s.scrollSensitivity = 40f;
            return content;
        }
    }

    /// <summary>
    /// Подпись поверх мира на тёмной подложке: на светлом небе одной тени букв мало. Подложка идёт по длине текста,
    /// а длинный текст становится мельче, но остаётся в одну строку.
    /// </summary>
    public sealed class Caption
    {
        const float Pad = 16f;
        public readonly RectTransform Root;
        readonly Image _back;
        readonly Text _text;
        readonly int _size;
        readonly float _width, _height;
        string _said = "";
        /// <summary>Длинную подсказку делит на две строки. Сообщениям в столбик нельзя: они налезли бы друг на друга.</summary>
        public bool Tall;

        public Caption(UiKit ui, Transform parent, int size, float width, float height, bool centered, bool bold)
        {
            _size = size; _width = width; _height = height;
            Root = UiKit.Rect(parent, "Подпись");
            UiKit.Stretch(Root);
            _back = ui.Picture(Root, "P_White", UiKit.Shade);
            var r = _back.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(centered ? 0.5f : 0f, 0.5f);
            r.anchoredPosition = Vector2.zero;
            _text = ui.Label(r, "", size, TextAnchor.MiddleCenter, UiKit.Ink, bold, true);
            _text.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch(_text.rectTransform);
            UiKit.Show(_back, false);
        }

        public void Set(string text)
        {
            if (_said == text) return;
            _text.text = _said = text;
            UiKit.Show(_back, text.Length > 0);
            _text.fontSize = _size;
            float wide = _text.preferredWidth, room = _width - Pad * 2f;
            float high = _height;
            int cut = text.IndexOf(": ", System.StringComparison.Ordinal);
            if (Tall && wide > room * 1.15f && cut > 0)
            {
                // Длинная подсказка идёт в две строки, вверх от кнопки, а не мельчит.
                _text.text = text.Substring(0, cut + 1) + "\n" + text.Substring(cut + 2);
                wide = _text.preferredWidth;
                high = _height * 1.72f;
            }
            if (wide > room) { _text.fontSize = Mathf.FloorToInt(_size * room / wide); wide = room; }
            _back.rectTransform.sizeDelta = new Vector2(wide + Pad * 2f, high);
            _back.rectTransform.anchoredPosition = new Vector2(0f, (high - _height) * 0.5f);
        }

        public float Alpha
        {
            set
            {
                Color ink = UiKit.Ink, shade = UiKit.Shade;
                ink.a = value;
                shade.a *= value;
                _text.color = ink;
                _back.color = shade;
            }
        }
    }

    public sealed class ProgressBar
    {
        public readonly Image Back, Fill;
        float _value = -1f;
        public ProgressBar(Image back, Image fill) { Back = back; Fill = fill; Set(1f); }

        public void Set(float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Abs(value - _value) < 0.002f) return;
            _value = value;
            var r = Fill.rectTransform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = new Vector2(value, 1f);
            r.offsetMin = new Vector2(3f, 3f);
            r.offsetMax = new Vector2(-3f, -3f);
            Fill.enabled = value > 0.01f;
        }
    }
}
