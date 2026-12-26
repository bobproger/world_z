using System;

namespace Kotd.Core
{
    /// <summary>
    /// Одно поручение: куда дойти и что там сделать. Работы складываются из поручений, поэтому новая профессия — это
    /// новый порядок поручений, а не новый мозг.
    /// </summary>
    public abstract class Errand
    {
        protected readonly GameSession S;
        protected readonly Villager V;
        protected Errand(GameSession s, Villager v) { S = s; V = v; }

        protected Settlement Folk => S.Folk;
        /// <summary>Чем занято поручение: двое не рубят одно дерево и не пашут одну ферму.</summary>
        public virtual object Target => null;
        /// <summary>Есть ли ещё смысл: дерево могли срубить, постройку — разрушить.</summary>
        public virtual bool Valid => true;
        public abstract Vec2 Spot { get; }
        /// <summary>Подходит на это расстояние: клип рассчитан так, что топор, молоток и руки достают до цели.</summary>
        public virtual float Close => 0.15f;
        /// <summary>Если ближе не подпускают, берётся за дело и отсюда. Дальше — цель недоступна.</summary>
        public virtual float Near => 0.6f;
        /// <summary>Куда смотреть за работой.</summary>
        public virtual Vec2 Face => Spot;
        public virtual VillagerAct Act => VillagerAct.None;
        /// <summary>Длина одного движения, с.</summary>
        public virtual float Beat => 1.5f;
        public virtual bool Run => false;
        /// <summary>Досуг: ради дела его бросают сразу.</summary>
        public virtual bool Idle => false;
        /// <summary>Середина движения: топор дошёл до ствола, ведро — до воды. true — поручение выполнено.</summary>
        public abstract bool Strike();
        public abstract string Going { get; }
        public abstract string Doing { get; }

        /// <summary>Точка у края постройки со стороны from, на расстоянии gap от неё, даже если from внутри пятна.</summary>
        public static Vec2 Edge(in Obb foot, Vec2 from, float gap)
        {
            var d = from - foot.Center;
            float u = Vec2.Dot(d, foot.Right), v = Vec2.Dot(d, foot.Forward), w = foot.HalfWidth + gap, h = foot.HalfDepth + gap;
            if (MathF.Abs(u) < w && MathF.Abs(v) < h)
            {
                // Изнутри выходим через ближайшую сторону.
                if (w - MathF.Abs(u) < h - MathF.Abs(v)) u = u < 0f ? -w : w;
                else v = v < 0f ? -h : h;
            }
            return foot.Center + foot.Right * Num.Clamp(u, -w, w) + foot.Forward * Num.Clamp(v, -h, h);
        }
    }

    /// <summary>Срубить дерево. Бревно падает на землю кучей и ждёт, пока его унесут.</summary>
    public sealed class ChopTree : Errand
    {
        /// <summary>Железный топор героя снимает 30 за 0,7 секунды, житель — 9 за две: он помощник, а не замена.</summary>
        public const float Damage = 9f;
        readonly VhmpRecord _tree;
        readonly Species _species;
        public ChopTree(GameSession s, Villager v, VhmpRecord tree, Species species) : base(s, v) { _tree = tree; _species = species; Target = tree.Id; }

        public override object Target { get; }
        public override bool Valid => S.Harvest.StateOf(_tree.Id) == HarvestState.Intact;
        public override Vec2 Spot => _tree.Position;
        public override float Close => _species.Trunk * _tree.Scale + 0.66f;
        public override float Near => _species.Trunk * _tree.Scale + 0.95f;
        public override VillagerAct Act => VillagerAct.Chop;
        public override float Beat => 2f;
        public override string Going => "Идёт к дереву";
        public override string Doing => "Рубит дерево";

        public override bool Strike()
        {
            var r = S.Harvest.HitTree(_tree.Id, _species.Trunk * _tree.Scale, Damage);
            if (r.Finished) S.Harvest.Root(_tree.Id, _tree.Position);
            Folk.OnTreeStruck(V, _tree, r, Damage);
            // Ledger уже выдал эту щепу. Она должна стать частью мира сейчас, а не исчезнуть вместе с поручением.
            if (!r.Yield.IsEmpty) S.Drop(r.Yield, V.Position, V.Elevation);
            return r.Finished;
        }
    }

