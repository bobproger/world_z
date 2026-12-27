using System;
using System.Collections.Generic;
using Concentus;
using Concentus.Enums;

namespace Kotd.Core
{
    /// <summary>
    /// Речь в сеть: Opus, моно, 16 кГц, отрезки по 40 мс. Молчание не передаётся. Начало фразы не теряется: два отрезка до неё хранятся и уходят вместе с ней.
    /// Каждый отрезок знает свой номер, поэтому пропавшее слышно коротким провалом, а не сдвигом.
    /// </summary>
    public sealed class VoiceEncoder
    {
        public const int Rate = 16000, Frame = 640, Bitrate = 20000, WeakBitrate = 12000;
        public const int Header = 7, MaxPayload = 400;
        const int Before = 2, After = 7;
        readonly IOpusEncoder _opus;
        readonly float[][] _kept = new float[Before + 1][];
        readonly float[] _scaled = new float[Frame];
        readonly byte[] _bits = new byte[MaxPayload];
        /// <summary>Такой громкости добиваются громкие слоги, и сильнее этого тихий микрофон не усиливают.</summary>
        const float Loud = 0.3f, Boost = 90f;
        float _floor = Calm, _least = 1f, _gain = 6f, _prev, _high, _leak = 0.15f, _voice;
        const float Calm = 0.0008f;
        int _hang, _at, _ready, _heard;
        ushort _seq;
        uint _stream = Fresh();
        bool _newTalk = true, _weak;
        static VoiceEncoder() { OpusCodecFactory.AttemptToUseNativeLibrary = false; }
        static uint Fresh() => BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0);

        public VoiceEncoder()
        {
            for (int i = 0; i < _kept.Length; i++) _kept[i] = new float[Frame];
            _opus = OpusCodecFactory.CreateEncoder(Rate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
            _opus.Bitrate = Bitrate;
            _opus.UseVBR = true;
            _opus.UseConstrainedVBR = true;
            _opus.Complexity = 5;
            _opus.UseDTX = false;
            _opus.UseInbandFEC = false;
        }

        /// <summary>Слабая сеть: речь чуть проще, зато без разрывов.</summary>
        public bool Weak { get => _weak; set { if (_weak == value) return; _weak = value; _opus.Bitrate = value ? WeakBitrate : Bitrate; } }

        public void Reset()
        {
            _opus.ResetState();
            _hang = _ready = 0; _newTalk = true; _prev = _high = 0f;
            // Громкость голоса помнится: после паузы или обрыва первое слово не должно быть тихим.
            _floor = Calm; _least = 1f; _heard = 0; _stream = Fresh(); _seq = 0;
        }

        /// <summary>
        /// Отрезок с микрофона. played — насколько громко сейчас звучит друг из динамика. Телефон сам вычитает его голос из микрофона, но не всегда до конца:
        /// остаток узнаётся по громкости и не отправляется, иначе друг слышал бы сам себя. Настоящая речь громче остатка и проходит, даже когда говорят оба.
        /// </summary>
        public void Encode(float[] pcm, float played, List<byte[]> packets)
        {
            if (pcm == null || pcm.Length != Frame) throw new ArgumentException("Неверная длина кадра речи");
            var now = _kept[_at];
            _at = (_at + 1) % _kept.Length;
            float sum = 0f;
            for (int i = 0; i < Frame; i++)
            {
                // Гул и постоянная составляющая не нужны.
                float x = Num.Clamp(pcm[i], -1f, 1f);
                _high = x - _prev + 0.965f * _high;
                _prev = x;
                now[i] = _high;
                sum += _high * _high;
            }
            float rms = MathF.Sqrt(sum / Frame);

            // Шум вокруг — самое тихое за две секунды: между словами всегда есть паузы.
            _least = MathF.Min(_least, rms);
            if (++_heard >= 50) { _heard = 0; _floor = Num.Lerp(_floor, Num.Clamp(_least, 0.0002f, 0.02f), 0.6f); _least = 1f; }
            float echo = 0f;
            if (played > 0.02f)
            {
                float share = rms / played;
                _leak = Num.Clamp(Num.Lerp(_leak, share, share < _leak ? 0.2f : 0.008f), 0f, 0.8f);
                echo = _leak * played * 1.7f;
            }
            // Телефоны слышат очень по-разному: у одних речь на вытянутой руке в двадцать раз тише, чем у других.
            bool speech = rms > MathF.Max(MathF.Max(0.0007f, _floor * 2f), echo);
            _hang = speech ? After : Math.Max(0, _hang - 1);
            if (_hang == 0)
            {
                _newTalk = true;
                _ready = Math.Min(Before, _ready + 1);
                return;
            }
            float gain = _gain;
            if (speech)
            {
                // Меряются громкие слоги, а не окончания слов. Чем шумнее вокруг, тем меньше усиление: иначе друг слышал бы шум.
                _voice = MathF.Max(rms, _voice * 0.98f);
                float want = Num.Clamp(Loud / _voice, 0.7f, Num.Clamp(0.02f / _floor, 3f, Boost));
                _gain = Num.Lerp(_gain, want, want < _gain ? 0.4f : 0.15f);
            }
            if (_newTalk)
            {
                _opus.ResetState();
                for (int k = _ready; k > 0; k--) Pack(_kept[(_at + _kept.Length - 1 - k) % _kept.Length], gain, gain, packets);
            }
            _ready = 0;
            Pack(now, gain, _gain, packets);
        }

        void Pack(float[] from, float g0, float g1, List<byte[]> packets)
        {
            // Громкость меняется плавно внутри отрезка, а пики скругляются: без щелчков и хрипа.
            for (int i = 0; i < Frame; i++)
            {
                float x = from[i] * (g0 + (g1 - g0) * i / Frame), a = MathF.Abs(x);
                if (a > 0.6f) x = MathF.Sign(x) * (0.6f + 0.35f * (1f - 1f / (1f + (a - 0.6f) / 0.35f)));
                _scaled[i] = x;
            }
            int n = _opus.Encode(_scaled.AsSpan(), Frame, _bits.AsSpan(), _bits.Length);
            if (n <= 0 || n > MaxPayload) return;
            var data = new byte[Header + n];
            for (int i = 0; i < 4; i++) data[i] = (byte)(_stream >> (8 * i));
            data[4] = (byte)_seq; data[5] = (byte)(_seq >> 8); data[6] = (byte)(_newTalk ? 1 : 0);
            _newTalk = false;
            unchecked { _seq++; }
            Buffer.BlockCopy(_bits, 0, data, Header, n);
            packets.Add(data);
        }
    }

