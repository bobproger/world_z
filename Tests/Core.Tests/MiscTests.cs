using System;
using System.Collections.Generic;
using System.IO;
using Shashki.Core;
using Xunit;

namespace Shashki.Tests;

public class RoadTests
{
    [Fact]
    public void Origin_ThirtyMinutesAt250Kmh_KeepsPrecision()
    {
        var road = new RoadSpec();
        var origin = new FloatingOrigin(road.SegmentLengthCm, 60000);
        double local = 0, expected = 0;
        double v = Units.KmhToCms(250);
        double worst = 0;
        int shifts = 0;
        for (int i = 0; i < 60 * 60 * 30; i++)
        {
            local = (float)(local + v * Kit.Dt); // физика хранит float
            expected += v * Kit.Dt;
            double shift = origin.Update(local);
            if (shift != 0)
            {
                shifts++;
                Assert.Equal(0, Math.IEEERemainder(shift, road.SegmentLengthCm), 9);
                double before = origin.ToAbsolute(local) + shift;
                local = (float)(local + shift);
                Assert.Equal(before, origin.ToAbsolute(local), 6);
            }
            worst = Math.Max(worst, Math.Abs(local));
        }
        Assert.True(shifts > 150);
        Assert.True(worst < 61000, $"Локальная координата ушла до {worst}");
        double error = Math.Abs(origin.ToAbsolute(local) - expected) / expected;
        Assert.True(error < 1e-4, $"Относительная ошибка пробега {error:E2}");
    }

    [Fact]
    public void Ring_HasNoGapsAndConstantCount()
    {
        var ring = new SegmentRing(15000, 6, 1);
        int placed = 0;
        ring.Placed += (_, _) => placed++;
        double s = 0;
        for (int i = 0; i < 60 * 600; i++)
        {
            s += Units.KmhToCms(240) * Kit.Dt;
            ring.Update(s, 1);
            if (i < 10) continue;
            long current = (long)Math.Floor(s / 15000);
            for (long want = current - 1; want <= current + 5; want++)
            {
                bool found = false;
                for (int k = 0; k < ring.Count; k++) found |= ring.IndexAt(k) == want;
                Assert.True(found, $"Нет сегмента {want} при текущем {current}");
            }
        }
        Assert.Equal(8, ring.Count);
        Assert.True(placed > 260);
    }

    [Fact]
    public void Planner_NoNeighbourRepeats_AllDistrictsAppear_Deterministic()
    {
        var a = new DistrictPlanner(42, 3, 4, 5, 9);
        var b = new DistrictPlanner(42, 3, 4, 5, 9);
        var seen = new HashSet<int>();
        int transitions = 0;
        for (long i = -200; i < 5000; i++)
        {
            var p = a.Plan(i);
            var n = a.Plan(i + 1);
            seen.Add(p.District);
            Assert.Equal(p, b.Plan(i));
            Assert.False(p.District == n.District && p.RightVariant == n.RightVariant, $"Повтор справа у {i}");
            Assert.False(p.LeftDistrict == n.LeftDistrict && p.LeftVariant == n.LeftVariant, $"Повтор слева у {i}");
            Assert.NotEqual(p.RoadDetail, n.RoadDetail);
            if (p.Transition)
            {
                transitions++;
                Assert.NotEqual(p.District, p.LeftDistrict); // квартал меняется сначала с одной стороны
                Assert.Equal(p.District, n.District);
            }
        }
        Assert.Equal(3, seen.Count);
        Assert.True(transitions > 500);
    }

    [Fact]
    public void RequiredAhead_CoversSpeedAndPreparation()
        => Assert.Equal(6, SegmentRing.RequiredAhead(80000, Units.KmhToCms(250), 0.5, 15000));
}

public class InputTests
{
    private static TouchControls Make()
    {
        var t = new TouchControls { SliderRadiusPx = 100 };
        t.SetZone(TouchZone.Steer, new ZoneRect(0, 200, 800, 800));
        t.SetZone(TouchZone.Gas, new ZoneRect(1700, 600, 200, 300));
        t.SetZone(TouchZone.Brake, new ZoneRect(1450, 600, 200, 300));
        t.SetZone(TouchZone.Left, new ZoneRect(50, 700, 200, 200));
        t.SetZone(TouchZone.Right, new ZoneRect(300, 700, 200, 200));
        return t;
    }

    private static DriverInput Settle(TouchControls t)
    {
        DriverInput r = default;
        for (int i = 0; i < 90; i++) r = t.Read(Kit.Dt);
        return r;
    }

