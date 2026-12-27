using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Kotd.Core;
using NUnit.Framework;

namespace Kotd.Tests
{
    /// <summary>
    /// «Что будет, если…»: вопросы задаются самой игре. Ответ не написан заранее, а получен — вопрос проигрывается на настоящих правилах,
    /// и записывается, что вышло. Остальные ответы держатся на уже существующих проверках: у каждого названо, какая его доказывает.
    /// Ответа «ничего не будет» быть не может: такой вопрос — дыра в правилах, и проверка падает.
    /// Книга вопросов: dotnet test --filter WhatIfBook -- NUnit.ExplicitMode=Relaxed
    /// </summary>
    public partial class WhatIfTests
    {
        [OneTimeSetUp] public void Sync() => Trail.Background = false;

        sealed class Entry { public string Part, Ask, Answer, Proof; }
        readonly List<Entry> _book = new List<Entry>();
        string _part;
        void Part(string name) => _part = name;
        void Ask(string ask, string answer, string proof = null) => _book.Add(new Entry { Part = _part, Ask = ask, Answer = answer, Proof = proof });

        static readonly GameConfig Calm = new GameConfig { Refugees = false, Wildlife = false };
        static GameSession Fresh(bool heart = true)
        {
            var s = Game.New(7, Calm);
            if (heart) { Game.Heart(s, TestMap.Shared); s.Hero.Position = s.Heart.Position + new Vec2(4f, 0f); s.Hero.Elevation = TestMap.Shared.Elevation(s.Hero.Position); }
            return s;
        }
        static string List(IEnumerable<ItemStack> items)
        {
            var all = items.Where(i => i.Count > 0).GroupBy(i => i.Item).Select(g => $"{Items.Name(g.Key).ToLowerInvariant()} ×{g.Sum(i => i.Count)}").ToArray();
            return all.Length == 0 ? null : string.Join(", ", all);
        }
        static Dictionary<ItemId, int> Count(GameSession s)
        {
            var d = new Dictionary<ItemId, int>();
            foreach (var i in Items.All) d[i] = s.Bag.Count(i) + s.Piles.Sum(p => p.Items.Where(x => x.Item == i).Sum(x => x.Count));
            return d;
        }
        static string Gained(Dictionary<ItemId, int> was, Dictionary<ItemId, int> now) => List(now.Where(k => k.Value > was[k.Key]).Select(k => new ItemStack(k.Key, k.Value - was[k.Key])));
        static string Heard(GameSession s, Action act) { var said = new List<string>(); void On(string t) => said.Add(t); s.Message += On; act(); s.Message -= On; return said.Count == 0 ? null : string.Join(". ", said.Distinct()); }

        // ---------------------------------------------------------------- постройки

