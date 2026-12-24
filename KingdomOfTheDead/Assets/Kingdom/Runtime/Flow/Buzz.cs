using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Короткая дрожь телефона в руке: свой удар, выстрел в цель, рана. На компьютере и без моторчика ничего не делает.</summary>
    public static class Buzz
    {
        public static bool On = true;
        static float _next;
#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject _motor;
        static AndroidJavaClass _effect;
        static bool _asked, _strength;
#endif

        /// <summary>ms — сколько длится, power — сила от нуля до единицы.</summary>
        public static void Tap(int ms, float power)
        {
            if (!On || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.06f;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                if (!_asked)
                {
                    _asked = true;
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                        _motor = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    if (_motor != null && !_motor.Call<bool>("hasVibrator")) _motor = null;
                    if (_motor != null) { _effect = new AndroidJavaClass("android.os.VibrationEffect"); _strength = _motor.Call<bool>("hasAmplitudeControl"); }
                }
                if (_motor == null) return;
                using (var e = _effect.CallStatic<AndroidJavaObject>("createOneShot", (long)ms, _strength ? Mathf.Clamp(Mathf.RoundToInt(power * 255f), 1, 255) : -1)) _motor.Call("vibrate", e);
            }
            catch (System.Exception) { _motor = null; }
#endif
        }

        /// <summary>Не вызывается: по этой строке сборщик сам просит у системы право на дрожь.</summary>
#if UNITY_ANDROID
        [UnityEngine.Scripting.Preserve] static void Permission() => Handheld.Vibrate();
#endif
    }
}
