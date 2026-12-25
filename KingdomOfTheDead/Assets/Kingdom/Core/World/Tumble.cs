using System;
using System.Collections.Generic;
using System.Numerics;

namespace Kotd.Core
{
    /// <summary>
    /// Падающее тело: точки суставов с весом, соединённые костями. Мышцы держат позу и быстро слабеют, ноги
    /// подкашиваются, тело валится туда, куда его толкнули, и ложится на землю по-настоящему, каждый раз иначе.
    /// Своя, а не движковая физика: считается за доли миллисекунды, поэтому на слабом телефоне хватает на всю толпу.
    /// </summary>
    public sealed class Tumble
    {
        /// <summary>Точки торса и головы идут первыми и у человека, и у зверя.</summary>
        public const int HipL = 0, HipR = 1, ShoulderL = 2, ShoulderR = 3, Neck = 4, Head = 5, Limbs = 6;
        /// <summary>Земля под точкой: высота и наклон. Второй ответ — стена на пути точки.</summary>
        public interface IGround
        {
            void Floor(Vector3 at, out float height, out Vector3 normal);
            bool Wall(Vector3 from, Vector3 to, float radius, out Vector3 at, out Vector3 normal);
        }

        struct Rod { public int A, B; public float Min, Max, Give; }
        struct Hinge { public int A, B, C; public Vector3 Axis; public float Fold, Flat; }
        struct Guard { public int A, B; public Vector3 Side; public float Least; }

        readonly Vector3[] _p, _was, _tick, _normal;
        readonly float[] _inv, _r, _floor;
        readonly bool[] _wet;
        readonly List<Rod> _rods = new List<Rod>(), _muscles = new List<Rod>();
        readonly List<Hinge> _hinges = new List<Hinge>();
        readonly List<Guard> _guards = new List<Guard>();
        readonly float _hand, _hold, _size;
        bool _beast;
        float _time, _spare, _still;
        Vector3 _right, _spine, _front;

        public const float Step = 1f / 90f;
        const float Gravity = 9.81f, Longest = 4.5f;
        const int Passes = 7;

        public int Count => _p.Length;
        public Vector3 this[int i] => _p[i];
        public float Radius(int i) => _r[i];
        /// <summary>Тело легло и больше не шевелится: считать его дальше незачем.</summary>
        public bool Rest { get; private set; }
        public float Time => _time;
        /// <summary>Туловище впервые коснулось земли: здесь звучит удар.</summary>
        public bool Landed { get; private set; }

        Tumble(Vector3[] joints, float[] mass, float[] radius, Vector3 front, float hold, float size)
        {
            int n = joints.Length;
            _p = (Vector3[])joints.Clone();
            _was = (Vector3[])joints.Clone();
            _tick = (Vector3[])joints.Clone();
            _normal = new Vector3[n];
            _floor = new float[n];
            _wet = new bool[n];
            _inv = new float[n];
            _r = radius;
            for (int i = 0; i < n; i++) { _inv[i] = 1f / mass[i]; _normal[i] = Vector3.UnitY; _floor[i] = float.MinValue; }
            _hold = hold;
            _size = size;
            _hand = 1f;
            Frame();
            _hand = Vector3.Dot(_front, front) < 0f ? -1f : 1f;
            Frame();
        }

        /// <summary>Скорость всего тела и движение каждой точки в клипе, м/с.</summary>
        public void Throw(int i, Vector3 velocity) => _was[i] -= velocity * Step;
        public void Throw(Vector3 velocity) { for (int i = 0; i < _p.Length; i++) _was[i] -= velocity * Step; }

        /// <summary>Удар в точку at: ближние суставы получают его целиком, дальние — почти ничего.</summary>
        public void Hit(Vector3 at, Vector3 velocity, float reach)
        {
            for (int i = 0; i < _p.Length; i++) _was[i] -= velocity * (Step * MathF.Exp(-(_p[i] - at).LengthSquared() / (reach * reach)));
        }

