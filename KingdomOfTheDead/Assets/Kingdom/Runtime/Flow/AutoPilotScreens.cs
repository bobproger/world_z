using System.Collections;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Экраны на настоящей сборке, ключ -kotdHome -kotdScreens: сердце, карта, стройка, пауза, — и ночь, которую позвали раньше.</summary>
    public sealed partial class AutoPilot
    {
        IEnumerator ScreensStory(Vec2 camp)
        {
            _always = () => { H.Health = 100f; H.Stamina = 100f; };
            Supply();
            Stand(camp + Vec2.FromYaw(200f) * 2.6f);
            yield return Wait(0.6f);
            Game.Hud.Build.Open();
            for (int i = 0; i < 20; i++) yield return null;
            yield return Shot("build_panel");
            Game.Play.Build.Close();
            yield return Wait(0.3f);
            Game.Hud.MapPressed();
            yield return Until(() => Game.Top is MapScreen, 3f);
            for (int i = 0; i < 10; i++) yield return null;
            yield return Shot("map_sides");
            Game.Back();
            Game.Hud.PausePressed();
            yield return Until(() => Game.Top is PauseScreen, 3f);
            for (int i = 0; i < 6; i++) yield return null;
            yield return Shot("pause");
            Tap(b => UiKit.TextOf(b)?.text == "Настройки");
            yield return Until(() => Game.Top is SettingsScreen, 3f);
            for (int i = 0; i < 6; i++) yield return null;
            Check("Настройки открыты", Game.Top is SettingsScreen);
            yield return Shot("settings");
            while (Game.Top != null) { Game.Back(); yield return null; }
            yield return Wait(0.3f);
            Stand(camp + Vec2.FromYaw(200f) * 2.6f);
            H.Yaw = 20f;
            yield return Until(() => Game.Play.Current.Kind == InteractionKind.Heart, 3f);
            Game.Play.Interact();
            yield return Until(() => Game.Top is HeartScreen, 5f);
            for (int i = 0; i < 6; i++) yield return null;
            Check("Экран сердца открыт", Game.Top is HeartScreen);
            yield return Shot("heart");
            float before = S.Cycle.TimeToNight;
            Tap(b => UiKit.TextOf(b)?.text == "Начать ночь сейчас");
            yield return Wait(0.5f);
            Check("Ночь можно позвать раньше", Game.Top == null && S.Cycle.TimeToNight < GameSession.CallAhead + 1f, $"было {before:0} с, стало {S.Cycle.TimeToNight:0} с");
            yield return Until(() => S.Cycle.Phase == DayPhase.Night, 60f);
            yield return Wait(1f);
            Check("Ночь наступила сама", S.Cycle.Phase == DayPhase.Night);
            yield return Shot("night_name");
        }
    }
}
