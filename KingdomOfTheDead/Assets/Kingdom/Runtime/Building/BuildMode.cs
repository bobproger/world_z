using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Свободная расстановка: полупрозрачная модель идёт за взглядом камеры, зелёная — можно, красная — нельзя.
    /// Ресурсы списывает партия и только по подтверждению.
    /// </summary>
    public sealed class BuildMode
    {
        const float Near = 1.2f, Far = 12f;
        readonly GameContent _content;
        readonly GameMap _map;
        readonly GameSession _session;
        readonly OrbitCamera _camera;
        readonly Transform _root;
        Transform _ghost;
        ModelView _model;
        float _check, _yaw;
        Material _look;

        public bool Active { get; private set; }
        public BuildingDef Def { get; private set; }
        public PlacementResult Result { get; private set; }
        /// <summary>Место годится, и есть строитель: поставит сам, даже если материалов пока нет.</summary>
        public bool CanPlan => Moving == null && _session.Folk.CanPlan && (Result.Ok || Result.Error == PlacementError.NoResources || Result.Error == PlacementError.Creature);
        public Vec2 Position { get; private set; }
        /// <summary>Постройка, на которую смотрит игрок: её можно снести.</summary>
        public Building Pointed { get; private set; }

        public BuildMode(GameContent content, GameMap map, GameSession session, OrbitCamera camera, Transform parent)
        {
            _content = content; _map = map; _session = session; _camera = camera;
            _root = parent.Child("Превью постройки").transform;
        }

        /// <summary>Что переставляют; null — ставят новое.</summary>
        public Building Moving { get; private set; }

        /// <summary>Взять свою постройку и поставить её в другое место: бесплатно, с уровнем и вещами.</summary>
        public void Move(Building b)
        {
            Open(b.Def);
            Moving = b;
            Dress(b.Level);
            _yaw = b.Yaw;
            _check = 0f;
        }

        public void Open(BuildingDef def)
        {
            if (!Active) { _camera.Zoom = 1.5f; _camera.Pitch = Mathf.Max(_camera.Pitch, 27f); }
            Active = true;
            Select(def);
        }

        void Dress(int level)
        {
            Drop();
            _look = null;
            _ghost = _root.Child(Def.Name).transform;
            _model = new ModelView(_content.Building(Def.Type, level), _ghost, 2);
            _model.SetLod(Def.Type == BuildingType.Hut || Def.Type == BuildingType.Storage ? 1 : 0, false);
            Paint(_content.GhostBad);
        }

        public void Select(BuildingDef def)
        {
            Def = def;
            Moving = null;
            Dress(1);
            // Стена поворачивается лицом от игрока, остальное — фасадом к нему.
            _yaw = Mathf.Repeat(_camera.Yaw + (def.IsWall ? 0f : 180f), 360f);
            _check = 0f;
        }

        public void Close()
        {
            Active = false;
            _camera.Zoom = 1f;
            Pointed = null;
            Moving = null;
            Drop();
        }

        void Paint(Material look) { if (_look == look) return; _look = look; _model.SetMaterial(look); }
        void Drop() { if (_ghost != null) Object.Destroy(_ghost.gameObject); _ghost = null; }
        public void Rotate(float degrees) { _yaw = Mathf.Repeat(_yaw + degrees, 360f); _check = 0f; }

        /// <summary>Точное место: им пользуется автопрогон, игрок целится камерой.</summary>
        public Vec2? Override;
        public float Yaw { get => _yaw; set { _yaw = value; _check = 0f; } }

        public void Tick(float dt)
        {
            if (!Active) return;
            var hero = _session.Hero.Position;
            var aim = Override ?? Aim(hero);
            var p = aim;
            PlacementRules.SnapWall(Def, ref p, _yaw, _session.Buildings);
            Position = p;
            _check -= dt;
            if (_check <= 0f)
            {
                _check = 0.1f;
                if (Moving != null && !_session.Buildings.Contains(Moving)) { Close(); return; }
                Result = Moving != null ? _session.CheckMove(Moving, p, _yaw, _map) : _session.CheckPlacement(Def, p, _yaw, _map);
                Pointed = null;
                float best = 0.6f;
                // Внутри хижины сама хижина всегда ближе всего: там смотрят на мебель.
                var room = HutRoom.Around(_session.Hero.Position, _session.Buildings);
                if (Moving == null) foreach (var b in _session.Buildings)
                {
                    if (b == room) continue;
                    float d = b.Footprint.Distance(aim) - (b.Host != null ? 0.05f : 0f);
                    if (b.IsAlive && d < best) { best = d; Pointed = b; }
                }
            }
            Paint(Result.Ok ? _content.GhostGood : CanPlan ? _content.GhostPlan : _content.GhostBad);
            _ghost.SetPositionAndRotation(Vector3.Lerp(_ghost.position, p.ToWorld(Result.Elevation), _ghost.position == Vector3.zero ? 1f : 1f - Mathf.Exp(-22f * dt)), Space3.Facade(_yaw));
        }

        Vec2 Aim(Vec2 hero)
        {
            var ray = _camera.Camera.ViewportPointToRay(new Vector3(0.5f, 0.52f, 0f));
            var point = Physics.Raycast(ray, out var hit, 60f, Layers.GroundMask, QueryTriggerInteraction.Ignore) ? hit.point.ToMap() : hero + Vec2.FromYaw(_camera.Yaw) * Far;
            var d = point - hero;
            float min = Near + Mathf.Min(Def.Width, Def.Depth) * 0.5f, length = d.Length;
            if (length < 0.01f) return hero + Vec2.FromYaw(_camera.Yaw) * min;
            return hero + d * (Mathf.Clamp(length, min, Far) / length);
        }

        public bool Confirm(out string problem)
        {
            problem = null;
            if (!Active) return false;
            if (Moving != null)
            {
                bool moved = _session.Move(Moving, Position, _yaw, _map, out var place);
                Result = place;
                _check = 0f;
                if (moved) Close(); else problem = place.Message;
                return moved;
            }
            var built = _session.Build(Def, Position, _yaw, _map, out var result);
            Result = result;
            _check = 0f;
            if (built == null)
            {
                problem = result.Error == PlacementError.NoResources ? "Не хватает: " + _session.Resources().Missing(Def.Cost) : result.Message;
                return false;
            }
            return true;
        }

        /// <summary>Поручить строителям: место занято сразу, материалы спишутся, когда они возьмутся за дело.</summary>
        public bool Plan(out string problem)
        {
            problem = null;
            if (!Active) return false;
            var plan = _session.Mark(Def, Position, _yaw, _map, out var result);
            _check = 0f;
            if (plan != null) return true;
            if (!result.Ok) { Result = result; problem = result.Message; }
            return false;
        }
    }
}