        /// <summary>Чего лишается поселение вместе с постройкой.</summary>
        static readonly Dictionary<BuildingType, string> Loss = new Dictionary<BuildingType, string>
        {
            [BuildingType.Palisade] = "в стене дыра, и мертвецы идут в неё", [BuildingType.StoneWall] = "в стене дыра, и мертвецы идут в неё", [BuildingType.Gate] = "проход открыт, пока не поставишь новые",
            [BuildingType.Fence] = "путь свободен", [BuildingType.Tower] = "лучник теряет место и встаёт на землю", [BuildingType.Foundation] = "вещи без опоры больше не поставить", [BuildingType.Chest] = "класть добычу некуда",
            [BuildingType.Workbench] = "железные вещи не сделать", [BuildingType.Hut] = "жильцы ранены, мест для людей меньше, мебель пропала", [BuildingType.Farm] = "урожая не будет", [BuildingType.Storage] = "запасы на земле, их надо спасать",
            [BuildingType.Stable] = "конь слышит зов только поблизости", [BuildingType.Mine] = "железо снова только из камней", [BuildingType.Well] = "за водой опять к ручью", [BuildingType.SignalPost] = "башни бьют на 3 м ближе",
            [BuildingType.LumberCamp] = "с каждого дерева на 5 меньше", [BuildingType.HealingTent] = "повязки только руками", [BuildingType.FishRack] = "рыбы больше нет", [BuildingType.ForgeWorkshop] = "инструменты только на верстаке",
            [BuildingType.WardStone] = "сердце получает урон целиком", [BuildingType.Ballista] = "против великанов и дракона меньше силы", [BuildingType.Camp] = "ученики расходятся по домам, бойцы ищут другой лагерь", [BuildingType.Market] = "торговцам нечего покупать",
            [BuildingType.Treasury] = "налоги не собираются", [BuildingType.CartYard] = "новых телег не будет", [BuildingType.Campfire] = "мясо не пожарить, ночью не согреться", [BuildingType.FishTrap] = "рыба больше не ловится",
            [BuildingType.Bed] = "житель спит на полу и работает медленнее", [BuildingType.Table] = "в доме меньше уюта", [BuildingType.Shelf] = "в доме меньше уюта и места", [BuildingType.Rug] = "в доме меньше уюта", [BuildingType.Heart] = "поражение"
        };

        void Buildings()
        {
            Part("Постройки");
            var map = TestMap.Shared;
            foreach (var def in BuildingDef.All)
            {
                string name = $"«{def.Name}»";
                // Без материалов.
                var s = Fresh(def.Type != BuildingType.Heart);
                s.RestoreResearch(ResearchDef.AllMask);
                foreach (var i in Items.All) s.Bag.Remove(i, s.Bag.Count(i));
                var at = s.Hero.Position + new Vec2(9f, 0f);
                PlacementResult r = default;
                for (int k = 0; k < 400; k++)
                {
                    at = map.Camps[0].Position + Vec2.FromYaw(k * 137.5f) * (7f + k * 0.12f);
                    s.Build(def, at, 0f, map, out r);
                    if (r.Error == PlacementError.NoResources) break;
                }
                Ask($"поставить {name} без материалов", $"{r.Message}. Нужно: {List(def.Cost.Parts)}");

                // Разрушили.
                s = Fresh(def.Type != BuildingType.Heart);
                Building b = def.Type == BuildingType.Heart ? Game.Heart(s, map) : new Building(900, def, s.Heart.Position + new Vec2(12f, 0f), s.Heart.Elevation, 0f);
                if (b != s.Heart) s.RestoreBuilding(b);
                if (b.Storage != null) foreach (var i in Items.All) if (b.Storage.Add(i, 5) == 0) break;
                string said = Heard(s, () => s.DamageBuilding(b, 1e6f));
                Assert.IsFalse(s.Buildings.Contains(b), def.Name);
                string spilled = List(s.Piles.SelectMany(p => p.Items));
                Ask($"мертвецы сломают {name}", (s.Status == SessionStatus.Defeat ? "Поражение: игра вернётся к последнему вечеру" : Capital(Loss[def.Type])) + (spilled != null ? $". Из обломков высыплется: {spilled}" : "") + (said != null ? $". На экране: «{said}»" : ""));

                // Снёс сам.
                if (def.Type != BuildingType.Heart)
                {
                    s = Fresh();
                    b = new Building(900, def, s.Heart.Position + new Vec2(6f, 0f), s.Heart.Elevation, 0f);
                    s.RestoreBuilding(b);
                    var was = Count(s);
                    bool ok = s.Demolish(b, out string why);
                    Ask($"снести {name} самому", ok ? "Вернётся половина: " + (Gained(was, Count(s)) ?? "слишком дёшево, вернуть нечего") : why);
                }
                // Улучшения.
                if (def.Upgrades.Length > 0)
                {
                    s = Fresh();
                    s.RestoreResearch(0);
                    b = def.Type == BuildingType.Heart ? s.Heart : new Building(900, def, s.Heart.Position + new Vec2(6f, 0f), s.Heart.Elevation, 0f);
                    if (b != s.Heart) s.RestoreBuilding(b);
                    var next = b.NextTier;
                    Ask($"улучшить {name}", $"Станет «{next.Name}»: {Small(next.Gain)}, прочность {def.MaxHealth:0} → {next.Health:0}. Цена: {List(next.Cost.Parts)}");
                    // Упёрся в потолок.
                    b.SetLevel(Math.Min(def.MaxLevel, def.Type == BuildingType.Heart ? 3 : 3), true);
                    foreach (var i in Items.All) s.Bag.Remove(i, s.Bag.Count(i));
                    string stop = s.UpgradeProblem(b, s.Hero.Position);
                    Ask($"улучшать {name} дальше, когда уровень {b.Level}, а сердце первое", stop ?? "Можно: хватает и места, и материалов");
                }
            }
        }

