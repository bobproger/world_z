using System;
using System.Collections.Generic;
using FlaxEngine;

namespace Shashki.UI
{
    /// <summary>Картинки интерфейса. Имена совпадают с ArtSource/kit/ui_art.py.</summary>
    public enum Icon { Round, Frame, Shadow, Disc, Ring, Pause, Play, Left, Right, Camera, Wheel, Gas, Brake, Gear, Again, Home, Car, Checker, Fade }

    /// <summary>
    /// Цвета, шрифты и рисование. Размеры в условных единицах: высота экрана в альбомной ориентации - 720.
    /// Строки чисел не создаются: цифры рисуются по одной из готового набора.
    /// </summary>
    public sealed class Theme
    {
        public static readonly Color Ink = new(0.045f, 0.052f, 0.062f), White = new(0.97f, 0.97f, 0.95f), Muted = new(0.70f, 0.73f, 0.76f);
        /// <summary>Жёлтый такси: единственный акцент игры.</summary>
        public static readonly Color Taxi = new(1.0f, 0.76f, 0.05f);
        public static readonly Color Danger = new(0.94f, 0.27f, 0.20f), Good = new(0.36f, 0.80f, 0.47f);

        private static readonly string[] Digits = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };
        private readonly FontAsset _display = GameAssets.Load<FontAsset>("Game/UI/Play-Bold"), _text = GameAssets.Load<FontAsset>("Game/UI/Manrope-SemiBold");
        private readonly Dictionary<int, Font> _fonts = new();
        private readonly Texture[] _icons;
        private readonly char[] _buffer = new char[1];

        /// <summary>Загружает картинки сразу, чтобы первый показ экрана не дёргался.</summary>
        public Theme()
        {
            var names = Enum.GetNames<Icon>();
            _icons = new Texture[names.Length];
            for (int i = 0; i < names.Length; i++)
                _icons[i] = GameAssets.Load<Texture>("Game/UI/" + names[i].ToLowerInvariant());
        }

        /// <summary>Пикселей интерфейса в одной условной единице.</summary>
        public float Unit { get; private set; } = 1;

        /// <summary>Пересчитывает масштаб под размер экрана и сбрасывает шрифты прежнего размера.</summary>
        public void Resize(Float2 size)
        {
            float unit = Mathf.Max(0.2f, Mathf.Min(Mathf.Min(size.X, size.Y) / 720.0f, Mathf.Max(size.X, size.Y) / 1180.0f));
            if (Mathf.Abs(unit - Unit) < 0.001f)
                return;
            Unit = unit;
            _fonts.Clear();
        }

        /// <summary>Шрифт нужного размера в условных единицах.</summary>
        public Font Font(float size, bool display)
        {
            int key = (int)(size * 4) * 2 + (display ? 1 : 0);
            if (_fonts.TryGetValue(key, out var font) && font)
                return font;
            // Размер шрифта Flax задаётся в пунктах при 96 точках на дюйм
            font = (display ? _display : _text).CreateFont(Mathf.Max(5, size * Unit * 0.75f));
            _fonts[key] = font;
            if (display)
                font.CacheText("0123456789"); // буква попадает на экран через кадр после первого запроса: цифры мигали бы при счёте
            return font;
        }

        /// <summary>Заранее кладёт буквы в атлас шрифта.</summary>
        public void Cache(string text, float size, bool display) => Font(size, display).CacheText(text);

        /// <summary>Скруглённая плашка.</summary>
        public void Panel(Rectangle rect, Color color, float radius = 16, bool shadow = false)
        {
            if (shadow)
            {
                float m = 22 * Unit;
                Slice(Icon.Shadow, new Rectangle(rect.X - m, rect.Y - m * 0.6f, rect.Width + 2 * m, rect.Height + 2.2f * m), new Color(0, 0, 0, 0.55f * color.A), 46, 0.5f);
            }
            Slice(Icon.Round, rect, color, radius, 0.36f);
        }

        /// <summary>Скруглённая рамка.</summary>
        public void Frame(Rectangle rect, Color color, float radius = 16) => Slice(Icon.Frame, rect, color, radius, 0.36f);

