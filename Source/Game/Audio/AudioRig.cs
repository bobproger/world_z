using System;
using FlaxEngine;
using Shashki.Core;
using Shashki.Session;
using Shashki.UI;
using Shashki.View;
using Object = FlaxEngine.Object;

namespace Shashki.Sound
{
    /// <summary>
    /// Весь звук игры: слои двигателя по оборотам и нагрузке, шины, ветер, ближайшие машины потока, удары и сигналы.
    /// Число голосов постоянно, источники создаются один раз. Физику и очки только слушает.
    /// </summary>
    public sealed class AudioRig : IDisposable
    {
        /// <summary>Обороты, на которых рассчитаны слои. Совпадает с ArtSource/audio/synth.py.</summary>
        private static readonly double[] LayerRpm = { 900, 1700, 2700, 3900, 5200, 6600 };
        private const int TrafficVoices = 5, ShotVoices = 8;
        private const float SoundSpeed = 34300, HearCm = 7500, Silent = 0.004f;

        private sealed class Loop
        {
            public AudioSource Source;
            public float Volume;

            /// <summary>Неслышный слой останавливается и не занимает микшер.</summary>
            public void Set(float volume, float pitch = 1)
            {
                Volume = volume;
                if (volume < Silent)
                {
                    // Именно остановка: OpenAL не даёт заново назначить буфер источнику на паузе
                    if (Source.State != AudioSource.States.Stopped)
                        Source.Stop();
                    return;
                }
                Source.Volume = Mathf.Min(volume, 1);
                Source.Pitch = Mathf.Clamp(pitch, 0.5f, 2);
                if (Source.State != AudioSource.States.Playing)
                    Source.Play();
            }
        }

        private sealed class TrafficVoice
        {
            public Loop Loop;
            public int Slot = -1;
            public int Generation;
            public float Gain;
        }

        private readonly RunWorld _world;
        private readonly CameraRig _camera;
        private readonly GameSettings _settings;
        private readonly Actor _root;
        private readonly EngineMixer _mixer = new(LayerRpm);
        private readonly Loop[] _on = new Loop[LayerRpm.Length], _off = new Loop[LayerRpm.Length];
        private readonly Loop _roll, _rumble, _squeal, _wind, _city, _steel, _concrete;
        private readonly TrafficVoice[] _traffic = new TrafficVoice[TrafficVoices];
        private readonly AudioSource[] _shots = new AudioSource[ShotVoices];
        private readonly AudioClip[] _trafficClips, _light, _medium, _heavy, _stone;
        private readonly AudioClip _shift, _lift, _whoosh, _tap, _score, _close, _lost, _count, _go, _result, _record;
        private double _rpm = 850, _load, _slip, _scrape, _ears, _hitTime, _throttle, _liftTime;
        private int _shot, _variant, _shifts, _lastCount;
        private float _pickTimer;
        private Vector3 _eye;
        private SessionPhase _phase;

        /// <summary>Загружает все звуки и создаёт источники.</summary>
        public AudioRig(Actor parent, Camera camera, RunWorld world, CameraRig rig, GameSettings settings)
        {
            _world = world;
            _camera = rig;
            _settings = settings;
            _root = new EmptyActor { Name = "Звук", Parent = parent };
            new AudioListener { Parent = camera };
            for (int i = 0; i < LayerRpm.Length; i++)
            {
                _on[i] = Create("engine_on" + i);
                _off[i] = Create("engine_off" + i);
            }
            _roll = Create("tyre_roll");
            _rumble = Create("tyre_rumble");
            _squeal = Create("tyre_squeal");
            _wind = Create("wind");
            _city = Create("city");
            _steel = Create("scrape_steel");
            _concrete = Create("scrape_concrete");
            _trafficClips = new[] { Clip("traffic_a"), Clip("traffic_b") };
            for (int i = 0; i < TrafficVoices; i++)
            {
                var loop = Create("traffic_a");
                loop.Source.AllowSpatialization = true;
                loop.Source.MinDistance = 420;
                loop.Source.Attenuation = 1.15f;
                loop.Source.DopplerFactor = 0; // сдвиг высоты считается здесь: перенос начала координат его не искажает
                _traffic[i] = new TrafficVoice { Loop = loop };
            }
            for (int i = 0; i < ShotVoices; i++)
                _shots[i] = new AudioSource { Name = "Разовый " + i, Parent = _root, AllowSpatialization = false };
            _light = new[] { Clip("hit_light0"), Clip("hit_light1") };
            _medium = new[] { Clip("hit_medium0"), Clip("hit_medium1") };
            _heavy = new[] { Clip("hit_heavy0"), Clip("hit_heavy1") };
            _stone = new[] { Clip("hit_concrete0"), Clip("hit_concrete1") };
            _shift = Clip("shift");
            _lift = Clip("lift");
            _whoosh = Clip("whoosh");
            _tap = Clip("ui_tap");
            _score = Clip("score");
            _close = Clip("score_close");
            _lost = Clip("chain_lost");
            _count = Clip("count");
            _go = Clip("go");
            _result = Clip("result");
            _record = Clip("record");
            world.Score.Overtaken += OnOvertaken;
            world.Score.ChainLost += OnChainLost;
            world.Hit += OnHit;
            Widget.Tapped += OnTapped;
        }

