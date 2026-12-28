using System;
using FlaxEngine;
using Shashki.Vehicle;
using Object = FlaxEngine.Object;

namespace Shashki.Rendering
{
    /// <summary>
    /// Салонное зеркало: отдельная камера назад в маленькую текстуру. Работает только при виде из салона и через кадр,
    /// без теней и постобработки - цена измеряется в отчёте.
    /// </summary>
    public sealed class MirrorView : IDisposable
    {
        private const int Width = 448, Height = 104;
        private static readonly Vector3 Eye = new(-6, 121, -168); // за задним стеклом: своя крыша в кадр не попадает

        private readonly HeroVisual _hero;
        private readonly Camera _camera;
        private GPUTexture _target;
        private SceneRenderTask _task;
        private int _frame;

        /// <summary>Создаёт камеру; картинка появится при первом виде из салона.</summary>
        public MirrorView(HeroVisual hero)
        {
            _hero = hero;
            // Собственный кузов игрока зеркалу не нужен: его слой выключен из маски
            _camera = new Camera
            {
                Name = "Зеркало", Parent = hero.Root, FieldOfView = 17, NearPlane = 20, FarPlane = 32000, LocalPosition = Eye,
                LocalOrientation = Quaternion.Euler(2.0f, 180, 0),
                RenderLayersMask = new LayersMask(~((1 << GameLayers.Player) | (1 << GameLayers.Interior))),
            };
        }

        /// <summary>Работает ли зеркало сейчас.</summary>
        public bool Live { get; private set; }

        /// <summary>Включает или выключает съёмку. Вызывается каждый кадр.</summary>
        public void Update(bool wanted)
        {
            if (wanted != Live)
            {
                Live = wanted;
                if (wanted && _task == null)
                    Create();
                _hero.Mirror.SetParameterValue("Live", wanted ? 1.0f : 0.0f);
                _frame = 0;
            }
            if (_task != null)
                _task.Enabled = Live && (_frame++ & 1) == 0;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_task != null)
            {
                _task.Enabled = false;
                Object.Destroy(_task);
            }
            if (_target)
            {
                _target.ReleaseGPU();
                Object.Destroy(_target);
            }
            _task = null;
            _target = null;
        }

        private void Create()
        {
            _target = new GPUTexture();
            var description = GPUTextureDescription.New2D(Width, Height, PixelFormat.R11G11B10_Float);
            if (_target.Init(ref description))
                throw new InvalidOperationException("Не удалось создать текстуру зеркала");
            _task = Object.New<SceneRenderTask>();
            _task.Order = -10;
            _task.Camera = _camera;
            _task.Output = _target;
            _task.ViewFlags = ViewFlags.Reflections | ViewFlags.Fog | ViewFlags.DirectionalLights | ViewFlags.SkyLights | ViewFlags.SpecularLight | ViewFlags.Sky;
            _hero.Mirror.SetParameterValue("Image", _target);
        }
    }
}
