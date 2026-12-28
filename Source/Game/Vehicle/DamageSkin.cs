using System;
using FlaxEngine;
using Object = FlaxEngine.Object;

namespace Shashki.Vehicle
{
    /// <summary>
    /// Следы ударов на кузове: до четырёх мест со вмятиной, содранной краской и трещинами стекла. Физика от них не меняется.
    /// Материалы с повреждениями надеваются только на битую машину.
    /// </summary>
    public sealed class DamageSkin : IDisposable
    {
        private const int Max = 4;
        private const float Merge = 45, MaxDepth = 16;
        private static readonly string[] Names = { "Hit0", "Hit1", "Hit2", "Hit3" };
        private readonly MaterialInstance _paint = GameAssets.Instance("PaintHit"), _parts = GameAssets.Instance("PartsHit"), _glass = GameAssets.Instance("GlassHit"), _plate = GameAssets.Instance("PlateHit");
        private readonly Float3[] _points = new Float3[Max];
        private readonly float[] _depth = new float[Max];
        private int _count;

        /// <summary>Есть ли хоть одна вмятина.</summary>
        public bool Any => _count > 0;
        /// <summary>Номер владельца для общего пула или -1.</summary>
        public int Owner = -1;
        /// <summary>Материал деталей с лампами.</summary>
        public MaterialInstance Parts => _parts;

        /// <summary>Готовит чистую оболочку под цвет и номер машины.</summary>
        public void Begin(Color color, Float4 finish, int plate)
        {
            _plate.SetParameterValue("Plate", (float)plate);
            _count = 0;
            _paint.SetParameterValue("Color", color);
            _paint.SetParameterValue("Finish", finish);
            for (int i = 0; i < Max; i++)
            {
                _depth[i] = 0;
                Write(i, Float4.Zero);
            }
        }

        /// <summary>Добавляет удар. Близкие удары углубляют прежнюю вмятину, лишние вытесняют самую мелкую.</summary>
        /// <param name="local">Точка в осях кузова, см.</param>
        /// <param name="depth">Глубина, см.</param>
        public void Add(Float3 local, float depth)
        {
            int slot = -1;
            for (int i = 0; i < _count && slot < 0; i++)
                if (Float3.Distance(_points[i], local) < Merge)
                    slot = i;
            if (slot >= 0)
            {
                _depth[slot] = Mathf.Min(MaxDepth, Mathf.Max(_depth[slot], depth) + Mathf.Min(_depth[slot], depth) * 0.3f);
                return;
            }
            if (_count < Max)
                slot = _count++;
            else
            {
                slot = 0;
                for (int i = 1; i < Max; i++)
                    if (_depth[i] < _depth[slot])
                        slot = i;
                if (_depth[slot] >= depth)
                    return;
            }
            _points[slot] = local;
            _depth[slot] = Mathf.Min(depth, MaxDepth);
        }

        /// <summary>Надевает материалы на модель кузова. Слоты ищутся по именам исходных материалов.</summary>
        public void Wear(StaticModel body)
        {
            var slots = body.Model.MaterialSlots;
            for (int i = 0; i < slots.Length; i++)
            {
                var own = slots[i].Name switch { "Paint" => _paint, "Parts" => _parts, "Glass" => _glass, "Plate" => _plate, _ => null };
                if (own)
                    body.SetMaterial(i, own);
            }
        }

        /// <summary>Переносит точки ударов вслед за кузовом: материал считает их в мировых координатах.</summary>
        public void Follow(in Transform body)
        {
            for (int i = 0; i < _count; i++)
            {
                var p = body.LocalToWorld(_points[i]);
                Write(i, new Float4((float)p.X, (float)p.Y, (float)p.Z, _depth[i]));
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Object.Destroy(_paint);
            Object.Destroy(_parts);
            Object.Destroy(_glass);
            Object.Destroy(_plate);
        }

        private void Write(int i, Float4 value)
        {
            _paint.SetParameterValue(Names[i], value);
            _parts.SetParameterValue(Names[i], value);
            _glass.SetParameterValue(Names[i], value);
            _plate.SetParameterValue(Names[i], value);
        }
    }
}
