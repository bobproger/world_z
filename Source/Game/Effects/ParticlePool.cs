using System;
using FlaxEngine;
using Object = FlaxEngine.Object;

namespace Shashki.Effects
{
    /// <summary>
    /// Искры, дым шин, пыль и осколки ударов. Всё живёт в пулах постоянного размера: сильная авария вытесняет старые частицы, а не создаёт новые объекты.
    /// </summary>
    public sealed class ParticlePool : IDisposable
    {
        private const int Sparks = 40, Puffs = 22, Chips = 14, AlphaSteps = 6;

        private struct Particle
        {
            public Vector3 Position, Velocity;
            public Quaternion Spin;
            public Float3 SpinAxis;
            public float Age, Life, Size, Alpha, SpinSpeed;
            public int Level;
            public bool On;
        }

        private readonly EmptyActor _root;
        private readonly StaticModel[] _models = new StaticModel[Sparks + Puffs + Chips];
        private readonly Particle[] _items = new Particle[Sparks + Puffs + Chips];
        private readonly MaterialInstance[] _puff = new MaterialInstance[AlphaSteps];
        private readonly RandomStream _random = new(5381);
        private int _spark, _smoke, _chip;

        /// <summary>Создаёт все частицы выключенными.</summary>
        public ParticlePool(Actor parent)
        {
            _root = new EmptyActor { Name = "Частицы", Parent = parent };
            var quad = GameAssets.Load<Model>("Game/Effects/fx_quad");
            var chip = Content.LoadAsyncInternal<Model>("Engine/Models/SimpleBox");
            var spark = GameAssets.Material("Spark");
            var parts = GameAssets.Material("Neutral");
            for (int i = 0; i < AlphaSteps; i++)
            {
                _puff[i] = GameAssets.Instance("Puff");
                _puff[i].SetParameterValue("Alpha", 0.42f * (i + 1) / AlphaSteps);
                _puff[i].SetParameterValue("Seed", i * 0.17f);
            }
            for (int i = 0; i < _models.Length; i++)
            {
                bool isSpark = i < Sparks, isPuff = !isSpark && i < Sparks + Puffs;
                var model = new StaticModel { Name = isSpark ? "Искра" : isPuff ? "Дым" : "Осколок", Model = isSpark || isPuff ? quad : chip, Parent = _root, IsActive = false };
                model.SetMaterial(0, isSpark ? spark : isPuff ? _puff[0] : parts);
                _models[i] = model;
            }
        }

        /// <summary>Сколько частиц видно.</summary>
        public int Alive { get; private set; }

        /// <summary>Искры веером от точки.</summary>
        public void SparkBurst(Vector3 point, Vector3 drift, Vector3 normal, int count, float speed)
        {
            for (int i = 0; i < count; i++)
            {
                int k = _spark;
                _spark = (_spark + 1) % Sparks;
                var spread = new Vector3(Range(-1, 1), Range(0.1f, 1.3f), Range(-1, 1)) + normal * 0.8f;
                Emit(k, point, drift * Range(0.35f, 0.85f) + spread * speed * Range(0.3f, 1), Range(0.18f, 0.55f), Range(0.7f, 1.4f), 1);
            }
        }

        /// <summary>Клуб дыма или пыли.</summary>
        public void Puff(Vector3 point, Vector3 velocity, float size, float life, float alpha)
        {
            int k = Sparks + _smoke;
            _smoke = (_smoke + 1) % Puffs;
            Emit(k, point, velocity + new Vector3(Range(-30, 30), Range(10, 60), Range(-30, 30)), life * Range(0.8f, 1.2f), size * Range(0.8f, 1.25f), alpha);
        }

        /// <summary>Осколки пластика.</summary>
        public void ChipBurst(Vector3 point, Vector3 drift, int count)
        {
            for (int i = 0; i < count; i++)
            {
                int k = Sparks + Puffs + _chip;
                _chip = (_chip + 1) % Chips;
                Emit(k, point, drift * Range(0.5f, 0.95f) + new Vector3(Range(-260, 260), Range(80, 420), Range(-200, 200)), Range(1.6f, 3.0f), Range(2.0f, 7.0f), 1);
                ref var p = ref _items[k];
                p.SpinAxis = Float3.Normalize(new Float3(Range(-1, 1), Range(-1, 1), Range(-1, 1)) + 0.01f);
                p.SpinSpeed = Range(300, 1100);
            }
        }

