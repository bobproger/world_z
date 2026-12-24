using System.Collections.Generic;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Вытоптанная земля поселения: дворы, полоса у стен и тропы от дверей к сердцу.</summary>
    public class TroddenTests
    {
        static Building At(int id, BuildingType type, float x, float z, float yaw = 0f) => new Building(id, BuildingDef.Get(type), new Vec2(x, z), 0f, yaw);

        [Test]
        public void HutIsJoinedToTheHeartByATrail()
        {
            var land = Trodden.Of(new List<Building> { At(1, BuildingType.Heart, 0f, 0f), At(2, BuildingType.Hut, 0f, 18f, 180f) });
            Assert.That(land.Ways.Count, Is.EqualTo(1));
            Assert.That(land.At(new Vec2(0f, 9f)), Is.GreaterThan(0.6f), "тропа посередине");
            Assert.That(land.At(new Vec2(6f, 9f)), Is.EqualTo(0f), "в стороне от тропы — луг");
            Assert.That(land.At(new Vec2(0f, 18f)), Is.GreaterThan(0.6f), "двор");
        }

        [Test]
        public void LoneAndDeadBuildingsGetNoTrail()
        {
            var ruin = At(3, BuildingType.Storage, 10f, 0f); ruin.Health = 0f;
            var land = Trodden.Of(new List<Building> { At(1, BuildingType.Heart, 0f, 0f), At(2, BuildingType.Hut, 0f, 90f), ruin });
            Assert.That(land.Ways.Count, Is.EqualTo(0));
            Assert.That(land.At(new Vec2(0f, 90f)), Is.GreaterThan(0.6f), "двор далёкой хижины вытоптан");
            Assert.That(land.At(new Vec2(10f, 0f)), Is.EqualTo(0f), "разрушенное заросло");
        }

        [Test]
        public void GateTrailGoesOutside()
        {
            var land = Trodden.Of(new List<Building> { At(1, BuildingType.Heart, 0f, 0f), At(2, BuildingType.Gate, 0f, 12f, 180f) });
            Assert.That(land.At(new Vec2(0f, 6f)), Is.GreaterThan(0.5f), "внутри");
            Assert.That(land.At(new Vec2(0f, 17f)), Is.GreaterThan(0.5f), "снаружи");
            Assert.That(land.At(new Vec2(0f, 23f)), Is.EqualTo(0f));
        }

        [Test]
        public void TrailsForkInsteadOfAllRunningToTheHeart()
        {
            var land = Trodden.Of(new List<Building> { At(1, BuildingType.Heart, 0f, 0f), At(2, BuildingType.Hut, 0f, 16f, 180f), At(3, BuildingType.Storage, 8f, 26f, 180f) });
            Assert.That(land.Ways.Count, Is.EqualTo(2));
            Assert.That(Vec2.Distance(land.Ways[1].B, new Vec2(0f, 0f)), Is.GreaterThan(5f), "дальняя тропа подходит к ближней хижине");
        }
    }
}