        /// <summary>Нет звукового устройства - нечего и считать.</summary>
        private static bool Deaf => Audio.Devices.Length == 0;

        /// <summary>Сколько голосов звучит сейчас.</summary>
        public int Voices { get; private set; }

        /// <summary>Обновляет громкости и высоты. Время настоящее: на паузе звук мира плавно уходит, а сигналы интерфейса слышны.</summary>
        public void Update(float dt, SessionPhase phase, float countdown)
        {
            _phase = phase;
            if (Deaf)
                return;
            Audio.MasterVolume = _settings.Sound ? (float)_settings.MasterVolume : 0;
            // Сколько мира слышно: в меню улица звучит, машина молчит на холостых
            double ears = phase switch { SessionPhase.Paused => 0, SessionPhase.Boot => 0, SessionPhase.Loading => 0, SessionPhase.Results => 0.35, _ => 1 };
            _ears = Smooth.Exp(_ears, ears, dt, ears < _ears ? 0.07 : 0.25);
            float world = (float)_ears, effects = (float)_settings.EffectsVolume * world;
            float engine = (float)_settings.EngineVolume * world * (phase == SessionPhase.Menu || phase == SessionPhase.Results ? 0.22f : 1);
            bool cabin = _world.Hero.CabinView;
            var t = _world.Car.Telemetry;
            float speed = (float)Math.Abs(t.SpeedKmh);

            _rpm = Smooth.Exp(_rpm, Math.Max(700, t.Rpm), dt, 0.035);
            _load = Smooth.Exp(_load, t.Load, dt, 0.06);
            _mixer.Update(_rpm, _load, engine * (cabin ? 0.78 : 0.92));
            for (int i = 0; i < LayerRpm.Length; i++)
            {
                _on[i].Set((float)_mixer.OnLoad[i], (float)_mixer.Pitch[i]);
                _off[i].Set((float)_mixer.OffLoad[i], (float)_mixer.Pitch[i]);
            }

            float ground = t.WheelsOnGround * 0.25f, hush = cabin ? 0.55f : 1, pace = speed / 140;
            _roll.Set(effects * hush * ground * 0.50f * Mathf.Saturate(speed / 170), 0.72f + 0.42f * Mathf.Min(pace, 1.6f));
            _rumble.Set(effects * ground * 0.55f * Mathf.Saturate(speed / 110), 0.75f + 0.35f * Mathf.Min(pace, 1.6f));
            _wind.Set(effects * hush * 0.62f * Mathf.Min(1, Mathf.Pow(speed / 210, 1.7f)), 0.80f + 0.30f * Mathf.Min(pace, 1.6f));
            _city.Set(effects * hush * 0.55f);
            double slip = speed > 8 && t.WheelsOnGround > 0 ? Math.Max((t.MaxLongitudinalSlip - 0.22) / 0.55, (t.MaxLateralSlip - 0.11) / 0.16) : 0;
            _slip = Smooth.Exp(_slip, Math.Clamp(slip, 0, 1), dt, 0.05);
            _squeal.Set(effects * 0.60f * (float)_slip, 0.88f + 0.16f * (float)_slip + 0.10f * Mathf.Saturate(speed / 200));
            _scrape = Smooth.Exp(_scrape, _world.Scraping ? Math.Clamp(speed / 90, 0.25, 1) : 0, dt, _world.Scraping ? 0.03 : 0.10);
            bool steel = _world.Player.X > 0; // справа стальной отбойник, слева бетон
            _steel.Set(steel ? effects * 0.70f * (float)_scrape : 0, 0.85f + 0.25f * Mathf.Saturate(speed / 150));
            _concrete.Set(steel ? 0 : effects * 0.75f * (float)_scrape, 0.85f + 0.25f * Mathf.Saturate(speed / 150));

            Events(dt, t, countdown);
            Traffic(dt, effects * hush);
            Count();
        }

