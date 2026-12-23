using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Слышит, когда ступня встала на землю. На экране — по самим костям, поэтому шаг совпадает с ногой у любой походки.
    /// За спиной кости не двигаются, и там шаг берётся из фазы: мертвеца сзади слышно так же.
    /// </summary>
    public sealed class Soles
    {
        readonly CharacterBody _body;
        readonly Transform[] _feet = new Transform[2];
        readonly float[] _low = new float[2], _top = new float[2], _rest = new float[2];
        readonly bool[] _up = new bool[2];
        int _half = -1;

        public Soles(CharacterBody body)
        {
            _body = body;
            _feet[0] = body.Bone("LeftFoot") ?? body.Bone("Left_Foot");
            _feet[1] = body.Bone("RightFoot") ?? body.Bone("Right_Foot");
        }

        /// <summary>true — в этом кадре нога встала. at — где.</summary>
        public bool Tick(float dt, float phase, float speed, out Vector3 at)
        {
            at = _body.Pivot.position;
            bool walks = speed > 0.25f, seen = false;
            foreach (var r in _body.Renderers) if (r.enabled && r.isVisible) { seen = true; break; }
            if (!seen || _feet[0] == null || _feet[1] == null)
            {
                int half = phase < 0.5f ? 0 : 1;
                bool turn = half != _half && _half >= 0 && walks;
                _half = half;
                return turn;
            }
            _half = -1;
            bool stepped = false;
            for (int i = 0; i < 2; i++)
            {
                _rest[i] -= dt;
                float y = _feet[i].position.y - at.y;
                // Нижняя точка медленно подтягивается вверх: поза и рост у каждого свои.
                _low[i] = Mathf.Min(y, _low[i] + dt * 0.12f);
                if (!_up[i])
                {
                    if (y > _low[i] + 0.045f) { _up[i] = true; _top[i] = y; }
                    continue;
                }
                _top[i] = Mathf.Max(_top[i], y);
                if (y > _low[i] + Mathf.Max(0.02f, (_top[i] - _low[i]) * 0.3f)) continue;
                _up[i] = false;
                if (!walks || _rest[i] > 0f) continue;
                _rest[i] = 0.22f;
                at = new Vector3(_feet[i].position.x, at.y, _feet[i].position.z);
                stepped = true;
            }
            return stepped;
        }
    }
}
