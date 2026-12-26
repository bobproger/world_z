using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Плащ рыцаря: полы отстают от бегущего, взлетают в прыжке и ходят по общему ветру. Кости не нужны: считает шейдер Kingdom/Knight,
    /// здесь только то, куда ткань сейчас тянет.
    /// </summary>
    public sealed class Cloak
    {
        static readonly int TrailId = Shader.PropertyToID("_Trail"), BodyId = Shader.PropertyToID("_Body");
        readonly Renderer _skin;
        readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        readonly float _phase;
        Vector3 _last, _lag, _speed;
        bool _known;

        public Cloak(Renderer skin, float phase) { _skin = skin; _phase = phase; }

        public void Tick(float dt, Vector3 at)
        {
            if (_skin == null || dt <= 0f) return;
            var move = _known ? (at - _last) / dt : Vector3.zero;
            _known = true; _last = at;
            // Перенос на новое место — не рывок.
            if (move.sqrMagnitude > 400f) move = Vector3.zero;
            var want = new Vector3(-move.x * 0.052f, Mathf.Clamp(-move.y * 0.035f, -0.04f, 0.24f), -move.z * 0.052f);
            want = Vector3.ClampMagnitude(want, 0.40f);
            // Ткань с весом: догоняет с опозданием и чуть перелетает.
            for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= 0.02f)
            {
                float step = Mathf.Min(left, 0.02f);
                _speed += ((want - _lag) * 58f - _speed * 9.5f) * step;
                _lag += _speed * step;
            }
            _block.SetVector(TrailId, new Vector4(_lag.x, _lag.y, _lag.z, _phase));
            _block.SetVector(BodyId, new Vector4(at.x, at.y, at.z, 1f));
            _skin.SetPropertyBlock(_block);
        }
    }
}
