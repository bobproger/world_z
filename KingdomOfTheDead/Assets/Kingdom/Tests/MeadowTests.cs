using System;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    public sealed class MeadowTests
    {
        static byte[] Field(byte meadow, byte wood)
        {
            var data = new byte[GroundCover.Bytes];
            for (int i = 0; i < data.Length; i += 2) { data[i] = meadow; data[i + 1] = wood; }
            return data;
        }

        static (int grass, int wood, int all) Count(byte meadow, byte wood, Func<Vec2, float> busy)
        {
            var map = TestMap.Fresh(); var cover = new GroundCover(Field(meadow, wood)); int grass = 0, woods = 0, all = 0;
            for (int z = -120; z < 120; z++) for (int x = -120; x < 120; x++)
            {
                var m = MeadowPatch.At(x, z, cover, map.Grid, busy); all++;
                if (m.Kind < 0) continue;
                if (m.Kind < 3) grass++; else woods++;
                Assert.Less(MathF.Abs(m.Y - map.Grid.Elevation(new Vec2(m.X, m.Z))), 0.01f);
                Assert.IsFalse(map.Grid.NearWater(new Vec2(m.X, m.Z)));
            }
            return (grass, woods, all);
        }

        [Test] public void Луг_растёт_на_лугу_а_лес_в_лесу()
        {
            var field = Count(255, 0, _ => 0f); var wood = Count(0, 255, _ => 0f);
            Assert.Greater(field.grass, field.all / 3); Assert.Zero(field.wood);
            Assert.Greater(wood.wood, wood.all / 8); Assert.Zero(wood.grass);
        }

        [Test] public void На_вытоптанном_и_на_голой_земле_травы_нет()
        {
            var worn = Count(255, 0, _ => 1f); var sand = Count(0, 0, _ => 0f);
            Assert.Zero(worn.grass + worn.wood); Assert.Zero(sand.grass + sand.wood);
        }

        [Test] public void Валежник_и_грибы_лежат_только_в_лесу_и_не_сплошняком()
        {
            var map = TestMap.Fresh(); var forest = new GroundCover(Field(0, 255)); var field = new GroundCover(Field(255, 0)); int found = 0, all = 0; var kinds = new int[ForestLitter.Kinds];
            for (int z = -60; z < 60; z++) for (int x = -60; x < 60; x++)
            {
                all++; Assert.Less(ForestLitter.At(x, z, field, map.Grid, _ => 0f).Kind, 0); Assert.Less(ForestLitter.At(x, z, forest, map.Grid, _ => 1f).Kind, 0);
                var m = ForestLitter.At(x, z, forest, map.Grid, _ => 0f);
                if (m.Kind < 0) continue;
                found++; kinds[m.Kind]++; Assert.IsFalse(map.Grid.NearWater(m.Place)); Assert.AreEqual(m.Place, ForestLitter.At(x, z, forest, map.Grid, _ => 0f).Place);
            }
            Assert.Greater(found, all / 12); Assert.Less(found, all * 2 / 3);
            foreach (int k in kinds) Assert.Greater(k, found / 30);
        }

        [Test] public void Лоскут_всегда_один_и_тот_же()
        {
            var map = TestMap.Fresh(); var cover = new GroundCover(Field(255, 0));
            for (int i = 0; i < 200; i++)
            {
                var a = MeadowPatch.At(i, -i, cover, map.Grid, _ => 0f); var b = MeadowPatch.At(i, -i, cover, map.Grid, _ => 0f);
                Assert.AreEqual((a.Kind, a.X, a.Height, a.Cos), (b.Kind, b.X, b.Height, b.Cos));
            }
        }

        [Test] public void На_дороге_трава_не_растёт()
        {
            var map = TestMap.Fresh(); var roads = new byte[GroundCover.RoadBytes];
            for (int i = 0; i < roads.Length; i++) roads[i] = 255;
            var bare = new GroundCover(Field(255, 0), roads);
            for (int i = -200; i < 200; i++) Assert.Less(MeadowPatch.At(i, i / 3, bare, map.Grid, _ => 0f).Kind, 0);
            Assert.AreEqual(-1, GroundCover.RoadBit(-641, 0)); Assert.AreEqual(0, GroundCover.RoadBit(-640, -480));
        }

        [Test] public void Чужая_сетка_не_ломает_игру() => Assert.IsFalse(new GroundCover(new byte[5]).Known);
    }
}
