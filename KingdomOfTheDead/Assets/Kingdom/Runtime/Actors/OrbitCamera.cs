using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Камера третьего лица: вращается вокруг героя и не проходит сквозь стены, дома и рельеф.</summary>
    public sealed class OrbitCamera
    {
        const float CloseWalk = 3.85f, LegacyDistance = 4.7f, Shoulder = 0.35f, AimShoulder = 0.86f, AimNear = 0.56f, AimAngle = 0.8f, DrawAngle = 0.7f, Radius = 0.2f, Highest = -32f, AimHighest = -54f;
        /// <summary>Верхом: взгляд выше, камера дальше и быстрее доворачивает вслед.</summary>
        const float SaddleRise = 0.55f, SaddleFar = 0.36f, FollowOnFoot = 38f, FollowOnHorse = 54f;
        public readonly Camera Camera;
        public float Yaw, Pitch = 13f;
        /// <summary>Множитель отдаления: стройке нужен обзор шире.</summary>
        public float Zoom = 1f;
        /// <summary>Герой целится: камера уходит за плечо, чтобы он не закрывал цель, и смотрит выше — туда, где летают.</summary>
        public bool Aiming;
        /// <summary>Насколько натянута тетива: чем сильнее, тем ближе картинка.</summary>
        public float Draw;
        /// <summary>За баллистой и на башне камера не прижимается к спине: её закрыли бы ложе и столбы.</summary>
        public bool Roomy;
        /// <summary>Луч через середину экрана: куда смотрит крестик.</summary>
        public Ray Sight { get; private set; }
        readonly float _angle;
        float _narrow = 1f, _lift;
        /// <summary>За рычагом баллисты камера поднимается: иначе крестик закрывают герой и плечи лука.</summary>
        public bool Above;
        /// <summary>Съёмка для протокола: камера стоит, где скажут, а не за спиной героя. В обычной игре пусто.</summary>
        public System.Func<(Vector3 From, Vector3 To)> Watch;
        float _walk = CloseWalk, _distance = CloseWalk, _zoom = 1f, _shake, _sinceLook = 10f, _aim;
        Vector3 _focus;
        bool _placed;
        /// <summary>В комнате камеру прижимает к спине: берём угол шире и уходим дальше вбок, чтобы герой не закрывал полкадра.</summary>
        float _tight;

        public OrbitCamera(Camera camera) { Camera = camera; _angle = camera.fieldOfView; Sight = new Ray(camera.transform.position, camera.transform.forward); }

        /// <summary>Куда камера смотрит на герое: ветки на этом луче становятся прозрачнее. При съёмке для протокола — никуда.</summary>
        public Vector4 Hero { get; private set; }

        /// <summary>Поставить сразу на место: новая партия, загрузка, возвращение к жизни.</summary>
        public void Snap(float yaw) { Yaw = yaw; Pitch = 13f; Zoom = _zoom = 1f; _placed = false; }

        // The user controls only the free on-foot camera. Mounted/aim/build keep their own framing.
        public float WalkDistance => _walk;
        public void ZoomOnFoot(float delta)
        {
            _walk = Mathf.Clamp(_walk - 4f * delta, 3.45f, 5.4f);
        }

        public void Shake(float power) => _shake = Mathf.Max(_shake, power);

        /// <summary>mounted — насколько герой уже на коне, 0–1.</summary>
        public void Tick(float dt, Vector3 feet, Vector2 look, float strafe, bool follow, float mounted = 0f)
        {
            _sinceLook = look.sqrMagnitude > 0.0001f ? 0f : _sinceLook + dt;
            Yaw = Mathf.Repeat(Yaw + look.x, 360f);
            _aim = Mathf.MoveTowards(_aim, Aiming ? 1f : 0f, dt * (Aiming ? 5f : 3f));
            _narrow = Mathf.Lerp(_narrow, Aiming ? Mathf.Lerp(AimAngle, DrawAngle, Draw) + (Roomy ? .06f : 0f) : 1f, 1f - Mathf.Exp(-9f * dt));
            if (_narrow > .9995f) _narrow = 1f;
            bool cramped = _placed && !Aiming && !Roomy && mounted <= 0f && Zoom <= 1.01f;
            _tight = Mathf.MoveTowards(_tight, cramped ? Mathf.InverseLerp(2.5f, 1.2f, _distance) : 0f, dt * 1.4f);
            float room = Mathf.SmoothStep(0f, 1f, _tight);
            Camera.fieldOfView = _angle * _narrow * (1f + 0.24f * room);
            Pitch = Mathf.Clamp(Pitch + look.y, Mathf.Lerp(Highest, AimHighest, _aim), 68f);
            // Мягкий доворот вслед за бегом вбок: одной рукой можно идти и поворачивать.
            if (follow && _sinceLook > 0.6f) Yaw = Mathf.Repeat(Yaw + strafe * Mathf.Lerp(FollowOnFoot, FollowOnHorse, mounted) * dt, 360f);

            _lift = Mathf.MoveTowards(_lift, Above ? 1f : 0f, dt * 2f);
            var focus = feet + Vector3.up * (1.52f + SaddleRise * mounted + .62f * _lift + .1f * room);
            // По горизонтали камера идёт точно за героем, по высоте сглаживает ступени и прыжки.
            if (!_placed) { _focus = focus; _distance = _walk; _placed = true; }
            else _focus = new Vector3(focus.x, Mathf.Lerp(_focus.y, focus.y, 1f - Mathf.Exp(-9f * dt)), focus.z);

            _zoom = Mathf.Lerp(_zoom, Zoom, 1f - Mathf.Exp(-5f * dt));
            var rotation = Quaternion.Euler(Pitch, Yaw, 0f);
            float shoulder = Mathf.Lerp(Shoulder, AimShoulder, Mathf.Max(Mathf.SmoothStep(0f, 1f, Mathf.Max(_aim, _lift)), .55f * room));
            var side = rotation * Vector3.right * shoulder;
            var origin = _focus;
            if (!Physics.SphereCast(origin, Radius, side.normalized, out _, shoulder, Layers.CameraBlockMask, QueryTriggerInteraction.Ignore)) origin += side;

            var back = rotation * Vector3.back;
            // Keep the original boom in aim, mounted, building, station and menu views.
            float wide = Mathf.Max(Mathf.Clamp01(mounted), Mathf.SmoothStep(0f, 1f, _aim));
            wide = Roomy ? 1f : Mathf.Max(wide, Mathf.InverseLerp(1f, 1.5f, _zoom));
            float want = Mathf.Lerp(_walk, LegacyDistance, wide) * (1f + SaddleFar * mounted) * _zoom * Mathf.Lerp(1f, Roomy ? .85f : AimNear, Mathf.SmoothStep(0f, 1f, _aim)) * Mathf.Lerp(1f, 0.72f, Mathf.InverseLerp(5f, Highest, Pitch)) * Mathf.Lerp(1f, 0.75f, Mathf.InverseLerp(Highest, AimHighest, Pitch));
            bool blocked = Physics.SphereCast(origin, Radius, back, out var hit, want, Layers.CameraBlockMask, QueryTriggerInteraction.Ignore);
            float free = blocked ? Mathf.Max(0f, hit.distance - .015f) : want;
            // К стене камера прижимается мгновенно, к прицелу — вместе с плечом, назад отходит плавно.
            _distance = blocked && free < _distance ? free : Mathf.Lerp(_distance, free, 1f - Mathf.Exp((Aiming ? -11f : -6f) * dt));

            var t = Camera.transform;
            t.position = origin + back * _distance;
            Sight = new Ray(t.position, rotation * Vector3.forward);
            if (_shake > 0f)
            {
                _shake = Mathf.Max(0f, _shake - dt * 2.6f);
                float n = Time.time * 27f, k = _shake * _shake;
                rotation *= Quaternion.Euler((Mathf.PerlinNoise(n, 0.1f) - 0.5f) * 5f * k, (Mathf.PerlinNoise(0.3f, n) - 0.5f) * 5f * k, 0f);
            }
            t.rotation = rotation;
            Hero = new Vector4(_focus.x, _focus.y - 0.45f, _focus.z, Watch == null ? 1f : 0f);
            if (Watch == null) return;
            var (from, to) = Watch();
            t.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
        }
    }
}