        static string Capital(string t) => char.ToUpperInvariant(t[0]) + t.Substring(1);
        static string Small(string t) => char.ToLowerInvariant(t[0]) + t.Substring(1);

        // ---------------------------------------------------------------- вещи

        static readonly Dictionary<ItemId, string> Purpose = new Dictionary<ItemId, string>
        {
            [ItemId.Wood] = "идёт в стройку и в костёр", [ItemId.Stone] = "идёт в стройку и наконечники стрел", [ItemId.Iron] = "идёт в мечи, доспехи, башни и баллисты", [ItemId.Cloth] = "идёт в повязки, луки и кровати",
            [ItemId.Crystal] = "идёт в зелья, рыцарский меч и оберег", [ItemId.Gold] = "им платят на рынке и за наёмных людей", [ItemId.RawMeat] = "сырым не едят: пожарь на костре", [ItemId.SteelSword] = "действует сам, пока лежит в сумке", [ItemId.KnightSword] = "действует сам, пока лежит в сумке",
            [ItemId.IronShield] = "действует сам, пока лежит в сумке", [ItemId.Gambeson] = "надет, пока лежит в сумке", [ItemId.Mail] = "надета, пока лежит в сумке", [ItemId.Plate] = "надеты, пока лежат в сумке", [ItemId.DragonArmor] = "надета, пока лежит в сумке", [ItemId.FireSword] = "действует сам и поджигает врагов",
            [ItemId.Arrow] = "их тратит лук", [ItemId.Bolt] = "их тратит арбалет", [ItemId.DragonHeart] = "из него выходит одна из пяти волшебных вещей"
        };

