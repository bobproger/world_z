using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Кто сейчас мнёт траву и где по воде идут круги. Трава под ногой ложится сразу, а поднимается секунды три.
    /// Мест всегда не больше десяти, кругов не больше восьми: видеокарта получает их одним массивом.
    /// </summary>
    public sealed class Treads
    {
        const int Bodies = 5, Trail = 5, Rings = 8;
        const float Recover = 3.2f, RingLife = 2.4f, Stride = 0.85f;
        static readonly int Spots = Shader.PropertyToID("_KotdTread"), Count = Shader.PropertyToID("_KotdTreads"),
            Circles = Shader.PropertyToID("_KotdRing"), CircleCount = Shader.PropertyToID("_KotdRings");

        struct Mark { public float X, Z, Radius, Power; }
        readonly Mark[] _bodies = new Mark[Bodies], _trail = new Mark[Trail];
        readonly float[] _reach = new float[Bodies];
        readonly Vector4[] _spots = new Vector4[Bodies + Trail], _rings = new Vector4[Rings], _sent = new Vector4[Rings];
        int _seen, _next, _ring;
        Vector2 _last;

        /// <summary>Сколько мест передано в этом кадре: для проверок.</summary>
        public int Shown { get; private set; }
        public int Waves { get; private set; }

        public void Begin() => _seen = 0;

        /// <summary>Кто-то стоит или идёт по земле. Ближние важнее: дальний уступает место.</summary>
        public void Press(Vector3 at, float radius, float distance)
        {
            int i = _seen < Bodies ? _seen++ : Far(distance);
            if (i < 0) return;
            _bodies[i] = new Mark { X = at.x, Z = at.z, Radius = radius, Power = 1f };
            _reach[i] = distance;
        }

        int Far(float distance)
        {
            int worst = -1;
            for (int i = 0; i < Bodies; i++) if (_reach[i] > distance) { distance = _reach[i]; worst = i; }
            return worst;
        }

        /// <summary>След за героем или его конём: примятое поднимается не сразу.</summary>
        public void Follow(Vector3 at, float radius)
        {
            var p = new Vector2(at.x, at.z);
            if ((p - _last).sqrMagnitude < Stride * Stride) return;
            // Первый кадр и переносы по карте следа не оставляют.
            if ((p - _last).sqrMagnitude < 9f) { _trail[_next] = new Mark { X = _last.x, Z = _last.y, Radius = radius, Power = 1f }; _next = (_next + 1) % Trail; }
            _last = p;
        }

        /// <summary>Круг по воде от шага, копыта или прыжка.</summary>
        public void Ring(Vector3 at, float power)
        {
            _rings[_ring] = new Vector4(at.x, at.z, 0.001f, Mathf.Clamp01(power));
            _ring = (_ring + 1) % Rings;
        }

        public void Send(float dt, LodProfile profile)
        {
            int limit = profile == LodProfile.Low ? 3 : profile == LodProfile.Medium ? 7 : Bodies + Trail, n = 0;
            for (int i = 0; i < _seen && n < limit; i++) _spots[n++] = new Vector4(_bodies[i].X, _bodies[i].Z, _bodies[i].Radius, 1f);
            for (int k = 0; k < Trail; k++)
            {
                // Свежие следы первыми: на слабом телефоне старым места может не хватить.
                int i = (_next + Trail - 1 - k) % Trail;
                if (_trail[i].Power <= 0f) continue;
                _trail[i].Power -= dt / Recover;
                if (_trail[i].Power > 0f && n < limit) _spots[n++] = new Vector4(_trail[i].X, _trail[i].Z, _trail[i].Radius, Mathf.SmoothStep(0f, 1f, _trail[i].Power));
            }
            Shown = n;
            Shader.SetGlobalVectorArray(Spots, _spots);
            Shader.SetGlobalFloat(Count, n);
            int w = 0;
            for (int i = 0; i < Rings; i++)
            {
                if (_rings[i].z <= 0f) continue;
                _rings[i].z += dt;
                if (_rings[i].z > RingLife) { _rings[i].z = 0f; continue; }
                float fade = 1f - _rings[i].z / RingLife;
                _sent[w++] = new Vector4(_rings[i].x, _rings[i].y, _rings[i].z, _rings[i].w * fade * fade);
            }
            Waves = w;
            Shader.SetGlobalVectorArray(Circles, _sent);
            Shader.SetGlobalFloat(CircleCount, w);
        }

        public void Clear()
        {
            _seen = 0;
            for (int i = 0; i < Trail; i++) _trail[i].Power = 0f;
            for (int i = 0; i < Rings; i++) _rings[i].z = 0f;
        }
    }
}
