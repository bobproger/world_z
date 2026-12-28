using FlaxEngine;

namespace Shashki.Vehicle
{
    /// <summary>Состояние световых приборов машины. Пишется в материал деталей двумя векторами.</summary>
    public struct CarLamps
    {
        /// <summary>Фары, 0..1.</summary>
        public float Head;
        /// <summary>Стоп-сигналы, 0..1.</summary>
        public float Brake;
        /// <summary>Левый указатель, 0..1.</summary>
        public float Left;
        /// <summary>Правый указатель, 0..1.</summary>
        public float Right;
        /// <summary>Задний ход, 0..1.</summary>
        public float Reverse;
        /// <summary>Дневные ходовые огни, 0..1.</summary>
        public float Daytime;
        /// <summary>Габариты, 0..1.</summary>
        public float Tail;

        /// <summary>Обычный дневной режим без торможения и поворотников.</summary>
        public static CarLamps Day => new() { Daytime = 1, Tail = 0.15f };

        /// <summary>Совпадает ли с другим состоянием с точностью, заметной глазу.</summary>
        public bool Near(in CarLamps o)
        {
            const float e = 0.02f;
            return Mathf.Abs(Head - o.Head) < e && Mathf.Abs(Brake - o.Brake) < e && Mathf.Abs(Left - o.Left) < e && Mathf.Abs(Right - o.Right) < e
                && Mathf.Abs(Reverse - o.Reverse) < e && Mathf.Abs(Daytime - o.Daytime) < e && Mathf.Abs(Tail - o.Tail) < e;
        }

        /// <summary>Записывает яркости в экземпляр материала <c>Parts</c>.</summary>
        public void Apply(MaterialInstance parts)
        {
            parts.SetParameterValue("Lamps A", new Float4(Head, Brake, Left, Right));
            parts.SetParameterValue("Lamps B", new Float4(Reverse, Daytime, Tail, 0));
        }
    }
}
