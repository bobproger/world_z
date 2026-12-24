namespace Kotd.Core
{
    public sealed partial class GameSession
    {
        /// <summary>Указание у кнопки раннего заката. Это запасы на текущий момент, не обещание урожая к утру.</summary>
        public string CallNightNotice(out bool shortage)
        {
            shortage = false;
            if (Heart == null || !Heart.IsAlive) return "Сначала поставь сердце.";
            if (Owner != null) return "Начать ночь может хозяин мира.";
            if (!CanCallNight) return Cycle.Phase == DayPhase.Day ? "До заката уже недолго." : "Сейчас не дневное время.";
            if (Config.Endless) return "Проба: припасы бесконечны.";
            int people = Folk.Settled;
            if (people == 0) return "Жителей пока нет. Часть дневного времени будет пропущена.";
            int food = MorningStock(ItemId.Food), water = MorningStock(ItemId.Water);
            // Morning даёт по одной порции каждому уже поселившемуся жителю.
            shortage = food < people || water < people;
            return $"Сейчас: еда {food}, вода {water}. Нужно по {people}.\n" +
                (shortage ? "Запас пока мал. Дневная работа сократится." : "Дневная работа сократится.");
        }

        // Считать те же доступные запасы, что Settlement.Consume: сумка, куча у Сердца и общие хранилища.
        // Resources() включает также особую казну, а Food в костре не доступна до ручного извлечения.
        int MorningStock(ItemId item)
        {
            int n = Bag.Count(item) + Loose(item);
            foreach (var b in Buildings)
                if (b.IsAlive && b.Storage != null && !ResearchDef.ReservedStorage(b.Def.Type))
                    n += b.Storage.Count(item);
            return n;
        }
    }
}
