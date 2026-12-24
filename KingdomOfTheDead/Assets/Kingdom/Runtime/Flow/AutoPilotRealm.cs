using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Королевства и телеги на настоящей сборке, ключ -kotdWorld -kotdRealm: каретный двор, упряжь, груз, дорога с телегой, оба города
    /// с залами замков, торговля, казна, караван торговца и переселенцы.
    /// </summary>
    public sealed partial class AutoPilot
    {
        Vector3 At(Vec2 p, float up) => p.ToWorld(Map.Elevation(p) + up);

        IEnumerator Look(string name, Vector3 from, Vector3 to, float wait = 0.7f)
        {
            Game.World.Camera.Watch = () => (from, to);
            yield return Wait(wait);
            yield return Shot(name);
            Game.World.Camera.Watch = null;
        }

        Building Settle(BuildingType type, Vec2 near, float yaw)
        {
            var def = BuildingDef.Get(type);
            for (int i = 0; i < 300; i++)
            {
                foreach (var part in def.Cost.Parts) S.Bag.Add(part.Item, Mathf.Max(0, part.Count - S.Bag.Count(part.Item)));
                var b = S.Build(def, near + Vec2.FromYaw(i * 137.5f) * (i * 0.12f), yaw, Map, out _);
                if (b != null) return b;
            }
            Check("Место для постройки: " + def.Name, false);
            return null;
        }

        IEnumerator RealmStory()
        {
            Await(Season.Summer, Weather.Clear);
            var eye = Game.World.Camera;
            var home = S.Heart.Position;
            Promote(S.Heart, 5);
            for (int i = 0; i < S.Bag.SlotCount; i++) S.Bag.ClearSlot(i);
            var row = new List<Building>();
            foreach (var (type, at) in new[] { (BuildingType.Market, new Vec2(-16f, 16f)), (BuildingType.Treasury, new Vec2(0f, 20f)), (BuildingType.CartYard, new Vec2(17f, 15f)) })
            {
                var b = Settle(type, home + at, 180f);
                if (b == null) continue;
                row.Add(b);
                Stand(home + new Vec2(at.X * 0.6f, 2f));
                yield return Look("realm_" + type, At(b.Position + new Vec2(4.5f, -9.5f), 4.2f), At(b.Position, 1.5f));
                if (type == BuildingType.CartYard) continue;
                Promote(b, 7);
                yield return Look("realm_" + type + "_3", At(b.Position + new Vec2(4.5f, -9.5f), 4.2f), At(b.Position, 1.8f));
            }
            for (int i = 0; i < S.Bag.SlotCount; i++) S.Bag.ClearSlot(i);
            if (!Has("-kotdTowns")) yield return CartStory(home, row[2]);
            if (!Has("-kotdCarts")) { yield return TownStory(Map.Towns[0]); yield return TownStory(Map.Towns[1]); yield return CaravanStory(home); }
        }

        IEnumerator CartStory(Vec2 home, Building yard)
        {
            var eye = Game.World.Camera;
            foreach (var def in CartDef.All)
            {
                foreach (var part in def.Cost.Parts) S.Bag.Add(part.Item, part.Count);
                Stand(yard.Position + Vec2.FromYaw(yard.Yaw) * (yard.Def.Depth * 0.5f + 0.9f));
                H.Yaw = yard.Yaw + 180f;
                yield return Until(() => Game.Play.Current.Kind == InteractionKind.Yard, 3f);
                Check("Кнопка «Собрать телегу»", Game.Play.Current.Kind == InteractionKind.Yard, Game.Play.Current.Kind.ToString());
                C.Interact = true;
                yield return Wait(0.6f);
                if (def.Kind == CartKind.Small) yield return Shot("realm_yard_screen");
                int was = S.Carts.All.Count;
                Game.Yard.MakeButton(def.Kind).onClick.Invoke();
                yield return Wait(0.6f);
                Check("Собрана: " + def.Name, S.Carts.All.Count == was + 1);
                if (S.Carts.All.Count == was) { Game.Back(); yield break; }
                var c = S.Carts.All[was];
                yield return Look("cart_" + def.Kind, At(c.Position + Vec2.FromYaw(c.Yaw + 140f) * 5.6f, 2.6f), At(c.Position, 0.8f));
                // Отогнать, чтобы двор был свободен для следующей.
                c.Position = home + new Vec2(-26f + was * 13f, -14f);
                c.Yaw = 90f;
                c.Elevation = Map.Grid.Elevation(c.Position);
            }
            var cart = S.Carts.All[0];
            cart.Position = home + new Vec2(12f, -10f); cart.Yaw = 100f;
            foreach (var (item, n) in new[] { (ItemId.Wood, 120), (ItemId.Food, 40) }) S.Bag.Add(item, n);
            Stand(cart.Position + Vec2.FromYaw(cart.Yaw + 90f) * 1.9f);
            H.Yaw = cart.Yaw - 90f;
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Cargo, 3f);
            Check("Кнопка «Открыть» у телеги", Game.Play.Current.Kind == InteractionKind.Cargo, Game.Play.Current.Kind.ToString());
            C.Interact = true;
            yield return Wait(0.6f);
            Game.Cargo.LoadAll.onClick.Invoke();
            yield return Wait(0.4f);
            yield return Shot("realm_cargo_screen");
            Check("Груз в телеге", cart.Cargo.Count(ItemId.Wood) == 120 && S.Bag.Count(ItemId.Wood) == 0, $"{cart.Weight:0} кг");
            Game.Back();
            yield return Wait(0.6f);
            yield return Look("cart_loaded", At(cart.Position + Vec2.FromYaw(cart.Yaw + 140f) * 5.6f, 2.9f), At(cart.Position, 0.8f));

            // Все виды груза, половина и полный.
            foreach (var item in new[] { ItemId.Stone, ItemId.Iron, ItemId.Food, ItemId.Bandage })
            {
                for (int i = 0; i < cart.Cargo.SlotCount; i++) cart.Cargo.ClearSlot(i);
                int most = cart.RoomFor(item);
                cart.Load(item, most);
                yield return Look("cart_load_" + item, At(cart.Position + Vec2.FromYaw(cart.Yaw + 140f) * 5f, 2.9f), At(cart.Position, 0.8f), 0.5f);
            }
            for (int i = 0; i < cart.Cargo.SlotCount; i++) cart.Cargo.ClearSlot(i);
            cart.Load(ItemId.Wood, 120);

            var horse = S.Steed;
            PutHorse(horse, cart.Position + Vec2.FromYaw(cart.Yaw) * 3.4f + Vec2.FromYaw(cart.Yaw + 90f) * 1.5f, cart.Elevation, cart.Yaw);
            Stand(horse.Position + Vec2.FromYaw(cart.Yaw + 90f) * 2.4f);
            yield return Wait(0.6f);
            yield return Mounting("cart_mount");
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Hitch, 4f);
            Check("Кнопка «Запрячь»", Game.Play.Current.Kind == InteractionKind.Hitch, Game.Play.Current.Kind.ToString());
            C.Interact = true;
            yield return Wait(1.2f);
            Check("Телега запряжена", cart.Horse == horse);
            var side = Vec2.FromYaw(cart.Yaw + 90f);
            yield return Look("cart_hitched", At(cart.Position + side * 7f + Vec2.FromYaw(cart.Yaw) * 2f, 2f), At(cart.Position + Vec2.FromYaw(cart.Yaw) * 1.4f, 0.9f));
            yield return Look("cart_hitched_front", At(cart.Position + side * 3.6f + Vec2.FromYaw(cart.Yaw) * 7.4f, 2.2f), At(cart.Position + Vec2.FromYaw(cart.Yaw) * 1.4f, 0.9f));
            float rolled = cart.Rolled, far = 0f;
            var from = cart.Position;
            _always = () => { H.Health = 100f; H.Stamina = 100f; far = Mathf.Max(far, Mathf.Abs(Vec2.Distance(cart.Position, horse.Position) - cart.Def.Reach)); };
            float course = Widest(horse.Position, cart.Yaw);
            for (float t = 0f; t < 9f; t += Frame)
            {
                Steer(course, 1f, false);
                yield return null;
                if (t > 4f && t < 4f + Frame) yield return Film("cart_drive", 12, 2, () => (Horse.Transform.position + new Vector3(0f, 1.6f, 0f) + (Vec2.FromYaw(horse.Yaw + 100f) * 6.6f).ToWorld(0.8f), Horse.Transform.position + Vec2.FromYaw(horse.Yaw).ToWorld(0f) * -1.4f + Vector3.up));
            }
            Game.World.Camera.Watch = null;
            Halt();
            Check("Телега едет за конём", Vec2.Distance(from, cart.Position) > 12f && cart.Rolled - rolled > 10f && far < 0.3f, $"проехала {Vec2.Distance(from, cart.Position):0} м, колёса {cart.Rolled - rolled:0} м, расхождение {far:0.00} м, скорость {Horse.Speed:0.0}");
            yield return Until(() => Horse.Speed < 0.2f, 5f);
            C.Interact = true;
            yield return Wait(0.8f);
            Check("Распряжена", cart.Horse == null, Game.Play.Current.Kind.ToString());

            // Люди в повозке.
            var wagon = S.Carts.All.Find(c => c.Def.Kind == CartKind.People);
            wagon.Position = home + new Vec2(-12f, -9f); wagon.Yaw = 60f;
            C.Dismount = true;
            yield return Until(() => !horse.Ridden, 6f);
            Settle(BuildingType.Hut, home + new Vec2(-13f, 0f), 90f);
            S.Bag.Add(ItemId.Food, 60);
            yield return Wait(1f);
            int riders = 0;
            foreach (var v in S.Folk.People)
            {
                if (riders >= 3) break;
                if (v.Ours) continue;
                H.Position = v.Position;
                if (!S.Folk.Call(v, out string deaf)) { Note(v.Name + ": " + deaf); continue; }
                riders++;
            }
            // Из дома они выходят своими ногами, а дальше — сразу к сердцу: дорогу через остров проверяет другой сценарий.
            var called = S.Folk.People.FindAll(v => v.Ours);
            yield return Until(() => called.TrueForAll(v => !v.Brain.InDoorway), 25f);
            for (int i = 0; i < called.Count; i++)
            {
                called[i].Position = S.Heart.Position + Vec2.FromYaw(200f + i * 40f) * 5f;
                called[i].Elevation = Map.Elevation(called[i].Position);
                called[i].Moved = true;
            }
            yield return Wait(1f);
            Stand(wagon.Position + new Vec2(0f, -5f));
            yield return Until(() => S.Folk.Settled >= riders, 25f);
            foreach (var v in S.Folk.People) if (v.Ours) Check("Позван в повозку: " + v.Name, S.Carts.Board(v, wagon, out string why), why ?? "");
            yield return Until(() => S.Carts.Aboard(wagon) >= riders, 40f);
            Check("Люди сели", S.Carts.Aboard(wagon) == riders && riders > 0, $"{S.Carts.Aboard(wagon)} из {riders}");
            Stand(wagon.Position + Vec2.FromYaw(wagon.Yaw - 90f) * 5f);
            Check("Сидят на скамьях", S.Folk.People.FindAll(v => v.Riding).TrueForAll(v => Vector3.Distance(Game.Play.People.Find(v).Transform.position, wagon.Position.ToWorld(wagon.Elevation)) < 3f));
            yield return Look("cart_people_side", At(wagon.Position + Vec2.FromYaw(wagon.Yaw + 178f) * 5.4f, 2.4f), At(wagon.Position, 1.5f), 1.2f);
            yield return Look("cart_people", At(wagon.Position + Vec2.FromYaw(wagon.Yaw + 130f) * 5.6f, 3.2f), At(wagon.Position, 1.2f), 1.2f);
            Check("Люди вышли дома", S.Carts.Alight(wagon, out string bad), bad ?? "");
            yield return Wait(1f);
        }

        void PutHorse(Steed h, Vec2 at, float ground, float yaw) { h.Position = at; h.Elevation = ground; h.Yaw = yaw; h.Speed = 0f; Game.Play.Horses.All[h.Index].Place(); }

        /// <summary>Куда дальше всего видно без препятствий.</summary>
        float Widest(Vec2 from, float yaw)
        {
            float best = yaw, most = 0f;
            for (int i = 0; i < 24; i++)
            {
                float turn = (i % 2 == 0 ? 1 : -1) * (i + 1) / 2 * 7.5f, y = yaw + turn;
                float d = Physics.SphereCast(At(from, 1f), 1.1f, Vec2.FromYaw(y).ToWorld(0f), out var hit, 60f, Layers.BarrierMask, QueryTriggerInteraction.Ignore) ? hit.distance : 60f;
                if (d <= most + 4f) continue;
                most = d;
                best = y;
            }
            return best;
        }

        IEnumerator TownStory(Town town)
        {
            var eye = Game.World.Camera;
            string key = "town_" + town.Key + "_";
            Vec2 forward = Vec2.FromYaw(town.GateYaw), side = Vec2.FromYaw(town.GateYaw + 90f);
            Stand(town.Gate + forward * 26f);
            eye.Yaw = town.GateYaw + 180f; eye.Pitch = 6f;
            yield return Wait(3f);
            yield return Shot(key + "gate");
            // Fixed-condition framing comparison: the same hero, transform, pitch, FOV and HUD.
            float initialWalk = eye.WalkDistance;
            eye.ZoomOnFoot((initialWalk - 4.7f) / 4f);
            yield return Wait(1.6f);
            float FramedHeight()
            {
                Vector3 feet = Game.Play.Hero.Position;
                var cam = eye.Camera;
                return (cam.WorldToScreenPoint(feet + Vector3.up * 1.8f).y - cam.WorldToScreenPoint(feet).y) / Screen.height;
            }
            float oldHeight = FramedHeight();
            yield return Shot(key + "walk_470");
            eye.ZoomOnFoot((eye.WalkDistance - 3.85f) / 4f);
            yield return Wait(1.6f);
            float height = FramedHeight();
            Check("Герой крупнее, без смены перспективы: " + town.Key,
                height > oldHeight * 1.14f && height < oldHeight * 1.32f,
                $"проекция от стоп до 1,8 м: {oldHeight:P0} → {height:P0}");
            yield return Shot(key + "walk_385");
            eye.ZoomOnFoot((eye.WalkDistance - initialWalk) / 4f);
            yield return Look(key + "above", (town.Center + forward * 95f + side * 40f).ToWorld(town.Elevation + 55f), town.Center.ToWorld(town.Elevation), 1.5f);
            // Пешком через ворота на площадь: стены не держат, земля ровная.
            yield return Go(town.Gate, 1.5f, 25f, true);
            Check("Прошёл в ворота: " + town.Key, Vec2.Distance(H.Position, town.Gate) < 2f, $"до ворот {Vec2.Distance(H.Position, town.Gate):0.0} м");
            yield return Go(town.Square, 3f, 40f, true);
            Check("Дошёл до площади: " + town.Key, Vec2.Distance(H.Position, town.Square) < 4f, $"{Vec2.Distance(H.Position, town.Square):0.0} м");
            yield return Wait(2.5f);
            foreach (float yaw in new[] { 0f, 90f, 180f, 270f }) { eye.Yaw = town.GateYaw + yaw; eye.Pitch = 6f; yield return Wait(0.6f); yield return Shot(key + "square_" + yaw); }
            Speed("в городе " + town.Key);
            Check("Люди на улицах: " + town.Key, Game.Play.Folk.Count >= 6, Game.Play.Folk.Count.ToString());
            Check("Все стоят в рост: " + town.Key, Game.Play.Folk.Shortest > 1.2f, $"самый низкий: голова на {Game.Play.Folk.Shortest:0.00} м");
            // К торговцу.
            var spot = town.Counters[0];
            Stand(spot);
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Trade, 4f);
            Check("Кнопка «Торговать»: " + town.Key, Game.Play.Current.Kind == InteractionKind.Trade, Game.Play.Current.Kind.ToString());
            eye.Yaw = (town.Pieces.Find(p => p.Model == "Trade").At - spot).Yaw; eye.Pitch = 8f;
            yield return Wait(1f);
            yield return Shot(key + "trader");
            S.Bag.Add(ItemId.Gold, 200);
            C.Interact = true;
            yield return Wait(0.8f);
            yield return Shot(key + "buy");
            var wanted = town.Key == "Gold" ? ItemId.Cloth : ItemId.Iron;
            int gold = S.Purse, have = S.Bag.Count(wanted);
            var deal = Game.Trade.Deal(wanted);
            if (deal != null) deal.onClick.Invoke();
            yield return null;
            Check("Куплено: " + town.Key, S.Purse < gold && S.Bag.Count(wanted) > have, $"золото {gold} → {S.Purse}, {wanted} {have} → {S.Bag.Count(wanted)}");
            Game.Trade.Tab(1);
            yield return Wait(0.4f);
            gold = S.Purse;
            deal = Game.Trade.Deal(wanted);
            if (deal != null) deal.onClick.Invoke();
            yield return null;
            Check("Продано: " + town.Key, S.Purse > gold, $"золото {gold} → {S.Purse}");
            yield return Shot(key + "sell");
            Game.Trade.Tab(2);
            yield return Wait(0.4f);
            yield return Shot(key + "people");
            Game.Back();
            yield return Wait(0.4f);
            // В замок: по проходу в зал, к правителю.
            var keep = town.Pieces.Find(p => p.Model == "Keep");
            var door = keep.At + Vec2.FromYaw(keep.Yaw) * 12f;
            Stand(door);
            eye.Yaw = keep.Yaw + 180f; eye.Pitch = 4f;
            yield return Wait(1f);
            yield return Shot(key + "keep");
            yield return Go(town.Throne + Vec2.FromYaw(keep.Yaw) * 2.4f, 0.8f, 20f);
            Check("Вошёл в зал замка: " + town.Key, Vec2.Distance(H.Position, town.Throne) < 3.6f && Mathf.Abs(H.Elevation - town.Elevation - Town.KeepFloor) < 0.3f, $"до трона {Vec2.Distance(H.Position, town.Throne):0.0} м, пол {H.Elevation - town.Elevation:0.00}");
            eye.Yaw = keep.Yaw + 180f; eye.Pitch = 6f;
            yield return Wait(1.6f);
            yield return Shot(key + "hall");
            eye.Yaw = keep.Yaw; eye.Pitch = 6f;
            yield return Wait(0.8f);
            yield return Shot(key + "hall_back");
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Audience, 2f);
            Check("Аудиенция у трона: " + town.Key, Game.Play.Current.Kind == InteractionKind.Audience, Game.Play.Current.Kind.ToString());
            if (Game.Play.Current.Kind == InteractionKind.Audience)
            {
                C.Interact = true;
                yield return Wait(.6f);
                Check("У правителя не торговая лавка", Game.Top is AudienceScreen, Game.Top?.GetType().Name ?? "нет окна");
                if (Game.Top is AudienceScreen) { yield return Shot(key + "audience"); Game.Back(); yield return Wait(.4f); }
            }
            var piece = town.Pieces.Find(p => p.Model == "Works");
            Stand(piece.At + Vec2.FromYaw(piece.Yaw) * 12f);
            eye.Yaw = piece.Yaw + 180f; eye.Pitch = 2f;
            yield return Wait(1.4f);
            yield return Shot(key + "works");
            // Крупно: прохожий идёт прямо на камеру, куры у сеновала.
            int seen = 0;
            foreach (var man in town.People)
            {
                if (man.Role != ResidentRole.Folk || !man.Walks || seen > 1) continue;
                Game.World.Camera.Watch = () =>
                {
                    var p = man.At(Time.time, out float yaw, out _);
                    var from = p + Vec2.FromYaw(yaw + 24f) * 2.6f;
                    return (from.ToWorld(Map.Elevation(from) + 1.55f), p.ToWorld(Map.Elevation(p) + 1.2f));
                };
                yield return Wait(0.6f);
                yield return Shot(key + "folk" + seen++);
            }
            if (Game.World.Village.Towns.AnyHen(town) is Vector3)
            {
                Game.World.Camera.Watch = () => { var hen = Game.World.Village.Towns.AnyHen(town) ?? Vector3.zero; return (hen + new Vector3(2.2f, 1.3f, 1.6f), hen + Vector3.up * 0.2f); };
                yield return Wait(0.6f);
                yield return Shot(key + "hens");
            }
            Game.World.Camera.Watch = null;
        }

        IEnumerator CaravanStory(Vec2 home)
        {
            var eye = Game.World.Camera;
            var realm = S.Realms.All[0];
            Stand(realm.Town.Gate + Vec2.FromYaw(realm.Town.GateYaw) * 14f + Vec2.FromYaw(realm.Town.GateYaw + 90f) * 7f);
            yield return Wait(1f);
            var c = S.Realms.Send(realm, false, new Rng(5), 7, 0f);
            yield return Until(() => Vec2.Distance(c.Position, H.Position) < 9f, 90f);
            Check("Караван вышел из ворот", Vec2.Distance(c.Position, H.Position) < 12f, $"до него {Vec2.Distance(c.Position, H.Position):0} м, {c.Speed:0.0} м/с");
            yield return Look("caravan_close", c.Wagon.ToWorld(c.Elevation + 2.2f) + (Vec2.FromYaw(c.Yaw + 55f) * 4.6f).ToWorld(0f), c.Wagon.ToWorld(c.Elevation + 1.6f) + (Vec2.FromYaw(c.Yaw) * 0.8f).ToWorld(0f), 0.1f);
            yield return Film("caravan", 12, 3, () => (c.Position.ToWorld(c.Elevation + 2.3f) + (Vec2.FromYaw(c.Yaw + 70f) * 7f).ToWorld(0f), c.Wagon.ToWorld(c.Elevation + 1.1f) + (Vec2.FromYaw(c.Yaw) * 1.3f).ToWorld(0f)));
            Game.World.Camera.Watch = null;
            Stand(home + new Vec2(0f, -4f));
            yield return Until(() => c.Trading, 160f);
            Check("Торговец приехал на рынок", c.Trading, $"до дома {Vec2.Distance(c.Position, home):0} м");
            if (!c.Trading) yield break;
            Stand(c.Trader + Vec2.FromYaw(c.WagonYaw + 90f) * 1.6f);
            yield return Wait(1.2f);
            yield return Look("caravan_trade", At(c.Wagon + Vec2.FromYaw(c.WagonYaw + 110f) * 8f, 3f), At(c.Wagon, 1f), 1f);
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Trade, 3f);
            C.Interact = true;
            yield return Wait(0.8f);
            yield return Shot("caravan_screen");
            Game.Back();
            S.Deposit(100);
            var vault = S.Buildings.Find(b => b.Def.Type == BuildingType.Treasury);
            Stand(vault.Position + Vec2.FromYaw(vault.Yaw) * (vault.Def.Depth * 0.5f + 0.9f));
            H.Yaw = vault.Yaw + 180f;
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Vault, 3f);
            Check("Кнопка казны", Game.Play.Current.Kind == InteractionKind.Vault, Game.Play.Current.Kind.ToString());
            C.Interact = true;
            yield return Wait(0.6f);
            yield return Shot("vault_screen");
            Game.Back();
            Game.Hud.MapPressed?.Invoke();
            yield return Wait(1f);
            yield return Shot("realm_map");
        }
    }
}