    [Fact]
    public void GasAndSteer_WorkTogetherWithIndependentIds()
    {
        var t = Make();
        Assert.Equal(TouchZone.Gas, t.Down(7, 1800, 700));
        Assert.Equal(TouchZone.Steer, t.Down(3, 400, 600));
        t.Move(3, 480, 600);
        var r = Settle(t);
        Assert.Equal(1, r.Throttle);
        Assert.InRange(r.Steer, 0.7, 0.85);
        // Газ отпущен, руль остаётся
        t.Up(7);
        r = Settle(t);
        Assert.Equal(0, r.Throttle);
        Assert.True(r.Steer > 0.7);
        // Палец газа, съехавший за край, держит педаль
        t.Down(9, 1800, 700);
        t.Move(9, 1200, 100);
        Assert.Equal(1, Settle(t).Throttle);
    }

    [Fact]
    public void CancelAndRelease_ResetInput()
    {
        var t = Make();
        t.Down(1, 1800, 700); t.Down(2, 1500, 700); t.Down(3, 400, 600); t.Move(3, 200, 600);
        Assert.True(Settle(t).Brake > 0.99);
        t.Cancel(2);
        Assert.Equal(0, Settle(t).Brake);
        t.Release(); // потеря фокуса
        var r = t.Read(Kit.Dt);
        Assert.Equal(0, r.Throttle);
        Assert.Equal(0, r.Brake);
        Assert.Equal(0, r.Steer);
        t.Move(3, 700, 600); // старый палец после сброса ничего не двигает
        Assert.Equal(0, Settle(t).Steer);
    }

    [Fact]
    public void SecondFingerOnSamePedal_DoesNotStealOwnership()
    {
        var t = Make();
        t.Down(1, 1800, 700);
        Assert.Equal(TouchZone.None, t.Down(2, 1810, 710));
        t.Up(2);
        Assert.Equal(1, Settle(t).Throttle);
    }

    [Fact]
    public void Slider_RecentersSoReverseReactsAtOnce()
    {
        var t = Make();
        t.Down(1, 300, 500);
        t.Move(1, 700, 500);
        Assert.Equal(1, t.SliderValue, 6);
        t.Move(1, 600, 500);
        Assert.InRange(t.SliderValue, -0.01, 0.01);
    }

    [Fact]
    public void ButtonsAndTilt()
    {
        var t = Make();
        t.SetScheme(SteeringScheme.Buttons);
        Assert.Equal(TouchZone.Left, t.Down(1, 100, 800));
        Assert.Equal(-1, Settle(t).Steer, 3);
        Assert.Equal(TouchZone.Right, t.Down(2, 400, 800));
        Assert.Equal(0, Settle(t).Steer, 3);
        t.SetScheme(SteeringScheme.Tilt);
        t.SetTilt(10); // нейтраль
        t.SetTilt(11.5);
        Assert.Equal(0, Settle(t).Steer);
        t.SetTilt(60);
        Assert.Equal(1, Settle(t).Steer);
        t.SetTilt(double.NaN);
        Assert.Equal(1, Settle(t).Steer);
    }

    /// <summary>Телефон в руках: крен считается от экрана, одинаково в обоих альбомных положениях и при любом наклоне от себя.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(20, 0)]
    [InlineData(-35, 0)]
    [InlineData(20, 60)]
    [InlineData(-20, -40)]
    public void TiltFollowsScreen(double roll, double away)
    {
        const double G = 9.81, Rad = Math.PI / 180;
        // Реакция опоры в осях экрана: вправо, вверх, к игроку
        double right = -Math.Sin(roll * Rad) * G, rest = Math.Cos(roll * Rad) * G, up = rest * Math.Cos(away * Rad), toward = rest * Math.Sin(away * Rad);
        Assert.Equal(roll, TiltMath.RollDegrees(right, up, toward, 0), 6);  // книжное: оси телефона совпадают с экраном
        Assert.Equal(roll, TiltMath.RollDegrees(up, -right, toward, 1), 6); // верх телефона слева
        Assert.Equal(roll, TiltMath.RollDegrees(-up, right, toward, 3), 6); // верх телефона справа
    }

    [Fact]
    public void TiltWithoutDataIsIgnored()
    {
        Assert.True(double.IsNaN(TiltMath.RollDegrees(0, 0, 0, 1)));
        Assert.True(double.IsNaN(TiltMath.RollDegrees(1, 9, 1, -1)));
    }

    [Fact]
    public void DeadZone_IsContinuous()
    {
        Assert.Equal(0, TouchControls.DeadZone(0.1, 0.1));
        Assert.InRange(TouchControls.DeadZone(0.101, 0.1), 0, 0.01);
        Assert.Equal(-1, TouchControls.DeadZone(-1, 0.1), 9);
    }

    [Fact]
    public void NormalizedRanges()
    {
        var r = new DriverInput { Steer = double.NaN, Throttle = 5, Brake = -3 }.Clamped();
        Assert.Equal(0, r.Steer); Assert.Equal(1, r.Throttle); Assert.Equal(0, r.Brake);
    }
}