    /// <summary>Что с микрофоном у говорящего: друг видит, почему его не слышно.</summary>
    public enum MicState { Fine = 0, Muted = 1, Forbidden = 2, Silent = 3 }

    /// <summary>Несколько отрезков речи одним сообщением: на слабой сети лишние байты каждой посылки дороже самой речи.</summary>
    public static class VoiceBundle
    {
        public static byte[] Join(List<byte[]> packets)
        {
            var w = new WireWriter();
            foreach (var p in packets) w.Bytes(p);
            return w.ToArray();
        }
        /// <summary>Вместо речи — состояние микрофона. Старые версии такой отрезок просто пропускают.</summary>
        public static byte[] Join(MicState state) => Join(new List<byte[]> { new[] { (byte)state } });
        public static bool IsState(byte[] packet, out MicState state) { bool is1 = packet != null && packet.Length == 1 && packet[0] <= (byte)MicState.Silent; state = is1 ? (MicState)packet[0] : MicState.Fine; return is1; }
        public static IEnumerable<byte[]> Split(byte[] bundle)
        {
            var r = new WireReader(bundle);
            for (int i = 0; i < 16 && !r.End; i++) yield return r.Bytes();
        }
    }

    /// <summary>Речь одного друга. Сразу 48 кГц: столько играет телефон, и лишнего пересчёта, от которого голос звенит, нет.</summary>
    public sealed class VoiceDecoder
    {
        public const int Rate = 48000, Frame = VoiceEncoder.Frame * (Rate / VoiceEncoder.Rate);
        readonly IOpusDecoder _opus;
        bool _hasSequence;
        ushort _expected;
        uint _stream;
        /// <summary>Последний отрезок начинал фразу.</summary>
        public bool Started { get; private set; }
        public VoiceDecoder()
        {
            OpusCodecFactory.AttemptToUseNativeLibrary = false;
            _opus = OpusCodecFactory.CreateDecoder(Rate, 1);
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
            if (_hasSequence && missing >= 32768) return Array.Empty<float>(); // повтор или опоздавший
            if (start || !_hasSequence || missing > 2) { _opus.ResetState(); missing = 0; }
            Started = start;
            var pcm = new float[Frame * (missing + 1)];
            try
            {
                for (int i = 0; i < missing; i++)
                    _opus.Decode(ReadOnlySpan<byte>.Empty, pcm.AsSpan(i * Frame, Frame), Frame, false);
                int n = _opus.Decode(data.AsSpan(VoiceEncoder.Header), pcm.AsSpan(missing * Frame, Frame), Frame, false);
                if (n != Frame) throw new FormatException("Неверная длина речи");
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

    /// <summary>
    /// Голос перед динамиком. Сеть приносит речь неровно, поэтому немного её всегда в запасе. Запас подстраивается сам: на ровной сети он мал и ответ слышен
    /// сразу, а после каждого провала посреди фразы растёт. Лишнее проигрывается чуть быстрее, а не копится.
    /// </summary>
    public sealed class VoiceQueue
    {
        const int Rate = VoiceDecoder.Rate, Size = Rate;
        const float Least = 0.08f, Most = 0.45f;
        readonly float[] _ring = new float[Size];
        int _head, _count;
        bool _on, _cut;
        float _spare = 0.1f, _waited, _a, _b, _at = 1f, _fade, _level;

        public bool Speaking { get { lock (_ring) return _on; } }
        /// <summary>Сколько раз речь друга начинала звучать: короткую фразу взгляд раз в кадр может не застать.</summary>
        public int Turns { get { lock (_ring) return _turns; } }
        int _turns;
        /// <summary>Запас, с.</summary>
        public float Spare { get { lock (_ring) return _spare; } }
        /// <summary>Сколько речи ждёт очереди, с.</summary>
        public float Waiting { get { lock (_ring) return (float)_count / Rate; } }
        /// <summary>Насколько громко голос звучит сейчас.</summary>
        public float Level => _level;
        /// <summary>Сколько раз речь обрывалась посреди фразы.</summary>
        public int Cuts { get; private set; }
        public void Clear() { lock (_ring) { _head = _count = 0; _on = _cut = false; _a = _b = _fade = _level = _waited = 0f; _at = 1f; } }

        /// <summary>start — с этого отрезка началась фраза.</summary>
        public void Push(float[] pcm, bool start = false)
        {
            if (pcm == null || pcm.Length == 0 || pcm.Length > Size) return;
            lock (_ring)
            {
                if (start) { _cut = false; _spare = MathF.Max(Least, _spare - 0.012f); }
                else if (_cut) { _cut = false; Cuts++; _spare = MathF.Min(Most, _spare * 1.3f + 0.03f); }
                int over = _count + pcm.Length - Size * 8 / 10;
                if (over > 0)
                {
                    int keep = Math.Min(_count, (int)(_spare * Rate));
                    _head = (_head + _count - keep) % Size;
                    _count = keep;
                    _fade = 0f;
                }
                int to = (_head + _count) % Size, first = Math.Min(pcm.Length, Size - to);
                Array.Copy(pcm, 0, _ring, to, first);
                Array.Copy(pcm, first, _ring, 0, pcm.Length - first);
                _count += pcm.Length;
            }
        }

        public void Mix(float[] data, int channels, int rate)
        {
            if (channels <= 0 || rate <= 0) return;
            lock (_ring)
            {
                int frames = data.Length / channels;
                if (!_on && _count > 0)
                {
                    // Короткое слово меньше запаса: дальше запаса оно ждать не станет.
                    _waited += (float)frames / rate;
                    if (_count >= _spare * Rate || _waited >= _spare) { _on = true; _turns++; _waited = 0f; }
                }
                float loud = 0f;
                if (_on || _fade > 0f)
                {
                    float extra = (float)_count / Rate - _spare;
                    float step = (float)Rate / rate * (extra > 0.3f ? 1.12f : extra > 0.12f ? 1.05f : 1f), ramp = 1f / MathF.Max(1f, rate * 0.006f);
                    for (int f = 0, i = 0; f < frames; f++, i += channels)
                    {
                        for (_at += _on ? step : 0f; _at >= 1f && _on; _at -= 1f)
                        {
                            _a = _b;
                            if (_count > 0) { _b = _ring[_head]; _head = (_head + 1) % Size; _count--; }
                            else { _on = false; _cut = true; _at = 1f; break; }
                        }
                        _fade = Num.Clamp01(_fade + (_on ? ramp : -ramp));
                        float v = Num.Lerp(_a, _b, Num.Clamp01(_at)) * _fade;
                        loud += v * v;
                        for (int c = 0; c < channels; c++) data[i + c] = Num.Clamp(data[i + c] + v, -1f, 1f);
                    }
                }
                loud = frames > 0 ? MathF.Sqrt(loud / frames) : 0f;
                // Эхо в комнате живёт дольше звука.
                _level = MathF.Max(loud, _level * MathF.Exp(-frames / (rate * 0.12f)));
            }
        }
    }
}
