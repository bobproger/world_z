using System;

namespace Kotd.Core
{
    /// <summary>Личная метка одного известного места; не входит в GameSession, сейв или сетевой протокол.</summary>
    public sealed class LocalSiteRoute
    {
        public string Selected { get; private set; }
        public void Clear() => Selected = null;
        bool Find(GameSession s, string id, out MapPoint site)
        {
            if (s.Folk.Map != null && id != null)
                foreach (var p in s.Folk.Map.ExplorationSites)
                    if (p.Id == id && s.Explored.IsSeen(p.Position)) { site = p; return true; }
            site = default;
            return false;
        }

        public bool Choose(GameSession s, string id)
        {
            if (!Find(s, id, out _)) return false;
            Selected = id;
            return true;
        }

        public static string Direction(float delta)
        {
            float d = Angles.Delta(0f, delta);
            float a = MathF.Abs(d);
            return a < 25f ? "прямо" : a > 155f ? "назад" :
                a > 115f ? (d > 0 ? "правее назад" : "левее назад") :
                d > 0 ? "правее" : "левее";
        }

        public bool TryGuide(GameSession s, float cameraYaw, out string text)
        {
            text = "";
            if (!Find(s, Selected, out var site)) { Clear(); return false; }
            // Основная подсказка, ночная тревога и локальная угроза всегда важнее метки.
            if (!s.Hero.Alive || s.Heart == null || s.Cycle.Phase != DayPhase.Day ||
                s.Cycle.IsDusk || s.Raids.Warned || s.Lairs.Fight(s.Hero.Position, out _) != null)
                return false;
            var delta = site.Position - s.Hero.Position;
            if (delta.Length <= 12f) { Clear(); return false; }
            text = $"Метка: {delta.Length:0} м, {Direction(Angles.Delta(cameraYaw, delta.Yaw))}";
            return true;
        }
    }
}
