using System;
using System.Collections.Generic;
using Concentus;
using Concentus.Enums;

namespace Kotd.Core
{
    /// <summary>Full duplex speech. Opus mono 16 kHz, 40 ms, 18 kbit/s CBR, silence suppression.
    /// Each talkspurt has a reset flag and 16-bit sequence, so expired media cannot accumulate.</summary>
    public sealed class VoiceEncoder
    {
        public const int Rate = 16000, Frame = 640, Bitrate = 18000;
        public const int Header = 7, MaxPayload = 256;
        readonly IOpusEncoder _opus;
        readonly float[] _samples = new float[Frame];
        readonly byte[] _bits = new byte[MaxPayload];
        float _floor = 0.002f, _gain = 1f, _prev, _high;
        int _hang;
        ushort _seq;
        uint _stream = BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0);
        bool _newTalk = true;
        static VoiceEncoder() { OpusCodecFactory.AttemptToUseNativeLibrary = false; }

        public VoiceEncoder()
        {
            _opus = OpusCodecFactory.CreateEncoder(Rate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
            _opus.Bitrate = Bitrate;
            _opus.UseVBR = false; // a strict, small predictable payload
            _opus.Complexity = 3;
            _opus.UseDTX = false; // we omit entire silent frames ourselves
            _opus.UseInbandFEC = false; // WebSocket is reliable; stale local packets use PLC
        }

        public void Reset()
        {
            _opus.ResetState(); _hang = 0; _newTalk = true; _prev = 0; _high = 0;
            _floor = 0.002f; _gain = 1f; _stream = BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0); _seq = 0;
        }