        void Frame()
        {
            var right = _p[HipR] - _p[HipL] + _p[ShoulderR] - _p[ShoulderL];
            var spine = _p[ShoulderL] + _p[ShoulderR] - _p[HipL] - _p[HipR];
            _spine = Unit(spine, Vector3.UnitY);
            _right = Unit(right - _spine * Vector3.Dot(right, _spine), Vector3.UnitX);
            _front = Vector3.Cross(_right, _spine) * _hand;
        }

        static Vector3 Unit(Vector3 v, Vector3 other) { float l = v.Length(); return l > 1e-5f ? v / l : other; }
        Vector3 Local(Vector3 v) => new Vector3(Vector3.Dot(v, _right), Vector3.Dot(v, _spine), Vector3.Dot(v, _front));
        Vector3 World(Vector3 v) => _right * v.X + _spine * v.Y + _front * v.Z;

        void Bone(int a, int b, float least = 1f, float most = 1f, float give = 1f)
        {
            float l = Vector3.Distance(_p[a], _p[b]);
            _rods.Add(new Rod { A = a, B = b, Min = l * least, Max = l * most, Give = give });
        }
        void Apart(int a, int b, float least) => _rods.Add(new Rod { A = a, B = b, Min = MathF.Min(least, Vector3.Distance(_p[a], _p[b])), Max = float.MaxValue, Give = 0.6f });
        void Muscle(int a, int b, float give = 1f) { float l = Vector3.Distance(_p[a], _p[b]); _muscles.Add(new Rod { A = a, B = b, Min = l, Max = l, Give = give }); }

        /// <summary>Сустав-петля: голень складывается только в свою сторону. flat — насколько строго держится плоскость.</summary>
        void Knee(int a, int b, int c, Vector3 axis, Vector3 fold, float flat)
        {
            var u = Unit(_p[b] - _p[a], -Vector3.UnitY);
            var n = axis - u * Vector3.Dot(axis, u);
            if (n.LengthSquared() < 0.1f) return;
            float s = Vector3.Dot(Vector3.Cross(n, u), fold) < 0f ? -1f : 1f;
            _hinges.Add(new Hinge { A = a, B = b, C = c, Axis = Local(axis), Fold = s, Flat = flat });
        }
        void Limit(int a, int b, Vector3 side, float least)
        {
            var local = Local(side);
            _guards.Add(new Guard { A = a, B = b, Side = local, Least = MathF.Min(least, Vector3.Dot(_p[b] - _p[a], side)) });
        }