public class CameraAudioDiagnosticsTests
{
    private static double RunCamera(int fps, out double fov)
    {
        var cam = new ChaseCamera(new CameraConfig());
        double x = 0;
        cam.Step(0, 0, 0, 0, 0, 0, 0);
        for (int i = 0; i < fps * 3; i++)
        {
            double t = (double)i / fps;
            x = t < 1 ? 0 : 350;
            cam.Step(1.0 / fps, x, 0, t * 3000, 0, 5000, 0);
            if (Math.Abs(t - 1.25) < 0.5 / fps) break;
        }
        fov = cam.Fov;
        return cam.X;
    }

    [Fact]
    public void Camera_SameAt30And60Fps()
    {
        double a = RunCamera(30, out double fa), b = RunCamera(60, out double fb);
        Assert.InRange(Math.Abs(a - b), 0, 25);
        Assert.InRange(Math.Abs(fa - fb), 0, 0.3);
    }

    [Fact]
    public void Camera_DoesNotDriftWhenPaused()
    {
        var cam = new ChaseCamera(new CameraConfig());
        for (int i = 0; i < 30; i++) cam.Step(Kit.Dt, i * 10, 0, i * 50, 0.1, 4000, 0.3);
        double x = cam.X, y = cam.Y, z = cam.Z, f = cam.Fov;
        for (int i = 0; i < 1000; i++) cam.Step(0, 290, 0, 1450, 0.1, 4000, 0.3);
        Assert.Equal((x, y, z, f), (cam.X, cam.Y, cam.Z, cam.Fov));
    }

    [Fact]
    public void Camera_FovIsBounded_AndSpringSurvivesHugeStep()
    {
        var cam = new ChaseCamera(new CameraConfig());
        cam.Step(0, 0, 0, 0, 0, 0, 0);
        for (int i = 0; i < 50; i++) cam.Step(5, 400, 0, 0, 0, 1e6, 0);
        Assert.InRange(cam.Fov, 58, 69.001);
        Assert.InRange(cam.X, 370, 380);
    }

    [Fact]
    public void EngineMixer_NoClippingAndEqualPower()
    {
        var m = new EngineMixer(new[] { 850.0, 1700, 3000, 4600, 6400 });
        for (double rpm = 500; rpm < 7500; rpm += 37)
            for (double load = 0; load <= 1; load += 0.1)
            {
                m.Update(rpm, load, 1);
                double sum = 0, power = 0;
                for (int i = 0; i < m.Layers; i++)
                {
                    sum += m.OnLoad[i] * m.OnLoad[i] + m.OffLoad[i] * m.OffLoad[i];
                    power += m.OnLoad[i] + m.OffLoad[i];
                    Assert.InRange(m.Pitch[i], 0.5, 2);
                }
                Assert.InRange(Math.Sqrt(sum), 0.3, 0.85);
                Assert.True(power < 1.65);
            }
    }

    [Fact]
    public void FrameStats_Percentiles()
    {
        var s = new FrameStats(1000);
        for (int i = 1; i <= 1000; i++) s.Add(i);
        var r = s.Summarize();
        Assert.Equal((500, 950, 990, 1000), (r.Median, r.P95, r.P99, r.Max));
        s.Add(double.NaN); s.Add(-1);
        Assert.Equal(1000, s.Count);
        for (int i = 0; i < 1000; i++) s.Add(16);
        Assert.Equal(16, s.Summarize().P99);
        Assert.Equal(0, new FrameStats(16).Summarize().Count);
    }
}

public class SaveTests
{
    private sealed class MemoryFiles : ISaveFiles
    {
        public readonly Dictionary<string, string> Data = new();
        public int FailAfter = int.MaxValue;
        public bool Torn;
        private void Tick() { if (FailAfter-- <= 0) throw new IOException("обрыв питания"); }
        public bool Exists(string p) => Data.ContainsKey(p);
        public string ReadAll(string p) => Data.TryGetValue(p, out var v) ? v : throw new FileNotFoundException(p);
        public void WriteDurable(string p, string t)
        {
            if (FailAfter <= 0 && Torn) Data[p] = t[..(t.Length / 2)];
            Tick();
            Data[p] = t;
        }
        public void Replace(string a, string b) { Tick(); Data[b] = Data[a]; Data.Remove(a); }
        public void Copy(string a, string b) { Tick(); Data[b] = Data[a]; }
    }

    private static SaveData Sample(long score) => new()
    {
        Settings = { Sensitivity = 1.25, Scheme = SteeringScheme.Buttons, Vibration = false, Quality = GraphicsQualityLevel.High },
        Records = { BestScore = score, BestDistanceM = 12345.678, Runs = 9 },
    };

