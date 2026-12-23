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
        readonly Dictionary<int, VoiceQueue> _voices = new Dictionary<int, VoiceQueue>();
        volatile VoiceQueue[] _mix = Array.Empty<VoiceQueue>();
        readonly float[] _frame = new float[VoiceEncoder.Frame];
        AudioClip _mic;
        float[] _raw;
        int _read, _rate;
        float _retry, _talk;
        bool _asked;

        /// <summary>Готовый отрезок речи: отправить другу.</summary>
        public Action<byte[]> Spoken;
        public bool Muted { get; private set; }
        /// <summary>Меня сейчас слышно.</summary>
        public bool Talking => _talk > 0f;
        /// <summary>Сколько отсчётов поток звука забрал: по нему видно, что голос доходит до динамика.</summary>
        public long Played { get; private set; }

        void Awake()
        {
            Muted = PlayerPrefs.GetInt(MutedKey, 0) == 1;
            _rate = AudioSettings.outputSampleRate;
            // Тихая дорожка по кругу: пока она играет, Unity отдаёт поток звука, а в него подмешиваются голоса.
            var source = gameObject.AddComponent<AudioSource>();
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
            q.Push(VoiceEncoder.Decode(data));
        }

        public bool Speaking(int who) => _voices.TryGetValue(who, out var q) && q.Speaking;
        bool Anyone { get { foreach (var q in _mix) if (q.Speaking) return true; return false; } }

        /// <summary>live — друг в игре: только тогда микрофон включён.</summary>
        public void Tick(float dt, bool live)
        {
            _talk -= dt;
            if (!live || Muted) { Hush(); return; }
            if (_mic == null) { _retry -= dt; if (_retry <= 0f) { _retry = 2f; Listen(); } return; }
            int now = Microphone.GetPosition(null);
            if (!Microphone.IsRecording(null)) { Hush(); return; }
            int have = (now - _read + _mic.samples) % _mic.samples;
            // После долгого кадра старое не нужно: разговор идёт сейчас.
            if (have > _raw.Length * 8) { _read = (now - _raw.Length + _mic.samples) % _mic.samples; have = _raw.Length; }
            while (have >= _raw.Length)
            {
                _mic.GetData(_raw, _read);
                _read = (_read + _raw.Length) % _mic.samples;
                have -= _raw.Length;
                float step = (float)_raw.Length / _frame.Length;
                for (int i = 0; i < _frame.Length; i++)
                {
                    float at = i * step;
                    int k = (int)at;
                    _frame[i] = Mathf.Lerp(_raw[k], _raw[Mathf.Min(k + 1, _raw.Length - 1)], at - k);
                }
                var packet = _encoder.Encode(_frame, Anyone);
                if (packet == null) continue;
                _talk = 0.25f;
                Spoken?.Invoke(packet);
            }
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
            if (Microphone.devices.Length == 0) return;
            Microphone.GetDeviceCaps(null, out int low, out int high);
            int rate = high == 0 ? VoiceEncoder.Rate : Mathf.Clamp(VoiceEncoder.Rate, low, high);
            _mic = Microphone.Start(null, true, 2, rate);
            if (_mic == null) return;
            _raw = new float[VoiceEncoder.Frame * _mic.frequency / VoiceEncoder.Rate];
            _read = 0;
        }

        void Hush()
        {
            if (_mic == null) return;
            Microphone.End(null);
            Destroy(_mic);
            _mic = null;
        }

        void OnApplicationPause(bool paused) { if (paused) Hush(); }
        void OnDestroy() => Hush();

        /// <summary>Поток звука.</summary>
        void OnAudioFilterRead(float[] data, int channels)
        {
            Played += data.Length / channels;
            foreach (var q in _mix) q.Mix(data, channels, _rate);
        }
    }
}