        /// <summary>
        /// Человек. joints: таз Л П, плечи Л П, шея, макушка, затем колено, ступня Л; колено, ступня П; локоть, кисть Л; локоть, кисть П.
        /// </summary>
        public static Tumble Human(Vector3[] joints, Vector3 front, float bulk = 1f, float hold = 0.34f)
        {
            float tall = 0f;
            foreach (var j in joints) foreach (var k in joints) tall = MathF.Max(tall, Vector3.Distance(j, k));
            float leg = Vector3.Distance(joints[HipL], joints[6]) + Vector3.Distance(joints[6], joints[7]);
            float size = leg / 0.86f, w = size * bulk;
            var t = new Tumble(joints,
                new[] { 12f, 12f, 10f, 10f, 4f, 5f, 5f, 2.4f, 5f, 2.4f, 2.4f, 1.4f, 2.4f, 1.4f },
                new[] { 0.115f * w, 0.115f * w, 0.105f * w, 0.105f * w, 0.08f * w, 0.1f * size, 0.065f * w, 0.055f * size, 0.065f * w, 0.055f * size, 0.05f * w, 0.045f * size, 0.05f * w, 0.045f * size },
                front, hold, size);
            t.Bone(HipL, HipR); t.Bone(ShoulderL, ShoulderR);
            t.Bone(HipL, ShoulderL, 0.88f, 1f, 0.9f); t.Bone(HipR, ShoulderR, 0.88f, 1f, 0.9f);
            t.Bone(HipL, ShoulderR, 0.88f, 1.02f, 0.9f); t.Bone(HipR, ShoulderL, 0.88f, 1.02f, 0.9f);
            t.Bone(Neck, ShoulderL); t.Bone(Neck, ShoulderR); t.Bone(Neck, HipL, 0.92f, 1.01f); t.Bone(Neck, HipR, 0.92f, 1.01f);
            t.Bone(Head, Neck); t.Bone(Head, ShoulderL, 0.82f, 1.15f, 0.8f); t.Bone(Head, ShoulderR, 0.82f, 1.15f, 0.8f);
            t.Bone(Head, HipL, 0.88f, 1.03f, 0.8f); t.Bone(Head, HipR, 0.88f, 1.03f, 0.8f);
            var f = t._front; var up = t._spine; var right = t._right;
            for (int side = 0; side < 2; side++)
            {
                int hip = side, knee = 6 + side * 2, foot = knee + 1, sh = ShoulderL + side, elbow = 10 + side * 2, hand = elbow + 1;
                var outward = side == 0 ? -right : right;
                float thigh = Vector3.Distance(joints[hip], joints[knee]), shin = Vector3.Distance(joints[knee], joints[foot]);
                float arm = Vector3.Distance(joints[sh], joints[elbow]), fore = Vector3.Distance(joints[elbow], joints[hand]);
                t.Bone(hip, knee); t.Bone(knee, foot); t.Bone(sh, elbow); t.Bone(elbow, hand);
                t._rods.Add(new Rod { A = hip, B = foot, Min = 0.42f * (thigh + shin), Max = 0.995f * (thigh + shin), Give = 0.8f });
                t._rods.Add(new Rod { A = sh, B = hand, Min = 0.4f * (arm + fore), Max = arm + fore, Give = 0.8f });
                t.Knee(hip, knee, foot, right, -f, 0.6f);
                t.Knee(sh, elbow, hand, right, f, 0.15f);
                // Бедро назад дальше шага не отводится, внутрь и наружу — только немного; руки не заламываются за спину.
                t.Limit(hip, knee, f, -0.38f * thigh); t.Limit(hip, knee, -up, -0.35f * thigh);
                t.Limit(hip, knee, outward, -0.3f * thigh); t.Limit(hip, knee, -outward, -0.62f * thigh);
                t.Limit(sh, elbow, f, -0.6f * arm); t.Limit(sh, elbow, outward, -0.35f * arm);
                t.Apart(elbow, hip, 0.16f * w); t.Apart(hand, hip, 0.17f * w); t.Apart(hand, Neck, 0.2f * w);
                t.Muscle(hip, foot); t.Muscle(sh, hand, 0.6f); t.Muscle(sh, knee, 0.9f); t.Muscle(hip, elbow, 0.35f);
            }
            t.Limit(Neck, Head, up, 0.45f * Vector3.Distance(joints[Neck], joints[Head]));
            t.Apart(6, 8, 0.15f * w); t.Apart(7, 9, 0.14f * w); t.Apart(6, 9, 0.12f * w); t.Apart(8, 7, 0.12f * w); t.Apart(11, 13, 0.1f * w);
            t.Muscle(6, 8, 0.5f); t.Muscle(7, 9, 0.4f); t.Muscle(Head, HipL, 0.7f); t.Muscle(Head, HipR, 0.7f);
            return t;
        }

