using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Двое на настоящих сборках: ключ -kotdHost файл создаёт комнату и пишет в файл её ID, ключ -kotdJoin файл читает его и входит.
    /// Каждая сторона проверяет, что видит чужие шаги, дерево, постройку, мертвецов и голос. Ключ -kotdServer — адрес сервера рядом.
    /// </summary>
    public sealed partial class AutoPilot
    {
        static string Value(string key)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, key);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        FriendActor Mate => Game.Play.Friends.Count > 0 ? Game.Play.Friends[0] : null;
        static void Tell(string word) => File.WriteAllText((Value("-kotdHost") ?? Value("-kotdJoin")) + "." + word, "1");
        static bool Told(string word) => File.Exists((Value("-kotdHost") ?? Value("-kotdJoin")) + "." + word);

        /// <summary>Гул вместо микрофона: на машине без звука проверяется весь путь речи.</summary>
        void Hum()
        {
            var e = new VoiceEncoder();
            var pcm = new float[VoiceEncoder.Frame];
            var packets = new List<byte[]>();
            for (int k = 0; k < 40; k++)
            {
                for (int i = 0; i < pcm.Length; i++) pcm[i] = 0.3f * Mathf.Sin((k * pcm.Length + i) * 0.12f);
                packets.Clear();
                e.Encode(pcm, 0f, packets);
                if (packets.Count > 0) Game.Voice.Spoken(VoiceBundle.Join(packets));
            }
        }

        /// <summary>Ключ -kotdTalk вместе с -kotdHost и -kotdJoin: оба стоят и говорят в настоящий микрофон, а журнал каждую секунду пишет путь речи.</summary>
        IEnumerator Talk(int mate)
        {
            _always = () => H.Health = 100f;
            // Без видеокарты две игры рисуют по четыре кадра в секунду, а речь ждёт кадра. Реже рисуя, они идут как на телефоне.
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 40;
            int sent = 0, got = 0, frames = 0;
            float worst = 0f, second = 0f;
            for (float t = 0f; t < 110f && Game.Voice != null; t += Time.unscaledDeltaTime)
            {
                frames++;
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                if ((second += Time.unscaledDeltaTime) >= 1f)
                {
                    var v = Game.Voice;
                    Note($"речь: микрофон {v.Source ?? "нет"} ({v.State}), пик {v.Loudest:0.000}, ушло {v.Sent - sent}, пришло {v.Got - got}, {v.Ear(mate)}; кадров {frames}, худший {worst * 1000f:0} мс, у друга {v.StateOf(mate)}");
                    sent = v.Sent; got = v.Got; frames = 0; worst = second = 0f;
                }
                yield return null;
            }
            Check("Разговор был", Game.Voice != null && Game.Voice.Sent > 0 && Game.Voice.Got > 0, Game.Voice != null ? $"ушло {Game.Voice.Sent}, пришло {Game.Voice.Got}" : "");
        }

        IEnumerator HostStory()
        {
            string file = Value("-kotdHost");
            Game.Server = Value("-kotdServer") ?? Game.Server;
            yield return Until(() => Game.InMenu, 240f);
            Game.CreateRoom();
            yield return Until(() => Game.Room.Open, 20f);
            Check("Комната создана", Game.Room.Open && Game.Room.Id?.Length == 8, Game.Room.Problem ?? "ID из 8 цифр");
            yield return Wait(0.3f);
            yield return Shot("room");
            Game.StartNew(7);
            yield return Until(() => Game.InGame, 120f);
            var camp = Map.Camps[0].Position;
            Stand(camp + new Vec2(3f, 0f));
            S.Bag.Add(ItemId.Wood, 60); S.Bag.Add(ItemId.Stone, 60); S.Bag.Add(ItemId.Crystal, 1);
            S.Build(BuildingDef.Get(BuildingType.Heart), camp, 0f, Map, out var placed);
            Check("Сердце стоит", S.Heart != null, placed.Message ?? "");
            File.WriteAllText(file, Game.Room.Id);
            yield return Until(() => Mate != null && Mate.Friend.Here, 240f);
            Check("Друг вошёл по ID", Mate != null);
            if (Mate == null) yield break;
            if (Has("-kotdTalk")) { yield return Talk(1); yield break; }
            yield return Face(Mate.Friend.Position);
            yield return Wait(1f);
            yield return Shot("friend");

            // Ключ -kotdMate: только всадник, без стройки, обрыва и ночи.
            if (Has("-kotdMate")) { yield return Meadow(camp); Tell("heard"); yield return WatchRider(); yield break; }

            // Друг ходит, рубит и строит: всё это видно здесь.
            bool walked = false, chopped = false;
            int seen = 0;
            S.WorkSeen += (r, rock, res, from) => seen++;
            _always = () => { if (Mate == null) return; walked |= Mate.Doing == "шаг" && Mate.Friend.Shown.Speed > 1f; chopped |= Mate.Doing.StartsWith("клип", StringComparison.Ordinal); };
            yield return Until(() => Told("built"), 240f);
            yield return Wait(1.5f);
            _always = null;
            Check("Видно, как друг идёт", walked);
            Check("Видно, как друг рубит", chopped && seen > 0, $"ударов {seen}");
            Check("Постройка друга стоит и здесь", S.Buildings.Exists(b => b.Def.Type == BuildingType.Chest));
            yield return Shot("chest");
            Hum();
            yield return Until(() => Game.Voice.Turns(1) > 0, 30f);
            Check("Голос друга слышен", Game.Voice.Turns(1) > 0, $"фраз {Game.Voice.Turns(1)}, поток звука забрал {Game.Voice.Played} отсчётов");

            yield return Meadow(camp);
            Tell("heard");
            yield return WatchRider();

            // Сервер пропал и вернулся: комната та же, друг возвращается сам.
            string id = Game.Room.Id;
            Tell("drop");
            yield return Until(() => !Game.Room.Open, 40f);
            yield return Wait(0.5f);
            Note("Связь пропала: " + (Game.Room.Problem ?? "—"));
            yield return Until(() => Game.Room.Open && Mate != null && Mate.Friend.Here, 90f);
            Check("После обрыва комната та же и друг вернулся", Game.Room.Open && Game.Room.Id == id && Mate != null, Game.Room.Problem ?? "");

            // Ночь на двоих.
            H.Position = camp + new Vec2(3f, 0f);
            Stand(H.Position);
            Dusk(1f);
            yield return Until(() => S.Cycle.Phase == DayPhase.Night && S.Enemies.Count > 0, 60f);
            Tell("night");
            bool chased = false, hurt = false;
            S.WoundSeen += (e, r, f) => hurt = true;
            _always = () => { H.Health = 100f; S.Heart.Health = S.Heart.MaxHealth; foreach (var e in S.Enemies) chased |= e.Quarry != null; };
            yield return Until(() => Told("fought"), 300f);
            yield return Shot("night");
            _always = null;
            Check("Мертвецы идут и на друга", chased);
            Check("Удары друга ранят мертвецов", hurt || S.Kills > 0, $"убито {S.Kills}");
            Speed("двое, ночь");
            Tell("done");
            yield return Until(() => Mate == null, 60f);
            Check("Друг вышел, и его герой исчез", Mate == null);
            Check("Сумка друга осталась у хозяина", S.Guests.Count == 1);
        }

        /// <summary>Конь ждёт на поляне у лагеря: друга видно целиком, а не из-за дома и елей.</summary>
        IEnumerator Meadow(Vec2 camp)
        {
            for (int i = 0; i < 12; i++)
            {
                var spot = camp + Vec2.FromYaw(i * 30f) * 14f;
                if (Map.WaterDepth(spot) > 0f) continue;
                Carry(spot, 0f);
                yield return Wait(0.5f);
                if (OpenWay(S.Steed.Position, 40f) >= 0f) break;
            }
            yield return Wait(2f);
        }

        /// <summary>Хозяин смотрит, как друг садится, скачет, рубит, спешивается, меняет оружие и закрывается щитом.</summary>
        IEnumerator WatchRider()
        {
            var home = H.Position;
            yield return Until(() => Told("horse"), 60f);
            if (Mate == null) yield break;
            Stand(S.Steed.Position + new Vec2(6f, 5f));
            Func<(Vector3, Vector3)> View(float away, params float[] turns) => Beside(Mate.Transform, Side(Mate.Friend.Position, Map.Elevation(Mate.Friend.Position) + 1.5f, Mate.Friend.Shown.Yaw, away, turns), away, 1.7f, 1.4f);
            string rode = "", lost = "";
            bool sat = false, struck = false, bow = false, shield = false;
            _always = () =>
            {
                H.Health = 100f;
                if (Mate == null || !Mate.Friend.Here) return;
                bool up = Mate.Friend.Riding;
                sat |= up;
                if (up) { struck |= Mate.Acting; if (!rode.Contains(Mate.Sword)) rode += " " + Mate.Sword; if (Mate.Sword == "нет") lost = "верхом"; }
                else if (sat) { bow |= Mate.Friend.Shown.Tool == ItemId.Bow; shield |= Mate.Friend.Shown.Has(Snap.Block); if (Mate.Sword == "нет") lost = "пешком"; }
            };
            yield return Until(() => Told("seated"), 90f);
            yield return Film("mate_idle", 2, 8, View(3.8f, 60f, -60f, 100f, -100f, 20f));
            yield return Until(() => Told("gallop"), 60f);
            yield return Film("mate_gallop", 4, 5, View(4.6f, 75f, 45f, -75f, 110f));
            yield return Until(() => Told("cut"), 60f);
            yield return Film("mate_cut", 8, 4, View(3.8f, 45f, -45f, 80f, -80f, 15f));
            Game.World.Camera.Watch = null;
            yield return Until(() => Told("afoot"), 90f);
            yield return Film("mate_afoot", 1, 8, View(3.2f, 40f, -40f, 75f, -75f, 10f));
            Game.World.Camera.Watch = null;
            yield return Until(() => Told("rode"), 60f);
            _always = null;
            Check("Друг сел верхом, и меч у него в руке", sat && rode.Contains("в руке") && lost == "", $"меч верхом:{rode}{(lost == "" ? "" : ", пропадал " + lost)}");
            Check("Видно, как друг рубит с седла", struck);
            Check("Видно, как друг сменил оружие и закрылся щитом", bow && shield, $"лук {bow}, щит {shield}");
            Stand(home);
        }

        /// <summary>Гость едет верхом на глазах у хозяина.</summary>
        IEnumerator RideForFriend()
        {
            var home = H.Position;
            Stand(Approach(S.Steed.Position, S.Steed.Yaw, 4.5f));
            yield return Wait(1f);
            Tell("horse");
            yield return Wait(2f);
            yield return Mounting("guest_mount");
            Tell("seated");
            if (Game.Play.Hero.Riding)
            {
                yield return Wait(3f);
                float yaw = OpenWay(S.Steed.Position, 40f);
                Tell("gallop");
                for (float t = 0f; t < 5f; t += Frame) { Steer(yaw < 0f ? S.Steed.Yaw : yaw, 1f, true); yield return null; }
                Halt();
                yield return Wait(1.5f);
                Tell("cut");
                for (float t = 0f; t < 6f; t += Frame) { C.AttackHeld = true; yield return null; }
                C.AttackHeld = false;
                yield return Wait(1f);
                C.Dismount = true;
                yield return Until(() => !Game.Play.Hero.Riding, 8f);
                Check("Гость слез с коня", !Game.Play.Hero.Riding);
            }
            yield return Wait(1f);
            Tell("afoot");
            for (float t = 0f; t < 2.5f; t += Frame) { C.Block = true; yield return null; }
            C.Block = false;
            S.Bag.Add(ItemId.Bow, 1);
            Game.Play.Arm(ItemId.Bow);
            yield return Wait(2f);
            Game.Play.Arm(ItemId.None);
            yield return Wait(1.5f);
            Tell("rode");
            Stand(home);
        }

        IEnumerator JoinStory()
        {
            string file = Value("-kotdJoin");
            Game.Server = Value("-kotdServer") ?? Game.Server;
            yield return Until(() => Game.InMenu, 240f);
            yield return Until(() => File.Exists(file), 300f);
            yield return Wait(0.5f);
            Game.JoinRoom(File.ReadAllText(file).Trim());
            yield return Until(() => Game.InGame, 240f);
            Check("Вошёл в мир друга", Game.InGame && S.Owner != null, Game.Room.Problem ?? "");
            if (!Game.InGame) yield break;
            yield return Until(() => Mate != null && Mate.Friend.Here, 20f);
            Check("Видно друга", Mate != null && Mate.Friend.Here, Mate != null ? $"до него {Vec2.Distance(Mate.Friend.Position, H.Position):0.0} м" : "");
            Check("Сердце друга на месте", S.Heart != null);
            if (Has("-kotdTalk")) { yield return Talk(0); yield break; }
            yield return Face(Mate.Friend.Position);
            yield return Shot("friend");

            if (Has("-kotdMate"))
            {
                yield return Until(() => Told("heard"), 60f);
                yield return RideForFriend();
                yield return Wait(4f);
                yield break;
            }

            yield return Go(S.Heart.Position + (H.Position - S.Heart.Position).Normalized * 9f, 0.6f, 20f);
            int wood = S.Bag.Count(ItemId.Wood);
            yield return Gather(ItemId.Wood, 1, true);
            Check("Дерево досталось мне", S.Bag.Count(ItemId.Wood) > wood, $"дерева {S.Bag.Count(ItemId.Wood)}");
            S.Bag.Add(ItemId.Wood, 30);
            var def = BuildingDef.Get(BuildingType.Chest);
            Building chest = null;
            for (int i = 0; i < 60 && chest == null; i++)
            {
                var at = S.Heart.Position + Vec2.FromYaw(i * 40f) * (4f + i * 0.15f);
                if (!S.CheckPlacement(def, at, 0f, Map).Ok) continue;
                S.Build(def, at, 0f, Map, out _);
                yield return Until(() => S.Buildings.Exists(b => b.Def.Type == BuildingType.Chest), 6f);
                chest = S.Buildings.Find(b => b.Def.Type == BuildingType.Chest);
            }
            Check("Мой сундук построен у друга и вернулся сюда", chest != null);
            Tell("built");
            Hum();
            yield return Until(() => Game.Voice.Turns(0) > 0, 60f);
            Check("Голос друга слышен", Game.Voice.Turns(0) > 0, $"фраз {Game.Voice.Turns(0)}, поток звука забрал {Game.Voice.Played} отсчётов");

            // Говорит, пока хозяин не услышит, и только потом едет.
            for (float t = 0f, next = 0f; t < 60f && !Told("heard"); t += Frame) { if (t >= next) { next = t + 1.5f; Hum(); } yield return null; }
            yield return RideForFriend();

            for (float t = 0f, next = 0f; t < 200f && !Told("night"); t += Frame) { if (t >= next && Game.Voice != null && Game.Room.Open) { next = t + 3f; Hum(); } yield return null; }
            yield return Until(() => S.Enemies.Count > 0, 20f);
            Check("Ночь и мертвецы видны", S.Cycle.IsNight && S.Enemies.Count > 0, $"врагов {S.Enemies.Count}");
            int blows = 0;
            bool moved = false;
            S.BlowTaken += (e, r) => blows++;
            _always = () => { H.Health = 100f; foreach (var e in S.Enemies) moved |= e.Alive && e.Speed > 0.3f; };
            // Встречает ближайшего и бьёт.
            for (float t = 0f; t < 150f && (S.Kills < 1 || blows < 1); t += Frame)
            {
                Enemy near = null;
                foreach (var e in S.Enemies) if (e.Alive && (near == null || Vec2.SqrDistance(e.Position, H.Position) < Vec2.SqrDistance(near.Position, H.Position))) near = e;
                if (near == null) { yield return null; continue; }
                float d = Vec2.Distance(near.Position, H.Position);
                Steer((near.Position - H.Position).Yaw, d > 1.7f ? 1f : 0.16f, d > 12f);
                if (d < 2.3f && blows > 0) C.Attack = true;
                if (d < 4f && _shots < 2) yield return Shot("fight");
                yield return null;
            }
            Halt();
            Check("Мертвецы идут", moved);
            Check("Мертвец бьёт меня", blows > 0, $"ударов {blows}");
            Check("Мертвец пал от моего меча", S.Kills > 0, $"убито {S.Kills}");
            yield return Shot("night");
            Speed("двое, гость");
            Tell("fought");
            yield return Until(() => Told("done"), 60f);
            _always = null;
            Game.LeaveToMenu();
            yield return Wait(0.5f);
            Check("Вышел в меню", Game.InMenu && Game.Room == null);
            yield return Wait(2f);
        }
    }
}
