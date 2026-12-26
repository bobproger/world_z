using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Общий мир, разложенный на записи по номерам. Хозяин несколько раз в секунду сверяет их с тем, что уже отправил, и шлёт только изменения,
    /// поэтому любое действие доходит до гостей само, кто бы его ни совершил. Гость применяет запись целиком: повтор ничего не портит.
    /// </summary>
    public sealed class WorldSections
    {
        abstract class Section
        {
            public abstract void Reset();
            public abstract bool Scan(GameSession s, WireWriter w);
            public abstract void Full(WireWriter w);
            public abstract void Read(GameSession s, WireReader r, bool all);
        }

        abstract class Section<K, V> : Section
        {
            readonly Dictionary<K, byte[]> _sent = new Dictionary<K, byte[]>();
            readonly HashSet<K> _seen = new HashSet<K>();
            readonly List<K> _gone = new List<K>();
            readonly WireWriter _entry = new WireWriter(), _body = new WireWriter();

            protected abstract IEnumerable<V> All(GameSession s);
            protected abstract K Key(V v);
            protected abstract void PutKey(WireWriter w, K key);
            protected abstract K TakeKey(WireReader r);
            protected abstract void Put(WireWriter w, V v);
            protected abstract void Take(GameSession s, K key, WireReader r);
            protected abstract void Drop(GameSession s, K key);

            public override void Reset() => _sent.Clear();

            public override bool Scan(GameSession s, WireWriter w)
            {
                _seen.Clear();
                _body.Clear();
                int n = 0;
                foreach (var v in All(s))
                {
                    var key = Key(v);
                    _seen.Add(key);
                    _entry.Clear();
                    Put(_entry, v);
                    if (_sent.TryGetValue(key, out var was) && _entry.Same(was)) continue;
                    PutKey(_body, key);
                    _body.Bytes(_sent[key] = _entry.ToArray());
                    n++;
                }
                _gone.Clear();
                foreach (var key in _sent.Keys) if (!_seen.Contains(key)) _gone.Add(key);
                w.UInt((uint)n);
                w.Append(_body);
                w.UInt((uint)_gone.Count);
                foreach (var key in _gone) { _sent.Remove(key); PutKey(w, key); }
                return n + _gone.Count > 0;
            }

            public override void Full(WireWriter w)
            {
                w.UInt((uint)_sent.Count);
                foreach (var kv in _sent) { PutKey(w, kv.Key); w.Bytes(kv.Value); }
                w.UInt(0);
            }

            public override void Read(GameSession s, WireReader r, bool all)
            {
                _seen.Clear();
                for (int n = r.Count(200000); n > 0; n--) { var key = TakeKey(r); _seen.Add(key); Take(s, key, r.Part()); }
                for (int n = r.Count(200000); n > 0; n--) Drop(s, TakeKey(r));
                if (!all) return;
                _gone.Clear();
                foreach (var v in All(s)) if (!_seen.Contains(Key(v))) _gone.Add(Key(v));
                foreach (var key in _gone) Drop(s, key);
            }
        }

        abstract class ById<V> : Section<int, V>
        {
            protected override void PutKey(WireWriter w, int key) => w.UInt((uint)key);
            protected override int TakeKey(WireReader r) => (int)r.UInt();
        }

        abstract class ByName<V> : Section<string, V>
        {
            protected override void PutKey(WireWriter w, string key) => w.Text(key);
            protected override string TakeKey(WireReader r) => r.Text();
        }

        static Building Find(GameSession s, int id) { foreach (var b in s.Buildings) if (b.Id == id) return b; return null; }

        static BuildingDef ReadDef(WireReader r)
        {
            var type = (BuildingType)r.Byte();
            return BuildingDef.Exists(type) ? BuildingDef.Get(type) : throw new FormatException("Неизвестная постройка " + (int)type);
        }

        sealed class BuildingSection : ById<Building>
        {
            protected override IEnumerable<Building> All(GameSession s) => s.Buildings;
            protected override int Key(Building b) => b.Id;
            protected override void Put(WireWriter w, Building b)
            {
                w.Byte((int)b.Def.Type);
                w.Place(b.Position);
                w.Cm(b.Elevation);
                w.Angle(b.Yaw);
                w.Cm(b.Health);
                w.Byte(b.Level);w.UInt((uint)b.WardDay);
                w.Byte((b.DoorOpen ? 1 : 0) | (b.DoorBack ? 2 : 0) | (b.Storage != null ? 4 : 0));
                if (b.Storage != null) w.Stacks(b.Storage.Snapshot());
                if (b.Def.Type == BuildingType.Camp) w.Byte((int)b.Order);
                if (b.Def.Type == BuildingType.Campfire) { w.Byte((int)MathF.Ceiling(MathF.Max(0f, b.Burn) / 5f)); w.Byte((int)(Num.Clamp01(b.WorkProgress) * 10f)); }
                if (b.Def.Type == BuildingType.Farm) w.Byte((int)(Garden.Grown(b) * 20f));
            }

            protected override void Take(GameSession s, int id, WireReader r)
            {
                var def = ReadDef(r);
                var at = r.Place();
                float y = r.Cm(), yaw = r.Angle(), health = r.Cm();
                int level = r.Byte();int wardDay=(int)r.UInt();
                if (level < 1 || level > def.MaxLevel) throw new FormatException("Некорректный уровень постройки");
                int door = r.Byte();
                var items = (door & 4) != 0 ? r.Stacks() : null;
                var order = def.Type == BuildingType.Camp ? (CampOrder)Num.Clamp(r.Byte(), 0, 2) : CampOrder.Guard;
                float burn = 0f, cooked = 0f;
                if (def.Type == BuildingType.Campfire) { burn = r.Byte() * 5f; cooked = r.Byte() * 0.1f; }
                float grown = def.Type == BuildingType.Farm ? r.Byte() / 20f : 0f;
                bool open = (door & 1) != 0, back = (door & 2) != 0;
                var b = Find(s, id);
                bool fresh = b == null;
                if (fresh) b = new Building(id, def, at, y, yaw, level);
                b.Order = order;
                if (def.Type == BuildingType.Campfire) { b.Burn = burn; b.WorkProgress = cooked; }
                if (def.Type == BuildingType.Farm) b.WorkProgress = Num.Clamp01(grown);
                bool levelChanged = b.Level != level;
                if (!fresh && (Vec2.SqrDistance(b.Position, at) > 1e-4f || MathF.Abs(Angles.Delta(b.Yaw, yaw)) > 0.5f)) s.Shift(b, at, y, yaw);
                if (levelChanged) s.MirrorLevel(b, level);
                b.WardDay=wardDay;float was = b.Health;
                b.Health = Num.Clamp(health, 0.01f, b.MaxHealth);
                if (items != null && b.Storage != null) b.Storage.Restore(items);
                if (fresh) { b.DoorOpen = open; b.DoorBack = back; s.RestoreBuilding(b); return; }
                if (b.DoorOpen != open) { b.DoorOpen = open; b.DoorBack = back; s.MirrorDoors(); }
                if (levelChanged || MathF.Abs(was - b.Health) > 0.5f) s.MirrorHurt(b);
            }

            protected override void Drop(GameSession s, int id) { var b = Find(s, id); if (b != null) s.MirrorRemove(b); }
        }

        sealed class PlanSection : ById<Plan>
        {
            protected override IEnumerable<Plan> All(GameSession s) => s.Folk.Plans;
            protected override int Key(Plan p) => p.Site.Id;
            protected override void Put(WireWriter w, Plan p)
            {
                w.Byte((int)p.Site.Def.Type);
                w.Place(p.Site.Position);
                w.Cm(p.Site.Elevation);
                w.Angle(p.Site.Yaw);
                w.Bool(p.Paid);
                w.Byte((int)(Num.Clamp01(p.Progress) * 100f));
            }

            protected override void Take(GameSession s, int id, WireReader r)
            {
                var def = ReadDef(r);
                var at = r.Place();
                float y = r.Cm(), yaw = r.Angle();
                Plan plan = null;
                foreach (var p in s.Folk.Plans) if (p.Site.Id == id) plan = p;
                if (plan == null) s.RestorePlan(plan = new Plan(new Building(id, def, at, y, yaw)));
                plan.Paid = r.Bool();
                plan.Progress = r.Byte() * 0.01f;
            }

            protected override void Drop(GameSession s, int id) { foreach (var p in s.Folk.Plans) if (p.Site.Id == id) { s.Folk.RemovePlan(p); return; } }
        }

        sealed class PileSection : ById<Pile>
        {
            protected override IEnumerable<Pile> All(GameSession s) => s.Piles;
            protected override int Key(Pile p) => p.Id;
            protected override void Put(WireWriter w, Pile p) { w.Place(p.Position); w.Cm(p.Elevation); w.Stacks(p.Items); }
            protected override void Take(GameSession s, int id, WireReader r)
            {
                var at = r.Place();
                float y = r.Cm();
                var items = r.Stacks();
                Pile pile = null;
                foreach (var p in s.Piles) if (p.Id == id) pile = p;
                bool fresh = pile == null;
                if (fresh) pile = new Pile(id, at, y); else pile.Items.Clear();
                foreach (var i in items) if (!i.IsEmpty) pile.Add(i);
                if (fresh) s.MirrorPile(pile, true);
            }
            protected override void Drop(GameSession s, int id) { foreach (var p in s.Piles) if (p.Id == id) { s.MirrorPile(p, false); return; } }
        }

        sealed class HarvestSection : Section<ulong, (EntityId id, HarvestState state, float damage, float age, float yaw)>
        {
            protected override IEnumerable<(EntityId id, HarvestState state, float damage, float age, float yaw)> All(GameSession s) { Seen = s.Harvest; return s.Harvest.Entries(); }
            protected override ulong Key((EntityId id, HarvestState state, float damage, float age, float yaw) e) => e.id.Key;
            protected override void PutKey(WireWriter w, ulong key) => w.UInt(key);
            protected override ulong TakeKey(WireReader r) => r.UInt();
            protected override void Put(WireWriter w, (EntityId id, HarvestState state, float damage, float age, float yaw) e) { _size = Seen == null ? 1f : Seen.SizeOf(e.id); w.Byte((int)e.state); w.Cm(e.damage); w.Angle(e.yaw); w.Byte((int)MathF.Round(_size * 100f)); }
            float _size;
            HarvestLedger Seen;
            protected override void Take(GameSession s, ulong key, WireReader r)
            {
                var id = new EntityId((byte)(key >> 32), (uint)key);
                var state = (HarvestState)Num.Clamp(r.Byte(), 0, 3);
                float damage = r.Cm(), yaw = r.Angle(), size = Num.Clamp(r.Byte() * 0.01f, 0.05f, 1f);
                var (was, had, _) = s.Harvest.Raw(id);
                // Свой удар виден раньше, чем о нём узнал хозяин: назад дерево не срастается, вырасти может только новое.
                if (s.Harvest.HasChanges(id))
                    switch (was)
                    {
                        case HarvestState.Intact: if (state == HarvestState.Growing || state == was && damage <= s.Harvest.DamageOf(id)) return; break;
                        case HarvestState.Felled: if (state != HarvestState.Removed && (state != was || damage <= s.Harvest.DamageOf(id))) return; break;
                        case HarvestState.Removed: if (state != HarvestState.Growing) return; break;
                        default: if (state == was && size <= had && damage <= s.Harvest.DamageOf(id)) return; break;
                    }
                s.Harvest.Restore(id, state, damage, 0f, yaw, size);
                if (was == HarvestState.Growing ? state != HarvestState.Felled : state == HarvestState.Growing) s.OnTreeGrown(id);
                else if (state != was) s.MirrorHarvest(id, state);
            }
            protected override void Drop(GameSession s, ulong key) { }
        }

        sealed class LootSection : ByName<KeyValuePair<string, List<ItemStack>>>
        {
            protected override IEnumerable<KeyValuePair<string, List<ItemStack>>> All(GameSession s) => s.Loot.Entries;
            protected override string Key(KeyValuePair<string, List<ItemStack>> e) => e.Key;
            protected override void Put(WireWriter w, KeyValuePair<string, List<ItemStack>> e) => w.Stacks(e.Value);
            protected override void Take(GameSession s, string id, WireReader r)
            {
                var left = r.Stacks();
                bool same = s.Loot.IsOpened(id) && s.Loot.Left(id).Count == left.Count;
                s.Loot.Restore(id, left);
                if (!same) s.OnPropChanged(id);
            }
            protected override void Drop(GameSession s, string id) { }
        }

        sealed class OpenSection : ByName<string>
        {
            protected override IEnumerable<string> All(GameSession s) => s.Opened;
            protected override string Key(string id) => id;
            protected override void Put(WireWriter w, string id) { }
            protected override void Take(GameSession s, string id, WireReader r) => s.Opened.Add(id);
            protected override void Drop(GameSession s, string id) => s.Opened.Remove(id);
        }

        sealed class FolkSection : ById<Villager>
        {
            protected override IEnumerable<Villager> All(GameSession s) { foreach (var v in s.Folk.People) if (v.Stage != VillagerStage.Hidden) yield return v; }
            protected override int Key(Villager v) => v.Def.Id;
            protected override void Put(WireWriter w, Villager v)
            {
                w.Byte((int)v.Stage);
                w.Byte((int)v.Job);
                w.Int((int)MathF.Ceiling(v.Health));
                w.Stack(v.Carried);
                w.Bool(v.Hungry);
                w.UInt((uint)(v.Inside?.Id ?? 0));
                w.UInt((uint)(v.Camp?.Id ?? 0));
                w.Byte((int)v.Trade);
                w.Byte((int)(v.Drill * 100f));
                w.UInt((uint)(v.Perch?.Id ?? 0));
                w.UInt((uint)(v.Cart?.Id ?? 0));
                w.Byte(v.Seat);
                w.Text(v.Status);
            }
            protected override void Take(GameSession s, int id, WireReader r)
            {
                var v = s.Folk.Admit(id) ?? throw new FormatException("Неизвестный житель " + id);
                v.Stage = (VillagerStage)Num.Clamp(r.Byte(), 1, 4);
                v.Job = (Job)Num.Clamp(r.Byte(), 0, Jobs.Last);
                float was = v.Health;
                v.Health = Num.Clamp(r.Int(), 0f, v.MaxHealth);
                v.Carried = r.Stack();
                v.Hungry = r.Bool();
                int hut = (int)r.UInt();
                v.Inside = hut > 0 ? Find(s, hut) : null;
                int camp = (int)r.UInt();
                v.Camp = camp > 0 ? Find(s, camp) : null;
                v.Trade = (Job)Num.Clamp(r.Byte(), 0, Jobs.Last);
                v.Drill = Num.Clamp01(r.Byte() * 0.01f);
                int perch = (int)r.UInt();
                v.Perch = perch > 0 ? Find(s, perch) : null;
                v.Cart = s.Carts.Get((int)r.UInt());
                v.Seat = r.Byte();
                v.Brain.Mirror(r.Text());
                if (v.Health < was - 1.5f) s.Folk.MirrorHurt(v);
            }
            protected override void Drop(GameSession s, int id) { }
        }

        /// <summary>Телеги. Едущую каждый телефон ведёт сам за её конём, поэтому место пересылается только у стоящей.</summary>
        sealed class CartSection : ById<Cart>
        {
            protected override IEnumerable<Cart> All(GameSession s) => s.Carts.All;
            protected override int Key(Cart c) => c.Id;
            protected override void Put(WireWriter w, Cart c)
            {
                w.Byte((int)c.Def.Kind);
                w.Byte(c.Horse != null ? c.Horse.Index + 1 : 0);
                if (c.Horse == null) { w.Place(c.Position); w.Cm(c.Elevation); w.Angle(c.Yaw); }
                w.Stacks(c.Cargo.Snapshot());
            }
            protected override void Take(GameSession s, int id, WireReader r)
            {
                int kind = r.Byte(), horse = r.Byte();
                if (!CartDef.Exists(kind)) throw new FormatException("Неизвестная телега " + kind);
                var h = horse > 0 && horse <= s.Stud.All.Count ? s.Stud.All[horse - 1] : null;
                var c = s.Carts.Get(id);
                bool fresh = c == null;
                if (fresh) c = new Cart(id, CartDef.Get((CartKind)kind), h != null ? h.Position - Vec2.FromYaw(h.Yaw) * 3f : default, h?.Elevation ?? 0f, h?.Yaw ?? 0f);
                c.MirrorHorse(h);
                if (h == null) { c.Position = r.Place(); c.Elevation = r.Cm(); c.Yaw = r.Angle(); }
                c.Cargo.Restore(r.Stacks());
                if (fresh) s.Carts.Admit(c);
            }
            protected override void Drop(GameSession s, int id) { var c = s.Carts.Get(id); if (c != null) s.Carts.Forget(c); }
        }

        /// <summary>Соседние королевства: казна, отношение и склад.</summary>
        sealed class RealmSection : ById<Realm>
        {
            protected override IEnumerable<Realm> All(GameSession s) => s.Realms.All;
            protected override int Key(Realm r) => r.Index;
            protected override void Put(WireWriter w, Realm r)
            {
                w.UInt((uint)r.Coins);
                w.Byte((int)r.Standing);
                w.Byte((int)r.Settlers);
                int n = 0;
                foreach (var kv in r.Stock) n++;
                w.UInt((uint)n);
                foreach (var kv in r.Stock) { w.UInt((uint)kv.Key); w.UInt((uint)kv.Value); }
            }
            protected override void Take(GameSession s, int id, WireReader r)
            {
                var realm = s.Realms.Get(id) ?? throw new FormatException("Неизвестное королевство " + id);
                realm.Coins = r.UInt();
                realm.Standing = r.Byte();
                realm.Settlers = r.Byte();
                for (int n = r.Count(200); n > 0; n--) { var item = (ItemId)(int)r.UInt(); int count = (int)r.UInt(); if (Items.IsKnown(item)) realm.Restore(item, count); }
            }
            protected override void Drop(GameSession s, int id) { }
        }

        /// <summary>Караваны: что везут и чем заняты. Где они едут, приходит вместе с лошадьми.</summary>
        sealed class CaravanSection : ById<Caravan>
        {
            protected override IEnumerable<Caravan> All(GameSession s) => s.Realms.Caravans;
            protected override int Key(Caravan c) => c.Id;
            protected override void Put(WireWriter w, Caravan c)
            {
                w.Byte(c.From.Index);
                w.Byte(c.To != null ? c.To.Index + 1 : 0);
                w.Byte((int)c.Stage);
                w.UInt((uint)c.Coins);
                w.UInt((uint)c.Goods.Count);
                foreach (var kv in c.Goods) { w.UInt((uint)kv.Key); w.UInt((uint)kv.Value); }
            }
            protected override void Take(GameSession s, int id, WireReader r)
            {
                var from = s.Realms.Get(r.Byte()) ?? throw new FormatException("Неизвестное королевство");
                int to = r.Byte();
                var stage = (CaravanStage)Num.Clamp(r.Byte(), 0, 2);
                var c = s.Realms.Find(id);
                if (c == null) s.Realms.Restore(c = new Caravan(id, from, to > 0 ? s.Realms.Get(to - 1) : null));
                c.Coins = (int)r.UInt();
                c.Goods.Clear();
                for (int n = r.Count(200); n > 0; n--) { var item = (ItemId)(int)r.UInt(); int count = (int)r.UInt(); if (Items.IsKnown(item)) c.Put(item, count); }
                s.Realms.MirrorStage(c, stage);
            }
            protected override void Drop(GameSession s, int id) { var c = s.Realms.Find(id); if (c != null) s.Realms.Lose(c); }
        }

        /// <summary>Книга казны и новости торговли: одна запись.</summary>
        sealed class BookSection : ById<GameSession>
        {
            protected override IEnumerable<GameSession> All(GameSession s) { yield return s; }
            protected override int Key(GameSession s) => 1;
            protected override void Put(WireWriter w, GameSession s)
            {
                w.UInt((uint)s.Book.Entries.Count);
                foreach (var e in s.Book.Entries) { w.UInt((uint)e.Day); w.Int(e.Amount); w.Text(e.Reason); }
                w.UInt((uint)s.Realms.News.Count);
                foreach (var line in s.Realms.News) w.Text(line);
            }
            protected override void Take(GameSession s, int key, WireReader r)
            {
                s.Book.Entries.Clear();
                for (int n = r.Count(50); n > 0; n--) s.Book.Entries.Add(new Ledger.Entry((int)r.UInt(), r.Int(), r.Text()));
                s.Realms.News.Clear();
                for (int n = r.Count(50); n > 0; n--) s.Realms.News.Add(r.Text());
            }
            protected override void Drop(GameSession s, int key) { }
        }

        /// <summary>День, волна, конь: одна запись на весь мир.</summary>
        sealed class WorldSection : ById<GameSession>
        {
            protected override IEnumerable<GameSession> All(GameSession s) { yield return s; }
            protected override int Key(GameSession s) => 1;
            protected override void Put(WireWriter w, GameSession s)
            {
                w.Byte((int)s.Status);
                w.UInt((uint)s.Kills);
                w.UInt((uint)s.Cycle.Day);
                w.Byte((int)s.Cycle.Phase);
                w.Bool(s.Wave.Active);
                w.UInt((uint)s.Wave.Level);
                w.Byte((int)s.Wave.Raid.Kind);
                w.Cm(s.Wave.Raid.Strength);
                w.UInt((uint)s.Wave.Total);
                w.UInt((uint)s.Wave.Spawned);
                w.UInt((uint)s.Wave.Killed);
                w.UInt((uint)s.Raids.Repelled);
                w.UInt((uint)s.Raids.NextDay);
                w.Byte((int)s.Raids.Next.Kind);
                w.Cm(s.Raids.Next.Strength);
                w.UInt((uint)s.Sky.GreatDue);
                w.Bool(s.Sky.GreatSlain);
                foreach (var h in s.Stud.All) { w.Byte((h.Owned ? 1 : 0) | (h.Seen ? 2 : 0) | (int)h.Errand << 2); w.Byte((int)(h.Trust * 200f)); }
                w.UInt((uint)s.ResearchMask);
                w.UInt((uint)s.Lairs.Mask);
            }
            protected override void Take(GameSession s, int key, WireReader r)
            {
                var status = (SessionStatus)Num.Clamp(r.Byte(), 0, 2);
                int kills = (int)r.UInt(), day = (int)r.UInt();
                var phase = (DayPhase)Num.Clamp(r.Byte(), 0, 3);
                if (day != s.Cycle.Day || phase != s.Cycle.Phase) s.Cycle.Restore(phase, day, 0f);
                bool active = r.Bool();
                var raid = new Raid((int)r.UInt(), (RaidKind)Num.Clamp(r.Byte(), 0, 7), r.Cm());
                int total = (int)r.UInt(), spawned = (int)r.UInt(), killed = (int)r.UInt();
                s.Raids.Restore((int)r.UInt(), (int)r.UInt(), 0, (RaidKind)Num.Clamp(r.Byte(), 0, 7), r.Cm());
                s.Sky.RestoreGreat((int)r.UInt(), r.Bool(), 0, false, 0);
                if (active) s.Wave.Restore(raid, s.Seed, spawned, killed, total); else if (s.Wave.Active) s.Wave.End();
                foreach (var h in s.Stud.All) { int bits = r.Byte(); h.Seen = (bits & 2) != 0; h.MirrorWild(r.Byte() / 200f); h.Mirror((bits & 1) != 0, (SteedErrand)Num.Clamp(bits >> 2, 0, 5)); }
                s.RestoreResearch((int)r.UInt());s.Lairs.Mirror((int)r.UInt());s.MirrorCore(status, kills);
            }
            protected override void Drop(GameSession s, int key) { }
        }

        readonly Section[] _all = { new BuildingSection(), new PlanSection(), new PileSection(), new HarvestSection(), new LootSection(), new OpenSection(), new CartSection(), new FolkSection(), new RealmSection(), new CaravanSection(), new BookSection(), new WorldSection() };

        public void Reset() { foreach (var x in _all) x.Reset(); }
        /// <summary>Дописывает изменения с прошлого раза. false — всё по-прежнему.</summary>
        public bool Scan(GameSession s, WireWriter w) { bool any = false; foreach (var x in _all) any |= x.Scan(s, w); return any; }
        /// <summary>Весь мир, каким он был при последней сверке.</summary>
        public void Full(WireWriter w) { foreach (var x in _all) x.Full(w); }
        public void Read(GameSession s, WireReader r, bool all) { foreach (var x in _all) x.Read(s, r, all); }
    }
}
