using System;
using System.Collections.Generic;

namespace Kotd.Core
{
    /// <summary>
    /// Голос: 16 кГц, один канал, сжатие IMA ADPCM вчетверо — 8 КБ в секунду, и только пока человек говорит.
    /// Каждое сообщение разжимается само по себе, поэтому потеря одного не портит остальные.
    /// </summary>
    public sealed class VoiceEncoder
    {
        public const int Rate = 16000, Frame = 960;
        int _index;
        float _floor = 0.004f, _gain = 1f;
        int _hang;

        /// <summary>Сжимает отрезок речи или возвращает null, если сейчас тихо. friend — друг говорит: его голос из динамика обратно не уходит.</summary>
        public byte[] Encode(float[] pcm, bool friend)
        {
            float sum = 0f, peak = 0f;
            foreach (float f in pcm) { sum += f * f; peak = MathF.Max(peak, MathF.Abs(f)); }
            float loud = MathF.Sqrt(sum / pcm.Length);
            // Фон комнаты запоминается медленно вверх и быстро вниз: ветер или телевизор не держат микрофон открытым.
            _floor = Num.Clamp(loud < _floor ? Num.Lerp(_floor, loud, 0.3f) : _floor * 1.01f + 1e-6f, 0.0008f, 0.03f);
            bool speech = loud > MathF.Max(0.006f, _floor * 2.6f) * (friend ? 3.5f : 1f);
            _hang = speech ? 6 : _hang - 1;
            if (_hang <= 0) return null;
            if (speech) _gain = Num.Lerp(_gain, Num.Clamp(0.13f / loud, 0.7f, 8f), 0.15f);
            float gain = MathF.Min(_gain, 0.95f / MathF.Max(0.01f, peak));

            int Sample(int i) => (int)(Num.Clamp(pcm[i] * gain, -1f, 1f) * 32767f);
            int value = Sample(0);
            var data = new byte[3 + (pcm.Length + 1) / 2];
            data[0] = (byte)value; data[1] = (byte)(value >> 8); data[2] = (byte)_index;
            for (int i = 0; i < pcm.Length; i++)
            {
                int step = Steps[_index], delta = Sample(i) - value, code = delta < 0 ? 8 : 0;
                delta = Math.Abs(delta);
                if (delta >= step) { code |= 4; delta -= step; }
                if (delta >= step >> 1) { code |= 2; delta -= step >> 1; }
                if (delta >= step >> 2) code |= 1;
                Next(ref value, ref _index, code);
                data[3 + i / 2] |= (byte)(code << (i & 1) * 4);
            }
            return data;
        }

        public static float[] Decode(byte[] data)
        {
            if (data.Length < 4 || data.Length > 3 + Frame || data[2] >= Steps.Length) throw new FormatException("Голос испорчен");
            int value = (short)(data[0] | data[1] << 8), index = data[2];
            var pcm = new float[(data.Length - 3) * 2];
            for (int i = 0; i < pcm.Length; i++) { Next(ref value, ref index, data[3 + i / 2] >> (i & 1) * 4 & 15); pcm[i] = value / 32768f; }
            return pcm;
        }

        static void Next(ref int value, ref int index, int code)
        {
            int step = Steps[index], d = step >> 3;
            if ((code & 4) != 0) d += step;
            if ((code & 2) != 0) d += step >> 1;
            if ((code & 1) != 0) d += step >> 2;
            value = Math.Max(-32768, Math.Min(32767, (code & 8) != 0 ? value - d : value + d));
            index = Math.Max(0, Math.Min(Steps.Length - 1, index + ((code & 4) != 0 ? ((code & 3) + 1) * 2 : -1)));
        }

        static readonly int[] Steps =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796,
            876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767
        };
    }

    /// <summary>Голос одного человека на пути к динамику. Кладёт игра, берёт поток звука. Небольшой запас сглаживает неровную связь.</summary>
    public sealed class VoiceQueue
    {
        const float Ready = 0.16f, Most = 0.7f;
        readonly Queue<float> _q = new Queue<float>();
        bool _on;
        float _a, _b, _at = 1f, _fade;

        public bool Speaking { get { lock (_q) return _on; } }

        public void Push(float[] pcm)
        {
            lock (_q)
            {
                foreach (float f in pcm) _q.Enqueue(f);
                // Связь догнала одним куском: старое пропускается, иначе голос отставал бы всё сильнее.
                if (_q.Count > Most * VoiceEncoder.Rate) while (_q.Count > Ready * VoiceEncoder.Rate) _q.Dequeue();
                if (_q.Count >= Ready * VoiceEncoder.Rate) _on = true;
            }
        }

        /// <summary>Добавляет голос в звук, который сейчас уходит в динамик.</summary>
        public void Mix(float[] data, int channels, int rate)
        {
            lock (_q)
            {
                if (!_on && _fade <= 0f) return;
                float step = (float)VoiceEncoder.Rate / rate;
                for (int i = 0; i + channels <= data.Length; i += channels)
                {
                    for (_at += _on ? step : 0f; _at >= 1f && _on; _at -= 1f)
                    {
                        _a = _b;
                        if (_q.Count > 0) _b = _q.Dequeue(); else { _on = false; _at = 1f; break; }
                    }
                    _fade = Num.Clamp01(_fade + (_on ? 0.01f : -0.01f));
                    float v = Num.Lerp(_a, _b, Num.Clamp01(_at)) * _fade;
                    for (int c = 0; c < channels; c++) data[i + c] = Num.Clamp(data[i + c] + v, -1f, 1f);
                }
            }
        }
    }
}
