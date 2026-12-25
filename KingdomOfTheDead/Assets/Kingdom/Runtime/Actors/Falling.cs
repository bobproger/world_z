using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using V3 = System.Numerics.Vector3;

namespace Kotd.Game
{
    /// <summary>
    /// Надевает падение тела (Tumble) на настоящий скелет. Первые мгновения играет обычный клип — рывок от удара, —
    /// а дальше кости ведёт физика: с той же скоростью, с какой они уже двигались, поэтому перехода не видно.
    /// </summary>
    public sealed class Falling : Tumble.IGround
    {
        sealed class Limb { public Transform Bone; public int A, B, Fold = -1, Parent = -1; public Vector3 Way, Bend; public Quaternion Start, Turn; }

        readonly CharacterBody _body;
        readonly GameMap _map;
        readonly Transform _root;
        readonly bool _beast;
        readonly float _girth, _mass, _bulk;
        readonly Transform[] _joints;
        readonly Vector3[] _tips, _last, _speed;
        readonly List<Limb> _limbs = new List<Limb>();
        readonly Transform[] _core;
        readonly Transform[] _ends;
        readonly Vector3[] _endTips;
        readonly int[] _endPoints;
        readonly Dictionary<Transform, (Vector3 at, Quaternion turn)> _rest = new Dictionary<Transform, (Vector3, Quaternion)>();
        readonly bool[] _hind, _fore;
        readonly int _legs;
        Quaternion[] _coreStart;
        Quaternion _low, _high;
        Vector3 _hipsAt, _neckWay;
        Tumble _sim;
        bool _measured;

        public bool Active => _sim != null;
        public bool Rest => _sim != null && _sim.Rest;
        /// <summary>Туловище только что ударилось о землю.</summary>
        public bool Thud { get; private set; }
        bool _landed;
        /// <summary>Где сейчас туловище: тело могло уехать далеко от места, где стояло.</summary>
        public Vector3 Middle => _sim == null ? _root.position + Vector3.up * 0.3f : (At(0) + At(1) + At(2) + At(3)) * 0.25f;

        /// <summary>Где камера: издали падение играет клип, разницы не видно.</summary>
        public static Vector3 Eye;
        public static bool Near(Vector3 at) => (at - Eye).sqrMagnitude < 48f * 48f;

        static string Plain(string name) => name.Replace("_", "").Replace(".", "").ToLowerInvariant();

        /// <summary>null — у этого скелета нет нужных костей, пусть падает клипом.</summary>
        public static Falling Human(CharacterBody body, Transform root, GameMap map, float bulk = 1f)
        {
            var f = new Falling(body, root, map, false, 1f, 1f, bulk, 2, null, null, new[]
            {
                "leftupperleg", "rightupperleg", "leftupperarm", "rightupperarm", "neck", "head",
                "leftlowerleg", "leftfoot", "rightlowerleg", "rightfoot", "leftlowerarm", "lefthand", "rightlowerarm", "righthand"
            }, new[] { "hips", "spine", "chest", "upperchest", "neck", "head" }, new[] { "lefttoes", "righttoes" });
            return f._joints == null ? null : f;
        }

        /// <summary>chains — ноги: задняя левая, задняя правая, передняя левая, передняя правая, кости сверху вниз.</summary>
        public static Falling Beast(CharacterBody body, Transform root, GameMap map, string[][] chains, string[] core, bool[] hind, bool[] fore, float girth, float mass)
        {
            int legs = chains[0].Length;
            var names = new List<string> { chains[0][0], chains[1][0], chains[2][0], chains[3][0], core[core.Length - 2], core[core.Length - 1] };
            // Последняя точка ноги — копыто: у неё нет своей кости, её место запоминается в позе покоя.
            foreach (var c in chains) { for (int i = 1; i < legs; i++) names.Add(c[i]); names.Add(c[legs - 1]); }
            var f = new Falling(body, root, map, true, girth, mass, 1f, legs, hind, fore, names.ToArray(), core, new string[0]);
            return f._joints == null ? null : f;
        }

