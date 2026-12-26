using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine.Rendering;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>На что уходит кадр, ключ -kotdHome -kotdPerf: большое поселение днём и ночь, когда на острове тридцать мертвецов.</summary>
    public sealed partial class AutoPilot
    {
        IEnumerator PerfStory(Vec2 camp)
        {
            _always = () => { H.Health = 100f; H.Stamina = 100f; if (S.Heart != null) S.Heart.Health = S.Heart.MaxHealth; foreach (var v in S.Folk.People) if (v.Settled) v.Health = v.MaxHealth; };
            S.Config.Endless = true;
            Clear(camp, 11f);
            foreach (var (type, at, yaw) in Fortress()) Raise(type, camp + at, yaw);
            foreach (var (type, yaw) in new[] { (BuildingType.Hut, 20f), (BuildingType.Hut, 80f), (BuildingType.Hut, 140f), (BuildingType.Storage, 200f), (BuildingType.Farm, 260f), (BuildingType.Workbench, 320f) }) Put(type, camp, 6f, yaw);
            var jobs = new[] { Job.Guard, Job.Woodcutter, Job.Guard, Job.Farmer, Job.Builder, Job.Guard, Job.Woodcutter, Job.Guard };
            for (int i = 1; i <= 14; i++) if (S.Folk.Get(i) != null) Hire(i, jobs[i % jobs.Length], camp + Vec2.FromYaw(i * 26f) * 4f);
            Stand(camp + new Vec2(2.8f, 0f));
            yield return Wait(4f);
            foreach (string part in new[] { "день", "ночь" })
            {
                if (part == "ночь")
                {
                    S.Cycle.Restore(DayPhase.Day, 9, S.Config.DayLength - 2f);
                    S.Raids.Summon(14, RaidKind.Horde);
                    yield return Until(() => S.Cycle.Phase == DayPhase.Night, 20f);
                    yield return Until(() => S.Wave.Alive >= 26 || S.Cycle.Phase != DayPhase.Night, 200f);
                }
                for (int q = 0; q < LodProfile.All.Length; q++)
                {
                    Game.Settings.Quality = q;
                    Game.Settings.Apply(Game.Content, Game.World);
                    yield return Wait(1f);
                    yield return MeasureRendering(part, true);
                    Census();
                }
                yield return Shot("perf_" + part);
            }
            Check("Замер сделан", true);
        }

        /// <summary>Из чего сложены треугольники кадра: видимые сетки по материалам, с тенью и без. Лес и трава рисуются пачками мимо этого счёта.</summary>
        void Census()
        {
            var sum = new Dictionary<string, (int Count, long Triangles, long Shaded)>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.isVisible) continue;
                var mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;
                if (mesh == null) continue;
                long triangles = 0;
                for (int i = 0; i < mesh.subMeshCount; i++) triangles += mesh.GetIndexCount(i) / 3;
                string key = r is SkinnedMeshRenderer ? "живые " + mesh.name : r.sharedMaterial != null ? r.sharedMaterial.name : "?";
                sum.TryGetValue(key, out var old);
                sum[key] = (old.Count + 1, old.Triangles + triangles, old.Shaded + (r.shadowCastingMode != ShadowCastingMode.Off ? triangles : 0));
            }
            var rows = new List<KeyValuePair<string, (int Count, long Triangles, long Shaded)>>(sum);
            rows.Sort((a, b) => b.Value.Triangles.CompareTo(a.Value.Triangles));
            if (rows.Count > 14) rows.RemoveRange(14, rows.Count - 14);
            Note("Сетки в кадре: " + string.Join("; ", rows.ConvertAll(p => $"{p.Key} ×{p.Value.Count} {p.Value.Triangles / 1000f:0.0}к (тень {p.Value.Shaded / 1000f:0.0}к)")));
        }

        /// <summary>
        /// Только окно замера: -kotdHome/-kotdWorld обычно рендерят каждый тридцатый кадр.
        /// Из их условного времени FPS выводить нельзя. До/после окна обычный автопрогон не меняется.
        /// </summary>
        IEnumerator MeasureRendering(string key, bool rotate)
        {
            float oldCapture = Time.captureDeltaTime;
            int oldInterval = OnDemandRendering.renderFrameInterval;
            float oldYaw = Game.World.Camera.Yaw;
            // Длинный отдельный прогон на устройстве, короткий остаётся удобен для QA.
            bool longRun = Has("-kotdPerfLong");
            bool frameTimings = Has("-kotdGpuTiming");
            double duration = longRun ? 60.0 : 12.0;
            try
            {
                Time.captureDeltaTime = 0f;
                OnDemandRendering.renderFrameInterval = 1;
                double warmUntil = Time.realtimeSinceStartupAsDouble + 3.0;
                while (Time.realtimeSinceStartupAsDouble < warmUntil) yield return null;
                _frames.Clear();
                using (var stats = new RenderingStats(frameTimings))
                {
                    Meter.Begin();
                    double started = Time.realtimeSinceStartupAsDouble, last = started;
                    int enemiesMin = S.Enemies.Count, enemiesMax = enemiesMin;
                    var phase = S.Cycle.Phase;
                    bool stablePhase = true;
                    // Ни снимков экрана, ни файлового I/O, ни изменения качества внутри окна.
                    while (Time.realtimeSinceStartupAsDouble - started < duration)
                    {
                        if (rotate) Game.World.Camera.Yaw += 25f * Time.deltaTime;
                        yield return null;
                        double now = Time.realtimeSinceStartupAsDouble;
                        stats.Frame(Game.World.Field, now - last);
                        last = now;
                        enemiesMin = Math.Min(enemiesMin, S.Enemies.Count);
                        enemiesMax = Math.Max(enemiesMax, S.Enemies.Count);
                        stablePhase &= phase == S.Cycle.Phase;
                    }
                    string scripts = Meter.End();
                    string readings = stats.End();
                    var profile = Game.World.Profile;
                    Note($"RENDER {key}; {profile.Name}, заданный scale {profile.RenderScale:0.00}, цель {Application.targetFrameRate} FPS; {Screen.width}×{Screen.height}, {SystemInfo.graphicsDeviceType}, людей {S.Folk.Count}, врагов {enemiesMin}..{enemiesMax}, фаза {phase} → {S.Cycle.Phase}, стабильна={stablePhase}, построек {S.Buildings.Count}, {S.Climate.Weather}");
                    Note(readings);
                    Note($"Скрипты: {scripts}");
                    Note($"Память: картинки {Texture.currentTextureMemory / 1048576f:0} МБ, всего занято движком {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576f:0} МБ, скрипты {GC.GetTotalMemory(false) / 1048576f:0} МБ");
                }
                // Speed() собирал unscaledDeltaTime только в реальном, полночастотном окне.
                Speed(key + " (полный рендер)");
            }
            finally
            {
                if (Meter.On) Meter.End();
                Time.captureDeltaTime = oldCapture;
                OnDemandRendering.renderFrameInterval = oldInterval;
                if (rotate) Game.World.Camera.Yaw = oldYaw;
            }
        }

        /// <summary>Только автопрогон. Нет постоянных recorders, аллокаций или новых вызовов GPU в обычной игре.</summary>
        sealed class RenderingStats : IDisposable
        {
            const int RenderCounters = 5;
            readonly string[] _names = { "Triangles Count", "Draw Calls Count", "SetPass Calls Count", "Shadow Casters Count", "Visible Skinned Meshes Count", "CPU Main Thread Frame Time", "CPU Render Thread Frame Time", "GPU Frame Time" };
            readonly ProfilerRecorder[] _records;
            readonly List<double> _wall = new List<double>(4096), _field = new List<double>(4096), _fieldCalls = new List<double>(4096);
            double _elapsed;

            public RenderingStats(bool frameTimings)
            {
                // Дополнительные CPU/GPU таймеры включаются отдельным диагностическим запуском.
                // На OpenGL ES сами GPU-замеры могут влиять на производительность.
                _records = new ProfilerRecorder[frameTimings ? _names.Length : RenderCounters];
                // В некоторых сборках/устройствах счётчики отсутствуют. Не подменяем отсутствие нулём.
                var handles = new List<ProfilerRecorderHandle>();
                ProfilerRecorderHandle.GetAvailable(handles);
                try
                {
                    foreach (var handle in handles)
                    {
                        if (!handle.Valid) continue;
                        var d = ProfilerRecorderHandle.GetDescription(handle);
                        int i = Array.IndexOf(_names, d.Name);
                        if (i < 0 || i >= _records.Length || _records[i].Valid) continue;
                        if (i < RenderCounters && !d.Category.Equals(ProfilerCategory.Render)) continue;
                        if (i >= RenderCounters && !d.Category.Equals(ProfilerCategory.Render) && !d.Category.Equals(ProfilerCategory.Internal)) continue;
                        _records[i] = ProfilerRecorder.StartNew(d.Category, d.Name, 8192);
                    }
                }
                catch { Dispose(); throw; }
            }

            public void Frame(FieldRenderer field, double realSeconds)
            {
                if (realSeconds <= 0 || double.IsNaN(realSeconds) || double.IsInfinity(realSeconds)) return;
                _elapsed += realSeconds;
                _wall.Add(realSeconds * 1000.0);
                // Это поле/лес с запасом под тени и краями фрустума, НЕ видимые tris всей сцены.
                _field.Add(field.VisibleTriangles);
                _fieldCalls.Add(field.Calls);
            }

            static string Distribution(List<double> values)
            {
                if (values.Count == 0) return "н/д (0 samples)";
                values.Sort();
                double P(double part) => values[Math.Max(0, (int)Math.Ceiling(values.Count * part) - 1)];
                return $"{P(.50):0.0}/{P(.95):0.0}/{P(1):0.0} (n={values.Count})";
            }

            public string End()
            {
                int delayed = 0;
                foreach (double ms in _wall) if (ms > 1000.0 / 30.0 + .5) delayed++;
                string summary = $"p50/p95/max; FPS {(_elapsed > 0 ? _wall.Count / _elapsed : 0):0.0}, кадр мс {Distribution(_wall)}, сверх 33.8мс {delayed}/{_wall.Count}; FIELD отправлено tris {Distribution(_field)}, FIELD instanced calls {Distribution(_fieldCalls)}";
                for (int i = 0; i < _records.Length; i++)
                {
                    ref var r = ref _records[i];
                    if (!r.Valid) { summary += $"; Unity {_names[i]} н/д"; continue; }
                    r.Stop();
                    var raw = new List<ProfilerRecorderSample>(8192);
                    r.CopyTo(raw);
                    var values = new List<double>(raw.Count);
                    bool time = r.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds;
                    foreach (var sample in raw)
                    {
                        if (i >= RenderCounters && sample.Value <= 0) continue; // нет таймера/валидного GPU sample
                        values.Add(sample.Value * (time ? 1e-6 : 1.0));
                    }
                    string result = Distribution(values);
                    if (values.Count > 0 && values[values.Count - 1] == 0) result += " (все 0: проверить счётчик)";
                    string unit = time ? "мс" : r.UnitType.ToString();
                    summary += $"; Unity {_names[i]} [{unit}] {result}" + (r.WrappedAround ? " [ring buffer]" : "");
                }
                return summary;
            }

            public void Dispose() { for (int i = 0; i < _records.Length; i++) if (_records[i].Valid) _records[i].Dispose(); }
        }
    }
}
