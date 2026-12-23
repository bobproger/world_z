using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Kotd.Core;
using Kotd.Game;
using UnityEngine;

namespace Kotd.DryRun
{
    /// <summary>
    /// Рассчитывает укрытия выживших: где в доме можно стоять и как оттуда выйти через дверь, не задев стен и мебели.
    /// Пишет Assets/Kingdom/Core/Villagers/HideoutTable.cs. Проверяется теми же коллайдерами, в которые упирается герой.
    /// </summary>
    static class Hideouts
    {
        const float Cell = 0.12f;
        static GameSession S => Program.Game.Play.Session;

        public static bool Run()
        {
            if (!Program.StartGame()) return false;
            var lines = new List<string>();
            int bad = 0;
            foreach (var house in VillagerDef.All.GroupBy(v => v.House))
            {
                var h = Program.Game.World.Map.Village.Find(b => b.Id == house.Key);
                S.Opened.Add(h.Id);
                S.Hero.Position = h.Position; S.Hero.Elevation = h.Elevation;
                Program.Game.Play.Hero.Place();
                for (int i = 0; i < 60; i++) Program.Frame();
                var room = new Room(h);
                var taken = new List<Vec2>();
                foreach (var v in house)
                {
                    var path = room.Hide(taken);
                    if (path == null) { Program.Say($"{v.Name}: в {h.Id} нет места: {room.Note}"); bad++; continue; }
                    taken.Add(path[0]);
                    room.Floor(path[0], out float y);
                    var c = CultureInfo.InvariantCulture;
                    string F(float x) => x.ToString("0.00", c) + "f";
                    float yaw = (path[1] - path[0]).Yaw;
                    lines.Add($"            new Hideout({v.Id}, {F(path[0].X)}, {F(path[0].Z)}, {F(y)}, {yaw.ToString("0", c)}f, {string.Join(", ", path.Select(p => F(p.X) + ", " + F(p.Z)))})");
                    float length = 0f;
                    for (int i = 1; i < path.Count; i++) length += Vec2.Distance(path[i], path[i - 1]);
                    Program.Say($"{v.Name}: {h.Id} {h.Model}, от двери {Vec2.Distance(path[0], h.Door):0.0} м, путь {length:0.0} м в {path.Count} точек, пол {y - h.Elevation:+0.00;-0.00} м, {room.Note}");
                }
            }
            if (bad > 0) return false;
            var sb = new StringBuilder("namespace Kotd.Core\n{\n    /// <summary>Рассчитано: dotnet run --project Tools/verify/DryRun -- hideouts. Править руками не нужно.</summary>\n    public sealed partial class Hideout\n    {\n        public static readonly Hideout[] All =\n        {\n");
            sb.Append(string.Join(",\n", lines)).Append("\n        };\n    }\n}\n");
            string file = Path.Combine("Assets", "Kingdom", "Core", "Villagers", "HideoutTable.cs");
            File.WriteAllText(file, sb.ToString());
            Program.Say("Записано: " + file);
            return true;
        }

        sealed class Room
        {
            readonly SettlementBuilding _h;
            readonly Obb _foot;
            readonly Vec2 _out;
            Vec2 _start;
            float _body = 0.27f;
            readonly Dictionary<(int, int), bool> _free = new();
            readonly Dictionary<(int, int), (float d, (int, int) from)> _reach = new();

            public Room(SettlementBuilding h)
            {
                _h = h;
                _foot = h.Footprint;
                // Наружу ведёт нормаль стены, а не направление из середины дома.
                _out = new[] { 0f, 90f, 180f, 270f }.Select(a => Vec2.FromYaw(_foot.Yaw + a)).OrderByDescending(d => Vec2.Dot(d, h.Outward)).First();
                // У крыльца может стоять бочка, а проём бывает уже: берём первую точку и ширину плеч, с которых дом открывается целиком.
                foreach (float body in new[] { 0.27f, 0.24f, 0.21f })
                    foreach (float away in new[] { 1.7f, 1.4f, 2f, 1.1f })
                        foreach (float aside in new[] { 0f, 0.4f, -0.4f })
                        {
                            _body = body;
                            _start = _h.Door + _out * away + new Vec2(_out.Z, -_out.X) * aside;
                            _free.Clear();
                            _reach.Clear();
                            if (!Free(_start, _body)) continue;
                            Flood();
                            if (Inside > 60) { Note = $"плечи {body * 2f:0.00} м, выход в {away:0.0} м"; return; }
                        }
                Note = $"внутрь не попасть, клеток {Inside}";
            }