        Falling(CharacterBody body, Transform root, GameMap map, bool beast, float girth, float mass, float bulk, int legs, bool[] hind, bool[] fore, string[] joints, string[] core, string[] toes)
        {
            _body = body; _root = root; _map = map; _beast = beast; _girth = girth; _mass = mass; _bulk = bulk; _legs = legs; _hind = hind; _fore = fore;
            var bones = new Dictionary<string, Transform>();
            foreach (var t in body.Animator.GetComponentsInChildren<Transform>(true)) { string n = Plain(t.name); if (!bones.ContainsKey(n)) bones[n] = t; }
            var found = new Transform[joints.Length];
            for (int i = 0; i < joints.Length; i++) if (!bones.TryGetValue(Plain(joints[i]), out found[i])) return;
            _core = new Transform[core.Length];
            for (int i = 0; i < core.Length; i++) bones.TryGetValue(Plain(core[i]), out _core[i]);
            if (_core[0] == null) return;
            _joints = found;
            _tips = new Vector3[found.Length];
            _last = new Vector3[found.Length];
            _speed = new Vector3[found.Length];
            _coreStart = new Quaternion[_core.Length];
            float ground = root.position.y;
            // Макушка и копыта: точки без костей. Тело сейчас стоит в позе покоя, землю видно по корню.
            var head = found[Tumble.Head];
            var neck = found[Tumble.Neck];
            _tips[Tumble.Head] = beast ? head.InverseTransformPoint(head.position + root.forward * girth * 0.7f) : head.InverseTransformPoint(head.position + (head.position - neck.position).normalized * 0.1f * (head.position.y - ground) / 1.6f);
            if (beast)
                for (int leg = 0; leg < 4; leg++)
                {
                    int at = Tumble.Limbs + legs * leg + legs - 1;
                    var p = found[at].position;
                    _tips[at] = found[at].InverseTransformPoint(new Vector3(p.x, ground + 0.01f, p.z) + root.forward * girth * 0.12f);
                }
            // Кости конечностей ведут отрезки между точками; родитель идёт раньше ребёнка.
            void Add(int bone, int a, int b, int fold, int parent) => _limbs.Add(new Limb { Bone = found[bone], A = a, B = b, Fold = fold, Parent = parent });
            if (!beast)
                for (int side = 0; side < 2; side++)
                {
                    int knee = 6 + side * 2, elbow = 10 + side * 2, first = _limbs.Count;
                    Add(side, side, knee, knee + 1, -1); Add(knee, knee, knee + 1, -1, first);
                    Add(2 + side, 2 + side, elbow, elbow + 1, -2); Add(elbow, elbow, elbow + 1, -1, first + 2);
                }
            else
                for (int leg = 0; leg < 4; leg++)
                {
                    int at = Tumble.Limbs + legs * leg, first = _limbs.Count;
                    Add(leg, leg, at, at + 1, leg < 2 ? -1 : -2);
                    for (int k = 1; k < legs; k++) Add(at + k - 1, at + k - 1, at + k, k < legs - 1 ? at + k + 1 : -1, first + k - 1);
                }
            // Носки и морда не должны торчать из земли: их подворачивает после того, как легла вся нога.
            var ends = new List<Transform>(); var tips = new List<Vector3>(); var points = new List<int>();
            for (int i = 0; i < toes.Length; i++)
                if (bones.TryGetValue(toes[i], out var toe)) { var foot = found[7 + i * 2]; ends.Add(foot); tips.Add(foot.InverseTransformPoint(toe.position + (toe.position - foot.position).normalized * 0.05f)); points.Add(7 + i * 2); }
            if (beast) { ends.Add(head); tips.Add(head.InverseTransformPoint(head.position + root.forward * girth * 1.35f - root.up * girth * 0.25f)); points.Add(Tumble.Head); }
            _ends = ends.ToArray(); _endTips = tips.ToArray(); _endPoints = points.ToArray();
        }

        Vector3 Joint(int i) => _tips[i] == Vector3.zero ? _joints[i].position : _joints[i].TransformPoint(_tips[i]);
        static V3 To(Vector3 v) => new V3(v.x, v.y, v.z);
        static Vector3 To(V3 v) => new Vector3(v.X, v.Y, v.Z);
        Vector3 At(int i) => To(_sim[i]);

