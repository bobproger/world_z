using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>
    /// Лук и арбалет в настоящих руках. Клип лишь поднимает руки, а точную стойку строит этот класс после анимации:
    /// лук в вытянутой левой, тетива под пальцами правой у щеки, стрела между ними; арбалет прикладом в плечо, левая под
    /// цевьём, правая на спуске. Поэтому пальцы, тетива и стрела сходятся в одной точке при любом повороте и росте.
    /// </summary>
    public sealed class Archery
    {
        public struct Order
        {
            public ItemId Weapon;
            /// <summary>Целится или только что выстрелил.</summary>
            public bool On;
            /// <summary>Тетива уже спущена: стрелы нет, рука ушла назад.</summary>
            public bool Loosed;
            /// <summary>Руки заняты другим: конь, лестница. Оружие за спиной.</summary>
            public bool Slung;
            /// <summary>Правая рука нужна для другого дела.</summary>
            public bool Busy;
            /// <summary>0 — тетива в покое, 1 — натянута до щеки.</summary>
            public float Draw;
            public float Yaw, Pitch;
        }

        sealed class Arm
        {
            public Transform Upper, Lower, Hand, Mid, Index, Pinky;
            public float Length => Vector3.Distance(Upper.position, Lower.position) + Vector3.Distance(Lower.position, Hand.position);
            public Vector3 Forward => (Mid.position - Hand.position).normalized;
            public Vector3 Up => (Index.position - Pinky.position).normalized;
            public float Palm => Vector3.Distance(Mid.position, Hand.position);
        }

        // Размеры моделей, м (Tools/assets/build_archery.py): где тетива, концы дуг, приклад, спуск и цевьё.
        const float Brace = 0.131f, Nock = 0.732f, Bow = 0.78f, Riser = 0.16f;
        const float Rest = 0.155f, Butt = 0.418f, Trigger = -0.145f, Fore = 0.115f;
        static readonly Vector3 Prod = new Vector3(0.363f, -0.026f, 0.187f);

        readonly CharacterBody _body;
        readonly Transform _root, _pivot, _spine, _chest, _upper, _head;
        readonly Arm _left, _right;
        readonly MeshRenderer _bow, _cross, _arrow, _bolt, _cordA, _cordB;
        readonly Mesh _limbs, _bowFar, _crossNear, _crossFar;
        readonly Vector3[] _straight, _bent;
        float _bend = -1f, _on, _drawn;
        bool _far;

        /// <summary>null — у тела нет таких рук или моделей нет в сборке.</summary>
        public static Archery Try(GameContent content, CharacterBody body)
        {
            if (content.WarBow?.Part("Body") == null || content.WarCrossbow?.Part("Body") == null || body.Bone("Left_IndexProximal") == null || body.Bone("UpperChest") == null) return null;
            return new Archery(content, body);
        }

        Archery(GameContent content, CharacterBody body)
        {
            _body = body;
            _pivot = body.Pivot;
            _root = body.Pivot.parent;
            Arm Take(string side) => new Arm
            {
                Upper = body.Bone(side + "UpperArm"), Lower = body.Bone(side + "LowerArm"), Hand = body.Bone(side + "Hand"),
                Mid = body.Bone(side + "MiddleProximal"), Index = body.Bone(side + "IndexProximal"), Pinky = body.Bone(side + "PinkyProximal")
            };
            _left = Take("Left_"); _right = Take("Right_");
            _spine = body.Bone("Spine"); _chest = body.Bone("Chest"); _upper = body.Bone("UpperChest"); _head = body.Bone("Head");
            var bow = content.WarBow.Part("Body");
            var cross = content.WarCrossbow.Part("Body");
            _limbs = Object.Instantiate(bow.Lod(0));
            _limbs.name = "Лук в руке";
            _limbs.MarkDynamic();
            _straight = _limbs.vertices;
            _bent = new Vector3[_straight.Length];
            _bowFar = bow.Lod(1); _crossNear = cross.Lod(0); _crossFar = cross.Lod(1);
            _bow = _root.MeshChild("Лук", _limbs, bow.Material, Layers.Creatures);
            _cross = _root.MeshChild("Арбалет", _crossNear, cross.Material, Layers.Creatures);
            var arrow = content.WarArrow.Part("Body");
            var bolt = content.WarBolt.Part("Body");
            _arrow = _root.MeshChild("Стрела на тетиве", arrow.Lod(0), arrow.Material, Layers.Creatures);
            _bolt = _root.MeshChild("Болт на ложе", bolt.Lod(0), bolt.Material, Layers.Creatures);
            _cordA = _root.MeshChild("Тетива верх", Cord(), arrow.Material, Layers.Creatures);
            _cordB = _root.MeshChild("Тетива низ", Cord(), arrow.Material, Layers.Creatures);
            Show(false, false, false, false);
        }

        static Mesh _cord;
        /// <summary>Шнур длиной в метр вдоль Z; цвет берётся из нижней строки картинки стрелы.</summary>
        static Mesh Cord()
        {
            if (_cord != null) return _cord;
            const int n = 5;
            var v = new Vector3[n * 2];
            var uv = new Vector2[n * 2];
            var nor = new Vector3[n * 2];
            var t = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                nor[i] = nor[i + n] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                v[i] = nor[i] * 0.0024f; v[i + n] = v[i] + Vector3.forward;
                uv[i] = uv[i + n] = new Vector2(0.25f, 0.004f);
                int j = (i + 1) % n;
                t[i * 6] = i; t[i * 6 + 1] = j; t[i * 6 + 2] = i + n; t[i * 6 + 3] = j; t[i * 6 + 4] = j + n; t[i * 6 + 5] = i + n;
            }
            return _cord = new Mesh { name = "Тетива", vertices = v, uv = uv, normals = nor, triangles = t, bounds = new Bounds(Vector3.forward * 0.5f, new Vector3(0.02f, 0.02f, 1f)) };
        }

        void Show(bool bow, bool cross, bool arrow, bool bolt)
        {
            void Set(Renderer r, bool on) { if (r.enabled != on) r.enabled = on; }
            Set(_bow, bow); Set(_cross, cross); Set(_arrow, arrow); Set(_bolt, bolt); Set(_cordA, bow || cross); Set(_cordB, bow || cross);
        }

        /// <summary>Издали — сетка попроще, а руки остаются такими, какими их поставил клип.</summary>
        public void Lod(bool far)
        {
            if (_far == far) return;
            _far = far;
            _bow.GetComponent<MeshFilter>().sharedMesh = far ? _bowFar : _limbs;
            _cross.GetComponent<MeshFilter>().sharedMesh = far ? _crossFar : _crossNear;
        }

        public void Hide() { Show(false, false, false, false); _on = 0f; }

        /// <summary>Остриё лежащей на тетиве стрелы; null — оружия в руках нет.</summary>
        public Vector3? Muzzle => _bow.enabled ? _bow.transform.position + _bow.transform.up * 0.045f : _cross.enabled ? _cross.transform.position + _cross.transform.forward * 0.3f : (Vector3?)null;

        /// <summary>Вызывается после анимации, когда руки уже в позе клипа.</summary>
        public void Pose(float dt, in Order o)
        {
            bool bow = o.Weapon == ItemId.Bow, cross = o.Weapon == ItemId.Crossbow;
            if (!bow && !cross) { if (_bow.enabled || _cross.enabled) Hide(); return; }
            // Невидимому телу Unity кости не обновляет: доворот лёг бы поверх вчерашнего.
            if (!Seen()) return;
            _on = Mathf.MoveTowards(_on, o.On ? 1f : 0f, dt * (o.On ? 5.5f : 4f));
            // Натяжение идёт за правилами, а спуск — мгновенный: тетива бьёт быстрее глаза.
            _drawn = o.Loosed || !o.On ? 0f : Mathf.Clamp01(o.Draw);
            float w = Mathf.SmoothStep(0f, 1f, _on);
            var aim = Quaternion.Euler(-o.Pitch, o.Yaw, 0f) * Vector3.forward;
            var side = Vector3.Cross(Vector3.up, aim).normalized;
            var up = Vector3.Cross(aim, side);
            if (o.Slung) { Back(bow); return; }
            if (w > 0f) Turn(w, o.Yaw, o.Pitch, side, bow ? 20f : 50f);
            if (bow) Longbow(w, o, aim, side, up); else Arbalest(w, o, aim, side, up);
        }

        bool Seen()
        {
            foreach (var r in _body.Renderers) if (r != null && r.enabled && r.isVisible) return true;
            return false;
        }

        /// <summary>Плечи разворачиваются боком к цели, а голова продолжает смотреть на неё.</summary>
        void Turn(float w, float yaw, float pitch, Vector3 side, float open)
        {
            var line = _left.Upper.position - _right.Upper.position;
            float turn = Mathf.Clamp(Mathf.DeltaAngle(Mathf.Atan2(line.x, line.z) * Mathf.Rad2Deg, yaw - open), -85f, 85f) * w;
            float face = Mathf.DeltaAngle(_pivot.eulerAngles.y, yaw) * w;
            var share = Quaternion.AngleAxis(turn * 0.34f, Vector3.up);
            _spine.rotation = Quaternion.AngleAxis(-pitch * 0.5f * w, side) * share * _spine.rotation;
            _chest.rotation = share * _chest.rotation;
            _upper.rotation = Quaternion.AngleAxis(turn * 0.32f, Vector3.up) * _upper.rotation;
            _head.rotation = Quaternion.AngleAxis(-pitch * 0.4f * w, side) * Quaternion.AngleAxis(face - turn, Vector3.up) * _head.rotation;
        }

        void Longbow(float w, in Order o, Vector3 aim, Vector3 side, Vector3 up)
        {
            // Тетива приходит к углу рта, под правую скулу.
            var anchor = _head.position + up * 0.035f + aim * 0.075f + side * 0.06f;
            float palm = _left.Palm * 0.85f;
            if (w > 0f)
            {
                // Рукоять — на линии стрелы и ровно на длине почти прямой руки.
                var from = anchor - up * 0.04f - aim * palm - _left.Upper.position;
                float reach = _left.Length * 0.985f, along = Vector3.Dot(from, aim), under = along * along - from.sqrMagnitude + reach * reach;
                float t = Mathf.Clamp(under > 0f ? -along + Mathf.Sqrt(under) : -along, 0.35f, 0.78f);
                var wrist = anchor + aim * (t - palm) - up * 0.04f;
                Reach(_left, Vector3.Lerp(_left.Hand.position, wrist, w), -side * 0.8f - up * 0.55f);
                Hand(_left, aim, Quaternion.AngleAxis(-7f, aim) * up, w);
            }
            var fwd = _left.Forward;
            var turn = Quaternion.LookRotation(fwd, _left.Up);
            var grip = _left.Hand.position + fwd * palm;
            var rest = grip + turn * new Vector3(0f, 0.04f, -Brace);
            float pull = _drawn * w;
            var nock = Vector3.Lerp(rest, anchor, pull);
            if (w > 0f && !o.Busy)
            {
                // Спустил — кисть уходит назад вдоль щеки, а не возвращается к луку.
                var fingers = o.Loosed ? anchor - aim * 0.07f + side * 0.03f : nock;
                Reach(_right, Vector3.Lerp(_right.Hand.position, fingers - aim * _right.Palm * 1.12f + side * 0.012f, w), side * 0.75f + up * 0.3f - aim * 0.65f);
                Hand(_right, aim, up, w);
            }
            Limbs(pull);
            _bow.transform.SetPositionAndRotation(grip, turn);
            var tip = Bent(new Vector3(0f, Nock, -Brace), pull);
            Vector3 a = grip + turn * tip, b = grip + turn * new Vector3(tip.x, -tip.y, tip.z);
            Stretch(_cordA, a, nock); Stretch(_cordB, b, nock);
            bool arrow = o.On && !o.Loosed && w > 0.35f && _drawn > 0.02f;
            Show(true, false, arrow, false);
            if (arrow) _arrow.transform.SetPositionAndRotation(nock, Quaternion.LookRotation(grip + turn * new Vector3(0f, 0.045f, 0f) - nock, up));
        }

        void Arbalest(float w, in Order o, Vector3 aim, Vector3 side, Vector3 up)
        {
            // Наготове: наискось перед грудью, дугой влево и вниз.
            var ahead = _pivot.forward;
            var lowTurn = Quaternion.LookRotation(Quaternion.AngleAxis(-34f, Vector3.up) * Quaternion.AngleAxis(24f, _pivot.right) * ahead, Vector3.up);
            var low = _upper.position + ahead * 0.3f - Vector3.up * 0.2f + _pivot.right * 0.02f;
            // Взвод: дуга вниз, приклад в живот, тетиву тянут к ореху.
            float set = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.55f, _drawn)), raise = o.Loosed ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.95f, _drawn));
            var flat = Quaternion.Euler(0f, o.Yaw, 0f);
            var spanTurn = flat * Quaternion.Euler(42f, 0f, 0f);
            var span = _upper.position + flat * new Vector3(0.04f, -0.3f, 0.2f) + spanTurn * Vector3.forward * Butt;
            var readyTurn = Quaternion.LookRotation(aim, up);
            var ready = _right.Upper.position + aim * (Butt + 0.05f) - side * 0.05f + up * 0.05f;
            var turn = Quaternion.Slerp(lowTurn, Quaternion.Slerp(spanTurn, readyTurn, raise), w);
            var nut = Vector3.Lerp(low, Vector3.Lerp(span, ready, raise), w);
            Vector3 along = turn * Vector3.forward, across = turn * Vector3.right, over = turn * Vector3.up;

            // Левая ладонь под цевьём; короткая рука берёт ближе к себе.
            var hold = (over * 0.75f + across * 0.5f + along * 0.2f).normalized;
            float fore = Fore, longest = _left.Length * 0.97f;
            Vector3 Under(float z) => nut + along * z - over * 0.075f - hold * _left.Palm * 0.7f;
            for (int i = 0; i < 6 && Vector3.Distance(Under(fore), _left.Upper.position) > longest; i++) fore -= 0.04f;
            Reach(_left, Under(fore), -Vector3.up - side * 0.25f);
            Hand(_left, hold, along, 1f);

            float held = set;
            var cord = nut + along * Mathf.Lerp(Rest, 0f, o.On && !o.Loosed ? set : 0f) + over * 0.004f;
            if (!o.Busy)
            {
                float pulling = o.On && !o.Loosed ? w * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.72f, _drawn))) * Mathf.InverseLerp(0f, 0.05f, _drawn) : 0f;
                var squeeze = (over * 0.8f - across * 0.42f + along * 0.15f).normalized;
                var trigger = nut + along * Trigger - over * 0.05f - squeeze * _right.Palm * 0.75f;
                var tug = cord + over * 0.03f - along * _right.Palm * 1.05f;
                Reach(_right, Vector3.Lerp(trigger, tug, pulling), Vector3.Lerp(-Vector3.up * 0.8f, Vector3.up * 0.1f, pulling) + side * 0.6f - along * 0.2f);
                Hand(_right, Vector3.Slerp(squeeze, along, pulling), Vector3.Slerp(along, -across, pulling), 1f);
            }
            _cross.transform.SetPositionAndRotation(nut, turn);
            Stretch(_cordA, nut + turn * Prod, cord);
            Stretch(_cordB, nut + turn * new Vector3(-Prod.x, Prod.y, Prod.z), cord);
            bool bolt = o.On && !o.Loosed && _drawn > 0.6f;
            Show(false, true, false, bolt);
            if (bolt) _bolt.transform.SetPositionAndRotation(nut + over * 0.008f, turn);
        }

        /// <summary>В седле и на лестнице оружие за спиной наискось.</summary>
        void Back(bool bow)
        {
            Vector3 ahead = _pivot.forward, right = _pivot.right;
            var at = _upper.position - ahead * 0.2f;
            var turn = bow ? Quaternion.LookRotation(-ahead, (Vector3.up * 0.85f + right * 0.5f).normalized) : Quaternion.LookRotation((Vector3.up * 0.9f - right * 0.4f).normalized, -ahead);
            if (bow) { Limbs(0f); _bow.transform.SetPositionAndRotation(at, turn); Stretch(_cordA, at + turn * new Vector3(0f, Nock, -Brace), at + turn * new Vector3(0f, 0f, -Brace)); Stretch(_cordB, at + turn * new Vector3(0f, -Nock, -Brace), at + turn * new Vector3(0f, 0f, -Brace)); }
            else { _cross.transform.SetPositionAndRotation(at, turn); var c = at + turn * new Vector3(0f, 0f, Rest); Stretch(_cordA, at + turn * Prod, c); Stretch(_cordB, at + turn * new Vector3(-Prod.x, Prod.y, Prod.z), c); }
            Show(bow, !bow, false, false);
        }

        /// <summary>Упавший не держит стойку: оружие остаётся в кисти, как лежит.</summary>
        public void Limp(ItemId weapon)
        {
            if (weapon == ItemId.Bow)
            {
                var turn = Quaternion.LookRotation(_left.Forward, _left.Up);
                var at = _left.Hand.position + _left.Forward * _left.Palm * 0.85f;
                Limbs(0f);
                _bow.transform.SetPositionAndRotation(at, turn);
                Stretch(_cordA, at + turn * new Vector3(0f, Nock, -Brace), at + turn * new Vector3(0f, 0f, -Brace)); Stretch(_cordB, at + turn * new Vector3(0f, -Nock, -Brace), at + turn * new Vector3(0f, 0f, -Brace));
                Show(true, false, false, false);
            }
            else if (weapon == ItemId.Crossbow)
            {
                var turn = Quaternion.LookRotation(_right.Up, _right.Forward);
                var at = _right.Hand.position + _right.Forward * _right.Palm * 0.75f - turn * new Vector3(0f, -0.05f, Trigger);
                _cross.transform.SetPositionAndRotation(at, turn);
                var c = at + turn * new Vector3(0f, 0f, Rest);
                Stretch(_cordA, at + turn * Prod, c); Stretch(_cordB, at + turn * new Vector3(-Prod.x, Prod.y, Prod.z), c);
                Show(false, true, false, false);
            }
            else Hide();
        }

        // ---------------------------------------------------------------- дуги и тетива

        static Vector3 Bent(Vector3 v, float draw)
        {
            float t = Mathf.Clamp01((Mathf.Abs(v.y) - Riser) / (Bow - Riser));
            if (t <= 0f) return v;
            return new Vector3(v.x, v.y - Mathf.Sign(v.y) * draw * 0.06f * t * t, v.z - draw * 0.19f * Mathf.Pow(t, 1.6f));
        }

        void Limbs(float draw)
        {
            if (_far || Mathf.Abs(draw - _bend) < 0.012f && (draw > 0f || _bend == 0f)) return;
            _bend = draw;
            for (int i = 0; i < _bent.Length; i++) _bent[i] = Bent(_straight[i], draw);
            _limbs.vertices = _bent;
        }

        static void Stretch(Renderer cord, Vector3 from, Vector3 to)
        {
            var way = to - from;
            float l = way.magnitude;
            if (l < 1e-4f) return;
            cord.transform.SetPositionAndRotation(from, Quaternion.LookRotation(way));
            cord.transform.localScale = new Vector3(1f, 1f, l);
        }

        // ---------------------------------------------------------------- руки

        /// <summary>Две кости до цели; pole — куда смотрит локоть.</summary>
        static void Reach(Arm arm, Vector3 target, Vector3 pole)
        {
            Vector3 root = arm.Upper.position, way = target - root;
            float a = Vector3.Distance(root, arm.Lower.position), b = Vector3.Distance(arm.Lower.position, arm.Hand.position);
            float d = Mathf.Clamp(way.magnitude, Mathf.Abs(a - b) + 0.01f, (a + b) * 0.998f);
            if (way.sqrMagnitude < 1e-6f) return;
            way.Normalize();
            var bend = Vector3.ProjectOnPlane(pole, way).normalized;
            float cos = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
            var elbow = root + way * (a * cos) + bend * (a * Mathf.Sqrt(1f - cos * cos));
            arm.Upper.rotation = Quaternion.FromToRotation(arm.Lower.position - root, elbow - root) * arm.Upper.rotation;
            arm.Lower.rotation = Quaternion.FromToRotation(arm.Hand.position - arm.Lower.position, root + way * d - arm.Lower.position) * arm.Lower.rotation;
        }

        /// <summary>Повернуть кисть: forward — от запястья к костяшкам, up — от мизинца к указательному.</summary>
        static void Hand(Arm arm, Vector3 forward, Vector3 up, float w)
        {
            var now = Quaternion.LookRotation(arm.Forward, arm.Up);
            var turn = Quaternion.LookRotation(forward, up) * Quaternion.Inverse(now);
            // Половину проворота берёт предплечье: иначе запястье скручивается жгутом.
            var hand = Quaternion.Slerp(Quaternion.identity, turn, w) * arm.Hand.rotation;
            turn.ToAngleAxis(out float angle, out var axis);
            if (angle > 180f) angle -= 360f;
            var bone = (arm.Hand.position - arm.Lower.position).normalized;
            arm.Lower.rotation = Quaternion.AngleAxis(angle * Vector3.Dot(axis, bone) * 0.5f * w, bone) * arm.Lower.rotation;
            arm.Hand.rotation = hand;
        }
    }
}
