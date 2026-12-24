using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Числа в сохранениях: не менять.</summary>
    public enum CaravanStage { Going = 0, Trading = 1, Returning = 2 }

    /// <summary>Торговец с телегой в дороге: из своего королевства в другое или к герою.</summary>
    public sealed class Caravan
    {
        public const float Pace = 2.1f, Unseen = 10f;
        /// <summary>Ближе этого к герою караван едет, а не проскакивает, м.</summary>
        public const float Sight = 130f;
        public const float Reach = 2.65f;

        public readonly int Id;
        public readonly Realm From;
        /// <summary>Куда. null — к герою.</summary>
        public readonly Realm To;
        public CaravanStage Stage;
        public readonly Dictionary<ItemId, int> Goods = new Dictionary<ItemId, int>();
        public int Coins;
        /// <summary>Конь каравана и телега за ним.</summary>
        public Vec2 Position, Wagon;
        public float Elevation, Yaw, WagonYaw, Speed, Rolled;
        /// <summary>Сколько ещё стоит, с.</summary>
        public float Wait;
        /// <summary>Подарок союзника.</summary>
        public bool Gift;
        internal Haul Way;
        internal float Deal;
        internal int Earned;
        public Snap Shown;

        public Caravan(int id, Realm from, Realm to) { Id = id; From = from; To = to; }

        public bool Trading => Stage == CaravanStage.Trading;
        /// <summary>Где стоит сам торговец, пока торгует.</summary>
        public Vec2 Trader => Wagon + Vec2.FromYaw(WagonYaw + 90f) * 1.75f + Vec2.FromYaw(WagonYaw) * 0.9f;
        public int Count(ItemId item) => Goods.TryGetValue(item, out int n) ? n : 0;
        internal void Put(ItemId item, int n) { n += Count(item); if (n > 0) Goods[item] = n; else Goods.Remove(item); }

        internal void Pull()
        {
            if (!Placed) return;
            Rolled += Trailer.Follow(ref Wagon, ref WagonYaw, Position, Yaw, Reach, 1.7f, 2.6f, null);
        }
        /// <summary>Известно ли, где он: гость узнаёт это чуть позже самого каравана.</summary>
        public bool Placed { get; private set; }
        internal void Settle(Vec2 at, float yaw) { Placed = true; Position = at; Yaw = yaw; Wagon = at - Vec2.FromYaw(yaw) * Reach; WagonYaw = yaw; }
    }

    /// <summary>У кого герой сейчас покупает: в городе королевства или у приезжего торговца.</summary>
    public readonly struct Venue
    {
        public readonly Realm Realm;
        public readonly Caravan Caravan;
        public Venue(Realm realm, Caravan caravan = null) { Realm = caravan != null ? caravan.From : realm; Caravan = caravan; }
        public bool Exists => Realm != null;
        public int Count(ItemId item) => Caravan != null ? Caravan.Count(item) : Realm.Count(item);
        public int Coins => Caravan != null ? Caravan.Coins : (int)Realm.Coins;
        internal void Put(ItemId item, int n) { if (Caravan != null) Caravan.Put(item, n); else Realm.Put(item, n); }
        internal void Pay(int n) { if (Caravan != null) Caravan.Coins = Math.Max(0, Caravan.Coins + n); else Realm.Coins = MathF.Max(0f, Realm.Coins + n); }
        /// <summary>Приезжий берёт чуть дороже: за дорогу.</summary>
        public int Ask(ItemId item) => Caravan != null ? (int)MathF.Ceiling(Realm.Ask(item) * 1.1f) : Realm.Ask(item);
        public int Bid(ItemId item) => Realm.Bid(item);
        public Vec2 Place => Caravan != null ? Caravan.Trader : Realm.Town.Square;
    }
}