    /// <summary>Разбить валун: камень и руда падают кучей и ждут, пока их унесут.</summary>
    public sealed class BreakRock : Errand
    {
        public const float Damage = 8f;
        readonly VhmpRecord _rock;
        readonly float _size;
        public BreakRock(GameSession s, Villager v, VhmpRecord rock, float size) : base(s, v) { _rock = rock; _size = size; Target = rock.Id; }

        public override object Target { get; }
        public override bool Valid => S.Harvest.StateOf(_rock.Id) == HarvestState.Intact;
        public override Vec2 Spot => _rock.Position;
        public override float Close => _size + 0.6f;
        public override float Near => _size + 1.05f;
        public override VillagerAct Act => VillagerAct.Hammer;
        public override float Beat => 2f;
        public override string Going => "Идёт за камнем";
        public override string Doing => "Бьёт камень";

        public override bool Strike()
        {
            var r = S.Harvest.HitRock(_rock.Id, _size, Damage);
            Folk.OnRockStruck(V, _rock, r, Damage);
            // Куча сохраняется и синхронизируется обычным путём; повторный вход в работу не теряет осколки.
            if (!r.Yield.IsEmpty) S.Drop(r.Yield, V.Position, V.Elevation);
            if (!r.Finished) return false;
            int iron = HarvestLedger.RockIron(S.Seed, _rock.Id, Tool.Pickaxe);
            if (iron > 0) S.Drop(new ItemStack(ItemId.Iron, iron), V.Position, V.Elevation);
            return true;
        }
    }

    /// <summary>Поднять с земли столько, сколько унесут руки. Чужое поднимает только с пустыми руками.</summary>
    public sealed class TakePile : Errand
    {
        readonly Pile _pile;
        readonly ItemId _item;
        readonly int _load;
        public TakePile(GameSession s, Villager v, Pile pile, ItemId item, int load) : base(s, v) { _pile = pile; _item = item; _load = load; }

        public override object Target => _pile;
        public override bool Valid => S.Piles.Contains(_pile);
        public override Vec2 Spot => _pile.Position;
        public override float Close => 0.5f;
        public override float Near => 0.9f;
        public override VillagerAct Act => VillagerAct.Take;
        public override float Beat => 1.4f;
        public override string Going => _item == ItemId.Wood ? "Идёт за дровами" : _item == ItemId.Stone ? "Идёт за камнем" : "Идёт за вещами";
        public override string Doing => _item == ItemId.Wood ? "Собирает дрова" : "Собирает вещи";

        public override bool Strike()
        {
            int have = V.Carried.Item == _item ? V.Carried.Count : 0;
            int took = S.TakeFromPile(_pile, _item, _load - have);
            if (took > 0) V.Carried = new ItemStack(_item, have + took);
            return true;
        }
    }

    /// <summary>Отнести груз: в ближайшее хранилище со свободным местом, а если его нет — сложить у сердца.</summary>
    public sealed class Deliver : Errand
    {
        readonly Building _depot;
        public Deliver(GameSession s, Villager v, Building depot) : base(s, v) { _depot = depot; }

        public override object Target => _depot;
        public override bool Valid => _depot.IsAlive && !V.Carried.IsEmpty;
        bool Store => _depot.Storage != null;
        public override Vec2 Spot => Store ? Edge(_depot.Footprint, V.Position, 0.55f) : Folk.Yard;
        public override float Close => Store ? 0.15f : 0.5f;
        public override float Near => Store ? 0.8f : 1.3f;
        public override Vec2 Face => _depot.Position;
        public override VillagerAct Act => VillagerAct.Put;
        public override float Beat => 1.4f;
        /// <summary>В сумерках и ночью с грузом бежит: мертвецы не ждут.</summary>
        public override bool Run => S.Cycle.Phase != DayPhase.Day || S.Cycle.Evening(Settlement.HideBefore);
        public override string Going => "Несёт: " + Items.Name(V.Carried.Item).ToLowerInvariant();
        public override string Doing => Store ? "Складывает" : "Складывает у сердца";

