using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    public enum HallAction { Chart, Registry, InspectCoffer }

    public sealed class HallAnchor
    {
        public const float Reach = 1.65f;
        public readonly string Id;
        public readonly HallAction Action;
        public readonly Transform Socket;
        public readonly float FloorY;
        public Vector3 World => Socket.position;
        public HallAnchor(string id, HallAction action, Transform socket, float floorY)
        { Id = id; Action = action; Socket = socket; FloorY = floorY; }
    }

    // Visual service only. It never edits the economy, research or fog and never spawns an NPC.
    // Call Attach once for each keep, AFTER the existing main Keep ModelView is instantiated.
    public sealed class CastleHallLayer : MonoBehaviour
    {
        public const int CameraDecorLayer = 14; // not a movement/combat/nav layer
        static bool _cameraLayerReady;
        static readonly List<CastleHallLayer> _active = new List<CastleHallLayer>(2);
        public static IReadOnlyList<CastleHallLayer> Active => _active;
        readonly List<HallAnchor> _anchors = new List<HallAnchor>(4);
        public IReadOnlyList<HallAnchor> Anchors => _anchors;
        public string Side { get; private set; }
        public Transform NightLight { get; private set; }
        public bool IsNearLod => _ready && isActiveAndEnabled && _lod == 0;
        readonly GameObject[] _level = new GameObject[2];
        readonly Transform[] _lid = new Transform[2];
        readonly Quaternion[] _shut = new Quaternion[2];
        readonly Vector3[] _axis = new Vector3[2];
        readonly List<BoxCollider> _solid = new List<BoxCollider>(6);
        public IReadOnlyList<BoxCollider> FurnitureObstacles => _solid;
        bool _ready, _open;
        float _amount;
        int _lod = -2;
        string _cofferId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistration() { _active.Clear(); _cameraLayerReady = false; }

        static void PrepareCameraLayer()
        {
            if (_cameraLayerReady) return;
            // Reserved query-only layer. Disable contacts between this layer and any character, projectile or scenery.
            // Physics queries cast explicitly at this layer still see its non-trigger geometry; do not add it to any combat/ground/nav mask.
            for (int other = 0; other < 32; ++other)
                if (!Physics.GetIgnoreLayerCollision(CameraDecorLayer, other)) Physics.IgnoreLayerCollision(CameraDecorLayer, other, true);
            _cameraLayerReady = true;
        }

        public static CastleHallLayer Attach(Transform keep, string side, GameObject lod0, GameObject lod1, Material shared, Quaternion nearFrame, Quaternion midFrame)
        {
            if (keep == null || lod0 == null || lod1 == null || shared == null || (side != "North" && side != "Gold"))
                return null;  // No fallback box, hidden door or spurious point of interest.
            var existing = keep.GetComponentInChildren<CastleHallLayer>(true);
            if (existing != null) return existing;
            PrepareCameraLayer();
            var host = new GameObject("HallFurnishings_" + side);
            host.transform.SetParent(keep, false);
            var hall = host.AddComponent<CastleHallLayer>();
            hall.Side = side;
            // Match ModelView's baked Keep geometry. Transform only art: persistent colliders,
            // UI sockets and lids are measured AFTER this rotation, so it is applied exactly once.
            var assets = new[] { lod0, lod1 };
            for (int k = 0; k < 2; ++k)
            {
                var frame = new GameObject("Artwork_Coordinate_Check_LOD"+k).transform;
                frame.SetParent(host.transform, false);frame.localRotation=k==0?nearFrame:midFrame;
                var g = Instantiate(assets[k], frame, false);
                // Retain the importer root transform under the measured frame, like MeshBaker.Read.
                hall._level[k] = g;
                foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.sharedMaterial = shared; r.receiveShadows = true;
                    r.shadowCastingMode = k == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    r.gameObject.layer = Layers.Static;
                    string n = r.name;
                    if (n.EndsWith("_Lid", StringComparison.Ordinal))
                    {
                        hall._lid[k] = r.transform; hall._shut[k] = r.transform.localRotation;
                        var arm = Vector3.ProjectOnPlane(r.bounds.center - r.transform.position, keep.up);
                        // Axis determined in the imported reference frame, not hard-coded to Blender/Unity sign convention.
                        if (arm.sqrMagnitude > 0.00001f)
                        {
                            var worldAxis = Vector3.Cross(arm, keep.up).normalized;
                            hall._axis[k] = r.transform.parent.InverseTransformDirection(worldAxis).normalized;
                        }
                    }
                    if (k == 0 && IsOverheadGeometry(n))
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null)
                        {
                            // Real post/ring/tracery contours, no pretend wall through the open arches.
                            // One persistent static shape reuses the imported mesh (no copy, and no extra renderer).
                            var t = new GameObject("HallOverhead_" + n).transform;
                            t.SetParent(host.transform, false);
                            t.gameObject.layer = CameraDecorLayer;
                            var m = host.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                            var x = m.MultiplyVector(Vector3.right); var y = m.MultiplyVector(Vector3.up); var z = m.MultiplyVector(Vector3.forward);
                            t.localPosition = m.MultiplyPoint3x4(Vector3.zero);
                            t.localRotation = Quaternion.LookRotation(z, y);
                            float signX = Vector3.Dot(Vector3.Cross(y, z), x) < 0f ? -1f : 1f;
                            t.localScale = new Vector3(signX * x.magnitude, y.magnitude, z.magnitude);
                            var solid = t.gameObject.AddComponent<MeshCollider>();
                            solid.convex = false;
                            solid.sharedMesh = mf.sharedMesh;
                        }
                    }
                    if (k == 0 && IsFurnitureCollider(n))
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null)
                        {
                            var b = mf.sharedMesh.bounds;
                            // The model renderer is culled when LOD changes, but AI/other players must not walk through the furniture.
                            // World-oriented tight box copied into the always-active furnishing root, not into either visible LOD.
                            var t = new GameObject("HallSolid_" + n).transform;
                            t.gameObject.layer = Layers.Static;
                            t.SetParent(host.transform, false);
                            Matrix4x4 fromMesh = host.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                            var bx = fromMesh.MultiplyVector(Vector3.right);
                            var by = fromMesh.MultiplyVector(Vector3.up);
                            var bz = fromMesh.MultiplyVector(Vector3.forward);
                            t.localPosition = fromMesh.MultiplyPoint3x4(b.center);
                            t.localRotation = Quaternion.LookRotation(bz, by);
                            var box = t.gameObject.AddComponent<BoxCollider>();
                            box.center = Vector3.zero;
                            box.size = Vector3.Scale(b.size, new Vector3(bx.magnitude, by.magnitude, bz.magnitude));
                            hall._solid.Add(box);
                        }
                    }
                }
                // Imported empty socket nodes must be retained (model importer Preserve Hierarchy; disable hierarchy optimization).
                if (k == 0)
                {
                    foreach (var t in g.GetComponentsInChildren<Transform>(true))
                    {
                        string n = t.name; HallAction a;
                        if (n == "DaisLightLeft_Light_Point" || n == "AudienceL_Light_Point") hall.NightLight = t;
                        if (n.EndsWith("_Use_Chart", StringComparison.Ordinal) || n.EndsWith("_Read_Dispatch", StringComparison.Ordinal)) a = HallAction.Chart;
                        else if (n.EndsWith("_Read_Registry", StringComparison.Ordinal)) a = HallAction.Registry;
                        else if (n.EndsWith("_Use_Storage", StringComparison.Ordinal)) a = HallAction.InspectCoffer;
                        else continue;
                        string id = side + "/" + n;
                        if (a == HallAction.InspectCoffer) hall._cofferId = id;
                        // All action sockets are on original ground floor. Do not confuse tabletop Y with character foot height.
                        float floor = keep.TransformPoint(0f, side == "North" ? .11284f : .07f, 0f).y;
                        hall._anchors.Add(new HallAnchor(id, a, t, floor));
                    }
                }
            }
            hall._ready = true;
            hall.SetKeepLod(0);
            if (hall.isActiveAndEnabled && !_active.Contains(hall)) _active.Add(hall);
            return hall;
        }

        static bool IsOverheadGeometry(string n)
        {
            return n == "AudienceCanopy_Body" || n == "OathLights_Body" || n == "OathLights_Chain"
                || n == "ApproachLights_Body" || n == "ApproachLights_Chain" || n == "CanopyOfEstate_Body"
                || n == "SolarTracery_Body" || n == "HighCrown_Body";
        }
        static bool IsFurnitureCollider(string n)
        {
            return n == "OathCoffer_Body" || n == "TitheChest_Body" || n == "StewardShelves_Body"
                || n == "ButlerCupboard_Body" || n == "ClerkDesk_Body" || n == "TitheRegistry_Body"
                || n == "GrainRoutes_Body";
        }

        /// <summary>
        /// Знамя на стойке, люстра или канделябр между камерой и героем не закрывают кадр: пока мешают, остаётся одна тень.
        /// </summary>
        public void ClearView(Vector3 eye, Vector3 hero)
        {
            if (!IsNearLod) return;
            if (_loose.Count == 0)
                foreach (var r in _level[0].GetComponentsInChildren<MeshRenderer>(true))
                    if (!r.name.Contains("Runner") && r.bounds.size.x * r.bounds.size.z < 4.5f && r.bounds.size.y > 0.9f) _loose.Add(r);
            var way = hero - eye; float long_ = way.magnitude;
            foreach (var r in _loose)
            {
                var b = r.bounds; b.Expand(0.3f);
                bool hides = long_ > 0.2f && (b.Contains(eye) || b.IntersectRay(new Ray(eye, way / long_), out float at) && at < long_ - 0.7f);
                var mode = hides ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                if (r.shadowCastingMode != mode) r.shadowCastingMode = mode;
            }
        }
        readonly List<MeshRenderer> _loose = new List<MeshRenderer>();

        public void SetKeepLod(int lod)
        {
            if (!_ready || lod == _lod) return;
            _lod = lod;
            // Far LOD2: shell is sufficient. Aisle and original castle floor/collider remain untouched.
            for (int k = 0; k < 2; ++k) _level[k].SetActive(k == lod);
        }
        public bool ToggleInspection(string anchorId)
        {
            if (!IsNearLod || _cofferId == null || anchorId != _cofferId || _lid[0] == null) return false;
            _open = !_open; return true;
        }
        void Update()
        {
            if (!IsNearLod) return;
            float goal = _open ? 1f : 0f;
            if (_amount == goal) return;
            _amount = Mathf.MoveTowards(_amount, goal, Time.deltaTime / .38f);
            float t = _amount * _amount * (3f - 2f * _amount);
            for (int k = 0; k < 2; ++k)
                if (_lid[k] != null && _axis[k].sqrMagnitude > .9f)
                    _lid[k].localRotation = Quaternion.AngleAxis(t * 102f, _axis[k]) * _shut[k];
        }
        void OnEnable() { if (_ready && !_active.Contains(this)) _active.Add(this); }
        void OnDisable() { _active.Remove(this); }
        void OnDestroy() { _active.Remove(this); }
    }
}