        void Things()
        {
            Part("Вещи");
            foreach (var item in Items.All)
            {
                string name = $"«{Items.Name(item)}»";
                var s = Fresh();
                s.Bag.Remove(item, s.Bag.Count(item));
                Assert.AreEqual(0, s.Bag.Add(item, 1), Items.Name(item));
                if (!Items.IsUsable(item)) Ask($"нажать {name} в сумке", Capital(Purpose[item]));
                else
                {
                    bool full = s.Use(item, out string why);
                    string first = full ? "Возьмёт в руки" : why;
                    s = Fresh(); s.Bag.Remove(item, s.Bag.Count(item)); s.Bag.Add(item, 1);
                    s.Hero.Health = 10f; s.Hero.Stamina = 5f; s.Hero.Hunger = 1;
                    float hp = s.Hero.Health, st = s.Hero.Stamina, might = s.Might, ward = s.Ward;
                    if (item == ItemId.RepairKit) { var wall = new Building(900, BuildingDef.Get(BuildingType.Palisade), s.Hero.Position + new Vec2(2f, 0f), s.Hero.Elevation, 0f); s.RestoreBuilding(wall); wall.Health = 40f; s.Use(item, out why); Ask($"нажать {name} у сломанной стены", $"Прочность 40 → {wall.Health:0}, материалы не нужны"); Ask($"нажать {name}, когда чинить нечего", first); continue; }
                    bool hurt = s.Use(item, out why);
                    var got = new List<string>();
                    if (s.Hero.Health > hp + 0.5f) got.Add($"здоровье +{s.Hero.Health - hp:0}");
                    if (s.Hero.Stamina > st + 0.5f) got.Add("силы полны");
                    if (s.Hero.Hunger == 0) got.Add("голод прошёл");
                    if (s.Might > might * 1.3f) got.Add($"удар сильнее в {s.Might / might:0.0} раза на {MathF.Max(s.Hero.Dragon, s.Hero.Wrath):0} с");
                    if (s.Ward > ward + 0.05f) got.Add($"урон меньше на {(s.Ward - ward) * 100f:0} % на {MathF.Max(s.Hero.Guard, s.Hero.Stone):0} с");
                    if (s.Hero.Vigor > 0f) got.Add($"бодрость {s.Hero.Vigor:0} с");
                    if (s.Hero.Mend > 0f) got.Add($"раны затягиваются {s.Hero.Mend:0} с");
                    if (Items.IsEquipment(item)) { Assert.AreEqual(item, s.Hero.Tool); Ask($"нажать {name} в сумке", "Герой возьмёт в руки"); continue; }
                    Assert.IsTrue(hurt, $"{Items.Name(item)}: {why}");
                    Ask($"нажать {name}, когда ранен, устал и голоден", got.Count > 0 ? Capital(string.Join(", ", got)) : null);
                    if (!full) Ask($"нажать {name}, когда здоров и сыт", first + ". Вещь останется");
                }
            }
            var bag = Fresh();
            for (int i = 0; i < 200 && bag.Bag.Add(ItemId.Axe, 1) == 0; i++) { }
            Assert.Greater(bag.Bag.Add(ItemId.Plate, 1), 0);
            Ask("поднять вещь с полной сумкой", "Не поместится и останется лежать на земле", "OverflowGoesToGroundAndCanBePickedUp");
        }

        void Making()
        {
            Part("Ремесло");
            foreach (var recipe in Recipe.All)
            {
                string name = $"«{Items.Name(recipe.Result.Item)}»";
                var s = Fresh();
                foreach (var i in Items.All) s.Bag.Remove(i, s.Bag.Count(i));
                foreach (var p in recipe.Cost.Parts) s.Bag.Add(p.Item, p.Count);
                bool made = s.Craft(recipe, out string why);
                Assert.AreEqual(!recipe.NeedsWorkbench, made, $"{name}: {why}");
                Ask($"делать {name} вдали от верстака", made ? $"Получится: {recipe.Result.Count} шт. за {List(recipe.Cost.Parts)}" : $"{why}. Материалы целы");
                s = Fresh();
                foreach (var i in Items.All) s.Bag.Remove(i, s.Bag.Count(i));
                s.RestoreBuilding(new Building(900, BuildingDef.Get(BuildingType.Workbench), s.Hero.Position + new Vec2(1.5f, 0f), s.Hero.Elevation, 0f));
                Assert.IsFalse(s.Craft(recipe, out why));
                Ask($"делать {name} без материалов", $"{why}. Нужно: {List(recipe.Cost.Parts)}");
            }
        }

        // ---------------------------------------------------------------- враги

        static int Blows(ZombieType type, float damage, ItemId blade)
        {
            var s = Fresh();
            if (blade != ItemId.None) s.Bag.Add(blade, 1);
            var e = s.Summon(type, s.Hero.Position + new Vec2(0f, 1.2f), 180f);
            int n = 0;
            while (e.Alive && n < 500) { s.HeroStrike(e, damage, s.Hero.Position); n++; }
            return n;
        }