        public override bool Strike()
        {
            var s = V.Carried;
            int left = Store ? _depot.Storage.Add(s.Item, s.Count) : 0;
            if (!Store) S.Drop(s, Folk.Yard, S.Heart.Elevation);
            V.Carried = left > 0 ? new ItemStack(s.Item, left) : default;
            return true;
        }
    }

    /// <summary>Поставить то, что наметил игрок. Материалы списываются с первым ударом молотка.</summary>
    public sealed class RaisePlan : Errand
    {
        readonly Plan _plan;
        public RaisePlan(GameSession s, Villager v, Plan plan) : base(s, v) { _plan = plan; }

        public override object Target => _plan;
        public override bool Valid => Folk.Plans.Contains(_plan) && (_plan.Paid || S.Resources().Has(_plan.Site.Def.Cost));
        public override Vec2 Spot => Edge(_plan.Site.Footprint, V.Position, 0.62f);
        public override Vec2 Face => _plan.Site.Footprint.Closest(V.Position);
        public override VillagerAct Act => VillagerAct.Hammer;
        public override float Beat => 1.2f;
        public override string Going => "Идёт строить";
        public override string Doing => $"Строит: {_plan.Site.Def.Name.ToLowerInvariant()}, {_plan.Progress * 100f:0}%";

        public override bool Strike()
        {
            if (!_plan.Paid)
            {
                if (!S.Resources().Spend(_plan.Site.Def.Cost)) return true;
                _plan.Paid = true;
            }
            _plan.Progress = MathF.Min(1f, _plan.Progress + Beat / _plan.Labour);
            // Готовую постройку не ставят на голову тому, кто стоит внутри пятна: молоток просто ждёт.
            return _plan.Progress >= 1f && S.FinishPlan(_plan);
        }
    }

    /// <summary>Чинить повреждённое: каждая четверть прочности стоит столько же, сколько у героя.</summary>
    public sealed class Mend : Errand
    {
        const int Blows = 5;
        readonly Building _b;
        int _blow;
        public Mend(GameSession s, Villager v, Building b) : base(s, v) { _b = b; }

        public override object Target => _b;
        public override bool Valid => _b.IsAlive && _b.Health < _b.MaxHealth && S.Resources().Has(_b.RepairCost);
        public override Vec2 Spot => Edge(_b.Footprint, V.Position, 0.62f);
        public override Vec2 Face => _b.Footprint.Closest(V.Position);
        public override VillagerAct Act => VillagerAct.Hammer;
        public override float Beat => 1.2f;
        public override string Going => "Идёт чинить";
        public override string Doing => "Чинит: " + _b.Def.Name.ToLowerInvariant();

        public override bool Strike()
        {
            if (++_blow < Blows) return false;
            _blow = 0;
            return !S.Repair(_b, out _) || _b.Health >= _b.MaxHealth;
        }
    }

    /// <summary>
    /// Работать на ферме: растит грядки мотыгой, а созревшее собирает и уносит. Полторы минуты на порцию еды, политая даёт вдвое больше.
    /// Рост хранит сама ферма, поэтому прерванная работа не пропадает.
    /// </summary>
    public sealed class TendFarm : Errand
    {
        const int Digs = 40, Picks = 4;
        /// <summary>Уносит за раз столько.</summary>
        public const int Load = 4;
        readonly Building _farm;
        int _dig;
        int _pick;
        bool _watered;
        bool Ripe => Garden.Ripe(_farm);
        public TendFarm(GameSession s, Villager v, Building farm) : base(s, v) { _farm = farm; }

        public override object Target => _farm;
        public override bool Valid => _farm.IsAlive;
        /// <summary>Стоит на проходе между грядками и идёт вглубь; поворачивается то к левой грядке, то к правой.</summary>
        public override Vec2 Spot => _farm.Footprint.Point(0f, 0.62f - 0.42f * (_dig / 10 % 4));
        public override float Near => 0.6f;
        public override Vec2 Face => _farm.Footprint.Point(_dig / 10 % 2 == 0 ? 0.55f : -0.55f, 0.62f - 0.42f * (_dig / 10 % 4));
        public override VillagerAct Act => Ripe ? VillagerAct.Take : VillagerAct.Dig;
        public override float Beat => Ripe ? 1.4f : 2.25f;
        public override string Going => "Идёт на ферму";
        public override string Doing => Ripe ? "Собирает урожай" : _watered ? "Растит еду, грядки политы" : "Растит еду, воды нет";

