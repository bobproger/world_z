using System;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Рубка и добыча камня. Герой сперва встаёт на своё место — так, чтобы лезвие в миг контакта пришло в дно зарубки, — а потом бьёт.
    /// Работа засчитывается ровно в этот миг, поэтому каждый удар виден: клин в стволе, осколок от камня.
    /// </summary>
    public sealed partial class HeroActor
    {
        const float StepPace = 2.7f, StepTime = 1.1f, Slack = 0.3f;

        readonly Wounds _wounds;
        readonly AnimationClip[] _strokes;
        readonly Transform _spine;
        WorkAim _aim;
        HarvestTarget _work;
        bool _stepping, _struck, _enough;
        int _turn;
        float _lean, _leanNow, _pace;

        /// <summary>Удар дошёл: запись карты, камень ли это, результат.</summary>
        public event Action<VhmpRecord, bool, HarvestResult> Chopped;

        bool StartWork(in HarvestTarget target)
        {
            var h = _s.Hero;
            // Рука берёт лучший инструмент из сумки.
            _s.EquipFor(target.Rock);
            if (_work.Exists && _work.Record.Id.Key != target.Record.Id.Key) _turn = 0;
            if (!_wounds.Aim(target.Record, target.Rock, h.Position, h.Tool, _turn, out _aim)) return false;
            if (!h.TrySpend(WorkStroke.Stamina)) { _buffer = 0f; Tired?.Invoke(); return false; }
            _buffer = 0f;
            _work = target;
            _mode = Mode.Work;
            _length = 0f;
            _struck = false;
            _pace = target.Rock ? WorkStroke.RockPace : WorkStroke.Pace;
            _player.StopUpper(0.1f);
            _stepping = Vec2.Distance(_aim.Place, h.Position) > Slack;
            if (!_stepping) Swing();
            return true;
        }

        void Swing()
        {
            _stepping = false;
            _length = 0f;
            _velocity = new Vec2(0f, 0f);
            _lean = _aim.Lean;
            _player.Play(_strokes[_aim.Stroke], 0.11f, 0f);
        }

        void Work(float dt, Controls c, float tilt, Vec2 course)
        {
            var h = _s.Hero;
            _sinceAttack = 0f;
            var left = _aim.Place - h.Position;
            if (_stepping)
            {
                // Передумал — просто идёт дальше: удара ещё не было.
                if (tilt > 0.35f || c.Block || c.Jump) { StopWork(0.12f); return; }
                _length += dt;
                float d = left.Length;
                h.Yaw = Angles.MoveTowards(h.Yaw, d > 0.9f ? left.Yaw : _aim.Yaw, 620f * dt);
                if (d > 0.07f && _length < StepTime) { _velocity = left * (Mathf.Min(StepPace, d / Mathf.Max(dt, 1e-3f)) / d); return; }
                Swing();
                return;
            }
            _length += dt * _pace;
            if (!_struck)
            {
                // Последние сантиметры — вместе с замахом: ступни переставляются, а не едут.
                float time = Mathf.Max(dt, (WorkStroke.Contact - _length) / _pace);
                _push = Vec2.ClampLength(left * Mathf.Min(1f, dt / time), 1.6f * dt);
                h.Yaw = Angles.MoveTowards(h.Yaw, _aim.Yaw, 620f * dt);
                if (_length >= WorkStroke.Contact) { _struck = true; Land(); if (_mode != Mode.Work) return; }
            }
            _player.Time = _length;
            if (_struck && _length > WorkStroke.Stuck && (tilt > 0.35f || c.Block || c.Jump)) { StopWork(0.2f); return; }
            bool again = !_enough && (_buffer > 0f || c.AttackHeld);
            // Другим движением можно начать раньше: позы стыкуются. То же самое движение доигрывает до конца.
            bool same = _work.Rock || !again;
            if (_length < (same ? WorkStroke.Length : WorkStroke.Chain)) return;
            if (again && StartAttack()) return;
            StopWork(0.22f);
        }

        void Land()
        {
            var r = _work.Rock ? _s.HitRock(_work.Record.Id, _map.NameOf(_work.Record), _work.Record.Scale) : _s.HitTree(_work.Record.Id, _map.NameOf(_work.Record), _work.Record.Scale);
            _turn++;
            if (r.Hit) Chopped?.Invoke(_work.Record, _work.Rock, r);
            if (!r.Hit || r.Finished)
            {
                // Следующую цель удержанная кнопка сама не берёт: дерево должно упасть, а игрок — это увидеть.
                _work = default;
                _enough = true;
            }
        }

        void StopWork(float fade)
        {
            _velocity = new Vec2(0f, 0f);
            EndAction(fade);
        }

        /// <summary>Наклон корпуса к резу: рез выше или ниже обычного, а клип один. Добавляется поверх позы, когда она уже посчитана.</summary>
        void Bend(float dt)
        {
            float want = _mode == Mode.Work && !_stepping ? _lean : 0f;
            _leanNow = Mathf.MoveTowards(_leanNow, want, 62f * dt);
            if (Mathf.Abs(_leanNow) < 0.05f || _spine == null) return;
            _spine.rotation = Quaternion.AngleAxis(_leanNow, _visual.Pivot.right) * _spine.rotation;
        }

        HarvestTarget FindHarvest()
        {
            var h = _s.Hero;
            // Начатое дерево важнее соседнего: удары не перескакивают.
            if (_work.Exists && Standing(_work) && Vec2.Distance(_work.Position, h.Position) - _work.Radius < 1.6f && Mathf.Abs(Angles.Delta(h.Yaw, (_work.Position - h.Position).Yaw)) < 80f) return _work;
            var best = default(HarvestTarget);
            float bestScore = float.MaxValue;
            _trees.Clear();
            _rocks.Clear();
            _map.Nearby(h.Position, 7f, _trees, _rocks);
            void Consider(in VhmpRecord r, bool rock, bool stump, float radius, float bias)
            {
                float gap = Vec2.Distance(r.Position, h.Position) - radius;
                float turn = Mathf.Abs(Angles.Delta(h.Yaw, (r.Position - h.Position).Yaw));
                if (gap > 1.9f || turn > 115f) return;
                float score = gap + turn / 100f + bias;
                if (score >= bestScore) return;
                bestScore = score;
                best = new HarvestTarget { Exists = true, Rock = rock, Stump = stump, Record = r, Position = r.Position, Radius = radius };
            }
            foreach (var t in _trees)
            {
                var state = _s.Harvest.StateOf(t.Id);
                bool stump = state == HarvestState.Felled;
                if (state != HarvestState.Removed) Consider(t, false, stump, _map.SpeciesOf(t).Trunk * t.Scale, stump ? 0.7f : 0f);
            }
            foreach (var r in _rocks)
                if (_s.Harvest.StateOf(r.Id) != HarvestState.Removed) Consider(r, true, false, MapData.RockRadius(_map.NameOf(r)) * r.Scale * 0.85f, 0.25f);
            return best;
        }

        /// <summary>Стоит ли цель такой, какой её начали: упавшее дерево и убранный камень уже не цель.</summary>
        bool Standing(in HarvestTarget t) => _s.Harvest.StateOf(t.Record.Id) == (t.Stump ? HarvestState.Felled : HarvestState.Intact);
    }
}
