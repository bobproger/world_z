using System;

namespace Kotd.Core
{
    public enum Season { Spring = 0, Summer = 1, Autumn = 2, Winter = 3 }
    public enum Weather { Clear = 0, Cloudy = 1, Rain = 2, Snow = 3, Fog = 4, Wind = 5 }

    /// <summary>
    /// Время года и погода в этот миг. Считается из зерна партии, дня и времени: ничего не хранится и не пересылается,
    /// поэтому у обоих игроков и после загрузки погода одна и та же. Всё меняется плавно.
    /// </summary>
    public readonly struct Climate
    {
        public const int DaysPerSeason = 4;
        /// <summary>Погода за день меняется столько раз; ночь — ещё один отрезок.</summary>
        public const int Spells = 5;

        public readonly Season Season;
        public readonly Weather Weather;
        /// <summary>Доли, 0–1: сколько сейчас весны, осени и снега на земле.</summary>
        public readonly float Spring, Autumn, Snow;
        /// <summary>Сила, 0–1.</summary>
        public readonly float Clouds, Rain, Snowfall, Fog, Wind;

        Climate(Season season, Weather weather, float spring, float autumn, float snow, in Air air)
        {
            Season = season; Weather = weather; Spring = spring; Autumn = autumn; Snow = snow;
            Clouds = air.Clouds; Rain = air.Rain; Snowfall = air.Snowfall; Fog = air.Fog; Wind = air.Wind;
        }

        // ---------------------------------------------------------------- что меняется в игре

        /// <summary>Во сколько раз быстрее растёт огород.</summary>
        public float Growth => Num.Lerp(1f, 0.35f, Snow) * (1f + 0.5f * Rain) * (1f + 0.15f * Spring);
        /// <summary>Дождь поливает грядки сам.</summary>
        public bool Waters => Rain > 0.35f;
        /// <summary>В тумане и метели лучники видят ближе.</summary>
        public float Sight => 1f - 0.25f * MathF.Max(Fog, 0.6f * Snowfall);
        /// <summary>По снегу идти тяжелее — и живым, и мёртвым.</summary>
        public float Pace => 1f - 0.08f * Snow;

        public static string Name(Season s) => s == Season.Spring ? "Весна" : s == Season.Summer ? "Лето" : s == Season.Autumn ? "Осень" : "Зима";

        // ---------------------------------------------------------------- расчёт

        readonly struct Air
        {
            public readonly float Clouds, Rain, Snowfall, Fog, Wind;
            public Air(float clouds, float rain, float snowfall, float fog, float wind) { Clouds = clouds; Rain = rain; Snowfall = snowfall; Fog = fog; Wind = wind; }
            public static Air Lerp(in Air a, in Air b, float k) => new Air(Num.Lerp(a.Clouds, b.Clouds, k), Num.Lerp(a.Rain, b.Rain, k), Num.Lerp(a.Snowfall, b.Snowfall, k), Num.Lerp(a.Fog, b.Fog, k), Num.Lerp(a.Wind, b.Wind, k));
        }

        // Как часто бывает погода: ясно, облачно, дождь, снег, туман, ветер.
        static readonly int[][] Odds =
        {
            new[] { 34, 20, 24, 0, 9, 13 }, new[] { 56, 18, 13, 0, 3, 10 }, new[] { 22, 22, 26, 0, 14, 16 }, new[] { 26, 18, 0, 42, 6, 8 }
        };

        /// <summary>Часть дня 0–1 вместе с ночью: по ней идут и время года, и погода.</summary>
        static float Share(DayCycle c, GameConfig config) => c.Phase == DayPhase.Day ? 0.9f * Num.Clamp01(c.PhaseTime / config.DayLength)
            : c.Phase == DayPhase.Night ? 0.9f : c.Phase == DayPhase.Aftermath ? 0.92f : 0.92f + 0.08f * Num.Clamp01(c.PhaseTime / config.DawnLength);

        /// <summary>Какое время года в такой день с утра.</summary>
        public static Season Of(int day) => (Season)((Math.Max(1, day) - 1) / DaysPerSeason % 4);

        public static Climate At(int seed, DayCycle cycle, GameConfig config)
        {
            float year = (Math.Max(1, cycle.Day) - 1 + Share(cycle, config)) / DaysPerSeason;
            int whole = (int)MathF.Floor(year), now = whole % 4, next = (now + 1) % 4;
            // Последние полтора дня сезона он уже переходит в следующий.
            float turn = Num.SmoothStep(0.62f, 1f, year - whole);
            float Part(int s) => (s == now ? 1f - turn : 0f) + (s == next ? turn : 0f);

            int spell = (cycle.Day - 1) * (Spells + 1) + Spells;
            float fresh;
            if (cycle.Phase == DayPhase.Day)
            {
                float at = Num.Clamp01(cycle.PhaseTime / config.DayLength) * Spells;
                int k = Math.Min(Spells - 1, (int)at);
                spell += k - Spells;
                fresh = Num.SmoothStep(0f, 0.2f, at - k);
            }
            else fresh = cycle.Phase == DayPhase.Night ? Num.SmoothStep(0f, 25f, cycle.PhaseTime) : 1f;
            var weather = Pick(seed, spell);
            var air = Of(seed, spell, weather);
            if (fresh < 1f && spell > 0) air = Air.Lerp(Of(seed, spell - 1, Pick(seed, spell - 1)), air, fresh);
            return new Climate((Season)(turn > 0.5f ? next : now), weather, Part(0), Part(2), Part(3), air);
        }

        static Weather Pick(int seed, int spell)
        {
            // Первое утро всегда ясное.
            if (spell < 2) return Weather.Clear;
            float year = (spell + 0.5f) / ((Spells + 1) * DaysPerSeason);
            int season = (int)MathF.Floor(year + 0.19f) % 4;
            var odds = Odds[season];
            int roll = Rng.For(seed, "weather", spell).RangeInclusive(0, 99);
            for (int i = 0; i < odds.Length; i++) if ((roll -= odds[i]) < 0) return (Weather)i;
            return Weather.Clear;
        }

        static Air Of(int seed, int spell, Weather w)
        {
            float k = Rng.For(seed, "force", spell).Range(0.65f, 1f);
            switch (w)
            {
                case Weather.Cloudy: return new Air(0.85f * k, 0f, 0f, 0.08f, 0.3f);
                case Weather.Rain: return new Air(1f, k, 0f, 0.25f, 0.55f * k);
                case Weather.Snow: return new Air(0.95f, 0f, k, 0.35f * k, 0.3f);
                case Weather.Fog: return new Air(0.7f, 0f, 0f, k, 0.05f);
                case Weather.Wind: return new Air(0.45f, 0f, 0f, 0f, k);
                default: return new Air(0.1f * k, 0f, 0f, 0f, 0.2f);
            }
        }
    }

    public sealed partial class GameSession
    {
        Climate _climate; float _climateTime = -1f; int _climateDay; DayPhase _climatePhase;
        /// <summary>Время года и погода сейчас.</summary>
        public Climate Climate
        {
            get
            {
                if (_climateTime != Cycle.PhaseTime || _climateDay != Cycle.Day || _climatePhase != Cycle.Phase)
                {
                    _climateTime = Cycle.PhaseTime; _climateDay = Cycle.Day; _climatePhase = Cycle.Phase;
                    _climate = Climate.At(Seed, Cycle, Config);
                }
                return _climate;
            }
        }
    }
}
