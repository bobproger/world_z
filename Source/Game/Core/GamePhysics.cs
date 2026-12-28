using System;
using FlaxEngine;

namespace Shashki
{
    /// <summary>
    /// Ручной шаг физики. Движок запускает физику не чаще раза за проход главного цикла и при 30 к/с растягивает её шаг,
    /// поэтому автоматический запуск выключен, а игра сама делает нужное число шагов по 1/60 с.
    /// </summary>
    public static class GamePhysics
    {
        /// <summary>Постоянный шаг симуляции, с.</summary>
        public const double Step = 1.0 / 60.0;

        /// <summary>Забирает управление шагом у движка.</summary>
        public static void TakeControl()
        {
            Physics.DefaultScene.AutoSimulation = false;
        }

        /// <summary>Выполняет один шаг и сразу забирает результаты: события столкновений приходят внутри вызова.</summary>
        public static void Advance()
        {
            Physics.FlushRequests();
            Physics.DefaultScene.Simulate((float)Step);
            Physics.DefaultScene.CollectResults();
        }

        /// <summary>Физический материал на время работы игры. Хозяин обязан его уничтожить.</summary>
        /// <param name="friction">Трение; с другим материалом берётся среднее.</param>
        /// <param name="restitution">Упругость.</param>
        /// <param name="slippery">Брать меньшее из двух трений вместо среднего: скользкая деталь скользит и по асфальту.</param>
        /// <param name="dead">Брать меньшую из двух упругостей: об эту поверхность не отскакивают.</param>
        public static JsonAsset Surface(float friction, float restitution, bool slippery = false, bool dead = false)
        {
            var asset = Content.CreateVirtualAsset<JsonAsset>();
            if (!asset)
                throw new InvalidOperationException("Не удалось создать физический материал");
            asset.SetInstance(new PhysicalMaterial
            {
                Friction = friction, OverrideFrictionCombineMode = slippery, FrictionCombineMode = slippery ? PhysicsCombineMode.Minimum : PhysicsCombineMode.Average,
                Restitution = restitution, OverrideRestitutionCombineMode = dead, RestitutionCombineMode = dead ? PhysicsCombineMode.Minimum : PhysicsCombineMode.Average,
            });
            return asset;
        }
    }
}
