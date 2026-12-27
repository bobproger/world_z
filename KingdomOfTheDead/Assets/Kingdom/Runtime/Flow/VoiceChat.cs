using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Разговор во время игры: микрофон слушает, только пока друг в мире, игра открыта и кнопка микрофона включена.</summary>
    public sealed class VoiceChat : MonoBehaviour
    {
        const string MutedKey = "online.muted";
        readonly VoiceEncoder _encoder = new VoiceEncoder();
        readonly Dictionary<int, VoiceDecoder> _decoders = new Dictionary<int, VoiceDecoder>();
        readonly Dictionary<int, VoiceQueue> _voices = new Dictionary<int, VoiceQueue>();
        volatile VoiceQueue[] _mix = Array.Empty<VoiceQueue>();
        readonly float[] _frame = new float[VoiceEncoder.Frame];
        AudioClip _mic;
        AudioSource _loop;
        float[] _raw;
        MicState _told = MicState.Fine;
        int _read, _rate, _rawFrames;
#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaObject _native;
        bool _nativeUnavailable;
#endif
        float _retry, _talk;
        bool _asked;
        readonly List<byte[]> _packets = new List<byte[]>();
        readonly Dictionary<int, MicState> _states = new Dictionary<int, MicState>();
        float _quietFor, _tell, _loudest;
        int _kind, _fails, _tries;
        bool _dead, _warned, _heard;
        /// <summary>Для проверки: слушать микрофон и без друга.</summary>
        public bool Always;

        /// <summary>Готовый отрезок речи: отправить другу.</summary>
        public Action<byte[]> Spoken;
        public bool Muted { get; private set; }
        /// <summary>Какой микрофон работает: null — никакой.</summary>
        public string Source { get; private set; }
        /// <summary>Короткое сообщение игроку, когда без него голос не заработает.</summary>
        public Action<string> Notice;
        /// <summary>Что с моим микрофоном.</summary>
        public MicState State => Muted ? MicState.Muted : !Allowed ? MicState.Forbidden : _dead ? MicState.Silent : MicState.Fine;
        /// <summary>Что с микрофоном у друга.</summary>
        public MicState StateOf(int who) => _states.TryGetValue(who, out var s) ? s : MicState.Fine;
        /// <summary>Для проверки: самый громкий звук с микрофона за последнее время, посылок речи ушло и пришло.</summary>
        public float Loudest { get { float v = _loudest; _loudest = 0f; return v; } }
        public int Sent { get; private set; }
        public int Got { get; private set; }
        /// <summary>Меня сейчас слышно.</summary>
        public bool Talking => _talk > 0f;
        /// <summary>Сколько отсчётов поток звука забрал: по нему видно, что голос доходит до динамика.</summary>
        public long Played { get; private set; }

        void Awake()
        {
            Muted = PlayerPrefs.GetInt(MutedKey, 0) == 1;
            _rate = AudioSettings.outputSampleRate;
            AudioSettings.OnAudioConfigurationChanged += AudioChanged;
            // Тихая дорожка по кругу: пока она играет, Unity отдаёт поток звука, а в него подмешиваются голоса.
            var source = _loop = gameObject.AddComponent<AudioSource>();
            source.clip = AudioClip.Create("Тишина", 4800, 1, 48000, false);
            source.clip.SetData(new float[4800], 0);
            source.loop = true;
            source.spatialBlend = 0f;
            source.playOnAwake = false;
            source.bypassEffects = source.bypassListenerEffects = source.bypassReverbZones = true;
            source.priority = 0;
            source.Play();
        }

        /// <summary>Кнопка микрофона: выключает и включает, а запрещённый телефоном — просит разрешить.</summary>
        public void Toggle()
        {
            _tell = 0f;
            if (!Muted && !Allowed) { _asked = false; Ask(true); return; }
            Muted = !Muted;
            PlayerPrefs.SetInt(MutedKey, Muted ? 1 : 0);
            if (Muted) Hush(); else { _asked = false; _dead = false; _kind = _tries = 0; _retry = 0f; }
        }

        public void Heard(int who, byte[] data)
        {
            if (!_voices.TryGetValue(who, out var q))
            {
                _voices[who] = q = new VoiceQueue();
                var all = new VoiceQueue[_voices.Count];
                _voices.Values.CopyTo(all, 0);
                _mix = all;
            }
            if (!_decoders.TryGetValue(who, out var decoder)) _decoders[who] = decoder = new VoiceDecoder();
            foreach (var packet in VoiceBundle.Split(data))
            {
                if (VoiceBundle.IsState(packet, out var state)) { _states[who] = state; continue; }
                _states[who] = MicState.Fine;
                Got++;
                var pcm = decoder.Decode(packet);
                q.Push(pcm, decoder.Started);
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            // Друг говорит, а громкость телефона почти на нуле: об этом легко не догадаться.
            if (!_warned && Got > 20)
            {
                _warned = true;
                try
                {
                    using (var mic = new AndroidJavaClass("com.kotd.voice.KotdMic"))
                    using (var activity = Activity())
                        if (mic.CallStatic<int>("volume", activity) < 40) Notice?.Invoke("Друг говорит: прибавь громкость телефона");
                }
                catch (Exception) { }
            }
#endif
        }

        /// <summary>Для проверки: запас речи друга и громкость, с которой он звучит.</summary>
        public string Ear(int who) => _voices.TryGetValue(who, out var q) ? $"запас {q.Waiting * 1000f:0} из {q.Spare * 1000f:0} мс, громкость {q.Level:0.000}, провалов {q.Cuts}" : "друг молчит";
        public int Turns(int who) => _voices.TryGetValue(who, out var q) ? q.Turns : 0;
        public bool Speaking(int who) => _voices.TryGetValue(who, out var q) && q.Speaking;
        void AudioChanged(bool changed) { _rate = AudioSettings.outputSampleRate; foreach (var q in _mix) q.Clear(); }
        void SendFrame()
        {
            float played = 0f, top = 0f;
            foreach (var q in _mix) played = Mathf.Max(played, q.Level);
            foreach (float x in _frame) top = Mathf.Max(top, Mathf.Abs(x));
            _loudest = Mathf.Max(_loudest, top);
            // Полная тишина подолгу: микрофон занял звонок, закрыл телефон или этот вход не работает.
            _quietFor = top > 0.0001f ? 0f : _quietFor + VoiceEncoder.Frame / (float)VoiceEncoder.Rate;
            if (_quietFor == 0f) { _dead = false; _heard = true; _tries = 0; }
            int before = _packets.Count;
            _encoder.Encode(_frame, played, _packets);
            bool more = _packets.Count > before;
            if (more) _talk = 0.25f;
            // На слабой сети два отрезка едут вместе: вдвое меньше посылок. Конец фразы не ждёт.
            if (_packets.Count == 0 || more && _encoder.Weak && _packets.Count < 2) return;
            Sent += _packets.Count;
            Spoken?.Invoke(VoiceBundle.Join(_packets));
            _packets.Clear();
        }

        /// <summary>live — друг в игре: только тогда микрофон включён.</summary>
        public void Tick(float dt, bool live, bool weak = false)
        {
            live |= Always;
            _talk -= dt;
            _encoder.Weak = weak;
#if UNITY_ANDROID && !UNITY_EDITOR
            Answered();
#endif
            // Телефон сменил динамик или наушники: Unity останавливает все звуки, и друг бы замолчал.
            if (!_loop.isPlaying) _loop.Play();
            bool talks = false;
            foreach (var q in _mix) talks |= q.Speaking;
            GameSound.Duck = Mathf.MoveTowards(GameSound.Duck, talks ? 0.3f : 1f, dt * (talks ? 6f : 1f));
            // Раз в несколько секунд друг узнаёт, работает ли мой микрофон.
            if (live && (_tell -= dt) <= 0f) { _tell = 4f; if (State != MicState.Fine || _told != MicState.Fine) Spoken?.Invoke(VoiceBundle.Join(_told = State)); }
            if (!live || Muted) { Hush(); if (!live) ResetIncoming(); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_native != null)
            {
                if (!_native.Call<bool>("alive")) { Hush(); _retry = 0.3f; if (++_fails % 3 == 0) _kind++; return; }
                // Иные телефоны отдают в тишине ровный ноль, поэтому уже звучавшему микрофону верят дольше.
                if (_quietFor > (_heard ? 20f : 6f))
                {
                    // Этот вход микрофона молчит: пробуется следующий, а после круга игроку говорят, в чём дело.
                    _quietFor = 0f; _kind++; _retry = 0.2f;
                    if (++_tries == 3) { _dead = true; Notice?.Invoke("Микрофон молчит: закрой звонок или другую программу"); }
                    Hush();
                    return;
                }
                // Поток записи держит последние 0,6 с: короткая заминка игры не съедает слово.
                for (int j = 0; j < 15; j++)
                {
                    var pcm = _native.Call<short[]>("next");
                    if (pcm == null || pcm.Length != _frame.Length) break;
                    for (int i = 0; i < pcm.Length; i++) _frame[i] = pcm[i] / 32768f;
                    SendFrame();
                }
                return;
            }
#endif
            if (_mic == null) { _retry -= dt; if (_retry <= 0f) { _retry = 2f; Listen(); } return; }
            int now = Microphone.GetPosition(null);
            if (!Microphone.IsRecording(null)) { Hush(); return; }
            int have = (now - _read + _mic.samples) % _mic.samples;
            if (have > _rawFrames * 20) { _read = (now - _rawFrames + _mic.samples) % _mic.samples; have = _rawFrames; }
            while (have >= _rawFrames)
            {
                if (!_mic.GetData(_raw, _read)) break;
                _read = (_read + _rawFrames) % _mic.samples;
                have -= _rawFrames;
                VoiceCapture.ToMono(_raw, _mic.channels, _frame);
                SendFrame();
            }
        }

        void ResetIncoming()
        {
            if (_voices.Count == 0) return;
            foreach (var q in _mix) q.Clear();
            _mix = Array.Empty<VoiceQueue>(); _voices.Clear(); _decoders.Clear(); _states.Clear();
        }

        static bool Allowed
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone);
#else
                return true;
#endif
            }
        }

        /// <summary>Спрашивает телефон один раз: отказ остаётся в силе, пока игрок сам не нажмёт кнопку микрофона.</summary>
        public void Ask(bool pressed = false)
        {
            if (_asked || Allowed) return;
            _asked = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            _pressed = pressed;
            _askedAt = Time.realtimeSinceStartup;
            // Ответ телефона приходит в своём потоке, поэтому здесь только пометка, а дело делает Tick.
            var answer = new UnityEngine.Android.PermissionCallbacks();
            answer.PermissionGranted += _ => _answer = 1;
            answer.PermissionDenied += _ => _answer = 2;
            UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone, answer);
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        volatile int _answer;
        bool _pressed;
        float _askedAt;

        void Answered()
        {
            if (_answer == 0) return;
            bool yes = _answer == 1;
            _answer = 0;
            _tell = _retry = 0f;
            if (yes) return;
            // Телефон отказал сразу, даже не спросив: вернуть микрофон можно только в его настройках.
            if (_pressed && Time.realtimeSinceStartup - _askedAt < 0.8f)
                try { using (var mic = new AndroidJavaClass("com.kotd.voice.KotdMic")) using (var activity = Activity()) mic.CallStatic("permissions", activity); } catch (Exception) { }
            Notice?.Invoke(_pressed ? "Разрешения → Микрофон → Разрешить" : "Друг тебя не услышит: нажми на микрофон и разреши");
        }

        static AndroidJavaObject Activity() { using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer")) return player.GetStatic<AndroidJavaObject>("currentActivity"); }
#endif

        void Listen()
        {
            if (!Allowed) { Ask(); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_nativeUnavailable)
            {
                try
                {
                    _native = new AndroidJavaObject("com.kotd.voice.KotdMic");
                    using (var activity = Activity())
                    {
                        if (_native.Call<bool>("start", activity, _kind)) { Source = $"вход {_kind % 3}, подавление эха " + (_native.Call<bool>("echoCancellationEnabled") ? "есть" : "нет"); Debug.Log("Микрофон: " + Source); return; }
                    }
                }
                catch (Exception e) { Debug.LogWarning("Voice communication microphone unavailable: " + e.GetType().Name); }
                if (_native != null) { try { _native.Call("stop"); } catch (Exception) {} _native.Dispose(); _native = null; }
                _nativeUnavailable = true;
            }
#endif
            if (Microphone.devices.Length == 0) return;
            Microphone.GetDeviceCaps(null, out int low, out int high);
            int rate = high == 0 ? VoiceEncoder.Rate : Mathf.Clamp(VoiceEncoder.Rate, low, high);
            _mic = Microphone.Start(null, true, 2, rate);
            if (_mic == null) return;
            _rawFrames = Mathf.RoundToInt(VoiceEncoder.Frame * (float)_mic.frequency / VoiceEncoder.Rate);
            _raw = new float[_rawFrames * _mic.channels];
            _read = 0;
            Source = "обычный, " + _mic.frequency + " Гц";
        }

        void Hush()
        {
            #if UNITY_ANDROID && !UNITY_EDITOR
            if (_native != null)
            {
                try { _native.Call("stop"); } catch (Exception) {} _native.Dispose(); _native = null;
                _encoder.Reset(); _packets.Clear();
            }
#endif
            if (_mic == null) return;
            Microphone.End(null); Destroy(_mic); _mic = null; _encoder.Reset(); _packets.Clear();
        }

        void OnApplicationPause(bool paused) { if (paused) { Hush(); ResetIncoming(); } else { _retry = 0; } }
        void OnDestroy() { AudioSettings.OnAudioConfigurationChanged -= AudioChanged; GameSound.Duck = 1f; Hush(); ResetIncoming(); }

        /// <summary>Поток звука.</summary>
        void OnAudioFilterRead(float[] data, int channels)
        {
            Played += data.Length / channels;
            foreach (var q in _mix) q.Mix(data, channels, _rate);
        }
    }
}