        /// <summary>Пока играет клип, запоминает, как движутся суставы: с этой скоростью тело и полетит.</summary>
        public void Watch(float dt)
        {
            if (_sim != null || dt <= 0f) return;
            for (int i = 0; i < _joints.Length; i++)
            {
                var p = Joint(i);
                _speed[i] = _measured ? Vector3.ClampMagnitude((p - _last[i]) / dt, 5f) : Vector3.zero;
                _last[i] = p;
            }
            _measured = true;
        }

        /// <summary>Отпустить тело. velocity — как оно двигалось, blow — толчок удара в точку at.</summary>
        public void Drop(Vector3 velocity, Vector3 blow, Vector3 at, int seed)
        {
            if (_sim != null) return;
            _body.Animator.enabled = false;
            _rest.Clear();
            var joints = new V3[_joints.Length];
            for (int i = 0; i < joints.Length; i++) joints[i] = To(Joint(i));
            var rng = Rng.For(seed, "fall", 0);
            _sim = _beast ? Tumble.Beast(joints, To(-_root.up), _legs, _hind, _fore, _girth, _mass)
                : Tumble.Human(joints, To(_body.Pivot.forward), _bulk, 0.3f * Mathf.Sqrt(Mathf.Max(1f, _bulk)) + rng.Range(-0.06f, 0.14f));
            _landed = Thud = false;
            _sim.Throw(To(velocity));
            // Ход всего тела уже дан скоростью; от клипа берётся только то, как руки и ноги двигались вокруг него, иначе разгон удвоится.
            var ride = _measured ? (_speed[0] + _speed[1] + _speed[2] + _speed[3]) * 0.25f : Vector3.zero;
            ride.y = 0f;
            for (int i = 0; i < joints.Length; i++)
            {
                if (_measured) _sim.Throw(i, To(_speed[i] - ride));
                // Два одинаковых падения подряд сразу выдают игру: у каждого тела чуть своё.
                _sim.Throw(i, new V3(rng.Range(-0.25f, 0.25f), 0f, rng.Range(-0.25f, 0.25f)));
            }
            _sim.Hit(To(at), To(blow), _beast ? _girth * 3.5f : 0.45f * Mathf.Max(1f, _bulk));
            Frames(out _low, out _high);
            _neckWay = At(Tumble.Head) - At(Tumble.Neck);
            _hipsAt = Quaternion.Inverse(_low) * (_core[0].position - (At(0) + At(1)) * 0.5f);
            for (int i = 0; i < _core.Length; i++) if (_core[i] != null) { Keep(_core[i]); _coreStart[i] = _core[i].rotation; }
            foreach (var l in _limbs)
            {
                Keep(l.Bone);
                l.Way = At(l.B) - At(l.A);
                l.Start = l.Bone.rotation;
                l.Bend = l.Fold >= 0 ? Vector3.ProjectOnPlane(At(l.Fold) - At(l.B), l.Way) : Vector3.zero;
            }
            foreach (var e in _ends) Keep(e);
        }

        void Keep(Transform t) { if (!_rest.ContainsKey(t)) _rest[t] = (t.localPosition, t.localRotation); }

        /// <summary>Вернуть кости клипам: тело поднялось или ушло в запас.</summary>
        public void Restore()
        {
            _measured = false;
            if (_sim == null) return;
            _sim = null;
            foreach (var kv in _rest) if (kv.Key != null) { kv.Key.localPosition = kv.Value.at; kv.Key.localRotation = kv.Value.turn; }
            _body.Animator.enabled = true;
        }

        void Frames(out Quaternion low, out Quaternion high)
        {
            Vector3 hips = At(1) - At(0), chest = At(3) - At(2), spine = At(2) + At(3) - At(0) - At(1);
            // Скрутка торса делится между тазом и грудью, наклон у них общий.
            low = Quaternion.LookRotation(spine, Vector3.Cross(spine, hips));
            high = Quaternion.LookRotation(spine, Vector3.Cross(spine, chest));
        }

