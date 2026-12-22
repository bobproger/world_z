using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LastBase.World.Core;

// Engine-free acceptance checks for the master plan. Usage: CoreCheck [preview.ppm]
public static class Program
{
    private static int _failed;

    private static void Check(string name, bool ok, string detail)
    {
        if (!ok) _failed++;
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + ": " + detail);
    }

    public static int Main(string[] args)
    {
        var clock = Stopwatch.StartNew();
        HeightField map = null, again = null;
        Parallel.Invoke(() => map = new HeightField(WorldPlan.Half, 2049, WorldPlan.Seed), () => again = new HeightField(WorldPlan.Half, 2049, WorldPlan.Seed));
        Console.WriteLine($"generated twice in {clock.Elapsed.TotalSeconds:F1} s");

        Check("deterministic", map.Heights.AsSpan().SequenceEqual(again.Heights) && map.Forest.AsSpan().SequenceEqual(again.Forest), "two runs are identical");
        Check("height range", map.Heights.Max() - map.Heights.Min() > 80 && map.Heights.All(float.IsFinite), $"{map.Heights.Min():F1}..{map.Heights.Max():F1} m");
        double forest = map.Forest.Count(f => f) / (double)map.Forest.Length;
        Check("forest share 35-45%", forest >= 0.35 && forest <= 0.45, $"{forest:P1}");

        District[] ds = WorldPlan.Districts;
        for (int i = 0; i < ds.Length; i++)
        {
            for (int j = i + 1; j < ds.Length; j++)
                if (Math.Abs(ds[i].Center.X - ds[j].Center.X) < (ds[i].SizeX + ds[j].SizeX) / 2 && Math.Abs(ds[i].Center.Z - ds[j].Center.Z) < (ds[i].SizeZ + ds[j].SizeZ) / 2)
                    Check("districts apart", false, ds[i].Id + " / " + ds[j].Id);
            double water = map.River.Min(p => ds[i].Outside(p.X, p.Z));
            double lo = double.MaxValue, hi = double.MinValue;
            for (double x = -0.5; x <= 0.5; x += 0.02)
                for (double z = -0.5; z <= 0.5; z += 0.02)
                {
                    double h = map.HeightAt(ds[i].Center.X + x * ds[i].SizeX, ds[i].Center.Z + z * ds[i].SizeZ);
                    lo = Math.Min(lo, h); hi = Math.Max(hi, h);
                }
            Check("district " + ds[i].Id, water > 40 && hi - lo < 3, $"river {water:F0} m away, relief {hi - lo:F1} m");
        }

        foreach (BuildSite s in WorldPlan.BuildSites)
        {
            double lo = double.MaxValue, hi = double.MinValue;
            for (double x = -25; x <= 25; x += 2.5)
                for (double z = -25; z <= 25; z += 2.5)
                {
                    double h = map.HeightAt(s.Center.X + x, s.Center.Z + z);
                    lo = Math.Min(lo, h); hi = Math.Max(hi, h);
                }
            double road = map.Roads.Min(r => { HeightField.Nearest(r, s.Center, out double d); return d - r.Width / 2; });
            bool clear = ds.All(d => d.Outside(s.Center.X, s.Center.Z) > s.Size / 2) && map.LakeShape(s.Center.X, s.Center.Z) > 1.3;
            Check(s.Id, hi - lo < 2.5 && road > s.Size / 2 && clear, $"relief {hi - lo:F1} m, road {road:F0} m");
        }

        var bridges = new List<(Road road, double len)>();
        foreach (Road r in map.Roads)
        {
            double grade = 0;
            int spans = 0; double len = 0;
            for (int i = 0; i + 1 < r.Points.Count; i++)
            {
                double step = V2.Distance(r.Points[i], r.Points[i + 1]);
                if (Math.Abs(r.Points[i].X) <= WorldPlan.Half && Math.Abs(r.Points[i].Z) <= WorldPlan.Half)
                    grade = Math.Max(grade, Math.Abs(r.Heights[i + 1] - r.Heights[i]) / step);
                if (r.OnBridge[i]) { len += step; if (i == 0 || !r.OnBridge[i - 1]) spans++; }
            }
            if (spans > 0) bridges.Add((r, len));
            bool wet = r.Points.Any(p => map.LakeShape(p.X, p.Z) < 1.05);
            Check("road " + r.Id, grade <= (r.Class == RoadClass.Main ? 0.10 : 0.16) && spans <= 1 && !wet, $"max grade {grade:P1}" + (spans > 0 ? $", bridge {len:F0} m" : ""));
        }
        Check("bridges", bridges.Count(b => b.road.Class == RoadClass.Main) == 2 && bridges.Count(b => b.road.Class == RoadClass.Footpath) == 1 && bridges.Count == 3,
            string.Join(", ", bridges.Select(b => b.road.Id)));

        // Connectivity: roads touch when an end of one lies on the other.
        var seen = new HashSet<Road> { map.Roads[0] };
        var queue = new Queue<Road>(seen);
        while (queue.Count > 0)
        {
            Road r = queue.Dequeue();
            foreach (Road o in map.Roads)
                if (!seen.Contains(o) && r.Points.Any(p => { HeightField.Nearest(o, p, out double d); return d < 4; })) { seen.Add(o); queue.Enqueue(o); }
        }
        Check("roads connected", seen.Count == map.Roads.Count, $"{seen.Count} of {map.Roads.Count}");
        foreach (District d in ds) Check("access " + d.Id, map.Roads.Any(r => r.Class != RoadClass.Footpath && r.Points.Any(p => d.Outside(p.X, p.Z) <= 0)), "road enters the district");

        if (args.Length > 0) Preview(map, args[0]);
        Console.WriteLine($"{_failed} failed, total {clock.Elapsed.TotalSeconds:F1} s");
        return _failed == 0 ? 0 : 1;
    }

    private static void Preview(HeightField m, string path)
    {
        const int n = 1024;
        var px = new byte[n * n * 3];
        Parallel.For(0, n, row =>
        {
            for (int col = 0; col < n; col++)
            {
                int ix = col * 2, iz = (n - 1 - row) * 2, k = iz * m.Resolution + ix;
                double x = m.Coord(ix), z = m.Coord(iz), h = m.Heights[k];
                double shade = 0.85 + 0.35 * ((m.Heights[k] - m.Heights[k + 1]) + (m.Heights[k] - m.Heights[k + m.Resolution])) / m.Cell;
                double r = 118 + h * 0.4, g = 122 + h * 0.25, b = 84 + h * 0.4;
                if (m.Forest[k]) { r = 62; g = 84; b = 54; }
                foreach (District d in WorldPlan.Districts) if (d.Outside(x, z) <= 0) { r = 158; g = 140; b = 112; }
                foreach (BuildSite s in WorldPlan.BuildSites) if (Math.Max(Math.Abs(x - s.Center.X), Math.Abs(z - s.Center.Z)) < s.Size / 2) { r = 205; g = 170; b = 70; }
                if (m.LakeShape(x, z) < 1 || m.RiverDistance[k] < WorldPlan.RiverHalfWidth(z)) { r = 62; g = 98; b = 116; shade = 1; }
                if (m.RoadDistance[k] <= 1) { r = g = 66; b = 70; shade = 1; }
                int o = (row * n + col) * 3;
                px[o] = (byte)Math.Clamp(r * shade, 0, 255); px[o + 1] = (byte)Math.Clamp(g * shade, 0, 255); px[o + 2] = (byte)Math.Clamp(b * shade, 0, 255);
            }
        });
        using var f = File.Create(path);
        f.Write(System.Text.Encoding.ASCII.GetBytes($"P6\n{n} {n}\n255\n"));
        f.Write(px);
    }
}
