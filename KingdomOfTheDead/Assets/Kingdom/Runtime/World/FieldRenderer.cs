using System;
using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>
    /// Рисует лес, камни, кусты и предметы пачками (GPU instancing), без GameObject на каждый объект.
    /// Что видно и с какой детализацией, решает Field из ядра.
    /// </summary>
    public sealed class FieldRenderer : IFieldSink
    {
        const int MaxPerCall = 1023;

        sealed class Batch
        {
            public Mesh Mesh;
            public Material Material;
            public bool Shadows;
            public Matrix4x4[] Items = new Matrix4x4[32];
            public int Count, Triangles;
            public void Add(in Matrix4x4 m)
            {
                if (Count == Items.Length) Array.Resize(ref Items, Count * 2);
                Items[Count++] = m;
            }
        }

        sealed class Look
        {
            // [lod * 2 + тень]
            public Batch[] Normal, Changed, Lid;
            public Vector3 LidPivot;
            public float LidSign;
        }

        readonly Look[] _looks;
        readonly List<Batch> _batches = new List<Batch>();
        readonly Dictionary<ulong, float> _lids = new Dictionary<ulong, float>();
        readonly List<ulong> _done = new List<ulong>();
        public readonly List<FieldModel> Models = new List<FieldModel>();
        readonly Dictionary<string, int> _index = new Dictionary<string, int>();
        readonly ModelEntry[] _entries;
        readonly Plane[] _planes = new Plane[6];
        readonly ClipPlane[] _clip = new ClipPlane[6];
        float _shadowDistance;
        readonly FieldDetailGovernor _governor = new FieldDetailGovernor();
        LodProfile _profile;
        Vector3 _lastPos; Quaternion _lastRotation;
        float _age, _lastFov, _lastAspect, _lastDetail=1f;
        uint _natureRevision, _propRevision;
        public int VisibleTriangles { get; private set; }
        /// <summary>Насколько сейчас урезана мелкая зелень ради плавности.</summary>
        public float Detail => _governor.Scale;
        public int Traversals { get; private set; }
        public int Drawn { get; private set; }
        public int Calls { get; private set; }

        public FieldRenderer(ModelEntry[] entries)
        {
            _entries = entries;
            _looks = new Look[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                var e = entries[i];
                _index[e.Name] = i;
                float rx=Mathf.Max(-e.Bounds.min.x,e.Bounds.max.x), rz=Mathf.Max(-e.Bounds.min.z,e.Bounds.max.z);
                float radius=Mathf.Sqrt(rx*rx+rz*rz);
                Models.Add(new FieldModel(e.Name, Field.ClassOf(e.Category, e.Name), Mathf.Max(0.05f, e.Bounds.max.y), radius));
                var look = _looks[i] = new Look();
                var whole = e.Part("Whole");
                look.Normal = Batches(whole ?? e.Part("Body"));
                look.Changed = whole != null ? Batches(e.Part("Stump")) : look.Normal;
                var lid = e.Part("Lid");
                if (lid == null) continue;
                look.Lid = Batches(lid);
                look.LidPivot = lid.Pivot;
                // Крышка поднимается от шарнира: знак зависит от того, в какую сторону от него лежит её середина.
                look.LidSign = lid.Lods[0].bounds.center.z < 0f ? 1f : -1f;
            }
        }

        public int IndexOf(string model) => _index.TryGetValue(model, out int i) ? i : -1;
        public ModelEntry Entry(string model) => _index.TryGetValue(model, out int i) ? _entries[i] : null;

        Batch[] Batches(ModelPart part)
        {
            var list = new Batch[part.Lods.Length * 2];
            for (int i = 0; i < list.Length; i++)
                {
                var mesh=part.Lods[i/2];
                _batches.Add(list[i]=new Batch{ Mesh=mesh, Material=part.Material, Shadows=i%2==1, Triangles=(int)mesh.GetIndexCount(0)/3 });
            }
            return list;
        }

        /// <summary>Плавно открывает крышку у предмета, который только что стал открытым.</summary>
        public void AnimateLid(ulong key) => _lids[key] = 0f;

        public void Render(Camera camera, FieldStreamer stream, LodProfile profile, float dt)
        {
            Calls=0; _age+=dt;
            bool profileChanged=_profile!=profile;
            if(profileChanged) _governor.Reset();
            var p=camera.transform.position; var q=camera.transform.rotation;
            bool animate=_lids.Count>0;
            bool rebuild=profileChanged || animate || _natureRevision!=stream.Nature.Revision || _propRevision!=stream.Props.Revision
                || _age>=profile.RefreshSeconds || Vector3.SqrMagnitude(p-_lastPos)>profile.RefreshTranslation*profile.RefreshTranslation
                || Quaternion.Angle(q,_lastRotation)>profile.RefreshAngle || camera.fieldOfView>_lastFov+.05f || camera.fieldOfView<_lastFov-16f
                || Mathf.Abs(camera.aspect-_lastAspect)>.002f || Mathf.Abs(_lastDetail-_governor.Scale)>.04f;
            if(rebuild)
            {
            foreach(var b in _batches)b.Count=0;
            Drawn=0; Traversals++;
            _profile=profile;_shadowDistance=profile.ShadowDistance;
            _natureRevision=stream.Nature.Revision;_propRevision=stream.Props.Revision;
            _lastPos=p;_lastRotation=q;_lastFov=camera.fieldOfView;_lastAspect=camera.aspect;_lastDetail=_governor.Scale;
            if (_lids.Count > 0)
            {
                _done.Clear();
                foreach (ulong key in new List<ulong>(_lids.Keys)) { _lids[key] += dt / 0.45f; if (_lids[key] >= 1f) _done.Add(key); }
                foreach (ulong key in _done) _lids.Remove(key);
            }

            GeometryUtility.CalculateFrustumPlanes(camera, _planes);
            for (int i = 0; i < 6; i++) _clip[i] = new ClipPlane { X = _planes[i].normal.x, Y = _planes[i].normal.y, Z = _planes[i].normal.z, D = _planes[i].distance + (profile==LodProfile.Low?3f:2f) };
            var view = new FieldView { X = p.x, Y = p.y, Z = p.z, Planes = _clip, KeepRadius = profile.ShadowDistance * 0.75f, DetailScale=_lastDetail };
            stream.Nature.Visit(view, profile, this);
            stream.Props.Visit(view, profile, this);
            VisibleTriangles=0;
            foreach(var b in _batches) VisibleTriangles+=b.Count*b.Triangles;
            _governor.Observe(VisibleTriangles,profile.FieldTriangleBudget,Mathf.Max(.01f,_age));
            _age=0f;
            }

            var bounds = new Bounds(p, Vector3.one * (profile.MaxRange * 2f + 60f));
            foreach (var b in _batches)
                for (int start = 0; start < b.Count; start += MaxPerCall)
                {
                    var rp = new RenderParams(b.Material)
                    {
                        worldBounds = bounds, receiveShadows = true, lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off,
                        shadowCastingMode = b.Shadows ? ShadowCastingMode.On : ShadowCastingMode.Off
                    };
                    Graphics.RenderMeshInstanced(rp, b.Mesh, 0, b.Items, Mathf.Min(MaxPerCall, b.Count - start), start);
                    Calls++;
                }
        }

        public void Draw(in FieldItem item, FieldModel model, int lod, float fade, float distance)
        {
            var look = _looks[item.Model];
            float c = item.Cos * fade, s = item.Sin * fade;
            var m = new Matrix4x4 { m00 = c, m02 = s, m03 = item.X, m11 = item.Scale * fade, m13 = item.Y, m20 = -s, m22 = c, m23 = item.Z, m33 = 1f };
            bool shadows = Casts(model.Class,distance);
            if (model.Class == FieldClass.Stain) m.m13 += 0.012f;
            Pick(item.State == FieldItem.Changed ? look.Changed : look.Normal, lod, shadows).Add(m);
            Drawn++;
            if (look.Lid == null) return;
            float open = item.State != FieldItem.Changed ? 0f : _lids.TryGetValue(item.Key, out float t) ? Mathf.SmoothStep(0f, 1f, t) : 1f;
            var hinge = Matrix4x4.TRS(look.LidPivot, Quaternion.Euler(look.LidSign * 105f * open, 0f, 0f), Vector3.one);
            Pick(look.Lid, lod, shadows).Add(m * hinge);
        }

        static Batch Pick(Batch[] list, int lod, bool shadows) => list[Mathf.Min(lod, list.Length / 2 - 1) * 2 + (shadows ? 1 : 0)];

        /// <summary>Трава, следы и мелочь тени не отбрасывают: на телефоне это дорого и почти незаметно.</summary>
        bool Casts(FieldClass c,float distance)
        {
            if(distance>=_shadowDistance)return false;
            if(c==FieldClass.Tree)return true;
            if(c==FieldClass.Rock || c==FieldClass.LargeProp)return distance < (_profile==LodProfile.Low?_shadowDistance*.62f:_shadowDistance);
            if(c==FieldClass.Bush || c==FieldClass.Shrub || c==FieldClass.Interior)
                return _profile!=LodProfile.Low && distance<_shadowDistance*(_profile==LodProfile.Medium?.55f:1f);
            return false;
        }
    }
}