        public void Tick(float dt)
        {
            Thud = false;
            if (_sim == null || _sim.Rest) return;
            _sim.Tick(dt, this);
            if (_sim.Landed && !_landed) Thud = _landed = true;
            Pose();
        }

        void Pose()
        {
            Frames(out var low, out var high);
            Quaternion a = low * Quaternion.Inverse(_low), b = high * Quaternion.Inverse(_high);
            var neck = Quaternion.FromToRotation(b * _neckWay, At(Tumble.Head) - At(Tumble.Neck)) * b;
            int last = _core.Length - 1;
            for (int i = 0; i <= last; i++)
            {
                if (_core[i] == null) continue;
                var turn = i == last ? neck : i == last - 1 ? Quaternion.Slerp(b, neck, 0.55f) : Quaternion.Slerp(a, b, last < 3 ? i : i / (last - 2f));
                _core[i].rotation = turn * _coreStart[i];
                if (i == 0) _core[0].position = (At(0) + At(1)) * 0.5f + low * _hipsAt;
            }
            foreach (var l in _limbs)
            {
                var from = l.Parent >= 0 ? _limbs[l.Parent].Turn : l.Parent == -2 ? b : a;
                var way = At(l.B) - At(l.A);
                var turn = Quaternion.FromToRotation(from * l.Way, way) * from;
                if (l.Fold >= 0 && l.Bend.sqrMagnitude > 1e-5f)
                {
                    // Колено смотрит туда, куда на самом деле согнута нога, а не куда вышло при повороте бедра.
                    Vector3 want = Vector3.ProjectOnPlane(At(l.Fold) - At(l.B), way), have = Vector3.ProjectOnPlane(turn * l.Bend, way);
                    float bent = Mathf.InverseLerp(0.05f, 0.3f, want.magnitude / Mathf.Max(1e-4f, (At(l.Fold) - At(l.B)).magnitude));
                    if (bent > 0f && have.sqrMagnitude > 1e-6f) turn = Quaternion.AngleAxis(Vector3.SignedAngle(have, want, way) * bent, way) * turn;
                }
                l.Turn = turn;
                l.Bone.rotation = turn * l.Start;
            }
            for (int i = 0; i < _ends.Length; i++)
            {
                var bone = _ends[i];
                Vector3 at = bone.position, tip = bone.TransformPoint(_endTips[i]);
                Floor(To(at), out float floor, out _);
                float under = floor + 0.03f - tip.y;
                if (under <= 0f) continue;
                var way = tip - at;
                float l = way.magnitude;
                var up = way + Vector3.up * under;
                bone.rotation = Quaternion.FromToRotation(way, up.normalized * l) * bone.rotation;
            }
        }

        // ---------------------------------------------------------------- земля и стены

        static readonly RaycastHit[] Hits = new RaycastHit[1];

        public void Floor(V3 at, out float height, out V3 normal)
        {
            const int mask = Layers.SolidMask | 1 << Layers.Nature;
            if (Physics.RaycastNonAlloc(new Vector3(at.X, at.Y + 0.55f, at.Z), Vector3.down, Hits, 6f, mask, QueryTriggerInteraction.Ignore) > 0 && Hits[0].normal.y > 0.35f)
            {
                height = Hits[0].point.y;
                normal = To(Hits[0].normal);
                return;
            }
            height = _map.Elevation(new Vec2(at.X, at.Z));
            normal = V3.UnitY;
        }

        public bool Wall(V3 from, V3 to, float radius, out V3 at, out V3 normal)
        {
            at = normal = default;
            var way = To(to - from);
            way.y = 0f;
            float l = way.magnitude;
            if (l < 0.004f) return false;
            if (Physics.RaycastNonAlloc(To(from), way / l, Hits, l + radius, Layers.BarrierMask, QueryTriggerInteraction.Ignore) == 0 || Mathf.Abs(Hits[0].normal.y) > 0.7f) return false;
            at = To(Hits[0].point);
            normal = To(Hits[0].normal);
            return true;
        }
    }
}
