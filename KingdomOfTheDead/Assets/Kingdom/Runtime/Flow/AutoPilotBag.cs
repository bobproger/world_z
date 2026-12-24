using System.Collections;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Сумка с героем на настоящей сборке, ключ -kotdHome -kotdBag: ячейки, смена вещи в руке, доспехи на теле, ремесло.</summary>
    public sealed partial class AutoPilot
    {
        IEnumerator BagStory(Vec2 camp)
        {
            _always = () => { H.Health = 100f; H.Stamina = 100f; };
            var bench = Put(BuildingType.Workbench, camp, 5f, 300f);
            Check("Верстак стоит", bench != null);
            if (bench == null) yield break;
            Stand(bench.Position + bench.Footprint.Forward * 1.3f);
            H.Yaw = (bench.Position - H.Position).Yaw + 150f;
            Game.World.Camera.Snap(H.Yaw + 180f);
            yield return Wait(0.6f);
            yield return Shot("hero_plain");
            IEnumerator Open()
            {
                Game.Hud.BagPressed();
                yield return Until(() => Game.Top is BagScreen, 3f);
                for (int i = 0; i < 12; i++) yield return null;
                yield return Drawn();
            }
            IEnumerator Slot(int i, string shot)
            {
                Tap(b => b.name == "На герое " + i);
                for (int k = 0; k < 14; k++) yield return null;
                yield return Drawn();
                yield return Shot(shot);
            }
            yield return Open();
            Check("Сумка открыта", Game.Top is BagScreen);
            yield return Shot("bag_plain");
            Game.Back();
            string failed = "";
            foreach (var (item, name) in new[] { (ItemId.Gambeson, "gambeson"), (ItemId.Mail, "mail"), (ItemId.Plate, "plate") })
            {
                Supply();
                foreach (var (part, count) in new[] { (ItemId.Iron, 40), (ItemId.Gold, 8), (ItemId.Crystal, 3), (ItemId.Cloth, 10) }) S.Bag.Add(part, count);
                if (!Game.Play.Craft(System.Array.Find(Recipe.All, r => r.Result.Item == item), out string problem)) failed += $" {Kotd.Core.Items.Name(item)}: {problem};";
                yield return Wait(0.3f);
                yield return Shot("hero_" + name);
            }
            foreach (var item in new[] { ItemId.SteelSword, ItemId.KnightSword, ItemId.IronShield, ItemId.Bow, ItemId.Crossbow, ItemId.Arrow, ItemId.Bolt })
            {
                foreach (var (part, count) in new[] { (ItemId.Wood, 40), (ItemId.Stone, 20), (ItemId.Iron, 40), (ItemId.Gold, 8), (ItemId.Crystal, 3), (ItemId.Cloth, 10) }) { S.Bag.Remove(part, S.Bag.Count(part)); S.Bag.Add(part, count); }
                if (!Game.Play.Craft(System.Array.Find(Recipe.All, r => r.Result.Item == item), out string problem)) failed += $" {Kotd.Core.Items.Name(item)}: {problem};";
            }
            Check("Всё сделано", failed.Length == 0, failed);
            Check("Сделанный арбалет сразу в руках", H.Tool == ItemId.Crossbow, H.Tool.ToString());
            Game.Play.Arm(ItemId.None);
            yield return Wait(0.5f);
            yield return Shot("hero_knight");
            yield return Open();
            yield return Shot("bag_full");
            yield return Slot(3, "bag_armor");
            yield return Slot(0, "bag_bow");
            Check("Касание ячейки меняет вещь в руке", H.Tool == ItemId.Bow, H.Tool.ToString());
            yield return Slot(0, "bag_crossbow");
            Check("Ещё касание — арбалет", H.Tool == ItemId.Crossbow, H.Tool.ToString());
            yield return Slot(0, "bag_sword");
            Check("Ещё касание — меч", H.Tool == ItemId.None, H.Tool.ToString());
            Tap(b => UiKit.TextOf(b) != null && UiKit.TextOf(b).text == "Ремесло");
            yield return Drawn();
            Tap(b => UiKit.TextOf(b) != null && UiKit.TextOf(b).text == "Доспехи");
            yield return Drawn();
            yield return Shot("craft_armor");
            Game.Back();
            yield return Wait(0.4f);
            _always = null;
        }
    }
}