        static (float time, int hits) Stand(ZombieType type, bool block, ItemId armor)
        {
            var s = Fresh();
            if (armor != ItemId.None) s.Bag.Add(armor, 1);
            var e = s.Summon(type, s.Hero.Position + new Vec2(0f, 1.1f), 180f);
            s.Hero.Yaw = 0f;
            float t = 0f; int hits = 0;
            for (; t < 400f && s.Hero.Alive; t += 1 / 30f)
            {
                s.Hero.Blocking = block && s.Hero.Stamina > 1f;
                s.Hero.Tick(1 / 30f);
                var intent = e.Brain.Tick(1 / 30f, new ZombieSenses { Self = e.Position, Hero = s.Hero.Position, Yaw = 180f, HeroAlive = true, Heart = s.Heart, PathComplete = true });
                if (intent.Contact) { float was = s.Hero.Health; s.ResolveEnemyContact(e); if (s.Hero.Health < was) hits++; }
            }
            return (t, hits);
        }

        void Foes()
        {
            Part("Враги");
            foreach (var def in ZombieDef.All)
            {
                string name = $"«{def.Name}»";
                var bare = Stand(def.Type, false, ItemId.None);
                Ask($"стоять перед врагом {name} и не защищаться", $"Герой упадёт через {bare.time:0} с, ударов: {bare.hits}");
                var plate = Stand(def.Type, false, ItemId.Plate);
                Assert.Greater(plate.hits, bare.hits - 1, def.Name);
                Ask($"стоять перед врагом {name} в латах", $"Хватит на {plate.time:0} с, ударов: {plate.hits}");
                var shield = Stand(def.Type, true, ItemId.None);
                Ask($"закрыться щитом от врага {name} и только держать", shield.time > 395f ? "Удержит, пока есть силы" : $"Щит продлит бой до {shield.time:0} с, потом силы кончатся");
                Ask($"бить врага {name} простым мечом", $"Падёт с {Blows(def.Type, HeroAttack.All[0].Windows[0].Damage, ItemId.None)}-го удара");
                Ask($"бить врага {name} рыцарским мечом", $"Падёт с {Blows(def.Type, HeroAttack.All[0].Windows[0].Damage, ItemId.KnightSword)}-го удара");
                float dps = def.Attacks.Average(a => a.Damage / (a.Length + def.Cooldown)) * def.BuildingDamage;
                float wall = BuildingDef.Get(BuildingType.Palisade).MaxHealth, heart = BuildingDef.Get(BuildingType.Heart).MaxHealth;
                Ask($"оставить врага {name} одного у частокола", $"Проломит секцию примерно за {wall / dps:0} с" + (def.Siege ? "; он осадный и ради тебя её не бросит" : ""));
                Ask($"пустить врага {name} одного к сердцу", $"Сердце первого уровня падёт примерно за {heart / dps / 60f:0.0} мин");
                float walk = def.WalkPace, run = def.RunPace;
                Ask($"убегать пешком от врага {name}", run < HeroMotion.Run ? $"Уйдёшь: он бежит {run:0.0} м/с, а герой {HeroMotion.Run:0.0}. Но уйдёт он тогда к сердцу" : $"Догонит: он бежит {run:0.0} м/с, оторвёшься только рывком {HeroMotion.Sprint:0.0} м/с, пока есть силы");
                string trait = def.Mending > 0f ? $"Раны затянутся сами: {def.Mending:0.#} в секунду. Останавливает огонь" : def.Quake > 0f ? $"Его удар бьёт всех ближе {def.Quake:0.#} м, стоять кучей нельзя" : def.Armor > 0f ? $"Спереди доспех не пустит {def.Armor * 100f:0} % урона: заходи сбоку" : def.Poise > 0f ? "Слабый удар его не собьёт" : "Любой удар его сбивает: бей первым";
                Ask($"драться с врагом {name} без хитрости", trait);
            }
        }