        /// <summary>
        /// Зверь на четырёх ногах. joints: таз Л П, лопатки Л П, основание шеи, голова, затем четыре ноги по legs точек:
        /// задние Л П, передние Л П. forward — складывается ли сустав ноги вперёд: сначала суставы задних ног, потом передних.
        /// </summary>
        public static Tumble Beast(Vector3[] joints, Vector3 belly, int legs, bool[] hind, bool[] fore, float girth, float mass, float hold = 0.28f)
        {
            // Грудь и брюхо у зверя глубже, чем он широк: на киль не ляжешь, туша сама переваливается на бок.
            int limbs = joints.Length, n = limbs + 2;
            Array.Resize(ref joints, n);
            for (int end = 0; end < 2; end++) joints[limbs + end] = (joints[end * 2] + joints[end * 2 + 1]) * 0.5f + Vector3.Normalize(belly) * (girth * (end == 0 ? 1.15f : 1.45f));
            var weight = new float[n];
            var radius = new float[n];
            for (int i = 0; i < 4; i++) { weight[i] = 0.19f * mass; radius[i] = girth; }
            weight[Neck] = 0.07f * mass; radius[Neck] = girth * 0.62f;
            weight[Head] = 0.055f * mass; radius[Head] = girth * 0.42f;
            weight[limbs] = weight[limbs + 1] = 0.05f * mass; radius[limbs] = radius[limbs + 1] = girth * 0.55f;
            for (int i = Limbs; i < limbs; i++) { int k = (i - Limbs) % legs; weight[i] = mass * (k == 0 ? 0.024f : k == 1 ? 0.012f : 0.008f); radius[i] = girth * (k == 0 ? 0.3f : 0.16f); }
            float tall = 0f;
            for (int i = 0; i < 4; i++) tall = MathF.Max(tall, Vector3.Distance(joints[i], joints[Limbs + legs * i + legs - 1]));
            var t = new Tumble(joints, weight, radius, belly, hold, tall) { _beast = true };
            for (int a = 0; a < 4; a++) for (int b = a + 1; b < 4; b++) t.Bone(a, b, a / 2 == b / 2 ? 1f : 0.96f, 1f);
            for (int end = 0; end < 2; end++) for (int a = 0; a < 4; a++) t.Bone(limbs + end, a, 0.98f, 1f);
            for (int a = 0; a < 4; a++) t.Bone(Neck, a, a < 2 ? 0.95f : 1f, a < 2 ? 1.02f : 1f);
            t.Bone(Head, Neck); t.Bone(Head, ShoulderL, 0.72f, 1.18f, 0.7f); t.Bone(Head, ShoulderR, 0.72f, 1.18f, 0.7f);
            t.Bone(Head, HipL, 0.8f, 1.08f, 0.7f); t.Bone(Head, HipR, 0.8f, 1.08f, 0.7f);
            var ahead = t._spine; var right = t._right; var down = t._front;
            for (int leg = 0; leg < 4; leg++)
            {
                int at = Limbs + legs * leg, foot = at + legs - 1;
                var fold = leg < 2 ? hind : fore;
                var outward = leg % 2 == 0 ? -right : right;
                float whole = Vector3.Distance(joints[leg], joints[at]);
                t.Bone(leg, at);
                float upper = whole;
                for (int k = 1; k < legs; k++) { t.Bone(at + k - 1, at + k); whole += Vector3.Distance(joints[at + k - 1], joints[at + k]); }
                for (int k = 0; k < legs - 1; k++)
                {
                    int a = k == 0 ? leg : at + k - 1, b = at + k, c = at + k + 1;
                    t.Knee(a, b, c, right, fold[k] ? ahead : -ahead, 0.55f);
                    float two = Vector3.Distance(joints[a], joints[b]) + Vector3.Distance(joints[b], joints[c]);
                    t._rods.Add(new Rod { A = a, B = c, Min = MathF.Min(0.5f * two, Vector3.Distance(joints[a], joints[c])), Max = 0.995f * two, Give = 0.8f });
                }
                // Ноги зверя ходят вперёд-назад и почти не расходятся в стороны.
                t.Limit(leg, at, down, -0.05f * upper); t.Limit(leg, at, outward, -0.25f * upper); t.Limit(leg, at, -outward, -0.4f * upper);
                t.Limit(leg, foot, ahead, (leg < 2 ? -0.5f : -0.62f) * whole); t.Limit(leg, foot, -ahead, (leg < 2 ? -0.62f : -0.55f) * whole);
                t.Limit(leg, foot, outward, -0.22f * whole); t.Limit(leg, foot, -outward, -0.42f * whole);
                t.Muscle(leg, foot); t.Muscle(leg ^ 2, foot, 0.5f); if (legs > 2) t.Muscle(leg, at + 1, 0.5f);
            }
            for (int a = 0; a < 2; a++) t.Apart(Limbs + legs * (2 * a) + legs - 1, Limbs + legs * (2 * a + 1) + legs - 1, girth * 0.4f);
            t.Muscle(Head, ShoulderL, 0.6f); t.Muscle(Head, ShoulderR, 0.6f); t.Muscle(Head, HipL, 0.5f);
            return t;
        }

