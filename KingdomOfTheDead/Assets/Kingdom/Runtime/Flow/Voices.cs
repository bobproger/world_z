using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Речь героя и жителей. Герой слышен как свой голос, житель — с того места, где стоит. Одновременно говорит кто-то один.
    /// Записи лежат в Resources/KingdomAudio/Voice; если записи нет, никто не говорит, и ошибки тоже нет.
    /// </summary>
    public sealed class Voices
    {
        struct Line { public AudioClip Clip; public Villager Who; public float Pitch, Asked; }
        readonly GameSession _s;
        readonly AudioSource _own, _near;
        readonly Speech _rules = new Speech();
        readonly Queue<Line> _next = new Queue<Line>();
        readonly Dictionary<string, AudioClip[]> _takes = new Dictionary<string, AudioClip[]>();
        readonly Dictionary<string, int> _turn = new Dictionary<string, int>();
        Villager _speaker;
        float _time, _look, _morning, _low;
        int _hungryDay = -1, _coldDay = -1;
        bool _tamed, _brave = true;
        /// <summary>Для проверок: кто, что и нашлась ли запись.</summary>
        public static System.Action<string, bool> Said;

        public Voices(GameSession session, AudioSource own, AudioSource near)
        {
            _s = session; _own = own; _near = near;
            _near.maxDistance = 20f; _near.minDistance = 2.4f;
            Listen();
        }

        /// <summary>Все записи этой реплики этим голосом.</summary>
        AudioClip[] Takes(Voice voice, Cue cue)
        {
            string stem = voice + "_" + cue;
            if (_takes.TryGetValue(stem, out var known)) return known;
            var found = new List<AudioClip>();
            for (int i = 1; i <= 6; i++) { var c = Resources.Load<AudioClip>("KingdomAudio/Voice/" + stem + "_" + i.ToString("00")); if (c == null) break; found.Add(c); }
            return _takes[stem] = found.ToArray();
        }

        /// <summary>Записи идут по кругу со случайного места: подряд одно и то же не звучит.</summary>
        AudioClip Pick(Voice voice, Cue cue)
        {
            var takes = Takes(voice, cue);
            Said?.Invoke(voice + "_" + cue, takes.Length > 0);
            if (takes.Length == 0) return null;
            string stem = voice + "_" + cue;
            if (!_turn.TryGetValue(stem, out int i)) i = Random.Range(0, takes.Length);
            _turn[stem] = i + 1;
            return takes[i % takes.Length];
        }

        /// <summary>Говорит герой. first — перебить очередь: ждать некогда.</summary>
        public void Hero(Cue cue, bool first = false)
        {
            if (!first && !_rules.Allow(0, cue, _time)) return;
            var clip = Pick(Voice.Knight, cue);
            if (clip == null) return;
            if (first) { _next.Clear(); _own.Stop(); _near.Stop(); }
            _next.Enqueue(new Line { Clip = clip, Pitch = 1f, Asked = _time });
        }

        /// <summary>Говорит житель, если герой достаточно близко, чтобы услышать.</summary>
        public bool Folk(Villager v, Cue cue, float hearing = Speech.Hearing)
        {
            if (v == null || v.Health <= 0f || Vec2.Distance(v.Position, _s.Hero.Position) > hearing) return false;
            var voice = Speech.Of(v.Def);
            if (Takes(voice, cue).Length == 0 || _next.Count > 1 || !_rules.Allow(v.Def.Id, cue, _time)) return false;
            _next.Enqueue(new Line { Clip = Pick(voice, cue), Who = v, Pitch = Speech.Pitch(v.Def), Asked = _time });
            return true;
        }

        /// <summary>Приказ отдали из списка: ответ слышно, даже если человек далеко.</summary>
        public void Order(Villager v)
        {
            if (_next.Count > 0) return;
            var clip = Pick(Speech.Of(v.Def), Cue.Order);
            if (clip == null) return;
            _rules.Allow(v.Def.Id, Cue.Order, _time);
            bool close = Vec2.Distance(v.Position, _s.Hero.Position) < 10f;
            _next.Enqueue(new Line { Clip = clip, Who = close ? v : null, Pitch = Speech.Pitch(v.Def), Asked = _time });
        }

        Villager Nearest(float reach, System.Predicate<Villager> fits = null)
        {
            Villager best = null;
            foreach (var v in _s.Folk.People)
            {
                if (!v.Settled || v.Health <= 0f || fits != null && !fits(v)) continue;
                float d = Vec2.Distance(v.Position, _s.Hero.Position);
                if (d < reach) { reach = d; best = v; }
            }
            return best;
        }

        void Listen()
        {
            var s = _s;
            s.HeroDied += () => Hero(Cue.HeroDown, true);
            s.StatusChanged += status => { if (status == SessionStatus.Victory) Hero(Cue.Victory, true); else if (status == SessionStatus.Defeat) Hero(Cue.Defeat, true); };
            s.BuildingAdded += b =>
            {
                if (b.Def.Type == BuildingType.Heart) { Hero(Cue.Heart); return; }
                if (_s.Cycle.Phase != DayPhase.Night) Folk(Nearest(Speech.Hearing, v => v.Job == Job.Builder && Vec2.Distance(v.Position, b.Position) < 8f), Cue.Built);
            };
            s.BuildingRemoved += b =>
            {
                if (_s.Cycle.Phase != DayPhase.Night || b.IsAlive || b.Def.Type != BuildingType.Palisade && b.Def.Type != BuildingType.StoneWall && b.Def.Type != BuildingType.Gate) return;
                if (!Folk(Nearest(20f, v => Speech.Of(v.Def) == Voice.Bjarni), Cue.Breach, 20f)) Folk(Nearest(20f), Cue.Night, 20f);
            };
            s.Folk.Arrived += v => Folk(v, Cue.Arrive, 24f);
            s.Folk.Hurt += v => Folk(v, Cue.Hurt, 18f);
            // Накануне он только проходит высоко в небе: это предупреждение, а не бой.
            s.Sky.Came += d => { if (d.Omen) Hero(Cue.DragonSoon); else Hero(Cue.DragonCame, true); };
            s.Sky.Crashed += _ => Hero(Cue.DragonDown);
        }

        /// <summary>Ночь началась, наступил рассвет, стемнело: эти слова говорит герой.</summary>
        public void Phase(DayPhase phase)
        {
            if (phase == DayPhase.Night && _s.Wave.Active) { _brave = false; Hero(_s.Wave.Level == WaveTable.Goal ? Cue.LastNight : Cue.Night); }
            if (phase == DayPhase.Dawn && !_brave) { _brave = true; _morning = 75f; Hero(Cue.Dawn); }
        }

        public void Dusk() { if (_s.Raids.Tonight) Hero(Cue.Dusk); }

        public void Tick(float dt)
        {
            _time += dt; _morning -= dt; _low -= dt; _look -= dt;
            if (_look > 0f) return;
            _look = 0.6f;
            var h = _s.Hero;
            if (!h.Alive || _s.Status != SessionStatus.Playing) return;
            if (h.Health < HeroState.MaxHealth * 0.28f) { if (_low <= 0f) { _low = 45f; Hero(Cue.Low); } }
            int day = _s.Cycle.Day;
            if (h.Hunger > 0 && _hungryDay != day) { _hungryDay = day; Hero(Cue.Hungry); }
            if (_s.Freezing && _coldDay != day) { _coldDay = day; Hero(Cue.Cold); }
            if (!_tamed && _s.Steed.Ridden) { _tamed = true; if (_s.PlayTime > 5f) Hero(Cue.Horse); }
            // Кто рядом — перекинется словом. В бою и ночью не болтают, только предупреждают.
            bool night = _s.Cycle.Phase == DayPhase.Night;
            if (night && !_s.Wave.Active) return;
            var v = Nearest(night ? 11f : 3.6f);
            if (v == null) return;
            if (v.Leaving) { Folk(v, Cue.Leave); return; }
            Folk(v, Speech.Passing(v.Hungry, _s.Cycle.Phase, _s.Raids.Tonight, _s.Cycle.Evening(240f), _morning > 0f));
        }

        /// <summary>Каждый кадр: очередь, громкость и место говорящего.</summary>
        public void Play(float loud)
        {
            _own.volume = loud * 0.95f; _near.volume = loud;
            if (_speaker != null) { if (_near.isPlaying) At(_speaker); else _speaker = null; }
            if (_own.isPlaying || _near.isPlaying || _next.Count == 0) return;
            var line = _next.Dequeue();
            // Устаревшее не говорят: пока ждали очереди, всё уже случилось.
            if (loud <= 0f || line.Clip == null || _time - line.Asked > 9f) return;
            var a = line.Who != null ? _near : _own;
            _speaker = line.Who;
            if (_speaker != null) At(_speaker);
            a.pitch = line.Pitch; a.clip = line.Clip; a.Play();
        }

        void At(Villager v) => _near.transform.position = v.Position.ToWorld(v.Elevation + 1.6f);
    }
}