        public override bool Strike()
        {
            _farm.Tended = 5f;
            if (Ripe)
            {
                // Собирает, переходя по грядке: на глазах, а не за один взмах.
                _dig = (_dig + 10) % Digs;
                if (++_pick < Picks) return false;
                _pick = 0;
                _farm.WorkProgress = 0f;
                V.Carried = new ItemStack(ItemId.Food, Load);
                return true;
            }
            if (_dig == 0) _watered = Folk.Consume(ItemId.Water);
            _farm.WorkProgress = MathF.Min(1f, _farm.WorkProgress + S.Climate.Growth / (_watered || S.Climate.Waters ? Garden.Wet : Garden.Dry));
            _dig = (_dig + 1) % Digs;
            return false;
        }
    }

    /// <summary>Вынуть рыбу из верши у берега и отнести в хранилище.</summary>
    public sealed class EmptyTrap : Errand
    {
        public const int Load = 4;
        readonly Building _trap;
        public EmptyTrap(GameSession s, Villager v, Building trap) : base(s, v) { _trap = trap; }
        public override object Target => _trap;
        public override bool Valid => _trap.IsAlive && _trap.Storage.Count(ItemId.Food) > 0;
        public override Vec2 Spot => Edge(_trap.Footprint, V.Position, 0.5f);
        public override float Near => 0.9f;
        public override Vec2 Face => _trap.Position;
        public override VillagerAct Act => VillagerAct.Put;
        public override float Beat => 1.4f;
        public override string Going => "Идёт к верше за рыбой";
        public override string Doing => "Вынимает рыбу";
        public override bool Strike()
        {
            int have = V.Carried.Item == ItemId.Food ? V.Carried.Count : 0, n = Math.Min(Math.Max(0, Load - have), _trap.Storage.Count(ItemId.Food));
            if (n > 0 && _trap.Storage.Remove(ItemId.Food, n)) V.Carried = new ItemStack(ItemId.Food, have + n);
            return true;
        }
    }

    /// <summary>Взять из хранилища то, чему там не место. Дальше груз уходит обычным порядком: туда, где ему лежать.</summary>
    public sealed class Carry : Errand
    {
        readonly Building _from;
        readonly ItemId _item;
        readonly int _load;
        public Carry(GameSession s, Villager v, Building from, ItemId item, int load) : base(s, v) { _from = from; _item = item; _load = load; Target = Key(from); }
        /// <summary>Свой ключ, а не сама постройка: пока один копает, другой может выносить.</summary>
        public static object Key(Building b) => "haul" + b.Id;
        public override object Target { get; }
        public override bool Valid => _from.IsAlive && V.Carried.IsEmpty && _from.Storage.Count(_item) > 0;
        public override Vec2 Spot => _from.Def.Type == BuildingType.Mine ? _from.Position + Vec2.FromYaw(_from.Yaw) * (_from.Def.Depth * 0.5f + 0.55f) : Edge(_from.Footprint, V.Position, 0.55f);
        public override float Near => 0.9f;
        public override Vec2 Face => _from.Position;
        public override VillagerAct Act => VillagerAct.Take;
        public override float Beat => 1.4f;
        public override string Going => _from.Def.Type == BuildingType.Mine ? "Идёт в рудник за добычей" : "Наводит порядок на складе";
        public override string Doing => "Берёт: " + Items.Name(_item).ToLowerInvariant();
        public override bool Strike()
        {
            int n = Math.Min(_load, _from.Storage.Count(_item));
            if (n > 0 && _from.Storage.Remove(_item, n)) V.Carried = new ItemStack(_item, n);
            return true;
        }
    }

