using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Намерения игрока за кадр. Их пишут сенсорный экран, клавиатура (для проверки на компьютере) и автопрогон,
    /// а читает герой: он не знает, откуда пришла команда.
    /// </summary>
    public sealed class Controls
    {
        /// <summary>Джойстик: x — вправо, y — вперёд, длина 0–1.</summary>
        public Vector2 Move;
        /// <summary>Поворот камеры за кадр, градусы.</summary>
        public Vector2 Look;
        /// <summary>Pinch separation delta in screen heights. Positive = move closer.</summary>
        public float ZoomDelta;
        public bool Sprint, AttackHeld, Block;
        /// <summary>Нажатия живут один кадр.</summary>
        public bool Attack, AttackReleased, AttackCancelled, Jump, Dismount, Interact, Heal, Repair, CallSteed;

        public void EndFrame()
        {
            Look = Vector2.zero;
            ZoomDelta = 0f;
            Attack = AttackReleased = AttackCancelled = Jump = Dismount = Interact = Heal = Repair = CallSteed = false;
        }

        public void Clear()
        {
            EndFrame();
            AttackCancelled = true;
            Move = Vector2.zero;
            Sprint = AttackHeld = Block = false;
        }
    }

    /// <summary>Клавиатура и мышь: только редактор и сборки для компьютера.</summary>
    public static class DesktopInput
    {
#if UNITY_EDITOR || UNITY_STANDALONE
        static Vector3 _mouse;
        static bool _moved, _blocked;
#endif

        public static void Read(Controls c, float sensitivity)
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            var move = new Vector2(Axis(KeyCode.D, KeyCode.A), Axis(KeyCode.W, KeyCode.S));
            if (move.sqrMagnitude > 0f) { c.Move = Vector2.ClampMagnitude(move, 1f); c.Sprint = Input.GetKey(KeyCode.LeftShift); _moved = true; }
            else if (_moved) { c.Move = Vector2.zero; c.Sprint = _moved = false; }
            if (Input.GetMouseButtonDown(1)) _mouse = Input.mousePosition;
            if (Input.GetMouseButton(1))
            {
                var d = Input.mousePosition - _mouse;
                _mouse = Input.mousePosition;
                c.Look += new Vector2(d.x, -d.y) * 0.16f * sensitivity;
            }
            if (Input.GetKeyDown(KeyCode.F)) c.Attack = true;
            if (Input.GetKey(KeyCode.F)) c.AttackHeld = true; else if (Input.GetKeyUp(KeyCode.F)) { c.AttackHeld = false; c.AttackReleased = true; }
            if (Input.GetKey(KeyCode.Q)) c.Block = _blocked = true; else if (_blocked) c.Block = _blocked = false;
            if (Input.GetKeyDown(KeyCode.Space)) c.Jump = true;
            if (Input.GetKeyDown(KeyCode.LeftControl)) c.Dismount = true;
            if (Input.GetKeyDown(KeyCode.E)) c.Interact = true;
            if (Input.GetKeyDown(KeyCode.H)) c.Heal = true;
            if (Input.GetKeyDown(KeyCode.R)) c.Repair = true;
            if (Input.GetKeyDown(KeyCode.C)) c.CallSteed = true;
#endif
        }

        static float Axis(KeyCode plus, KeyCode minus) => (Input.GetKey(plus) ? 1f : 0f) - (Input.GetKey(minus) ? 1f : 0f);
    }
}
