using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    public enum InteractionKind { None, Loot, Pile, Door, Storage, Craft, Water, Lamp, Heart, Survivor, Villager, Plan, Steed, Inspect, Blueprint, Station, Camp, Hearth, Catch, Cargo, Hitch, Trade, Vault, Yard, Audience, HallProp, DistrictReading = 150 }

    /// <summary>То, что сделает кнопка взаимодействия прямо сейчас.</summary>
    public readonly struct Interaction
    {
        public readonly InteractionKind Kind;
        public readonly string Title, Verb;
        public readonly Vec2 Position;
        public readonly float Elevation;
        public readonly PropPlacement Prop;
        public readonly Pile Pile;
        public readonly Building Building;
        public readonly SettlementBuilding House;
        public readonly Villager Person;
        public readonly Plan Plan;
        public readonly Steed Horse;
        public readonly Cart Cart;
        /// <summary>С кем торговать: город или приезжий торговец.</summary>
        public readonly Venue Venue;
        public Interaction(InteractionKind kind, string title, string verb, Vec2 position, float elevation, PropPlacement prop = null, Pile pile = null, Building building = null, SettlementBuilding house = null, Villager person = null, Plan plan = null, Steed horse = null, Cart cart = null, Venue venue = default)
        { Kind = kind; Title = title; Verb = verb; Position = position; Elevation = elevation; Prop = prop; Pile = pile; Building = building; House = house; Person = person; Plan = plan; Horse = horse; Cart = cart; Venue = venue; }
        public bool Exists => Kind != InteractionKind.None;
        public bool SameTarget(in Interaction o) => Kind == o.Kind && Prop == o.Prop && Pile == o.Pile && Building == o.Building && House == o.House && Person == o.Person && Plan == o.Plan && Horse == o.Horse && Cart == o.Cart && Venue.Realm == o.Venue.Realm && Venue.Caravan == o.Venue.Caravan;
    }

    /// <summary>Выбирает ближайший осмысленный предмет перед героем и выполняет действие над состоянием партии.</summary>
    public sealed class Interactor
    {
        const float Reach = 1.55f;
        readonly MapData _map;
        readonly Dictionary<int, List<PropPlacement>> _props = new Dictionary<int, List<PropPlacement>>();

        public Interactor(MapData map)
        {
            _map = map;
            foreach (var list in new[] { map.Props, map.Furniture })
                foreach (var p in list)
                {
                    if (MapData.KindOf(p) == PropKind.Decor) continue;
                    int key = Cell(p.Position);
                    if (!_props.TryGetValue(key, out var cell)) _props[key] = cell = new List<PropPlacement>();
                    cell.Add(p);
                }
        }

        static int Cell(Vec2 p) => (int)((p.Z + 960f) / 8f) << 12 | (int)((p.X + 1280f) / 8f);

        /// <summary>sight — видит ли герой точку: через стену ничего не берётся. null — проверки нет.</summary>
        public Interaction Find(GameSession s, Func<Vec2, float, bool> sight = null)
        {
            var best = default(Interaction);
            float bestScore = float.MaxValue;
            if (!s.Hero.Alive) return best;
            var hero = s.Hero.Position;
            if (s.HeroStation != null)
            {
                var seat = s.HeroStation;
                return new Interaction(InteractionKind.Station, seat.Name, seat.Def.Type == BuildingType.Tower ? "Спуститься" : "Оставить", hero, s.Hero.Elevation, building: seat);
            }

            // Сама дверь или постройка — преграда для взгляда, поэтому прямая видимость нужна только предметам.
            void Consider(in Interaction i, float distance, float reach, float bias, bool item = true, float lift = 0f)
            {
                if (distance > reach || MathF.Abs(i.Elevation - s.Hero.Elevation) > 1.9f) return;
                float turn = distance < 0.4f ? 0f : MathF.Abs(Angles.Delta(s.Hero.Yaw, (i.Position - hero).Yaw)) / 180f;
                float score = distance / reach + turn * 0.8f + bias;
                if (score >= bestScore) return;
                if (item && sight != null && !sight(i.Position, i.Elevation + lift)) return;
                bestScore = score;
                best = i;
            }

            if (s.Steed.Ridden)
            {
                // Из седла достать можно только створку ворот. За остальным надо слезть.
                foreach (var b in s.Buildings)
                {
                    if (!b.IsAlive || b.Def.Type != BuildingType.Gate) continue;
                    float d = b.Footprint.Distance(hero);
                    if (d < 3.4f) Consider(new Interaction(InteractionKind.Door, b.Name, b.DoorOpen ? "Закрыть" : "Открыть", b.Footprint.Closest(hero), b.Elevation, building: b), d, 3.4f, 0f, false);
                }
                // Запрячь или оставить телегу — когда конь встал.
                if (best.Exists || s.Steed.Speed > 0.8f) return best;
                var towed = s.Carts.Of(s.Steed);
                if (towed != null) return new Interaction(InteractionKind.Hitch, towed.Def.Name, "Распрячь", hero, s.Hero.Elevation, cart: towed);
                var free = s.Carts.Free(s.Steed);
                return free != null ? new Interaction(InteractionKind.Hitch, free.Def.Name, "Запрячь", free.Position, free.Elevation, cart: free) : best;
            }

            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (_props.TryGetValue(Cell(hero + new Vec2(dx * 8f, dz * 8f)), out var cell))
                        foreach (var p in cell)
                        {
                            var kind = MapData.KindOf(p);
                            float d = Vec2.Distance(p.Position, hero), reach = Reach + MapData.SolidRadius(p.Model) * p.Scale;
                            if (d > reach) continue;
                            string title = MapData.TitleOf(p.Model);
                            if (kind == PropKind.Water) Consider(new Interaction(InteractionKind.Water, title, "Набрать воды", p.Position, p.Elevation, p), d, reach, 0.15f);
                            else if (kind == PropKind.Lamp) Consider(new Interaction(InteractionKind.Lamp, title, s.Opened.Contains(p.Id) ? "Погасить" : "Зажечь", p.Position, p.Elevation, p), d, reach, 0.2f);
                            else if (kind == PropKind.Blueprint) { if(!s.ResearchTaken(p.Id)) Consider(new Interaction(InteractionKind.Blueprint,ResearchDef.ForProp(p.Id).Title,"Изучить",p.Position,p.Elevation,p),d,reach,.0f); }
                            else if (kind == PropKind.Inspect) Consider(new Interaction(InteractionKind.Inspect,title,"Осмотреть",p.Position,p.Elevation,p),d,reach,.38f,false);
                            else if (!s.Loot.IsEmptied(p.Id))
                                Consider(new Interaction(InteractionKind.Loot, title, kind == PropKind.Container ? "Открыть" : "Взять", p.Position, p.Elevation, p), d, reach, 0f);
                        }

            foreach (var h in s.Stud.All)
            {
                // Под другом коня не займёшь.
                float d = Vec2.Distance(h.Position, hero);
                if (d > Steed.MountReach + 0.3f || h.Rider != null) continue;
                if (!h.Wild) Consider(new Interaction(InteractionKind.Steed, h.Name, "Сесть верхом", h.Position, h.Elevation, horse: h), d, Steed.MountReach, d <= 1.35f ? -1.35f : -0.1f, lift: 0.8f);
                else if (!h.Busy) Consider(new Interaction(InteractionKind.Steed, h.Name + (h.Trust > 0f ? $", доверие {h.Trust * 100f:0}%" : ""), s.Bag.Count(ItemId.Food) > 0 ? "Угостить" : "Погладить", h.Position, h.Elevation, horse: h), d, Steed.MountReach + 0.3f, -0.3f, lift: 0.8f);
            }

            foreach (var c in s.Carts.All)
            {
                float d = c.Footprint.Distance(hero);
                if (d < Carts.HandReach) Consider(new Interaction(InteractionKind.Cargo, c.Def.Name, "Открыть", c.Footprint.Closest(hero), c.Elevation, cart: c), d, Carts.HandReach, 0f, false);
            }

            foreach (var c in s.Realms.Caravans)
            {
                float d = Vec2.Distance(c.Trader, hero);
                if (c.Trading && d < 3f) Consider(new Interaction(InteractionKind.Trade, "Торговец " + c.From.Def.From, "Торговать", c.Trader, c.Elevation, venue: new Venue(null, c)), d, 3f, -0.3f, false);
            }
            var realm = s.Realms.At(hero);
            if (realm != null)
            {
                foreach (var spot in realm.Town.Counters)
                {
                    float d = Vec2.Distance(spot, hero);
                    if (d < 2.4f) Consider(new Interaction(InteractionKind.Trade, realm.Name, "Торговать", spot, realm.Town.Elevation, venue: new Venue(realm)), d, 2.4f, -0.2f, false);
                }
                float far = Vec2.Distance(realm.Town.Throne, hero);
                if (far < 3f) Consider(new Interaction(InteractionKind.Audience, realm.Def.Ruler, "Поговорить", realm.Town.Throne, realm.Town.Elevation + Town.KeepFloor, venue: new Venue(realm)), far, 3f, -0.2f, lift: 1.05f);
            }

            foreach (var p in s.Piles) Consider(new Interaction(InteractionKind.Pile, Meat(p) ? "Добыча" : "Вещи", Meat(p) ? "Взять мясо" : "Подобрать", p.Position, p.Elevation, pile: p), Vec2.Distance(p.Position, hero), Reach + 0.3f, 0f);

            foreach (var v in s.Folk.People)
            {
                float d = Vec2.Distance(v.Position, hero);
                if (d > 2.2f) continue;
                // Человек важнее мешка у его ног. Смотрим ему в грудь, а не под ноги: там может стоять что угодно.
                if (v.Stage == VillagerStage.Hidden) Consider(new Interaction(InteractionKind.Survivor, v.Name, "Позвать", v.Position, v.Elevation, person: v), d, 2.2f, -0.35f, lift: 0.7f);
                // Встречный житель не должен перехватывать кнопку у сундука и двери.
                else if (v.Settled && v.Inside == null && !v.Wounded)
                    Consider(new Interaction(InteractionKind.Villager, v.Name, v.Training ? "Учится" : v.Job == Job.None ? "Назначить работу" : Jobs.Name(v.Job), v.Position, v.Elevation, person: v), d, 1.8f, 0.5f, lift: 0.7f);
            }

            foreach (var h in _map.Village)
                if (HasDoor(h.Model))
                    Consider(new Interaction(InteractionKind.Door, "Дверь", s.Opened.Contains(h.Id) ? "Закрыть" : "Открыть", h.Door, h.Elevation, house: h), Vec2.Distance(h.Door, hero), 1.75f, 0.1f, false);

            // Сквозь стену хижины до сундука не дотянуться: ни снаружи, ни изнутри.
            var room = HutRoom.Around(hero, s.Buildings);
            foreach (var b in s.Buildings)
            {
                if (!b.IsAlive || b != room && b.Host != room) continue;
                float d = b.Footprint.Distance(hero);
                if (SiegeRules.Station(b))
                {
                    var a = s.Anchor(b);
                    if (a.Valid) Consider(new Interaction(InteractionKind.Station, b.Name, b.Def.Type == BuildingType.Tower ? "Подняться" : "Управлять", a.Entry, a.Floor, building: b),
                        Vec2.Distance(a.Entry, hero), SiegeRules.Reach, -.22f);
                    continue;
                }
                if (d > 1.8f) continue;
                var at = b.Footprint.Closest(hero);
                switch (b.Def.Type)
                {
                    case BuildingType.Hut: case BuildingType.Gate:
                        // У ворот дверь во всю ширину, у хижины — посередине фасада, и открыть её можно с обеих сторон.
                        if (b.Def.Type == BuildingType.Hut) { at = b.Door; d = Vec2.Distance(at, hero); }
                        Consider(new Interaction(InteractionKind.Door, b.Name, b.DoorOpen ? "Закрыть" : "Открыть", at, b.Elevation, building: b), d, 1.8f, 0.05f, false); break;
                    case BuildingType.HealingTent: case BuildingType.FishRack: case BuildingType.ForgeWorkshop: case BuildingType.WardStone:
                    case BuildingType.Chest: case BuildingType.Shelf: case BuildingType.Storage: case BuildingType.Mine: case BuildingType.Market:
                        Consider(new Interaction(InteractionKind.Storage, b.Name, b.Def.Type == BuildingType.Mine ? "Забрать руду" : b.Def.Type == BuildingType.Market ? "Выставить товар" : "Открыть", at, b.Elevation, building: b), d, 1.6f, 0f, false); break;
                    case BuildingType.Treasury:
                        Consider(new Interaction(InteractionKind.Vault, b.Name, "Открыть казну", at, b.Elevation, building: b), d, 1.7f, 0f, false); break;
                    case BuildingType.CartYard:
                        Consider(new Interaction(InteractionKind.Yard, b.Name, "Собрать телегу", at, b.Elevation, building: b), d, 1.7f, 0f, false); break;
                    case BuildingType.Campfire:
                        Consider(new Interaction(InteractionKind.Hearth, Hearth.State(b), Hearth.Verb(s.HearthNext(b)), at, b.Elevation, building: b), d, 1.7f, 0f, false); break;
                    case BuildingType.FishTrap:
                    {
                        int fish = b.Storage.Count(ItemId.Food);
                        Consider(new Interaction(InteractionKind.Catch, fish > 0 ? $"Улов: {fish}" : b.Name, fish > 0 ? "Забрать рыбу" : "Проверить", at, b.Elevation, building: b), d, 1.7f, 0f, false); break;
                    }
                    case BuildingType.Farm:
                        if (Garden.Ripe(b)) Consider(new Interaction(InteractionKind.Catch, b.Name + ": созрело", "Собрать урожай", at, b.Elevation, building: b), d, 1.6f, 0f, false);
                        break;
                    case BuildingType.Well:
                        Consider(new Interaction(InteractionKind.Water, b.Name, "Набрать воды", at, b.Elevation, building: b), d, 1.6f, 0f, false); break;
                    case BuildingType.Workbench:
                        Consider(new Interaction(InteractionKind.Craft, b.Def.Name, "Работать", at, b.Elevation, building: b), d, 1.6f, 0f, false); break;
                    case BuildingType.Camp:
                        // Полог палатки: туда подходят из любого места площадки.
                        at = CampRules.Place(b, new Vec2(CampRules.TentAt.X, CampRules.TentAt.Z + CampRules.TentSize.Z * 0.5f));
                        Consider(new Interaction(InteractionKind.Camp, b.Name, "Командовать", at, b.Elevation, building: b), Vec2.Distance(at, hero), 3.4f, 0.1f, false); break;
                    case BuildingType.Heart:
                        Consider(new Interaction(InteractionKind.Heart, b.Name, "Осмотреть", at, b.Elevation, building: b), d, 1.6f, 0.1f, false); break;
                }
            }

            foreach (var p in s.Folk.Plans)
            {
                float d = p.Site.Footprint.Distance(hero);
                if (d < 1.5f) Consider(new Interaction(InteractionKind.Plan, "План: " + p.Site.Def.Name.ToLowerInvariant(), "Отменить", p.Site.Footprint.Closest(hero), p.Site.Elevation, plan: p), d, 1.5f, 0.4f, false);
            }

            if (!best.Exists && _map.IsFreshWater(hero + Vec2.FromYaw(s.Hero.Yaw) * 0.8f))
                best = new Interaction(InteractionKind.Water, "Ручей", "Набрать воды", hero + Vec2.FromYaw(s.Hero.Yaw), s.Hero.Elevation);
            return best;
        }

        static bool Meat(Pile p) => p.Items.Count == 1 && p.Items[0].Item == ItemId.RawMeat;

        /// <summary>Повреждённая постройка рядом: для отдельной кнопки ремонта.</summary>
        public Building FindDamaged(GameSession s)
        {
            Building best = null;
            float bestDistance = 1.8f;
            if (!s.Hero.Alive) return null;
            foreach (var b in s.Buildings)
            {
                if (!b.IsAlive || b.Health >= b.MaxHealth - 0.5f) continue;
                float d = b.Footprint.Distance(s.Hero.Position);
                if (d < bestDistance) { bestDistance = d; best = b; }
            }
            return best;
        }

        /// <summary>Постройка рядом, которой можно управлять: та, что перед лицом, важнее той, что ближе.</summary>
        public Building FindOwn(GameSession s)
        {
            Building best = null;
            float bestScore = float.MaxValue;
            if (!s.Hero.Alive || s.Steed.Ridden) return null;
            var hero = s.Hero.Position;
            var room = HutRoom.Around(hero, s.Buildings);
            foreach (var b in s.Buildings)
            {
                if (!b.IsAlive || b.Def.Furniture || b != room && b.Host != room) continue;
                float d = b.Footprint.Distance(hero);
                if (d > 2.6f) continue;
                float turn = d < 0.05f ? 0f : MathF.Abs(Angles.Delta(s.Hero.Yaw, (b.Footprint.Closest(hero) - hero).Yaw)) / 180f;
                // Внутри дома выбирается вещь перед лицом, а сам дом — если рядом ничего нет.
                float score = b == room ? 0.9f : d / 2.6f + turn * 1.4f;
                if (score < bestScore) { bestScore = score; best = b; }
            }
            return best;
        }

        /// <summary>Мгновенные действия. false — нужен экран: хранилище, верстак, сердце.</summary>
        public bool Use(GameSession s, in Interaction i)
        {
            switch (i.Kind)
            {
                case InteractionKind.Blueprint: if(!s.StudyResearch(i.Prop.Id,out string researchProblem))s.Say(researchProblem);return true;
                case InteractionKind.Inspect: s.Say(MapData.StoryClue(i.Prop.Model)); return true;
                case InteractionKind.Hearth: if (!s.Tend(i.Building, out string cold) && cold != null) s.Say(cold); return true;
                case InteractionKind.Catch when Garden.Is(i.Building): if (!s.Reap(i.Building)) s.Say("Ферма: " + Garden.State(i.Building)); return true;
                case InteractionKind.Catch: if (s.TakeCatch(i.Building) == 0) s.Say(i.Building.Storage.Count(ItemId.Food) > 0 ? "Сумка полна" : "Рыбы пока нет: ловится днём"); return true;
                case InteractionKind.Loot: s.TakeLoot(i.Prop.Id, i.Prop.LootTable); return true;
                case InteractionKind.Pile: s.PickUp(i.Pile); return true;
                case InteractionKind.Water: if (i.Building == null || i.Building.IsAlive) s.DrawWater(); return true;
                case InteractionKind.Lamp: s.Toggle(i.Prop.Id); return true;
                case InteractionKind.Survivor: if (!s.Folk.Call(i.Person, out string problem)) s.Say(problem); return true;
                case InteractionKind.Plan: s.Cancel(i.Plan); return true;
                case InteractionKind.Hitch:
                    if (s.Carts.Of(s.Steed) != null) s.Carts.Unhitch(s.Steed);
                    else if (!s.Carts.Hitch(s.Steed, i.Cart)) s.Say("Подъедь к телеге ближе");
                    return true;
                case InteractionKind.Door:
                    if (i.Building != null) s.ToggleDoor(i.Building);
                    else s.Toggle(i.House.Id);
                    return true;
                default: return false;
            }
        }

        /// <summary>У руин и поваленных ворот двери нет.</summary>
        public static bool HasDoor(string model) => model != "CrofterRuin" && model != "TumbledGate";
    }
}