    /// <summary>Рабочий доходит до входа в шахту; каждый удар ускоряет добычу, пока вагонетка не заполнится.</summary>
    public sealed class DigMine : Errand
    {
        readonly Building _mine;
        public DigMine(GameSession s, Villager v, Building mine) : base(s, v) { _mine = mine; }
        public override object Target => _mine;
        public override bool Valid => S.Cycle.Phase == DayPhase.Day && S.MineHasRoom(_mine);
        public override Vec2 Spot => _mine.Position + Vec2.FromYaw(_mine.Yaw) * (_mine.Def.Depth * 0.5f + 0.55f);
        public override Vec2 Face => _mine.Position;
        public override VillagerAct Act => VillagerAct.Hammer;
        public override float Beat => 2.2f;
        public override string Going => "Идёт к руднику";
        public override string Doing => "Добывает руду";
        public override bool Strike() => !S.AdvanceMine(_mine, 5f);
    }

    /// <summary>Набрать воды там, где она есть на самом деле: у колодца или на берегу ручья.</summary>
    public sealed class FetchWater : Errand
    {
        public const int Load = 4;
        const int Dips = 3;
        readonly Spring _spring;
        int _dip;
        public FetchWater(GameSession s, Villager v, Spring spring) : base(s, v) { _spring = spring; }

        public override object Target => (object)_spring.Well ?? _spring;
        public override bool Valid => _spring.Well == null || _spring.Well.IsAlive;
        public override Vec2 Spot => _spring.Bank;
        public override float Near => 0.7f;
        public override Vec2 Face => _spring.Water;
        public override VillagerAct Act => VillagerAct.Draw;
        public override float Beat => 2f;
        public override string Going => $"Идёт к воде, {Vec2.Distance(V.Position, _spring.Bank):0} м";
        public override string Doing => "Набирает воду";

        public override bool Strike()
        {
            if (++_dip < Dips) return false;
            V.Carried = new ItemStack(ItemId.Water, Load);
            return true;
        }
    }

    /// <summary>Постоять, оглядеться и пойти дальше: прогулка без дела и обход стражника.</summary>
    public sealed class Stroll : Errand
    {
        readonly Vec2 _spot;
        readonly int _looks;
        readonly string _text;
        int _look;
        public Stroll(GameSession s, Villager v, Vec2 spot, int looks, string text, bool idle = false) : base(s, v) { _spot = spot; _looks = looks; _text = text; Idle = idle; }

        public override bool Idle { get; }

        public override Vec2 Spot => _spot;
        public override float Close => 0.4f;
        public override float Near => 0.9f;
        public override Vec2 Face => _spot + (_spot - (S.Heart != null ? S.Heart.Position : _spot + new Vec2(0f, 1f)));
        public override bool Strike() => ++_look >= _looks;
        public override string Going => _text;
        public override string Doing => _text;
    }

    /// <summary>Уйти навсегда: терпение кончилось. Пока идёт, его ещё можно накормить — тогда он вернётся к делам.</summary>
    public sealed class Depart : Errand
    {
        readonly Vec2 _spot;
        public Depart(GameSession s, Villager v, Vec2 spot) : base(s, v) { _spot = spot; }
        public override bool Valid => V.Leaving;
        public override Vec2 Spot => _spot;
        public override float Close => 1.5f;
        // Дальше не пускают вода или стены: всё равно ушёл.
        public override float Near => 25f;
        public override float Beat => 0.2f;
        public override bool Strike() { Folk.Gone(V); return true; }
        public override string Going => "Уходит: здесь голодно";
        public override string Doing => "Уходит: здесь голодно";
    }

    /// <summary>Дойти до повозки и сесть. Повозка могла отъехать: идёт к тому месту, где она сейчас.</summary>
    public sealed class BoardCart : Errand
    {
        readonly Cart _cart;
        public BoardCart(GameSession s, Villager v, Cart cart) : base(s, v) { _cart = cart; }

        public override object Target => _cart;
        public override bool Valid => S.Carts.All.Contains(_cart) && S.Carts.FreeBench(_cart) >= 0 && Vec2.Distance(_cart.Position, V.Position) < 120f;
        public override Vec2 Spot => _cart.Position - Vec2.FromYaw(_cart.Yaw) * (_cart.Def.Length * 0.5f + 0.7f);
        public override float Close => 0.4f;
        public override float Near => 1.2f;
        public override Vec2 Face => _cart.Position;
        public override float Beat => 0.5f;
        public override bool Run => true;
        public override string Going => "Идёт к повозке";
        public override string Doing => "Садится в повозку";
        public override bool Strike() { S.Carts.Sit(V, _cart); return true; }
    }