        /// <summary>friend is deliberately ignored: the other speaker must never close our microphone.
        /// Acoustic echo suppression belongs to the Android capture path, not this voice gate.</summary>
        public byte[] Encode(float[] pcm, bool friend = false)
        {
            if (pcm == null || pcm.Length != Frame) throw new ArgumentException("Неверная длина кадра речи");
            float sum = 0, peak = 0;
            for (int i = 0; i < Frame; i++)
            {
                // Remove DC / very low-frequency rumble without mangling the voice.
                float x = Num.Clamp(pcm[i], -1f, 1f);
                _high = x - _prev + 0.965f * _high; _prev = x;
                _samples[i] = _high; sum += _high * _high; peak = MathF.Max(peak, MathF.Abs(_high));
            }
            float rms = MathF.Sqrt(sum / Frame);
            bool speech = rms > MathF.Max(0.003f, _floor * 1.8f);
            // Learn the noise floor only during quiet, not while someone speaks.
            if (!speech) _floor = Num.Clamp(Num.Lerp(_floor, rms, 0.05f), 0.0008f, 0.015f);
            _hang = speech ? 5 : Math.Max(0, _hang - 1);
            if (_hang == 0) { _newTalk = true; return null; }
            if (speech) _gain = Num.Lerp(_gain, Num.Clamp(0.11f / rms, 0.7f, 3.5f), 0.14f);
            float gain = MathF.Min(_gain, 0.88f / MathF.Max(0.01f, peak));
            for (int i = 0; i < Frame; i++) _samples[i] = Num.Clamp(_samples[i] * gain, -0.92f, 0.92f);
            bool start = _newTalk;
            if (start) { _opus.ResetState(); _newTalk = false; }
            int n = _opus.Encode(_samples.AsSpan(), Frame, _bits.AsSpan(), _bits.Length);
            if (n <= 0 || n > MaxPayload) return null;
            var data = new byte[Header + n];
            for (int i = 0; i < 4; i++) data[i] = (byte)(_stream >> (8 * i));
            data[4] = (byte)_seq; data[5] = (byte)(_seq >> 8); data[6] = (byte)(start ? 1 : 0);
            unchecked { _seq++; }
            Buffer.BlockCopy(_bits, 0, data, Header, n);
            return data;
        }
    }

    /// <summary>One stateful decoder per peer. Conceal at most two missing frames; reset after a long gap
    /// rather than replay old conversation. Packet sequence wraps naturally.</summary>
    public sealed class VoiceDecoder
    {
        readonly IOpusDecoder _opus;
        bool _hasSequence;
        ushort _expected;
        uint _stream;
        public VoiceDecoder()
        {
            OpusCodecFactory.AttemptToUseNativeLibrary = false;
            _opus = OpusCodecFactory.CreateDecoder(VoiceEncoder.Rate, 1);
        }

        public void Reset() { _opus.ResetState(); _hasSequence = false; }

        public float[] Decode(byte[] data)
        {
            if (data == null || data.Length <= VoiceEncoder.Header ||
                data.Length > VoiceEncoder.Header + VoiceEncoder.MaxPayload || data[6] > 1)
                throw new FormatException("Голос повреждён");
            uint stream = (uint)(data[0] | data[1] << 8 | data[2] << 16 | data[3] << 24);
            ushort seq = (ushort)(data[4] | data[5] << 8);
            bool start = data[6] == 1;
            if (_hasSequence && stream != _stream) Reset();
            _stream = stream;
            int missing = _hasSequence ? (ushort)(seq - _expected) : 0;
            if (_hasSequence && missing >= 32768) return Array.Empty<float>(); // duplicate/late
            if (start || !_hasSequence || missing > 2) { _opus.ResetState(); missing = 0; }
            int frame = VoiceEncoder.Frame;
            var pcm = new float[frame * (missing + 1)];
            try
            {
                for (int i = 0; i < missing; i++)
                    _opus.Decode(ReadOnlySpan<byte>.Empty, pcm.AsSpan(i * frame, frame), frame, false);
                int n = _opus.Decode(data.AsSpan(VoiceEncoder.Header), pcm.AsSpan(missing * frame, frame), frame, false);
                if (n != frame) throw new FormatException("Неверная длина речи");
            }
            catch (Exception e) when (!(e is FormatException))
            {
                Reset();
                throw new FormatException("Голос повреждён", e);
            }
            unchecked { _expected = (ushort)(seq + 1); }
            _hasSequence = true;
            return pcm;
        }
    }

    /// <summary>Unity Microphone stores interleaved samples, whereas offsets and lengths of a clip
    /// are frames per channel. Downmix first, then resample.</summary>
    public static class VoiceCapture
    {
        public static void ToMono(float[] raw, int channels, float[] mono)
        {
            if (channels <= 0 || raw == null || raw.Length < channels || raw.Length % channels != 0 || mono == null || mono.Length == 0)
                throw new ArgumentException("Неверная конфигурация микрофона");
            int frames = raw.Length / channels;
            float step = (float)frames / mono.Length;
            for (int i = 0; i < mono.Length; i++)
            {
                float at = i * step; int a = Math.Min((int)at, frames - 1), b = Math.Min(a + 1, frames - 1);
                float x = 0, y = 0;
                for (int c = 0; c < channels; c++) { x += raw[a * channels + c]; y += raw[b * channels + c]; }
                mono[i] = Num.Lerp(x / channels, y / channels, at - a);
            }
        }
    }

    public sealed class VoiceQueue
    {
        const int Ready = VoiceEncoder.Rate * 120 / 1000, Most = VoiceEncoder.Rate * 320 / 1000;
        readonly Queue<float> _q = new Queue<float>();
        bool _on;
        float _a, _b, _at = 1f, _fade;
        public bool Speaking { get { lock (_q) return _on; } }
        public void Clear()
        {
            lock (_q) { _q.Clear(); _on = false; _a = _b = _fade = 0; _at = 1f; }
        }

        public void Push(float[] pcm)
        {
            if (pcm == null || pcm.Length == 0) return;
            lock (_q)
            {
                foreach (float f in pcm) _q.Enqueue(f);
                if (_q.Count > Most)
                {
                    while (_q.Count > Ready * 2) _q.Dequeue();
                    // Short ramp softens the abrupt skip.
                    _fade = 0; _at = 1f; _a = _b = 0;
                }
                if (_q.Count >= Ready) _on = true;
            }
        }
        public void Mix(float[] data, int channels, int rate)
        {
            if (channels <= 0 || rate <= 0) return;
            lock (_q)
            {
                if (!_on && _fade <= 0f) return;
                float step = (float)VoiceEncoder.Rate / rate;
                float ramp = 1f / Math.Max(1f, rate * 0.005f);
                for (int i = 0; i + channels <= data.Length; i += channels)
                {
                    for (_at += _on ? step : 0f; _at >= 1f && _on; _at -= 1f)
                    {
                        _a = _b;
                        if (_q.Count > 0) _b = _q.Dequeue();
                        else { _on = false; _at = 1f; break; }
                    }
                    _fade = Num.Clamp01(_fade + (_on ? ramp : -ramp));
                    float v = Num.Lerp(_a, _b, Num.Clamp01(_at)) * _fade;
                    for (int c = 0; c < channels; c++) data[i + c] = Num.Clamp(data[i + c] + v, -1f, 1f);
                }
            }
        }
    }
}