        /// <summary>Двигает частицы и поворачивает их к камере.</summary>
        public void Update(float dt, Vector3 eye)
        {
            Alive = 0;
            for (int i = 0; i < _items.Length; i++)
            {
                ref var p = ref _items[i];
                if (!p.On)
                    continue;
                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    p.On = false;
                    _models[i].IsActive = false;
                    continue;
                }
                Alive++;
                float t = p.Age / p.Life;
                bool spark = i < Sparks, puff = !spark && i < Sparks + Puffs;
                p.Velocity.Y -= (puff ? -12 : 981) * dt;
                p.Velocity *= Mathf.Exp(-dt * (puff ? 1.6f : 0.5f));
                p.Position += p.Velocity * dt;
                if (!puff && p.Position.Y < 1.5f && p.Velocity.Y < 0)
                {
                    p.Position.Y = 1.5f;
                    p.Velocity = new Vector3(p.Velocity.X * 0.6f, -p.Velocity.Y * 0.32f, p.Velocity.Z * 0.6f);
                    p.SpinSpeed *= 0.5f;
                }
                var toEye = Vector3.Normalize(eye - p.Position);
                if (spark)
                {
                    float v = p.Velocity.Length;
                    var along = v > 1 ? p.Velocity / v : Vector3.Up;
                    var side = Vector3.Cross(along, toEye);
                    float w = side.Length;
                    var orientation = w > 0.02f ? Quaternion.LookRotation(-Vector3.Normalize(Vector3.Cross(side / w, along)), along) : Quaternion.Identity;
                    _models[i].Transform = new Transform(p.Position, orientation, new Float3(0.016f * p.Size, Mathf.Clamp(v * 0.00028f, 0.05f, 0.55f), 1) * (1 - t * 0.7f));
                }
                else if (puff)
                {
                    float grow = 0.5f + 1.7f * Mathf.Sqrt(t);
                    // Клуб у самой камеры закрыл бы дорогу и стоил бы полного экрана заливки
                    float near = Mathf.Saturate(((float)Vector3.Distance(eye, p.Position) - 160) / 420);
                    _models[i].Transform = new Transform(p.Position, Quaternion.LookRotation(-toEye, Vector3.Up) * Quaternion.Euler(0, 0, i * 67 + p.Age * 25), new Float3(p.Size * grow * 0.01f));
                    int level = Mathf.Clamp((int)(p.Alpha * near * Mathf.Min(t * 8, 1) * (1 - t) * (1 - t) * AlphaSteps), 0, AlphaSteps - 1);
                    if (level != p.Level)
                    {
                        p.Level = level;
                        _models[i].SetMaterial(0, _puff[level]);
                    }
                }
                else
                {
                    p.Spin *= Quaternion.RotationAxis(p.SpinAxis, p.SpinSpeed * Mathf.DegreesToRadians * dt);
                    _models[i].Transform = new Transform(p.Position, p.Spin, new Float3(p.Size, p.Size * 0.22f, p.Size * 0.6f) * Mathf.Min(1, (1 - t) * 5));
                }
            }
        }

        /// <summary>Сдвигает всё вместе с началом координат.</summary>
        public void ShiftOrigin(double dz)
        {
            for (int i = 0; i < _items.Length; i++)
                _items[i].Position.Z += (float)dz;
        }

        /// <summary>Гасит всё перед новым заездом.</summary>
        public void Clear()
        {
            for (int i = 0; i < _items.Length; i++)
            {
                _items[i].On = false;
                _models[i].IsActive = false;
            }
            Alive = 0;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Object.Destroy(_root);
            foreach (var m in _puff)
                Object.Destroy(m);
        }

        private void Emit(int index, Vector3 position, Vector3 velocity, float life, float size, float alpha)
        {
            _items[index] = new Particle { On = true, Position = position, Velocity = velocity, Life = life, Size = size, Alpha = alpha, Level = -1, Spin = Quaternion.Identity };
            _models[index].IsActive = true;
        }

        private float Range(float a, float b) => a + (b - a) * _random.GetFraction();
    }
}
