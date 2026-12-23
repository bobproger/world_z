using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Огни факелов в темноте. Горят все, но пламя рисуется только у ближних, а отсвет на земле — у нескольких самых близких:
    /// больше слабый телефон не потянет. Отсвет переходит от факела к факелу плавно.
    /// </summary>
    sealed class Torchlight
    {
        const int Flames = 10, Spots = 4;
        const float Far = 55f, Dark = 0.45f;

        sealed class Spot { public GroundGlow Glow; public Vector3 At; public float Power; public bool Wanted; }
        struct Fire { public Vector3 At, Light; public float Far; }

        readonly Effects _effects;
        readonly Spot[] _spots = new Spot[Spots];
        readonly List<Fire> _near = new List<Fire>();
        readonly float[] _due = new float[Flames];
        readonly System.Comparison<Fire> _closer = (a, b) => a.Far.CompareTo(b.Far);
        bool _lit;

        public Torchlight(GameMap map, GameContent content, Effects effects, Transform parent)
        {
            _effects = effects;
            for (int i = 0; i < Spots; i++) _spots[i] = new Spot { Glow = new GroundGlow(map, content.Glow, parent, "Отсвет факела " + i, 4.2f) };
        }

        /// <summary>
        /// Откуда светит самый близкий горящий факел. Свет стоит чуть впереди пламени: вплотную к стене он скользил бы вдоль кладки
        /// и высвечивал одни швы.
        /// </summary>
        public Vector3? Nearest => _lit && _near.Count > 0 ? _near[0].Light : (Vector3?)null;

        public void Begin(float daylight) { _near.Clear(); _lit = daylight < Dark; }

        public void Offer(Vector3 at, Vector3 outward, Vector3 eye)
        {
            float far = (at - eye).sqrMagnitude;
            if (_lit && far < Far * Far) _near.Add(new Fire { At = at, Light = at + outward * 1.15f + Vector3.up * 0.2f, Far = far });
        }

        public void Settle()
        {
            _near.Sort(_closer);
            foreach (var s in _spots) s.Wanted = false;
            for (int i = 0; i < _near.Count && i < Spots; i++)
            {
                foreach (var s in _spots) if (s.Power > 0f && Same(s.At, _near[i].At)) { s.Wanted = true; break; }
            }
            for (int i = 0; i < _near.Count && i < Spots; i++)
            {
                Spot free = null;
                bool taken = false;
                foreach (var s in _spots)
                {
                    if (s.Wanted && Same(s.At, _near[i].At)) { taken = true; break; }
                    if (s.Power <= 0f && !s.Wanted) free = s;
                }
                if (taken || free == null) continue;
                free.At = _near[i].At;
                free.Wanted = true;
            }
        }

        static bool Same(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 0.01f;

        public void Tick(float dt, float time, float daylight)
        {
            for (int i = 0; i < _spots.Length; i++)
            {
                var s = _spots[i];
                s.Power = Mathf.MoveTowards(s.Power, s.Wanted && _lit ? 1f : 0f, dt * 2.2f);
                if (s.Power <= 0f) { s.Glow.Hide(); continue; }
                float flicker = 0.82f + 0.18f * Mathf.PerlinNoise(time * 4.1f, i * 3.7f);
                s.Glow.Show(s.At, new Color(0.4f, 0.25f, 0.12f) * (s.Power * flicker * Mathf.InverseLerp(Dark, 0.1f, daylight)));
            }
            if (!_lit) return;
            for (int i = 0; i < _near.Count && i < Flames; i++)
            {
                bool close = _near[i].Far < 18f * 18f;
                for (_due[i] += dt * (close ? 17f : 9f); _due[i] >= 1f; _due[i]--)
                {
                    _effects.TorchFlame(_near[i].At, close ? 1f : 1.3f);
                    if (close && Random.value < 0.03f) _effects.Spark(_near[i].At + Vector3.up * 0.15f);
                }
            }
        }
    }
}
