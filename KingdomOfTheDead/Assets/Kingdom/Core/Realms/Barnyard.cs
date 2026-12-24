using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Куры во дворах городов: клюют, переходят с места на место и разбегаются из-под ног. Чужое хозяйство — их не бьют и не ловят,
    /// поэтому они не входят в правила, сохранение и сеть: у каждого игрока свои.
    /// </summary>
    public sealed class Barnyard
    {
        public readonly List<Beast> Hens = new List<Beast>();
        readonly Town _town;
        const float Room = 4.5f, Shy = 2.6f;

        public Barnyard(Town town)
        {
            _town = town;
            var rng = new Rng((ulong)(town.Key.Length * 7919 + 17));
            int yards = 0;
            foreach (var p in town.Pieces)
            {
                // Кормятся у сеновала и корыта: по корыту узнаём рабочий двор, по лавке — палисадник.
                string thing = TownYards.Name(p);
                if (thing != "Trough_01" && thing != "Sacks_01" || yards >= 4) continue;
                yards++;
                for (int i = 0; i < 3; i++)
                {
                    var at = p.At;
                    for (int k = 0; k < 12; k++) { at = p.At + Vec2.FromYaw(rng.Range(0f, 360f)) * rng.Range(1.2f, Room); if (!town.Solid(at, 0.3f)) break; }
                    if (town.Solid(at, 0.3f)) continue;
                    var hen = new Beast(Hens.Count + 1, BeastDef.Get(BeastKind.Hen), p.At, rng.NextULong()) { Position = at, Elevation = town.Elevation, Yaw = rng.Range(0f, 360f), Present = true, Goal = at };
                    hen.Next = rng.Range(0f, 4f);
                    Hens.Add(hen);
                }
            }
        }

        public void Tick(float dt, Vec2 hero)
        {
            foreach (var hen in Hens)
            {
                hen.StateTime += dt;
                hen.Next -= dt;
                bool scared = Vec2.SqrDistance(hen.Position, hero) < Shy * Shy;
                if (scared && hen.State != BeastState.Flee)
                {
                    float away = (hen.Position - hero).Yaw + hen.Dice.Range(-35f, 35f);
                    for (int i = 0; i < 8; i++)
                    {
                        // Впереди стена или плетень — сворачивает.
                        hen.Goal = hen.Position + Vec2.FromYaw(away) * 3.4f;
                        if (Free(hen.Position, hen.Goal)) break;
                        away += 45f;
                    }
                    if (Free(hen.Position, hen.Goal)) hen.Turn(BeastState.Flee); else hen.Goal = hen.Position;
                }
                var way = hen.Goal - hen.Position;
                float left = way.Length;
                float pace = hen.State == BeastState.Flee ? hen.Def.Run : hen.State == BeastState.Walk ? hen.Def.Walk : 0f;
                if (pace > 0f)
                {
                    if (left < 0.08f) { hen.Turn(BeastState.Graze); hen.Next = hen.Dice.Range(2.5f, 7f); hen.Speed = 0f; continue; }
                    hen.Speed = pace;
                    hen.Yaw += Num.Clamp(Angles.Delta(hen.Yaw, way.Yaw), -420f * dt, 420f * dt);
                    hen.Position += way * (MathF.Min(left, pace * dt) / left);
                    continue;
                }
                hen.Speed = 0f;
                if (hen.Next > 0f) continue;
                hen.Next = hen.Dice.Range(2.5f, 7f);
                if (hen.State == BeastState.Graze && hen.Dice.Chance(0.35f)) { hen.Turn(BeastState.Idle); hen.Next = hen.Dice.Range(0.8f, 2f); continue; }
                var to = hen.Home + Vec2.FromYaw(hen.Dice.Range(0f, 360f)) * hen.Dice.Range(0.8f, Room);
                if (Free(hen.Position, to)) { hen.Goal = to; hen.Turn(BeastState.Walk); }
                else hen.Turn(BeastState.Graze);
            }
        }

        bool Free(Vec2 from, Vec2 to)
        {
            float far = Vec2.Distance(from, to);
            for (float s = 0.2f; s < far; s += 0.2f) if (_town.Solid(from + (to - from) * (s / far), 0.22f)) return false;
            return !_town.Solid(to, 0.22f);
        }
    }
}
