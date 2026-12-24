using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>Числа в сохранениях: не менять.</summary>
    public enum CartKind { Small = 1, Large = 2, People = 3 }

    public sealed class CartDef
    {
        public CartKind Kind;
        public string Name, Hint;
        public Cost Cost;
        /// <summary>Ячейки кузова и сколько он выдержит, кг.</summary>
        public int Slots, Room;
        /// <summary>Места для людей, кроме возницы.</summary>
        public int Seats;
        /// <summary>Кузов, м, и расстояние от его середины до коня в оглоблях.</summary>
        public float Width, Length, Reach;
        /// <summary>Скамьи от середины телеги: вправо, вперёд и высота сиденья.</summary>
        public (float X, float Z, float Y)[] Benches = Array.Empty<(float, float, float)>();

        public static readonly CartDef[] All =
        {
            new CartDef { Kind = CartKind.Small, Name = "Телега", Hint = "16 ячеек, до 400 кг", Slots = 16, Room = 400, Width = 1.7f, Length = 2.6f, Reach = 2.65f,
                Cost = Cost.Of(ItemId.Wood, 60, ItemId.Iron, 6, ItemId.Cloth, 2) },
            new CartDef { Kind = CartKind.Large, Name = "Большая телега", Hint = "32 ячейки, до 1000 кг", Slots = 32, Room = 1000, Width = 2f, Length = 3.8f, Reach = 3.2f,
                Cost = Cost.Of(ItemId.Wood, 120, ItemId.Iron, 18, ItemId.Cloth, 4) },
            new CartDef { Kind = CartKind.People, Name = "Повозка для людей", Hint = "6 мест и 6 ячеек для вещей", Slots = 6, Room = 150, Seats = 6, Width = 2f, Length = 3.9f, Reach = 3.25f,
                Cost = Cost.Of(ItemId.Wood, 100, ItemId.Iron, 12, ItemId.Cloth, 14),
                Benches = new[] { (-0.62f, 0.62f, 1.16f), (0.62f, 0.62f, 1.16f), (-0.62f, -0.24f, 1.16f), (0.62f, -0.24f, 1.16f), (-0.62f, -1.1f, 1.16f), (0.62f, -1.1f, 1.16f) } }
        };
        public static CartDef Get(CartKind kind) => All[(int)kind - 1];
        public static bool Exists(int kind) => kind >= 1 && kind <= All.Length;
    }

    /// <summary>Телега: где стоит, что везёт и кто её тянет.</summary>
    public sealed class Cart
    {
        /// <summary>Номера общие с постройками: запас в кузове узнаётся по ним же.</summary>
        public readonly int Id;
        public readonly CartDef Def;
        public readonly Inventory Cargo;
        public Vec2 Position;
        public float Elevation, Yaw;
        /// <summary>Конь в оглоблях. null — телега стоит сама.</summary>
        public Steed Horse { get; internal set; }
        internal void MirrorHorse(Steed h) => Horse = h;
        /// <summary>Сколько колёса проехали, м: по этому они крутятся.</summary>
        public float Rolled;

        public Cart(int id, CartDef def, Vec2 position, float elevation, float yaw)
        { Id = id; Def = def; Position = position; Elevation = elevation; Yaw = yaw; Cargo = new Inventory(def.Slots); }

        public Obb Footprint => new Obb(Position, Def.Width, Def.Length, Yaw);
        /// <summary>Вес груза, кг. Люди считаются отдельно.</summary>
        public float Weight
        {
            get
            {
                float kg = 0f;
                for (int i = 0; i < Cargo.SlotCount; i++) if (!Cargo[i].IsEmpty) kg += Items.Weight(Cargo[i].Item) * Cargo[i].Count;
                return kg;
            }
        }

        /// <summary>Сколько таких вещей ещё можно положить: и по весу, и по ячейкам.</summary>
        public int RoomFor(ItemId item) => Math.Min(Cargo.SpaceFor(item), (int)MathF.Floor((Def.Room - Weight) / Items.Weight(item) + 1e-3f));

        /// <summary>Кладёт сколько влезет и возвращает остаток.</summary>
        public int Load(ItemId item, int count)
        {
            int fits = Num.Clamp(RoomFor(item), 0, count);
            return count - fits + (fits > 0 ? Cargo.Add(item, fits) : 0);
        }

        /// <summary>Чего в кузове больше всего по весу: такой груз и виден снаружи. None — пусто.</summary>
        public ItemId Bulk
        {
            get
            {
                var best = ItemId.None;
                float most = 0f;
                for (int i = 0; i < Cargo.SlotCount; i++)
                {
                    if (Cargo[i].IsEmpty) continue;
                    float kg = Cargo.Count(Cargo[i].Item) * Items.Weight(Cargo[i].Item);
                    if (kg > most) { most = kg; best = Cargo[i].Item; }
                }
                return best;
            }
        }

        /// <summary>Место на скамье: где сидит человек и на какой высоте.</summary>
        public Vec2 Bench(int seat, out float height)
        {
            var b = Def.Benches[Num.Clamp(seat, 0, Def.Benches.Length - 1)];
            height = Elevation + b.Y;
            return Position + Vec2.FromYaw(Yaw) * b.Z + Vec2.FromYaw(Yaw + 90f) * b.X;
        }
    }

    /// <summary>Как телега едет за конём: на жёстких оглоблях, не складываясь и не цепляя стволы.</summary>
    public static class Trailer
    {
        /// <summary>Дальше стольких градусов от хвоста коня телега не отстаёт: иначе она сложилась бы.</summary>
        const float Fold = 72f;

        /// <summary>Новое место телеги, если конь теперь здесь. Возвращает, сколько проехали колёса.</summary>
        public static float Follow(ref Vec2 at, ref float yaw, Vec2 horse, float horseYaw, float reach, float width, float length, IReadOnlyList<Obstacle> near)
        {
            var was = at;
            var back = at - horse;
            float tail = horseYaw + 180f, course = back.Length > 0.05f ? back.Yaw : tail, off = Angles.Delta(tail, course);
            if (MathF.Abs(off) > Fold) course = tail + MathF.Sign(off) * Fold;
            if (near != null && near.Count > 0) course = Aside(horse, course, reach, width, length, near);
            at = horse + Vec2.FromYaw(course) * reach;
            yaw = Num.Repeat(course + 180f, 360f);
            return Vec2.Dot(at - was, Vec2.FromYaw(yaw));
        }

        /// <summary>Кузов отходит от ствола или камня вбок, поворачиваясь вокруг коня.</summary>
        static float Aside(Vec2 horse, float course, float reach, float width, float length, IReadOnlyList<Obstacle> near)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                var along = Vec2.FromYaw(course);
                var side = Vec2.FromYaw(course + 90f);
                float push = 0f;
                foreach (var o in near)
                {
                    var d = o.Position - horse;
                    float a = Vec2.Dot(d, along), b = Vec2.Dot(d, side), need = o.Radius + width * 0.5f;
                    if (a < reach - length * 0.5f - o.Radius || a > reach + length * 0.5f + o.Radius || MathF.Abs(b) >= need) continue;
                    float shift = (b >= 0f ? -1f : 1f) * (need - MathF.Abs(b));
                    float turn = MathF.Atan2(shift, MathF.Max(1f, a)) * Angles.Rad2Deg;
                    if (MathF.Abs(turn) > MathF.Abs(push)) push = turn;
                }
                if (push == 0f) break;
                course += Num.Clamp(push, -14f, 14f);
            }
            return course;
        }
    }

    /// <summary>Телеги поселения: сделать, запрячь, нагрузить, рассадить людей.</summary>
    public sealed class Carts
    {
        public const int Most = 8;
        /// <summary>Подъехать конём, чтобы запрячь, и подойти самому, чтобы достать до груза, м.</summary>
        public const float HitchReach = 5.5f, HandReach = 1.7f;
        /// <summary>Отсюда купленное грузят в телегу и из неё же продают, м.</summary>
        public const float MarketReach = 40f;

        readonly GameSession _s;
        readonly List<Obstacle> _near = new List<Obstacle>();
        readonly List<VhmpRecord> _trees = new List<VhmpRecord>();
        readonly List<Obstacle> _by = new List<Obstacle>();
        Vec2 _looked = new Vec2(float.MaxValue, 0f);
        public readonly List<Cart> All = new List<Cart>();
        public event Action<Cart> Added, Removed;

        public Carts(GameSession s) { _s = s; }

        public Cart Get(int id) { foreach (var c in All) if (c.Id == id) return c; return null; }
        public Cart Of(Steed h) { foreach (var c in All) if (c.Horse == h) return c; return null; }

        internal void Admit(Cart c) { All.Add(c); Added?.Invoke(c); }
        internal void Forget(Cart c) { if (All.Remove(c)) Removed?.Invoke(c); }

        // ---------------------------------------------------------------- мастерская

        /// <summary>Где встанет новая телега: перед навесом каретного двора.</summary>
        public static Vec2 Spot(Building yard) => yard.Position + Vec2.FromYaw(yard.Yaw) * (yard.Def.Depth * 0.5f + 2.6f);

        public string MakeProblem(CartDef def, Building yard, ResourcePool pool)
        {
            if (yard == null || !yard.IsAlive || yard.Def.Type != BuildingType.CartYard) return "Нужен каретный двор";
            if (All.Count >= Most) return "Телег достаточно: разбери старую";
            foreach (var c in All) if (Vec2.Distance(c.Position, Spot(yard)) < 3.2f) return "Место перед двором занято: отгони телегу";
            return pool.Has(def.Cost) ? null : "Не хватает: " + pool.Missing(def.Cost);
        }

        public bool Make(CartDef def, Building yard, out string problem)
        {
            problem = MakeProblem(def, yard, _s.Owner == null ? _s.Resources() : _s.UpgradeResources(false));
            if (problem != null) return false;
            if (_s.Owner != null) { _s.Owner.MakeCart(def.Kind, yard); return true; }
            return MakeFor(def, yard, _s.Resources(), out problem);
        }

        internal bool MakeFor(CartDef def, Building yard, ResourcePool pool, out string problem)
        {
            problem = MakeProblem(def, yard, pool);
            if (problem != null || !pool.Spend(def.Cost)) return false;
            var at = Spot(yard);
            Admit(new Cart(_s.TakeId(), def, at, _s.Grid.Elevation(at), Num.Repeat(yard.Yaw + 90f, 360f)));
            _s.Tell(def.Name + " готова. Подъезжай конём и запрягай");
            return true;
        }

        /// <summary>Разобрать: груз остаётся на земле, половина материалов возвращается.</summary>
        public bool Scrap(Cart c, out string problem)
        {
            problem = Aboard(c) > 0 ? "Сначала высади людей" : null;
            if (problem != null) return false;
            if (_s.Owner != null) { _s.Owner.ScrapCart(c); return true; }
            foreach (var x in c.Cargo.Snapshot()) if (!x.IsEmpty) _s.Drop(x, c.Position, c.Elevation);
            foreach (var x in c.Def.Cost.Scaled(0.5f, false).Parts) _s.Gain(x);
            c.Horse = null;
            Forget(c);
            return true;
        }

        // ---------------------------------------------------------------- упряжь

        /// <summary>Сколько этот конь тянет свободно, кг: телега, груз и люди вместе.</summary>
        public static float Strength(Steed h)
        {
            switch (h.Coat) { case 0: return 850f; case 1: return 1000f; case 2: return 950f; case 3: return 800f; case 4: return 700f; default: return 900f; }
        }

        /// <summary>Доля сил коня: больше единицы — тяжело, идёт шагом.</summary>
        public float Strain(Cart c, Steed h) => (c.Weight + Aboard(c) * 60f) / Strength(h);

        /// <summary>Быстрее этого с телегой не поедешь, м/с.</summary>
        public float Pace(Steed h)
        {
            var c = Of(h);
            if (c == null) return float.MaxValue;
            float k = Strain(c, h);
            return k > 1f ? 1.3f : Num.Lerp(6.6f, 3.4f, k);
        }

        /// <summary>Телега, которую конь сейчас может взять.</summary>
        public Cart Free(Steed h)
        {
            if (Of(h) != null) return null;
            Cart best = null;
            float near = HitchReach;
            foreach (var c in All)
            {
                float d = c.Footprint.Distance(h.Position);
                if (c.Horse != null || d >= near) continue;
                near = d;
                best = c;
            }
            return best;
        }

        public bool Hitch(Steed h, Cart c)
        {
            if (c == null || c.Horse != null || Of(h) != null || h.Wild || c.Footprint.Distance(h.Position) > HitchReach + 1.5f) return false;
            c.Horse = h;
            _s.Owner?.Hitched(h, c, true);
            return true;
        }

        public void Unhitch(Steed h)
        {
            var c = Of(h);
            if (c == null) return;
            c.Horse = null;
            _s.Owner?.Hitched(h, c, false);
        }

        internal void Tick(float dt)
        {
            foreach (var c in All)
            {
                if (c.Horse == null) continue;
                Around(c);
                c.Rolled += Trailer.Follow(ref c.Position, ref c.Yaw, c.Horse.Position, c.Horse.Yaw, c.Def.Reach, c.Def.Width, c.Def.Length, _by);
                if (_s.Grid != null) c.Elevation = _s.Grid.Elevation(c.Position);
            }
            foreach (var v in _s.Folk.People)
            {
                if (v.Stage != VillagerStage.Riding) continue;
                if (v.Cart == null || !All.Contains(v.Cart)) { v.Cart = null; if (_s.Owner == null) v.Stage = VillagerStage.Travelling; continue; }
                v.Position = v.Cart.Bench(v.Seat, out float height);
                v.Elevation = height;
                v.Yaw = Num.Repeat(v.Cart.Yaw + (v.Seat % 2 == 0 ? 90f : -90f), 360f);
            }
        }

        /// <summary>Стволы и камни рядом с телегой. Один список на всех: пересобирается, когда уехали.</summary>
        void Around(Cart c)
        {
            _by.Clear();
            if (_s.Folk.Map == null) return;
            if (Vec2.Distance(_looked, c.Position) > 3f) { _looked = c.Position; Trail.Gather(_s.Folk.Map, c.Position, 9f, _trees, _near); }
            foreach (var o in _near) if (Vec2.SqrDistance(o.Position, c.Position) < 25f && o.Radius < 1.6f) _by.Add(o);
            // Стена и дом — ближайшая к кузову точка: от неё телега и отходит.
            foreach (var b in _s.Buildings)
            {
                if (!b.IsAlive || !b.Def.Blocks || b.Host != null || Vec2.SqrDistance(b.Position, c.Position) > 100f || b.Def.Type == BuildingType.Gate && b.DoorOpen) continue;
                Near(b.Footprint, c);
            }
            var town = _s.Folk.Map.TownAt(c.Position, 4f);
            if (town == null) return;
            foreach (var piece in town.Pieces)
                if (piece.Solid.Length > 0 && Vec2.SqrDistance(piece.At, c.Position) < 400f)
                    foreach (var box in piece.Solid) Near(box, c);
        }

        void Near(in Obb box, Cart c)
        {
            if (box.Distance(c.Position) < 3.2f) _by.Add(new Obstacle(box.Closest(c.Position), 0.05f, PlacementError.Building));
        }

        // ---------------------------------------------------------------- люди

        public int Aboard(Cart c) { int n = 0; foreach (var v in _s.Folk.People) if (v.Stage == VillagerStage.Riding && v.Cart == c) n++; return n; }

        /// <summary>Свободная скамья. −1 — мест нет.</summary>
        public int FreeBench(Cart c)
        {
            for (int i = 0; i < c.Def.Seats; i++)
            {
                bool taken = false;
                foreach (var v in _s.Folk.People) if (v.Cart == c && v.Seat == i) taken = true;
                if (!taken) return i;
            }
            return -1;
        }

        public string BoardProblem(Villager v, Cart c)
        {
            if (!v.Settled || v.Wounded) return "Сейчас он не поедет";
            if (v.Soldier || v.Training) return "Бойцы не переселяются";
            if (_s.Cycle.Phase != DayPhase.Day) return "Ночью люди не поедут";
            if (Vec2.Distance(v.Position, c.Position) > 90f) return "Слишком далеко: подгони повозку ближе";
            return FreeBench(c) < 0 ? "Мест нет" : null;
        }

        /// <summary>Позвать жителя в повозку: он дойдёт до неё сам.</summary>
        public bool Board(Villager v, Cart c, out string problem)
        {
            problem = BoardProblem(v, c);
            if (problem != null) return false;
            if (_s.Owner != null) { _s.Owner.Board(v, c); return true; }
            v.Brain.Take(new BoardCart(_s, v, c));
            return true;
        }

        internal bool Sit(Villager v, Cart c)
        {
            int bench = FreeBench(c);
            if (bench < 0) return false;
            if (!v.Carried.IsEmpty) { _s.Drop(v.Carried, v.Position, v.Elevation); v.Carried = default; }
            v.Stage = VillagerStage.Riding;
            v.Cart = c;
            v.Seat = bench;
            return true;
        }

        /// <summary>Высадить всех. Дома они идут к сердцу, в чужом городе остаются жить там.</summary>
        public bool Alight(Cart c, out string problem)
        {
            problem = null;
            if (Aboard(c) == 0) { problem = "В повозке никого"; return false; }
            var realm = _s.Realms.At(c.Position, 90f);
            bool home = _s.Heart != null && Vec2.Distance(c.Position, _s.Heart.Position) < 90f;
            if (realm == null && !home) { problem = "Высади людей дома или в другом королевстве"; return false; }
            if (_s.Owner != null) { _s.Owner.Alight(c); return true; }
            int n = 0;
            foreach (var v in _s.Folk.People)
            {
                if (v.Stage != VillagerStage.Riding || v.Cart != c) continue;
                var at = Errand.Edge(c.Footprint, c.Position + Vec2.FromYaw(c.Yaw + 180f) * 6f + Vec2.FromYaw(c.Yaw + 90f) * ((n % 3 - 1) * 0.8f), 0.7f + n / 3 * 0.7f);
                n++;
                v.Cart = null;
                v.Seat = 0;
                v.Position = at;
                v.Elevation = _s.Grid.Elevation(at);
                v.Moved = true;
                v.Stage = realm != null && !home ? VillagerStage.Gone : VillagerStage.Travelling;
                v.Brain.Reconsider();
            }
            if (realm != null && !home) _s.Realms.Welcome(realm, n);
            else _s.Tell(n == 1 ? "Житель идёт к поселению" : $"Жителей идёт к поселению: {n}");
            return true;
        }
    }
}