        public void Tick(float dt, IGround ground)
        {
            if (Rest) return;
            _spare = MathF.Min(_spare + dt, 0.1f);
            if (_spare < Step) return;
            for (int i = 0; i < _p.Length; i++)
            {
                ground.Floor(_p[i], out _floor[i], out _normal[i]);
                if (i < Limbs && (_p[i] - _tick[i]).LengthSquared() > 1e-6f && ground.Wall(_tick[i], _p[i], _r[i], out var at, out var normal))
                {
                    var v = _p[i] - _was[i];
                    _p[i] = at + normal * _r[i];
                    v -= normal * MathF.Min(0f, Vector3.Dot(v, normal));
                    _was[i] = _p[i] - v * 0.6f;
                }
                _tick[i] = _p[i];
            }
            float fastest = 0f;
            for (; _spare >= Step; _spare -= Step) fastest = Advance();
            _still = fastest < 0.12f * _size ? _still + dt : 0f;
            if (_time > 0.7f && _still > 0.25f || _time > Longest) Rest = true;
        }

        float Advance()
        {
            _time += Step;
            // Мышцы отпускают не разом: сперва подкашиваются ноги, под конец движение вязнет в земле.
            float grip = _time < _hold ? 1f - Num.SmoothStep(0.05f, 1f, _time / _hold) : 0f, air = _time > 2.4f ? 0.93f : 0.997f;
            for (int i = 0; i < _p.Length; i++)
            {
                var v = (_p[i] - _was[i]) * air;
                _was[i] = _p[i];
                _p[i] += v;
                _p[i].Y -= Gravity * Step * Step;
            }
            Frame();
            if (_beast) Topple();
            for (int pass = 0; pass < Passes; pass++)
            {
                if (grip > 0.01f) foreach (var m in _muscles) Pull(m, m.Give * grip * 0.35f);
                Untwist();
                foreach (var g in _guards) Hold(g);
                foreach (var h in _hinges) Fold(h);
                foreach (var r in _rods) Pull(r, r.Give);
                Contact();
            }
            float fastest = 0f;
            for (int i = 0; i < _p.Length; i++)
            {
                if (_wet[i])
                {
                    // Земля держит: вбок тело почти не скользит, а вверх не отскакивает.
                    var v = _p[i] - _was[i];
                    var n = _normal[i];
                    float into = Vector3.Dot(v, n);
                    var along = v - n * into;
                    float keep = along.LengthSquared() < 0.09f * Step * Step ? 0.15f : i < Limbs ? 0.8f : 0.72f;
                    _was[i] = _p[i] - along * keep;
                    if (i < Limbs) Landed = true;
                    _wet[i] = false;
                }
                fastest = MathF.Max(fastest, (_p[i] - _was[i]).Length() / Step);
            }
            return fastest;
        }

        /// <summary>
        /// С разбега зверя ставит на голову. Туша не акробат: шея под ней подламывается, круп валится обратно и вбок, а не стоит столбом.
        /// </summary>
        void Topple()
        {
            float steep = MathF.Abs(_spine.Y) - 0.4f;
            if (steep <= 0f)
            {
                // Брюхом кверху туша не лежит: переваливается на тот бок, куда уже клонится.
                float flat = 0.62f - MathF.Abs(_right.Y);
                if (flat <= 0f || _time < 0.3f || _front.Y < 0.3f) return;
                float turn = (_right.Y >= 0f ? 1f : -1f) * (0.25f + flat) * 34f * Step * Step;
                _p[HipR].Y += turn; _p[ShoulderR].Y += turn; _p[HipL].Y -= turn; _p[ShoulderL].Y -= turn;
                return;
            }
            int high = _spine.Y < 0f ? HipL : ShoulderL;
            var way = new Vector3(_front.X, 0f, _front.Z) + new Vector3(_right.X, 0f, _right.Z) * (_right.Y > 0f ? -0.5f : 0.5f);
            var push = Unit(way, Vector3.UnitX) * ((0.15f + steep) * 110f * Step * Step);
            _p[high] += push;
            _p[high + 1] += push;
        }