        /// <summary>Итоги: другой сигнал, если побит рекорд.</summary>
        public void PlayResult(bool record) => Shot(record ? _record : _result, 0.8f);

        /// <inheritdoc />
        public void Dispose()
        {
            _world.Score.Overtaken -= OnOvertaken;
            _world.Score.ChainLost -= OnChainLost;
            _world.Hit -= OnHit;
            Widget.Tapped -= OnTapped;
            Object.Destroy(_root);
        }

        private void Events(float dt, in Vehicle.VehicleTelemetry t, float countdown)
        {
            _hitTime -= dt;
            _liftTime -= dt;
            bool drive = _phase == SessionPhase.Running;
            if (t.ShiftCount != _shifts)
            {
                _shifts = t.ShiftCount;
                if (drive)
                    Shot(_shift, 0.55f * (float)_settings.EngineVolume, 0.95f + 0.02f * (_variant++ % 5));
            }
            if (drive && _throttle > 0.6 && t.ThrottleInput < 0.15 && _rpm > 3000 && _liftTime <= 0)
            {
                _liftTime = 0.8;
                Shot(_lift, 0.45f * (float)_settings.EngineVolume, 0.92f + 0.03f * (_variant++ % 6));
            }
            _throttle = Smooth.Exp(_throttle, t.ThrottleInput, dt, 0.12);
            int count = (int)Math.Ceiling(countdown);
            if (count != _lastCount)
            {
                if (count > 0)
                    Shot(_count, 0.8f);
                else if (drive)
                    Shot(_go, 0.8f);
                _lastCount = count;
            }
        }

        /// <summary>Пять самых близких машин. Голос держится за своей машиной, пока новая не станет заметно ближе.</summary>
        private void Traffic(float dt, float volume)
        {
            var eye = _camera.Eye;
            var listener = _world.Car.Velocity;
            _pickTimer -= dt;
            if (_pickTimer <= 0)
            {
                _pickTimer = 0.15f;
                Pick(eye);
            }
            foreach (var voice in _traffic)
            {
                bool alive = voice.Slot >= 0 && _world.Traffic.Car(voice.Slot).Active && _world.Traffic.Car(voice.Slot).Generation == voice.Generation;
                voice.Gain = Mathf.MoveTowards(voice.Gain, alive ? 1 : 0, dt * 6);
                if (!alive)
                {
                    voice.Loop.Set(volume * voice.Gain * 0.95f);
                    if (voice.Gain <= 0)
                        voice.Slot = -1;
                    continue;
                }
                var car = _world.Traffic.Car(voice.Slot);
                var at = new Vector3((float)car.X, 60, (float)_world.Origin.ToLocal(car.S));
                voice.Loop.Source.Position = at;
                var way = Vector3.Normalize(at - eye);
                float toward = (float)Vector3.Dot(listener, way), away = (float)car.Speed * (float)way.Z;
                float doppler = (SoundSpeed + toward) / (SoundSpeed + away);
                float cruise = 0.86f + 0.24f * Mathf.Saturate((float)car.Speed / 2800) + 0.02f * (voice.Slot % 5);
                voice.Loop.Set(volume * voice.Gain * 0.95f, cruise * doppler);
            }
        }

        private void Pick(Vector3 eye)
        {
            double s = _world.Origin.ToAbsolute(eye.Z);
            var traffic = _world.Traffic;
            // Отпустить уехавших
            foreach (var voice in _traffic)
            {
                if (voice.Slot >= 0 && Math.Abs(traffic.Car(voice.Slot).S - s) > HearCm * 1.15)
                    voice.Generation = -1;
            }
            for (int i = 0; i < traffic.Capacity; i++)
            {
                var car = traffic.Car(i);
                double distance = Math.Abs(car.S - s);
                if (!car.Active || distance > HearCm || Taken(i))
                    continue;
                TrafficVoice best = null;
                double worst = 0;
                foreach (var voice in _traffic)
                {
                    if (voice.Slot < 0)
                    {
                        best = voice;
                        break;
                    }
                    double d = Math.Abs(traffic.Car(voice.Slot).S - s);
                    if (d > distance * 1.35 + 400 && d > worst)
                    {
                        worst = d;
                        best = voice;
                    }
                }
                if (best == null)
                    continue;
                if (best.Slot < 0)
                {
                    best.Slot = i;
                    best.Generation = car.Generation;
                    best.Gain = 0;
                    var clip = _trafficClips[i % _trafficClips.Length];
                    if (best.Loop.Source.Clip != clip)
                    {
                        best.Loop.Source.Stop();
                        best.Loop.Source.Clip = clip;
                    }
                }
                else
                    best.Generation = -1; // прежняя машина затихает, место займёт новая
            }
        }

