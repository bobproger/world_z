using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace LastBase.World.Core
{
    /// <summary>
    /// One global grid for the whole map. Sector terrains copy windows of it that share
    /// their border samples, therefore neighbouring sectors cannot have seams.
    /// </summary>
    public sealed class HeightField
    {
        public readonly double Half, Cell;
        public readonly int Resolution;
        public readonly float[] Heights, RiverDistance, RoadDistance;
        public readonly bool[] Forest;
        public readonly List<Road> Roads;
        public readonly List<V2> River;

        private const double RiverReach = 400;
        private readonly Noise _noise;

        public HeightField(double half, int resolution, int seed)
        {
            Half = half; Resolution = resolution; Cell = 2 * half / (resolution - 1);
            _noise = new Noise(seed);
            int n = resolution * resolution;
            Heights = new float[n]; RiverDistance = new float[n]; RoadDistance = new float[n]; Forest = new bool[n];
            Array.Fill(RiverDistance, float.MaxValue);
            Array.Fill(RoadDistance, float.MaxValue);
            River = WorldMath.Spline(WorldPlan.RiverControl, 8);
            Roads = WorldPlan.CreateRoads();

            for (int i = 0; i + 1 < River.Count; i++)
                Splat(River[i], River[i + 1], RiverReach, (k, d, t) => { if (d < RiverDistance[k]) RiverDistance[k] = (float)d; });
            Rows((k, x, z) => Heights[k] = (float)Natural(x, z, RiverDistance[k]));
            foreach (Road road in Roads) BuildProfile(road);
            CarveRoads();
            GrowForest();
        }

        public double Coord(int i) => -Half + i * Cell;

        public double HeightAt(double x, double z)
        {
            double fx = Math.Max(0, Math.Min(Resolution - 1.001, (x + Half) / Cell)), fz = Math.Max(0, Math.Min(Resolution - 1.001, (z + Half) / Cell));
            int ix = (int)fx, iz = (int)fz, k = iz * Resolution + ix;
            fx -= ix; fz -= iz;
            return WorldMath.Lerp(WorldMath.Lerp(Heights[k], Heights[k + 1], fx), WorldMath.Lerp(Heights[k + Resolution], Heights[k + Resolution + 1], fx), fz);
        }

        /// <summary>1 at the shoreline; the outline is perturbed so it does not read as an ellipse.</summary>
        public double LakeShape(double x, double z)
        {
            double dx = (x - WorldPlan.LakeCenter.X) / WorldPlan.LakeRadiusX, dz = (z - WorldPlan.LakeCenter.Z) / WorldPlan.LakeRadiusZ;
            return Math.Sqrt(dx * dx + dz * dz) * (1 + 0.12 * _noise.Fbm(x, z, 130, 2));
        }

        private double RiverDistanceAt(double x, double z)
        {
            double best = double.MaxValue;
            for (int i = 0; i + 1 < River.Count; i++) best = Math.Min(best, WorldMath.SegmentDistance(x, z, River[i], River[i + 1], out _));
            return best;
        }

        private double Natural(double x, double z, double riverDistance)
        {
            double hills = WorldMath.Smooth(-0.05, 0.75, _noise.Fbm(x + 900, z - 400, 820, 4));
            double h = 38 + 9 * _noise.Fbm(x, z, 600, 4) + 95 * hills;

            // Boundary ridge: steep rock beyond the last 200 m.
            double edge = Math.Max(Math.Abs(x), Math.Abs(z)) + 60 * _noise.Fbm(x, z, 300, 3);
            // Passes keep the ridge open where roads continue to the horizon.
            double pass = 1;
            foreach (V2 exit in WorldPlan.Exits)
                pass = Math.Min(pass, WorldMath.Smooth(50, 330, Math.Abs(exit.X) > Math.Abs(exit.Z) ? OffAxis(z, exit.Z, x, exit.X) : OffAxis(x, exit.X, z, exit.Z)));
            h = WorldMath.Lerp(Math.Min(h, 46), h, pass);
            h += pass * WorldMath.Smooth(1790, 2080, edge) * (55 + 35 * _noise.Fbm(x, z, 220, 4));

            foreach (District d in WorldPlan.Districts)
            {
                double o = d.Outside(x, z);
                if (o < d.Falloff * 2.2) h = WorldMath.Lerp(d.PadHeight, h, WorldMath.Smooth(0, d.Falloff * 2.2, o));
            }
            foreach (BuildSite s in WorldPlan.BuildSites)
            {
                double o = Math.Max(Math.Abs(x - s.Center.X), Math.Abs(z - s.Center.Z)) - s.Size / 2;
                if (o < 90) h = WorldMath.Lerp(SiteHeight(s), h, WorldMath.Smooth(2, 90, o));
            }
            h = Math.Max(h, 24.5);

            double e = LakeShape(x, z), lake = WorldPlan.LakeLevel;
            if (e < 1) h = lake - 5 * (1 - e * e);
            else if (e < 2.2) h = Math.Max(lake + Math.Min(1.5, (e - 1) * 10), WorldMath.SmoothMin(h, lake + 1.5 + (e - 1) * 45, 4));

            double half = WorldPlan.RiverHalfWidth(z), level = WorldPlan.RiverLevel(z);
            if (riverDistance < half) h = level - 2.8 * (1 - riverDistance * riverDistance / (half * half));
            else if (riverDistance < RiverReach)
            {
                double off = riverDistance - half;
                double bank = level + Math.Min(1.6, off * 0.16) + Math.Max(0, off - 10) * 0.10 + Math.Pow(off / 150, 3) * 9;
                h = off < 10 ? bank : Math.Max(level + 1.6, WorldMath.SmoothMin(h, bank, 16));
            }
            return h;
        }

        /// <summary>Lateral distance to a pass, growing once we are more than 450 m away from the map edge.</summary>
        private static double OffAxis(double lateral, double lateralExit, double along, double alongExit) =>
            Math.Abs(lateral - lateralExit) + Math.Max(0, (alongExit - along) * Math.Sign(alongExit) - 450);

        private double SiteHeight(BuildSite s) => Math.Max(27, 38 + 9 * _noise.Fbm(s.Center.X, s.Center.Z, 600, 4)
            + 95 * WorldMath.Smooth(-0.05, 0.75, _noise.Fbm(s.Center.X + 900, s.Center.Z - 400, 820, 4)));

        private void BuildProfile(Road road)
        {
            road.Points = WorldMath.Spline(road.Control, 5);
            int n = road.Points.Count;
            var h = new double[n]; var pinned = new bool[n]; road.OnBridge = new bool[n];
            for (int i = 0; i < n; i++)
            {
                V2 p = road.Points[i];
                double river = RiverDistanceAt(p.X, p.Z), half = WorldPlan.RiverHalfWidth(p.Z);
                h[i] = Math.Abs(p.X) <= Half && Math.Abs(p.Z) <= Half ? HeightAt(p.X, p.Z) : Natural(p.X, p.Z, river);
                foreach (District d in WorldPlan.Districts)
                    if (d.Outside(p.X, p.Z) <= 0) { pinned[i] = true; h[i] = d.PadHeight; }
                if (river < half + 9) { road.OnBridge[i] = pinned[i] = true; h[i] = WorldPlan.RiverLevel(p.Z) + 5; }
            }
            foreach (int end in new[] { 0, n - 1 })
                foreach (Road other in Roads)
                {
                    if (other == road) break;
                    int near = Nearest(other, road.Points[end], out double distance);
                    if (distance < 3) { h[end] = other.Heights[near]; pinned[end] = true; }
                }
            // Relaxation removes bumps, bridges and junctions stay fixed.
            var next = new double[n];
            for (int pass = 0; pass < 900; pass++)
            {
                for (int i = 0; i < n; i++)
                    next[i] = pinned[i] || i == 0 || i == n - 1 ? h[i] : 0.5 * h[i] + 0.25 * (h[i - 1] + h[i + 1]);
                (h, next) = (next, h);
            }
            double limit = road.Class == RoadClass.Main ? 0.08 : 0.12;
            for (int pass = 0; pass < 3000; pass++)
            {
                bool changed = false;
                for (int k = 0; k + 1 < n; k++)
                {
                    int i = pass % 2 == 0 ? k : n - 2 - k;
                    double max = limit * V2.Distance(road.Points[i], road.Points[i + 1]), diff = h[i + 1] - h[i], extra = Math.Abs(diff) - max;
                    if (extra <= 1e-3 || pinned[i] && pinned[i + 1]) continue;
                    double move = Math.Sign(diff) * extra;
                    if (pinned[i]) h[i + 1] -= move;
                    else if (pinned[i + 1]) h[i] += move;
                    else { h[i] += move / 2; h[i + 1] -= move / 2; }
                    changed = true;
                }
                if (!changed) break;
            }
            road.Heights = h;
        }

        public static int Nearest(Road road, V2 p, out double distance)
        {
            int best = 0; distance = double.MaxValue;
            for (int i = 0; i < road.Points.Count; i++)
            {
                double d = V2.Distance(road.Points[i], p);
                if (d < distance) { distance = d; best = i; }
            }
            return best;
        }

        private void CarveRoads()
        {
            var target = new float[Heights.Length]; var weight = new float[Heights.Length];
            foreach (Road road in Roads)
            {
                double core = road.Width / 2 + 2.5, blend = road.Class == RoadClass.Main ? 26 : 14;
                for (int i = 0; i + 1 < road.Points.Count; i++)
                {
                    if (road.OnBridge[i] && road.OnBridge[i + 1]) continue;
                    double a = road.Heights[i], b = road.Heights[i + 1];
                    Splat(road.Points[i], road.Points[i + 1], core + blend, (k, d, t) =>
                    {
                        float fromEdge = (float)Math.Max(0, d - road.Width / 2);
                        if (fromEdge < RoadDistance[k]) RoadDistance[k] = fromEdge;
                        float w = (float)(1 - WorldMath.Smooth(core, core + blend, d));
                        if (w > weight[k]) { weight[k] = w; target[k] = (float)WorldMath.Lerp(a, b, t); }
                    });
                }
            }
            Rows((k, x, z) =>
            {
                if (weight[k] > 0 && RiverDistance[k] > WorldPlan.RiverHalfWidth(z) + 2) Heights[k] = (float)WorldMath.Lerp(Heights[k], target[k], weight[k]);
            });
        }

        private void GrowForest()
        {
            const double share = 0.40;
            var score = new float[Heights.Length];
            Rows((k, x, z) =>
            {
                double s = _noise.Fbm(x - 3000, z + 1700, 420, 4);
                bool open = LakeShape(x, z) < 1.12 || RiverDistance[k] < WorldPlan.RiverHalfWidth(z) + 8 || RoadDistance[k] < 7;
                foreach (District d in WorldPlan.Districts) open |= d.Outside(x, z) < 25;
                foreach (BuildSite b in WorldPlan.BuildSites) open |= Math.Max(Math.Abs(x - b.Center.X), Math.Abs(z - b.Center.Z)) < b.Size / 2 + 10;
                s += 0.5 * WorldMath.Smooth(1650, 1900, Math.Max(Math.Abs(x), Math.Abs(z)));
                score[k] = open ? float.MinValue : (float)s;
            });
            // The threshold is a quantile, so the share holds whatever the seed is.
            var sorted = (float[])score.Clone();
            Array.Sort(sorted);
            float threshold = Math.Max(-1e6f, sorted[(int)(sorted.Length * (1 - share))]);
            Rows((k, x, z) => Forest[k] = score[k] >= threshold);
        }

        private void Rows(Action<int, double, double> cell) => Parallel.For(0, Resolution, iz =>
        {
            double z = Coord(iz);
            for (int ix = 0; ix < Resolution; ix++) cell(iz * Resolution + ix, Coord(ix), z);
        });

        private void Splat(V2 a, V2 b, double radius, Action<int, double, double> cell)
        {
            int x0 = Math.Max(0, (int)((Math.Min(a.X, b.X) - radius + Half) / Cell)), x1 = Math.Min(Resolution - 1, (int)((Math.Max(a.X, b.X) + radius + Half) / Cell) + 1);
            int z0 = Math.Max(0, (int)((Math.Min(a.Z, b.Z) - radius + Half) / Cell)), z1 = Math.Min(Resolution - 1, (int)((Math.Max(a.Z, b.Z) + radius + Half) / Cell) + 1);
            for (int iz = z0; iz <= z1; iz++)
                for (int ix = x0; ix <= x1; ix++)
                {
                    double d = WorldMath.SegmentDistance(Coord(ix), Coord(iz), a, b, out double t);
                    if (d <= radius) cell(iz * Resolution + ix, d, t);
                }
        }
    }
}
