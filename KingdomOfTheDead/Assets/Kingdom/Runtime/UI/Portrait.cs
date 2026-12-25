using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Kotd.Game
{
    /// <summary>
    /// Герой в сумке: тот же рыцарь, та же вещь в руке и тот же доспех, что на острове. Стоит далеко под островом
    /// перед своей камерой и живёт, только пока открыта сумка. Пальцем его можно повернуть.
    /// </summary>
    public sealed class Portrait : MonoBehaviour
    {
        static readonly Vector3 Place = new Vector3(0f, -600f, 0f);
        GameObject _stage;
        Camera _camera;
        CharacterBody _body;
        HeroLook _look;
        RenderTexture _picture;
        GameSession _session;
        float _time, _turn = 14f;

        public static Portrait Create(RectTransform parent)
        {
            var g = UiKit.Rect(parent, "Герой").gameObject;
            var image = g.AddComponent<RawImage>();
            image.raycastTarget = true;
            var p = g.AddComponent<Portrait>();
            g.AddComponent<LookPad>().Look = d => p._turn -= d.x * 0.45f;
            return p;
        }

        public void Watch(GameContent content, GameSession session)
        {
            var entry = content.Hero;
            _session = session;
            if (_stage != null) return;
            _stage = new GameObject("Герой в сумке");
            _stage.transform.position = Place;
            _body = new CharacterBody(entry, _stage.transform);
            _look = new HeroLook(content, _body);
            _look.Player.Free();
            Light("Свет", new Vector3(1.5f, 2.3f, 2.2f), new Color(1f, .93f, .82f), 7f);
            Light("Отсвет", new Vector3(-1.9f, 1.4f, 1.1f), new Color(.62f, .74f, 1f), 4f);
            var eye = new GameObject("Камера сумки");
            eye.transform.SetParent(_stage.transform, false);
            eye.transform.SetLocalPositionAndRotation(new Vector3(0f, 1.18f, 4.6f), Quaternion.Euler(2.6f, 180f, 0f));
            _camera = eye.AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(.075f, .06f, .055f, 1f);
            _camera.fieldOfView = 27f;
            _camera.nearClipPlane = .3f;
            _camera.farClipPlane = 9f;
            _camera.cullingMask = 1 << Layers.Creatures;
            _camera.allowMSAA = false;
            var data = _camera.GetUniversalAdditionalCameraData();
            data.renderShadows = data.renderPostProcessing = false;
            _picture = new RenderTexture(588, 980, 24) { name = "Герой в сумке" };
            _camera.targetTexture = _picture;
            GetComponent<RawImage>().texture = _picture;
            _stage.SetActive(isActiveAndEnabled);
        }

        void Light(string name, Vector3 at, Color color, float power)
        {
            var l = _stage.transform.Child(name).AddComponent<Light>();
            l.transform.localPosition = at;
            l.type = LightType.Point;
            l.color = color;
            l.intensity = power;
            l.range = 7f;
            l.shadows = LightShadows.None;
            l.cullingMask = 1 << Layers.Creatures;
        }

        void OnEnable() { if (_stage != null) { _stage.SetActive(true); _look.Player.Run(true); _turn = 14f; } }
        void OnDisable() { if (_stage != null) _stage.SetActive(false); }

        void Update()
        {
            if (_stage == null || _session == null) return;
            float dt = Mathf.Min(.05f, Time.unscaledDeltaTime);
            _time += dt;
            var tool = _session.Hero.Tool;
            _look.Hold(tool);
            _look.Wear(_session.Bag);
            var player = _look.Player;
            player.Move(0, 1f, _time / 4f);
            var carry = ArmoryRules.Ranged(tool) ? _look.ArmoryClip(tool, "Charge") : null;
            if (carry != null) player.PlayUpper(carry, .15f, 0f); else player.StopUpper(.15f);
            player.Tick(dt);
            _body.Pivot.localRotation = Quaternion.Euler(0f, _turn, 0f);
        }

        void LateUpdate()
        {
            if (_stage != null && _session != null) _look.Arms(Mathf.Min(.05f, Time.unscaledDeltaTime), false, false, false, 0f, _body.Pivot.eulerAngles.y, 0f);
        }

        void OnDestroy()
        {
            if (_stage == null) return;
            _look.Player.Dispose();
            Destroy(_stage);
            _picture.Release();
        }
    }
}