        /// <summary>Картинка, вписанная в прямоугольник.</summary>
        public void Draw(Icon icon, Rectangle rect, Color color) => Render2D.DrawTexture(_icons[(int)icon], rect, color);

        /// <summary>Полоса шашечек высотой в две клетки. Крайняя клетка обрезается, рисунок не растягивается.</summary>
        public void Checker(Rectangle rect, Color color)
        {
            float cell = rect.Height * 0.5f;
            for (int row = 0; row < 2; row++)
                for (float x = row * cell; x < rect.Width; x += cell * 2)
                    Render2D.FillRectangle(new Rectangle(rect.X + x, rect.Y + row * cell, Mathf.Min(cell, rect.Width - x), cell), color);
        }

        /// <summary>Текст с мягкой тенью: читается и на небе, и на асфальте.</summary>
        public void Text(string text, Rectangle rect, float size, Color color, TextAlignment align = TextAlignment.Near, bool display = false, bool shadow = false, TextWrapping wrap = TextWrapping.NoWrap)
        {
            var layout = new TextLayoutOptions { Bounds = rect, HorizontalAlignment = align, VerticalAlignment = TextAlignment.Center, TextWrapping = wrap, Scale = 1, BaseLinesGapScale = 1 };
            var font = Font(size, display);
            if (shadow)
            {
                var under = layout;
                under.Bounds.Location += new Float2(0, 2.0f * Unit);
                Render2D.DrawText(font, text, new Color(0, 0, 0, 0.55f * color.A), ref under);
            }
            Render2D.DrawText(font, text, color, ref layout);
        }

        /// <summary>Ширина текста в пикселях интерфейса.</summary>
        public float Measure(string text, float size, bool display) => Font(size, display).MeasureText(text).X;

        /// <summary>Число моноширинными цифрами без выделения памяти. Возвращает ширину в пикселях интерфейса.</summary>
        /// <param name="align">0 - влево, 0.5 - по центру, 1 - вправо от точки.</param>
        public float Number(long value, Float2 at, float size, Color color, float align = 0, bool group = true, bool shadow = false, int minimumDigits = 1)
        {
            var font = Font(size, true);
            float step = size * 0.60f * Unit, gap = group ? size * 0.20f * Unit : 0;
            bool negative = value < 0;
            ulong v = negative ? (ulong)(-value) : (ulong)value;
            int count = 1;
            for (ulong t = v; t >= 10; t /= 10)
                count++;
            count = Mathf.Max(count, minimumDigits);
            float width = count * step + (count - 1) / 3 * gap;
            float x = at.X - width * align + width - step;
            float y = at.Y - font.Height * 0.5f;
            for (int i = 0; i < count; i++)
            {
                var digit = Digits[v % 10];
                v /= 10;
                float inset = (step - font.MeasureText(digit).X) * 0.5f;
                if (shadow)
                    Render2D.DrawText(font, digit, new Color(0, 0, 0, 0.55f * color.A), new Float2(x + inset, y + 2 * Unit));
                Render2D.DrawText(font, digit, color, new Float2(x + inset, y));
                x -= step + (i % 3 == 2 ? gap : 0);
            }
            return width;
        }

        /// <summary>Начинает рисование с увеличением вокруг точки: шрифт остаётся одного размера, атлас не растёт.</summary>
        public static void BeginScale(Float2 center, float scale) =>
            Render2D.PushTransform(Matrix3x3.Translation2D(-center.X, -center.Y) * Matrix3x3.Scaling(scale, scale, 1) * Matrix3x3.Translation2D(center.X, center.Y));

        /// <summary>Заканчивает увеличение.</summary>
        public static void EndScale() => Render2D.PopTransform();

        private void Slice(Icon icon, Rectangle rect, Color color, float radius, float edge)
        {
            float r = Mathf.Min(radius * Unit, Mathf.Min(rect.Width, rect.Height) * 0.5f);
            Render2D.Draw9SlicingTexture(_icons[(int)icon], rect, new Float4(r, r, r, r), new Float4(edge, edge, edge, edge), color);
        }
    }
}