        private bool Taken(int slot)
        {
            foreach (var voice in _traffic)
                if (voice.Slot == slot)
                    return true;
            return false;
        }

        private void OnHit(ImpactReport report, Vector3 point, Vector3 normal, double closing)
        {
            if (_hitTime > 0 && report.Class < ImpactClass.Medium)
                return;
            _hitTime = 0.13; // серия контактов одного удара звучит один раз
            var set = report.Class switch { ImpactClass.Fatal => _heavy, ImpactClass.Medium => _medium, _ => report.Surface == ContactSurface.Barrier && point.X < 0 ? _stone : _light };
            float strength = report.Class switch { ImpactClass.Fatal => 1, ImpactClass.Medium => 0.9f, ImpactClass.Light => 0.75f, _ => 0.40f };
            float pan = Mathf.Clamp((float)(point.X - _world.Car.Position.X) / 160, -0.7f, 0.7f);
            Shot(set[_variant & 1], strength * (float)_settings.EffectsVolume, 0.92f + 0.04f * (_variant % 5), pan);
            if (report.Class >= ImpactClass.Medium && report.Surface == ContactSurface.Barrier && point.X < 0)
                Shot(_stone[_variant & 1], 0.7f * strength * (float)_settings.EffectsVolume, 0.95f, pan);
            _variant++;
        }

        private void OnOvertaken(OvertakeEvent e)
        {
            // Чем выше множитель, тем выше нота: серия слышна без взгляда на счёт
            float pitch = Mathf.Pow(2, Mathf.Min(e.Multiplier - 1, 7) / 12.0f);
            Shot(e.Close || e.Weave ? _close : _score, 0.60f, pitch);
            if (e.Close)
                Shot(_whoosh, 0.75f * (float)_settings.EffectsVolume, 0.95f + 0.03f * (_variant++ % 4), -e.Side * 0.6f);
        }

        private void OnChainLost()
        {
            if (_phase == SessionPhase.Running)
                Shot(_lost, 0.55f);
        }

        private void OnTapped() => Shot(_tap, 0.8f);

        private void Shot(AudioClip clip, float volume, float pitch = 1, float pan = 0)
        {
            if (Deaf)
                return;
            var source = _shots[_shot];
            _shot = (_shot + 1) % ShotVoices;
            source.Stop();
            source.Clip = clip;
            source.Volume = Mathf.Clamp(volume, 0, 1);
            source.Pitch = Mathf.Clamp(pitch, 0.5f, 2);
            source.Pan = pan;
            source.Play();
        }

        private void Count()
        {
            int voices = 0;
            for (int i = 0; i < LayerRpm.Length; i++)
                voices += (_on[i].Volume >= Silent ? 1 : 0) + (_off[i].Volume >= Silent ? 1 : 0);
            foreach (var voice in _traffic)
                voices += voice.Slot >= 0 ? 1 : 0;
            foreach (var source in _shots)
                voices += source.State == AudioSource.States.Playing ? 1 : 0;
            Voices = voices + (_roll.Volume >= Silent ? 1 : 0) + (_rumble.Volume >= Silent ? 1 : 0) + (_wind.Volume >= Silent ? 1 : 0) + (_city.Volume >= Silent ? 1 : 0) + (_squeal.Volume >= Silent ? 1 : 0) + (_steel.Volume >= Silent ? 1 : 0) + (_concrete.Volume >= Silent ? 1 : 0);
        }

        private static AudioClip Clip(string name) => GameAssets.Load<AudioClip>("Game/Audio/" + name);

        private Loop Create(string name) => new() { Source = new AudioSource { Name = name, Clip = Clip(name), Parent = _root, IsLooping = true, Volume = 0, AllowSpatialization = false } };
    }
}