    [Fact]
    public void RoundTrip()
    {
        var d = SaveCodec.Decode(SaveCodec.Encode(Sample(777)));
        Assert.Equal(777, d.Records.BestScore);
        Assert.Equal(12345.678, d.Records.BestDistanceM);
        Assert.Equal(1.25, d.Settings.Sensitivity);
        Assert.Equal(SteeringScheme.Buttons, d.Settings.Scheme);
        Assert.False(d.Settings.Vibration);
        Assert.Equal(GraphicsQualityLevel.High, d.Settings.Quality);
    }

    [Theory]
    [InlineData(0, false)] [InlineData(0, true)]
    [InlineData(1, false)] [InlineData(2, false)] [InlineData(3, false)]
    public void PowerLossAtAnyStep_LeavesReadableSave(int failAfter, bool torn)
    {
        var f = new MemoryFiles();
        var store = new SaveStore(f, "save.txt", null);
        store.Save(Sample(100));
        store.Save(Sample(200));
        f.FailAfter = failAfter;
        f.Torn = torn;
        try { store.Save(Sample(300)); } catch (IOException) { }
        f.FailAfter = int.MaxValue;
        var d = new SaveStore(f, "save.txt", null).Load(out var outcome);
        Assert.Contains(outcome, new[] { LoadOutcome.Loaded, LoadOutcome.RestoredFromBackup });
        Assert.Contains(d.Records.BestScore, new long[] { 200, 300 });
    }

    [Fact]
    public void CorruptedMain_RestoresBackupAndKeepsBadCopy()
    {
        var f = new MemoryFiles();
        var log = new List<string>();
        var store = new SaveStore(f, "save.txt", log.Add);
        store.Save(Sample(100));
        store.Save(Sample(200));
        f.Data["save.txt"] = f.Data["save.txt"].Replace("records.score=200", "records.score=999999");
        var d = store.Load(out var outcome);
        Assert.Equal(LoadOutcome.RestoredFromBackup, outcome);
        Assert.Equal(100, d.Records.BestScore);
        Assert.True(f.Exists(store.BadPath));
        Assert.Contains(log, l => l.Contains("Контрольная сумма"));
        // Следующее сохранение не затирает исправную копию повреждённой
        store.Save(d);
        Assert.Contains("records.score=100", f.Data[store.BackupPath]);
    }

    [Fact]
    public void BothCorrupted_FallsBackToDefaults()
    {
        var f = new MemoryFiles();
        f.Data["save.txt"] = "мусор";
        f.Data["save.txt.bak"] = "";
        var d = new SaveStore(f, "save.txt", null).Load(out var outcome);
        Assert.Equal(LoadOutcome.ResetToDefaults, outcome);
        Assert.Equal(0, d.Records.BestScore);
        new SaveStore(new MemoryFiles(), "x", null).Load(out outcome);
        Assert.Equal(LoadOutcome.Fresh, outcome);
    }

    [Fact]
    public void Version1_IsMigrated_FutureVersionRejected()
    {
        string body = "sensitivity_percent=120\nbest_km=3.5\nbest_score=4200\nsound=0\n";
        var d = SaveCodec.Decode($"SHASHKI-SAVE 1\ncrc={SaveCodec.Crc32(body):x8}\n{body}");
        Assert.Equal(1.2, d.Settings.Sensitivity, 9);
        Assert.Equal(3500, d.Records.BestDistanceM, 9);
        Assert.Equal(4200, d.Records.BestScore);
        Assert.False(d.Settings.Sound);
        Assert.Throws<SaveFormatException>(() => SaveCodec.Decode($"SHASHKI-SAVE 99\ncrc=0\n"));
    }

    [Fact]
    public void OutOfRangeValues_AreSanitized()
    {
        var bad = Sample(-5);
        bad.Settings.Sensitivity = double.NaN;
        bad.Settings.MasterVolume = 77;
        bad.Settings.Scheme = (SteeringScheme)42;
        bad.Sanitize();
        Assert.Equal(1.0, bad.Settings.Sensitivity);
        Assert.Equal(1.0, bad.Settings.MasterVolume);
        Assert.Equal(SteeringScheme.Slider, bad.Settings.Scheme);
        Assert.Equal(0, bad.Records.BestScore);
    }

    [Fact]
    public void RealDisk_AtomicReplaceWorks()
    {
        string dir = Path.Combine(Path.GetTempPath(), "shashki-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(dir, "save.txt");
            var store = new SaveStore(new DiskSaveFiles(), path, null);
            store.Save(Sample(1));
            store.Save(Sample(2));
            Assert.Equal(2, store.Load(out _).Records.BestScore);
            Assert.True(File.Exists(store.BackupPath));
            Assert.False(File.Exists(store.TempPath));
        }
        finally { Directory.Delete(dir, true); }
    }
}