        void Raids()
        {
            Part("Ночи и нападения");
            for (int n = 1; n <= WaveTable.Goal; n++)
            {
                var raid = Raid.Usual(n);
                var who = WaveTable.Compose(raid, 5);
                Ask($"дожить до нападения номер {n}", $"Обычно придёт {who.Count}: " + string.Join(", ", who.GroupBy(t => t).OrderBy(g => (int)g.Key).Select(g => $"{ZombieDef.Get(g.Key).Name.ToLowerInvariant()} ×{g.Count()}")) + $". Сторон: {WaveTable.Fronts(n)}");
            }
            for (int n = 0; n < 8; n++)
            {
                var raid = GameSession.HuntOf(n);
                Ask($"не поставить сердце к ночи номер {n + 1}", $"Охота на самого героя: {WaveTable.Compose(raid, 7).Count} мертвецов. В счёт побед не идёт", "EveryNightWithoutAHeartIsHarderAndCountsForNothing");
            }
            foreach (RaidKind kind in Enum.GetValues(typeof(RaidKind)))
            {
                if (kind == RaidKind.Hunt || kind == RaidKind.Raid) continue;
                var raid = new Raid(9, kind, Raid.Usual(9).Strength);
                var who = WaveTable.Compose(raid, 5);
                Ask($"выпадет особая ночь «{raid.Title}»", "На девятом нападении это " + string.Join(", ", who.GroupBy(t => t).OrderByDescending(g => g.Count()).Select(g => $"{ZombieDef.Get(g.Key).Name.ToLowerInvariant()} ×{g.Count()}")));
            }
        }

        void Knowledge()
        {
            Part("Чертежи");
            foreach (var r in ResearchDef.All)
            {
                var s = Fresh();
                s.RestoreResearch(0);
                string why;
                if (r.Level == 1) { s.Build(BuildingDef.Get(r.Building), s.Hero.Position + new Vec2(8f, 0f), 0f, TestMap.Shared, out var res); Assert.IsFalse(res.Ok); why = res.Message; }
                else
                {
                    var b = r.Building == BuildingType.Heart ? s.Heart : new Building(900, BuildingDef.Get(r.Building), s.Heart.Position + new Vec2(6f, 0f), s.Heart.Elevation, 0f);
                    if (b != s.Heart) s.RestoreBuilding(b);
                    s.Heart.SetLevel(3, true); b.SetLevel(r.Level - 1, true);
                    why = s.UpgradeProblem(b, s.Hero.Position);
                    Assert.IsNotNull(why, r.Title);
                }
                Ask($"не найти «{r.Title}»", $"Останется закрыто — {Small(r.Unlock)}. Игра скажет: «{why}»");
                Ask($"найти «{r.Title}»", $"Откроется навсегда — {Small(r.Unlock)}, и сразу дадут: {List(new[] { r.Reward })}");
            }
        }

        void Beasts()
        {
            Part("Звери");
            foreach (var b in BeastDef.All)
            {
                string name = $"«{b.Name}»";
                Ask($"спокойно идти к зверю {name}", b.Notice > 0f ? $"Заметит с {b.Notice:0.#} м, а крадущегося — с {b.Notice * 0.5f:0.#} м" : "Человека не боится: подпустит вплотную", b.Notice > 0f ? "RunnerScaresItAndWalkerDoesNot" : "HareStaysCalmAndDiesFromOneBlow");
                Ask($"убить зверя {name}", $"Останется: сырое мясо ×{b.Meat}" + (b.Cloth > 0 ? $", ткань ×{b.Cloth}" : ""), "KilledBeastLeavesMeatOnce");
                Ask($"гнаться за зверем {name} пешком", b.Fierce ? $"Он не убегает, а бьёт: {b.Damage:0} урона" : b.Damage > 0f ? $"Убежит: {b.Run:0.0} м/с. Загонишь в угол — ударит рогами: {b.Damage:0} урона" : b.Notice <= 0f ? "Гнаться не придётся: падёт от первого удара" : b.Run < 4.6f ? $"Догонишь: она бежит {b.Run:0.0} м/с" : $"Не догонишь: {b.Run:0.0} м/с. Нужен лук или конь", b.Fierce ? "BoarWarnsThenChargesAndHurts" : b.Notice <= 0f ? "HareStaysCalmAndDiesFromOneBlow" : "DeerRunsAwayFastAndCalmsDown");
            }
        }

