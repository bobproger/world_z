using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>Дом в деревне даёт герою передышку, но не вечное убежище: ночь длится до последнего мертвеца и обязана закончиться.</summary>
    public class ShelterTests
    {
        static float Siege(GameSession s, Enemy e, MapData map, SettlementBuilding house)
        {
            float time = 0f;
            while (time < 90f && s.ShelterDoor(map.Village) is { } door)
            {
                time += 0.05f;
                var intent = e.Brain.Tick(0.05f, new ZombieSenses { Self = e.Position, Hero = s.Hero.Position, Yaw = e.Yaw, HeroAlive = true, PathComplete = false, Barrier = door });
                if (intent.Contact) s.ResolveEnemyContact(e);
            }
            return time;
        }

        [Test]
        public void ClosedDoorHoldsForAWhileThenFalls()
        {
            var map = TestMap.Shared;
            var s = Game.New();
            var house = map.Village.Find(h => Interactor.HasDoor(h.Model));
            Assert.IsNull(s.ShelterDoor(map.Village), "герой снаружи: дверь никому не мешает");
            s.Hero.Position = house.Position;
            var door = s.ShelterDoor(map.Village);
            Assert.IsNotNull(door);
            Assert.AreSame(door, s.ShelterDoor(map.Village), "прочность двери копится, а не начинается заново");
            Assert.IsTrue(door.Footprint.Raycast(house.Door + house.Outward * 3f, house.Position, out _), "дверь стоит между домом и улицей");

            Game.ToNight(s);
            var e = Game.SpawnFirst(s);
            e.Position = house.Door + house.Outward * 0.6f;
            e.Yaw = (house.Outward * -1f).Yaw;
            float first = Siege(s, e, map, house);
            Assert.That(first, Is.InRange(6f, 40f), "один мертвец ломает дверь за секунды, но не сразу");
            Assert.IsTrue(s.Opened.Contains(house.Id), "выбитая дверь распахнута и так сохранится");
            Assert.IsEmpty(s.Buildings, "дверь деревни не становится постройкой игрока");
            Assert.AreEqual(1, map.Village.FindAll(h => s.Opened.Contains(h.Id)).Count);

            s.Opened.Remove(house.Id);
            Assert.That(Siege(s, e, map, house), Is.LessThan(first), "выбитая однажды держится меньше");
        }

        [Test]
        public void OpenDoorAndRuinsDoNotShelter()
        {
            var map = TestMap.Shared;
            var s = Game.New();
            foreach (var h in map.Village)
            {
                s.Hero.Position = h.Position;
                if (!Interactor.HasDoor(h.Model)) { Assert.IsNull(s.ShelterDoor(map.Village), h.Id + ": у руин нет двери"); continue; }
                Assert.IsNotNull(s.ShelterDoor(map.Village), h.Id);
                s.Opened.Add(h.Id);
                Assert.IsNull(s.ShelterDoor(map.Village), h.Id + ": в открытую дверь входят");
            }
        }
    }
}
