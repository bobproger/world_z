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
        int _read, _rate, _rawFrames;
#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaObject _native;
        bool _nativeUnavailable;
#endif
        float _retry, _talk;
        bool _asked;
        readonly List<byte[]> _packets = new List<byte[]>();

        /// <summary>Готовый отрезок речи: отправить другу.</summary>
        public Action<byte[]> Spoken;
        public bool Muted { get; private set; }
        /// <summary>Какой микрофон работает: null — никакой.</summary>
        public string Source { get; private set; }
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

        public void Toggle() { Muted = !Muted; PlayerPrefs.SetInt(MutedKey, Muted ? 1 : 0); if (Muted) Hush(); else { _asked = false; _retry = 0f; } }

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
            foreach (var packet in VoiceBundle.Split(data)) { var pcm = decoder.Decode(packet); q.Push(pcm, decoder.Started); }
        }

        public bool Speaking(int who) => _voices.TryGetValue(who, out var q) && q.Speaking;
        void AudioChanged(bool changed) { _rate = AudioSettings.outputSampleRate; foreach (var q in _mix) q.Clear(); }
        void SendFrame()
        {
            float played = 0f;
            foreach (var q in _mix) played = Mathf.Max(played, q.Level);
            int before = _packets.Count;
            _encoder.Encode(_frame, played, _packets);
            bool more = _packets.Count > before;
            if (more) _talk = 0.25f;
            // На слабой сети два отрезка едут вместе: вдвое меньше посылок. Конец фразы не ждёт.
            if (_packets.Count == 0 || more && _encoder.Weak && _packets.Count < 2) return;
            Spoken?.Invoke(VoiceBundle.Join(_packets));
            _packets.Clear();
        }

        /// <summary>live — друг в игре: только тогда микрофон включён.</summary>
        public void Tick(float dt, bool live, bool weak = false)
        {
            _talk -= dt;
            _encoder.Weak = weak;
            // Телефон сменил динамик или наушники: Unity останавливает все звуки, и друг бы замолчал.
            if (!_loop.isPlaying) _loop.Play();
            bool talks = false;
            foreach (var q in _mix) talks |= q.Speaking;
            GameSound.Duck = Mathf.MoveTowards(GameSound.Duck, talks ? 0.45f : 1f, dt * (talks ? 4f : 1f));
            if (!live || Muted) { Hush(); if (!live) ResetIncoming(); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_native != null)
            {
                if (!_native.Call<bool>("alive")) { Hush(); _retry = 0.3f; return; }
                // The Android recording thread retains only the latest few frames.
                for (int j = 0; j < 5; j++)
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
            if (have > _rawFrames * 5) { _read = (now - _rawFrames + _mic.samples) % _mic.samples; have = _rawFrames; }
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
            _mix = Array.Empty<VoiceQueue>(); _voices.Clear(); _decoders.Clear();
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
        public void Ask()
        {
            if (_asked || Allowed) return;
            _asked = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
#endif
        }

        void Listen()
        {
            if (!Allowed) { Ask(); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_nativeUnavailable)
            {
                try
                {
                    _native = new AndroidJavaObject("com.kotd.voice.KotdMic");
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    {
                        if (_native.Call<bool>("start", activity)) { Source = "связь, подавление эха " + (_native.Call<bool>("echoCancellationEnabled") ? "есть" : "нет"); Debug.Log("Микрофон: " + Source); return; }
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