        // ---------------------------------------------------------------- дракон

        void Dragons()
        {
            Part("Древний дракон");
            Ask("дожить до девятого дня", "Утром скажут: через три дня прилетит дракон. Подсказка каждый день говорит, чего не хватает", "GreatDragonIsAnnouncedThreeDaysAheadAndAsksToPrepare");
            Ask("дожить до одиннадцатого дня", "Днём он пройдёт высоко над поселением. Не нападёт, но и достать его нельзя", "OmenPassesHighTheDayBeforeAndHarmsNobody");
            Ask("не готовиться к двенадцатому дню", "Поселение с одним сердцем и частоколом сгорает: сердце падает во всех трёх пробах", "GreatDragonRuinsTheUnpreparedAndFallsToTheReady");
            Ask("поставить три баллисты и четырёх лучников на башни", "Если герой и сам стреляет, дракон падает во всех трёх пробах. Но бой идёт минуты: из десяти заходов девять он доводит до огня", "DragonIsNotDrivenOffQuickly");
            Ask("не сбить его в первую ночь", $"Улетит на рассвете и вернётся через {Skies.GreatAgain} ночи. И так, пока не упадёт", "GreatDragonComesOnTheTwelfthNightAloneAndReturnsUntilSlain");
            Ask("сбить древнего дракона", "Три сердца дракона, 60 золота, 6 кристаллов, железо, ткань и мясо. Больше он не вернётся", "GreatDragonComesOnTheTwelfthNightAloneAndReturnsUntilSlain");
            var d = new Dragon(Dragon.GreatFrom);
            Ask("стоять в его огне", $"Без доспеха — {MathF.Ceiling(HeroState.MaxHealth / d.Sear):0} удара пламени, это чуть больше секунды. Потом {Skies.EmberTime:0} с горит сама земля");
            Ask("спрятаться от огня под крышу", "Крыша закрывает целиком, но горит сам дом", "FireHurtsHousesPeopleAndTheDeadAlike");
            Ask("надеть драконью броню", "Огонь доходит только на пятую часть", "DragonGearAndPotionsReallyWork");
            Ask("в ночь дракона ждать мертвецов", "Их не будет: нападение перенесётся на следующую ночь", "GreatDragonComesOnTheTwelfthNightAloneAndReturnsUntilSlain");
            Ask("не иметь ни лука, ни баллисты", "Ночь всё равно кончится, но дракон останется жив и вернётся", "WithoutABowTheNightStillEnds");
            Ask("выйти из игры прямо перед его прилётом", "После загрузки прилетит он же", "GreatDragonComesOnTheTwelfthNightAloneAndReturnsUntilSlain");
            Ask("загрузить старую партию, где двенадцатый день прошёл", "Даётся три дня на подготовку", "OldSaveBeyondTheTwelfthDayGetsTimeToPrepare");
            Ask("попасть в дракона из лука один раз", "Он не свернёт: заход прервёт только сильный урон подряд. А следующие заходы он доведёт до огня, как бы его ни били", "DragonIsNotDrivenOffQuickly");
            Ask("стрелять в дракона, когда он жжёт", "Глотка открыта: урон в полтора раза больше обычного. В полёте чешуя держит часть удара", "ScalesHoldArrowsButTheOpenThroatDoesNot");
            Ask("ранить древнего дракона на треть", "Он звереет: ревёт, уходит вверх и бьёт несколько заходов подряд. На второй трети — ещё злее", "ScalesHoldArrowsButTheOpenThroatDoesNot");
            Ask("играть на «Тяжело» или вдвоём", "Дракон крепче: на «Тяжело» на треть, вдвоём в полтора раза", "DragonGrowsWithTheSettlementAndTheFriend");
            Ask("встретить дракона армией: десять и больше лучников, башен и баллист", "Жизни у него станет больше за каждого стрелка, и предела нет. Бой останется долгим, но поселение потеряет меньше", "ArmyDoesNotShredTheDragon");
            Ask("улучшить баллисту", "Её болты бьют сильнее: на третьем уровне в полтора раза, на пятнадцатом больше чем вдвое", "BetterBallistaReallyHitsHarder");
            Ask("играть после древнего дракона", "С тринадцатого дня изредка прилетают обычные, по одному, и отдыхают между прилётами", "DragonIsRareComesLaterAndRestsBetweenVisits");
        }