    /// <summary>Ночью мирный житель прячется: в хижину, где есть место, иначе стоит у сердца.</summary>
    public sealed class TakeShelter : Errand
    {
        readonly Building _hut;
        public TakeShelter(GameSession s, Villager v, Building hut) : base(s, v) { _hut = hut; }

        public override object Target => _hut;
        public override bool Valid => _hut.IsAlive;
        public override Vec2 Spot => _hut.Door + Vec2.FromYaw(_hut.Yaw) * 0.9f;
        public override float Near => 0.6f;
        public override Vec2 Face => _hut.Position;
        public override float Beat => 0.4f;
        public override bool Run => true;
        public override string Going => "Бежит в хижину";
        public override string Doing => "Входит в хижину";
        public override bool Strike() { V.Brain.Enter(_hut, S); return true; }
    }

    /// <summary>Обставить свой дом: дойти до двери, а внутри мозг ведёт к месту новой вещи.</summary>
    public sealed class FurnishHome : Errand
    {
        readonly Building _hut;
        readonly BuildingDef _def;
        readonly Vec2 _at;
        readonly float _yaw;
        bool _done;
        public FurnishHome(GameSession s, Villager v, Building hut, BuildingDef def, Vec2 at, float yaw) : base(s, v) { _hut = hut; _def = def; _at = at; _yaw = yaw; }

        public override object Target => _hut;
        public override bool Valid => !_done && _hut.IsAlive;
        public override Vec2 Spot => _hut.Door + Vec2.FromYaw(_hut.Yaw) * 0.9f;
        public override float Near => 0.6f;
        public override Vec2 Face => _hut.Position;
        public override float Beat => 0.4f;
        public override string Going => "Идёт обставлять дом";
        public override string Doing => "Входит в хижину";
        public override bool Strike() { _done = true; V.Brain.Settle(_hut, _def, _at, _yaw); return true; }
    }

    /// <summary>Стражник бьётся: подходит к мертвецу и бьёт в контактной фазе, как все.</summary>
    public sealed class Fight : Errand
    {
        public const float Damage = 16f, Reach = 1.5f, Leash = 24f;
        /// <summary>Мечник учился и бьёт сильнее.</summary>
        const float Trained = 24f;
        /// <summary>Мирный, которого загнали в угол, бьёт чем попало.</summary>
        const float Desperate = 8f;
        readonly Enemy _enemy;
        readonly float _leash;
        readonly Func<Vec2> _centre;
        /// <summary>centre — место, от которого нельзя далеко уходить. null — сердце поселения.</summary>
        public Fight(GameSession s, Villager v, Enemy enemy, float leash = Leash, Func<Vec2> centre = null) : base(s, v) { _enemy = enemy; _leash = leash; _centre = centre; }

        /// <summary>Нарочно не занимает цель: на сильного мертвеца можно идти вдвоём.</summary>
        public override bool Valid => _enemy.Alive && S.Heart != null && Vec2.Distance(_enemy.Position, _centre != null ? _centre() : S.Heart.Position) < _leash + 6f;
        public override Vec2 Spot => _enemy.Position;
        public override float Close => _enemy.Def.Radius + Reach * 0.6f;
        public override float Near => _enemy.Def.Radius + Reach * 0.75f;
        public override VillagerAct Act => VillagerAct.Strike;
        public override float Beat => 1.3f;
        public override bool Run => true;
        public override string Going => "Идёт на мертвеца";
        public override string Doing => "Бьётся";

        public override bool Strike()
        {
            if (GameSession.CanStrike(V.Position, V.Yaw, _enemy.Position, _enemy.Def.Radius, Reach)) Folk.OnGuardStruck(V, _enemy, S.StrikeEnemy(_enemy, V.Job == Job.Swordsman ? Trained : V.Fighter ? Damage : Desperate, V.Position, V));
            // После каждого удара выбирает заново: рядом может стоять тот, кто опаснее.
            return true;
        }
    }
}
