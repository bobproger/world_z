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
            yield return HardStory();
        }

        /// <summary>Отдых в хижине, затем меню: «Новая игра» → «Тяжело», и партия и правда тяжёлая.</summary>
        IEnumerator HardStory()
        {
            S.Cycle.Restore(DayPhase.Day, S.Cycle.Day + 1, 60f);
            var hut = Raise(BuildingType.Hut, S.Heart.Position + Vec2.FromYaw(110f) * 11f, 0f);
            if (hut != null)
            {
                Stand(hut.Position);
                yield return Until(() => H.Rested > 0f, 30f);
                Check("Дома герой отдохнул", H.Rested > 0f, $"{H.Rested:0} с бодрости");
                yield return Shot("rested");
            }
            _always = null;
            // Рекорд этого запуска открывает чёрное знамя для следующей партии.
            GameSettings.Beat(Honour.Black);
            Check("Рекорд открыл чёрное знамя", GameSettings.Opened != null && GameSettings.Opened.Contains("чёрное"), GameSettings.Opened ?? "ничего не открыто");
            Game.LeaveToMenu();
            yield return Until(() => !Game.InGame, 5f);
            yield return Wait(1f);
            yield return Shot("menu");
            Tap(b => UiKit.TextOf(b)?.text == "Новая игра");
            yield return Until(() => Game.Top is BeginScreen, 3f);
            for (int i = 0; i < 6; i++) yield return null;
            Check("Новая игра спрашивает сложность", Game.Top is BeginScreen);
            yield return Shot("begin");
            Tap(b => UiKit.TextOf(b)?.text == "Тяжело");
            yield return Until(() => Game.InGame, 60f);
            yield return Wait(1f);
            Check("Партия началась на «Тяжело»", Game.InGame && S.Raids.Hard && S.Cycle.Day == 1, $"сила первого нападения {S.Raids.Next.Strength:0.0}");
            yield return Shot("hard_game");
            var camp = Map.Camps[0].Position;
            Stand(camp + new Vec2(3f, 0f));
            S.Bag.Add(ItemId.Wood, 60); S.Bag.Add(ItemId.Stone, 60); S.Bag.Add(ItemId.Crystal, 1);
            S.Build(BuildingDef.Get(BuildingType.Heart), camp, 0f, Map, out var placed);
            Check("Сердце новой партии стоит", S.Heart != null, placed.Message ?? "");
            if (S.Heart == null) yield break;
            yield return Wait(2.5f);
            Stand(camp + new Vec2(-1.5f, -9f));
            H.Yaw = 12f;
            Game.World.Camera.Snap(12f);
            Game.World.Camera.Pitch = -4f;
            yield return Wait(0.6f);
            yield return Shot("black_banner");
        }
    }
}