        /// <summary>Позвоночник скручивается не больше чем на сорок градусов.</summary>
        void Untwist()
        {
            Vector3 a = _p[HipR] - _p[HipL], b = _p[ShoulderR] - _p[ShoulderL];
            float la = a.Length(), lb = b.Length();
            if (la < 1e-4f || lb < 1e-4f) return;
            a /= la; b /= lb;
            float cos = Vector3.Dot(a, b);
            if (cos >= 0.76f) return;
            // Развёрнуты навстречу: крутим вокруг хребта, иначе полуповорот не с чего начать.
            var help = cos < -0.6f ? Vector3.Cross(_spine, a) : Vector3.Zero;
            Vector3 na = Unit(a + b * 0.35f, a), nb = Unit(b + a * 0.35f + help * 0.5f, b);
            Vector3 mh = (_p[HipL] + _p[HipR]) * 0.5f, ms = (_p[ShoulderL] + _p[ShoulderR]) * 0.5f;
            _p[HipL] = Vector3.Lerp(_p[HipL], mh - na * (la * 0.5f), 0.4f); _p[HipR] = Vector3.Lerp(_p[HipR], mh + na * (la * 0.5f), 0.4f);
            _p[ShoulderL] = Vector3.Lerp(_p[ShoulderL], ms - nb * (lb * 0.5f), 0.4f); _p[ShoulderR] = Vector3.Lerp(_p[ShoulderR], ms + nb * (lb * 0.5f), 0.4f);
        }

        void Contact()
        {
            for (int i = 0; i < _p.Length; i++)
            {
                if (_floor[i] == float.MinValue) continue;
                // Плоскость под точкой, а не одна высота: на склоне тело лежит вдоль него.
                var d = _p[i] - new Vector3(_tick[i].X, _floor[i], _tick[i].Z);
                float depth = _r[i] - Vector3.Dot(d, _normal[i]);
                if (depth <= 0f) continue;
                _p[i] += _normal[i] * depth;
                _wet[i] = true;
            }
        }

        void Pull(in Rod r, float give)
        {
            var d = _p[r.B] - _p[r.A];
            float l = d.Length(), want = l < r.Min ? r.Min : l > r.Max ? r.Max : l;
            if (l < 1e-5f || want == l) return;
            float a = _inv[r.A], b = _inv[r.B];
            var move = d * (give * (l - want) / (l * (a + b)));
            _p[r.A] += move * a;
            _p[r.B] -= move * b;
        }

        void Hold(in Guard g)
        {
            var side = World(g.Side);
            float lack = g.Least - Vector3.Dot(_p[g.B] - _p[g.A], side);
            if (lack <= 0f) return;
            float a = _inv[g.A], b = _inv[g.B];
            // Легла туша — ноги под ней обмякают и не подпирают её.
            var move = side * ((_beast && _time > 0.6f ? 0.2f : 0.5f) * lack / (a + b));
            _p[g.B] += move * b;
            _p[g.A] -= move * a;
        }

        void Fold(in Hinge h)
        {
            var u = _p[h.B] - _p[h.A];
            float l = u.Length();
            if (l < 1e-5f) return;
            u /= l;
            var axis = World(h.Axis);
            axis -= u * Vector3.Dot(axis, u);
            float s = axis.Length();
            // Кость смотрит вдоль оси сустава: плоскость сгиба не определена, оставляем как есть.
            if (s < 0.4f) return;
            axis /= s;
            var fold = Vector3.Cross(axis, u) * h.Fold;
            var w = _p[h.C] - _p[h.B];
            float back = Vector3.Dot(w, fold), least = 0.03f * w.Length();
            var fix = -axis * (Vector3.Dot(w, axis) * h.Flat);
            if (back < least) fix += fold * (least - back);
            float b = _inv[h.B], c = _inv[h.C];
            fix *= 0.6f / (b + c);
            _p[h.C] += fix * c;
            _p[h.B] -= fix * b;
        }
    }
}
