using System.Collections;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Показ: каждая постройка на каждом уровне и все места острова, снятые в настоящей игре. Ключ -kotdTour.</summary>
    public sealed partial class AutoPilot
    {
        /// <summary>Связь и голос на настоящем Android: рядом должен работать сервер из Server/kingdom-online. Ключ -kotdMic.</summary>
        IEnumerator MicStory()
        {
            yield return Until(() => Game.InMenu, 600f);
            Check("Меню", Game.InMenu);
            Game.Server = Application.platform == RuntimePlatform.Android ? "ws://10.0.2.2:8787" : "ws://127.0.0.1:8787";
            Game.CreateRoom();
            yield return Until(() => Game.Room.Open, 60f);
            Check("Комната открыта", Game.Room.Open, Game.Room.Problem ?? Game.Room.Id);
            if (!Game.Room.Open) yield break;
            int sent = 0;
            Game.Voice.Spoken = p => sent++;
            string last = null;
            Game.Voice.Notice = m => Note("Игроку: " + m);
            Game.Voice.Always = true;
            for (float t = 0f; t < 45f; t += Time.unscaledDeltaTime)
            {
                string now = $"{Game.Voice.Source ?? "нет"}, {Game.Voice.State}";
                if (now != last) Note($"{t:0} с: микрофон {last = now}, пик {Game.Voice.Loudest:0.0000}");
                yield return null;
            }
            Check("Микрофон включился", Game.Voice.Source != null, Game.Voice.Source ?? "нет");
            Note("Посылок речи с микрофона: " + sent);
            Game.Voice.Always = false;

            // Речь через настоящий сервер и обратно к динамику.
            using (var guest = RoomLink.Join(Game.Server, "Гость", Game.Room.Id, "mic-test"))
            {
                yield return Until(() => guest.Open, 30f);
                Check("Второе соединение", guest.Open, guest.Problem ?? "");
                var e = new VoiceEncoder();
                var d = new VoiceDecoder();
                var pcm = new float[VoiceEncoder.Frame];
                var packets = new List<byte[]>();
                int heard = 0;
                float loud = 0f;
                for (int k = 0; k < 50; k++)
                {
                    for (int i = 0; i < pcm.Length; i++) pcm[i] = 0.2f * Mathf.Sin((k * pcm.Length + i) * 0.11f);
                    packets.Clear();
                    e.Encode(pcm, 0f, packets);
                    var w = new WireWriter(0);
                    w.Byte(10); w.Byte(0); w.Bytes(VoiceBundle.Join(packets));
                    Game.Room.Send(w.ToArray());
                    yield return Wait(0.04f);
                    while (guest.TryTake(out var p))
                    {
                        if (p.Kind != PacketKind.Data || p.Data[0] != 10) continue;
                        var r = new WireReader(p.Data, 2);
                        foreach (var x in VoiceBundle.Split(r.Bytes())) { heard++; foreach (float f in d.Decode(x)) loud = Mathf.Max(loud, Mathf.Abs(f)); }
                    }
                }
                Check("Речь дошла и раскодирована", heard > 40 && loud > 0.05f, $"отрезков {heard}, громкость {loud:0.00}");
            }
            using (var safe = RoomLink.Host(Game.Server.Replace("ws://", "wss://").Replace("8787", "8788"), "Проба"))
            {
                yield return Until(() => safe.Open || safe.Problem != null, 30f);
                Note("Шифрованное соединение с чужим сертификатом: " + (safe.Open ? "открылось" : safe.Problem ?? "нет ответа"));
            }
        }

        IEnumerator TourStory()
        {
            yield return Until(() => Game.InMenu, 240f);
            Game.StartNew(7);
            yield return Until(() => Game.InGame, 120f);
            S.Config.Refugees = false;
            var camp = Map.Camps[0].Position;
            var spots = new List<Vec2>();
            Vec2? Free(BuildingDef def)
            {
                for (int r = 0; r < 60; r++)
                    for (int i = 0; i < 6 + r * 3; i++)
                    {
                        var p = camp + Vec2.FromYaw(i * 360f / (6 + r * 3)) * (r * 1.5f);
                        bool far = true;
                        foreach (var q in spots) far &= Vec2.Distance(p, q) > 10f;
                        if (far && S.CheckPlacement(def, p, 0f, Map).Ok) return p;
                    }
                return null;
            }
            void Fill()
            {
                S.RestoreResearch(ResearchDef.AllMask);
                for (int i = 0; i < S.Bag.SlotCount; i++) S.Bag.ClearSlot(i);
                foreach (var (item, count) in new[] { (ItemId.Wood, 200), (ItemId.Stone, 260), (ItemId.Iron, 90), (ItemId.Cloth, 20), (ItemId.Food, 4), (ItemId.Water, 30), (ItemId.Crystal, 12) }) S.Bag.Add(item, count);
            }
            var heart = BuildingDef.Get(BuildingType.Heart);
            Fill();
            Stand(camp + new Vec2(3f, 0f));
            S.Build(heart, camp, 0f, Map, out var placed);
            Check("Сердце стоит", S.Heart != null, placed.Message ?? "");
            spots.Add(camp);
            var camera = Game.World.Camera;
            foreach (var type in new[] { BuildingType.Heart, BuildingType.Palisade, BuildingType.Tower, BuildingType.Hut, BuildingType.Mine, BuildingType.Well, BuildingType.Gate, BuildingType.Farm, BuildingType.Storage })
            {
                var def = BuildingDef.Get(type);
                Building b = S.Heart;
                if (type != BuildingType.Heart)
                {
                    var at = Free(def);
                    if (at == null) { Check(def.Name, false, "нет места"); continue; }
                    Fill();
                    Stand(at.Value + new Vec2(0f, def.Depth * 0.5f + 1.4f));
                    b = S.Build(def, at.Value, 0f, Map, out placed);
                    if (b == null) { Check(def.Name, false, placed.Message); continue; }
                    spots.Add(at.Value);
                }
                float size = Mathf.Max(def.Width, def.Height, 3f);
                var target = b.Position.ToWorld(b.Elevation + def.Height * 0.45f);
                var from = (b.Position + Vec2.FromYaw(28f) * (size * 1.25f + 2.5f)).ToWorld(b.Elevation + def.Height * 0.55f + 1.4f);
                for (int level = 1; ; level++)
                {
                    camera.Watch = () => (from, target);
                    yield return Wait(1.2f);
                    yield return Shot($"{type}_{level}");
                    if (b.NextTier == null) break;
                    Fill();
                    Stand(b.Position + new Vec2(0f, def.Depth * 0.5f + 1.2f));
                    if (!S.Upgrade(b, out string problem)) { Check(b.Name + " улучшается", false, problem); break; }
                }
                Check($"{def.Name}: {b.Level} из {def.MaxLevel}", b.Level == def.MaxLevel);
                camera.Watch = null;
            }
            foreach (var site in Map.ExplorationSites)
            {
                Stand(site.Position);
                camera.Watch = null;
                yield return Wait(2.5f);
                float y = Map.Elevation(site.Position);
                for (int k = 0; k < 2; k++)
                {
                    var eye = site.Position + Vec2.FromYaw(150f + k * 120f) * 15f;
                    camera.Watch = () => (eye.ToWorld(Mathf.Max(Map.Elevation(eye), y) + 4.5f), site.Position.ToWorld(y + 1.2f));
                    yield return Wait(0.6f);
                    yield return Shot($"{site.Id}_{k}");
                }
                Check("Место: " + site.Id, Mathf.Abs(H.Elevation - y) < 1f, $"высота {H.Elevation:0.0} и {y:0.0}");
            }
            camera.Watch = null;
        }
    }
}