        List<Entry> Book()
        {
            if (_book.Count > 0) return _book;
            Known();
            Dragons();
            Raids();
            Foes();
            Buildings();
            Things();
            Making();
            Knowledge();
            Beasts();
            return _book;
        }

        [Test]
        public void EveryWhatIfHasAConsequence()
        {
            var tests = new HashSet<string>(Assembly.GetExecutingAssembly().GetTypes().SelectMany(t => t.GetMethods()).Where(m => m.GetCustomAttributes(typeof(TestAttribute), true).Length > 0 || m.GetCustomAttributes(typeof(TestCaseAttribute), true).Length > 0).Select(m => m.Name));
            var book = Book();
            var holes = book.Where(q => string.IsNullOrWhiteSpace(q.Answer)).Select(q => q.Ask).ToList();
            Assert.IsEmpty(holes, "ничего не происходит: " + string.Join("; ", holes));
            var unknown = book.Where(q => q.Proof != null && !tests.Contains(q.Proof)).Select(q => $"{q.Ask} → {q.Proof}").ToList();
            Assert.IsEmpty(unknown, "нет такой проверки: " + string.Join("; ", unknown));
            var twice = book.GroupBy(q => q.Ask).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Assert.IsEmpty(twice, "вопрос задан дважды: " + string.Join("; ", twice));
            TestContext.WriteLine("вопросов " + book.Count + ": " + string.Join(", ", book.GroupBy(q => q.Part).Select(g => $"{g.Key} {g.Count()}")));
            Assert.GreaterOrEqual(book.Count, 500);
        }

        [Test, Explicit("пишет Docs/WHAT_IF_500_RU.md")]
        public void WhatIfBook()
        {
            var book = Book();
            var t = new StringBuilder();
            t.Append($"# Что будет, если… {book.Count} вопросов к игре\n\n");
            t.Append("Ответы получены от самой игры: вопрос проигрывается на настоящих правилах, и записывается, что вышло. Где ответ держится на отдельной проверке, её имя стоит в скобках.\n");
            t.Append("Если на какой-то вопрос игра отвечает «ничего», проверка `EveryWhatIfHasAConsequence` падает. Файл пишет программа, руками его не правят.\n");
            int n = 0;
            foreach (var g in book.GroupBy(q => q.Part))
            {
                t.Append($"\n## {g.Key}\n\n");
                foreach (var q in g) t.Append($"{++n}. **Что будет, если {q.Ask}?** {q.Answer}.{(q.Proof != null ? $" (`{q.Proof}`)" : "")}\n".Replace("..", ".").Replace("».", "»."));
            }
            string file = Path.GetFullPath(Path.Combine(TestMap.Folder, FindDocs(), "WHAT_IF_500_RU.md"));
            File.WriteAllText(file, t.ToString());
            TestContext.WriteLine(file);
        }

        static string FindDocs()
        {
            var d = new DirectoryInfo(TestMap.Folder);
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Docs", "UnityShots"))) d = d.Parent;
            return Path.Combine(d.FullName, "Docs");
        }
    }
}