            public string Note = "";
            int Inside => _reach.Keys.Count(c => _foot.Grow(-0.45f).Contains(At(c)));
            Vec2 At((int x, int z) c) => _start + new Vec2(c.x * Cell, c.z * Cell);

            public bool Floor(Vec2 p, out float y)
            {
                bool any = Physics.Raycast(p.ToWorld(_h.Elevation + 1.6f), Vector3.down, out var hit, 3.2f, Layers.SolidMask, QueryTriggerInteraction.Ignore);
                y = any ? hit.point.y : 0f;
                return any;
            }

            bool Free(Vec2 p, float radius)
            {
                if (!Floor(p, out float y) || Mathf.Abs(y - _h.Elevation) > 0.75f) return false;
                // Ступени крыльца и порог не мешают, поэтому снаружи нижний шар поднят до колена; внутри он ниже, чтобы не идти сквозь лавки.
                float knee = _foot.Grow(-0.3f).Contains(p) ? 0.32f : 0.6f;
                return !Physics.CheckSphere(p.ToWorld(y + radius + knee), radius, Layers.SolidMask, QueryTriggerInteraction.Ignore)
                    && !Physics.CheckSphere(p.ToWorld(y + 1.25f), radius, Layers.SolidMask, QueryTriggerInteraction.Ignore);
            }

            bool Free((int, int) c)
            {
                if (!_free.TryGetValue(c, out bool f)) _free[c] = f = Free(At(c), _body);
                return f;
            }

            void Flood()
            {
                var queue = new PriorityQueue<(int x, int z), float>();
                _reach[(0, 0)] = (0f, (0, 0));
                queue.Enqueue((0, 0), 0f);
                while (queue.TryDequeue(out var c, out float d))
                {
                    if (d > _reach[c].d + 1e-4f) continue;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if ((dx | dz) == 0) continue;
                            var n = (c.x + dx, c.z + dz);
                            var p = At(n);
                            if (!_foot.Grow(0.3f).Contains(p) && Vec2.Distance(p, _h.Door) > 1.9f || !Free(n)) continue;
                            if (dx != 0 && dz != 0 && (!Free((c.x + dx, c.z)) || !Free((c.x, c.z + dz)))) continue;
                            float next = d + (dx != 0 && dz != 0 ? 1.414f : 1f) * Cell;
                            if (_reach.TryGetValue(n, out var old) && old.d <= next + 1e-4f) continue;
                            _reach[n] = (next, c);
                            queue.Enqueue(n, next);
                        }
                }
            }

            /// <summary>Самый дальний от двери угол, где человеку просторно. Возвращает путь от него наружу.</summary>
            public List<Vec2> Hide(List<Vec2> taken)
            {
                foreach (float space in new[] { 0.45f, 0.38f, 0.32f })
                    foreach (var (c, r) in _reach.OrderByDescending(k => k.Value.d))
                    {
                        var p = At(c);
                        if (!_foot.Grow(-0.45f).Contains(p) || taken.Any(t => Vec2.Distance(t, p) < 1.2f) || !Free(p, space)) continue;
                        return Path(c);
                    }
                return null;
            }

            List<Vec2> Path((int, int) c)
            {
                var cells = new List<Vec2>();
                for (var at = c; ; at = _reach[at].from) { cells.Add(At(at)); if (at == (0, 0)) break; }
                // Натянуть путь: лишние точки убираются, пока прямая между соседними свободна.
                var path = new List<Vec2> { cells[0] };
                for (int i = 0; i < cells.Count - 1;)
                {
                    int next = i + 1;
                    for (int j = cells.Count - 1; j > next; j--) if (Straight(cells[i], cells[j])) { next = j; break; }
                    path.Add(cells[next]);
                    i = next;
                }
                return path;
            }

            bool Straight(Vec2 a, Vec2 b)
            {
                float length = Vec2.Distance(a, b);
                for (float t = 0f; t <= length; t += 0.06f) if (!Free(a + (b - a) * (t / length), _body)) return false;
                return true;
            }
        }
    }
}
