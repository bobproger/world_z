using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kotd.Game
{
    /// <summary>Дождь и снегопад вокруг камеры. Одна сетка и один вызов отрисовки; внутри дома не идёт.</summary>
    public sealed class Skyfall
    {
        static readonly int Color1 = Shader.PropertyToID("_Color"), Box = Shader.PropertyToID("_Box"), Drift = Shader.PropertyToID("_Drift"), Fall = Shader.PropertyToID("_Fall");
        static readonly int DryCount = Shader.PropertyToID("_DryCount"), DryBox0 = Shader.PropertyToID("_DryBox0"), DryAxes0 = Shader.PropertyToID("_DryAxes0"),
            DryBox1 = Shader.PropertyToID("_DryBox1"), DryAxes1 = Shader.PropertyToID("_DryAxes1");
        static readonly Vector3 Size = new Vector3(26f, 15f, 26f);
        readonly Mesh _mesh;
        readonly Material _rain, _snow;
        readonly List<WeatherRoofVolume> _roofs = new List<WeatherRoofVolume>(4);
        int _dryCount;
        Vector4 _dryBox0, _dryAxes0, _dryBox1, _dryAxes1;
        Vector3 _rainAt, _snowAt;
        float _open = 1f;

        public Skyfall(Material source, IReadOnlyList<Town> towns = null)
        {
            _mesh = Drops();
            _rain = new Material(source);
            _snow = new Material(source);
            if (towns != null) foreach (var town in towns) KeepWeatherRoof.Append(town, _roofs);
        }

        static Mesh Drops()
        {
            const int count = WeatherCardRange.Total;
            var cell = new Vector3[count * 4];
            var corner = new Vector4[count * 4];
            var dice = new System.Random(7);
            for (int i = 0; i < count; i++)
            {
                var c = new Vector3((float)dice.NextDouble(), (float)dice.NextDouble(), (float)dice.NextDouble());
                float seed = (float)dice.NextDouble(), rank = WeatherCardRange.Rank(i);
                for (int k = 0; k < 4; k++) { cell[i * 4 + k] = c; corner[i * 4 + k] = new Vector4(k == 0 || k == 3 ? -1f : 1f, k < 2 ? -1f : 1f, rank, seed); }
            }
            var m = new Mesh { name = "Осадки", vertices = cell };
            m.SetUVs(0, corner);
            // Общие вершины, одинаковый порядок индексов. Каждый проход отрисует только один префикс.
            // Вершинный shader всё ещё применяет точный amount, ветер, цвет и маски крыши.
            var index = WeatherCardRange.Indices();
            m.subMeshCount = WeatherCardRange.Submeshes;
            for (int slot = 0; slot < m.subMeshCount; slot++)
                m.SetTriangles(index, 0, WeatherCardRange.IndexCount(slot), slot, calculateBounds: false);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 60f);
            m.UploadMeshData(true);
            return m;
        }

        /// <summary>
        /// indoors — прежний признак старых домов/своих построек.
        /// Для двух Keep действуют только локальные 3D-маски: дождь за открытым проёмом не выключается целиком.
        /// thrift — доля капель на слабом телефоне.
        /// </summary>
        public void Draw(float dt, Camera camera, in Climate air, float daylight, bool indoors, float thrift)
        {
            _open = Mathf.MoveTowards(_open, indoors ? 0f : 1f, dt * 2.5f);
            if (air.Rain <= 0.02f && air.Snowfall <= 0.02f) return;
            FindRoofs(camera.transform.position);
            var wind = Breeze(air.Wind);
            if (air.Rain > 0.02f) Show(dt, camera, _rain, ref _rainAt, new Vector3(wind.x * 3.2f, -13f, wind.y * 3.2f), 0f, air.Rain * thrift, new Color(0.72f, 0.80f, 0.88f) * Mathf.Lerp(0.45f, 1f, daylight), 0.34f);
            if (air.Snowfall > 0.02f) Show(dt, camera, _snow, ref _snowAt, new Vector3(wind.x * 1.6f, -1.55f, wind.y * 1.6f), 1f, air.Snowfall * thrift, Color.white * Mathf.Lerp(0.5f, 1f, daylight), 0.85f);
        }

        void FindRoofs(Vector3 eye)
        {
            // Четыре постоянных объёма на два удалённых замка; в поле осадков помещается
            // максимум один замок (проверено тестом карты), поэтому только два shader uniforms.
            _dryCount = 0;
            foreach (var roof in _roofs)
            {
                if (!roof.NearCamera(eye.ToMap(), eye.y)) continue;
                var f = roof.Footprint;
                var box = new Vector4(f.Center.X, roof.Bottom, f.Center.Z, roof.Top);
                var axes = new Vector4(f.Right.X, f.Right.Z, f.HalfWidth, f.HalfDepth);
                if (_dryCount++ == 0) { _dryBox0 = box; _dryAxes0 = axes; }
                else { _dryBox1 = box; _dryAxes1 = axes; break; }
            }
        }

        void ApplyRoofs(Material m)
        {
            m.SetFloat(DryCount, _dryCount);
            if (_dryCount > 0) { m.SetVector(DryBox0, _dryBox0); m.SetVector(DryAxes0, _dryAxes0); }
            if (_dryCount > 1) { m.SetVector(DryBox1, _dryBox1); m.SetVector(DryAxes1, _dryAxes1); }
        }

        /// <summary>Куда и как сильно дует, м/с в долях.</summary>
        public static Vector2 Breeze(float wind) => new Vector2(0.86f, 0.5f) * wind;

        void Show(float dt, Camera camera, Material m, ref Vector3 at, Vector3 speed, float snow, float amount, Color tint, float alpha)
        {
            at += speed * dt;
            var p = camera.transform.position;
            // Узор стоит в мире, а куб едет за камерой: сдвиг считается здесь, чтобы не терять точность вдали от начала карты.
            m.SetVector(Drift, new Vector4(Mathf.Repeat((at.x - p.x) / Size.x, 1f), Mathf.Repeat((at.y - p.y) / Size.y, 1f), Mathf.Repeat((at.z - p.z) / Size.z, 1f), Time.time % 600f));
            m.SetVector(Box, new Vector4(Size.x, Size.y, Size.z, amount));
            m.SetVector(Fall, new Vector4(speed.x, speed.y, speed.z, snow));
            tint.a = alpha * _open;
            m.SetColor(Color1, tint);
            if (_open <= 0f) return;
            ApplyRoofs(m);
            var rp = new RenderParams(m) { worldBounds = new Bounds(p, Vector3.one * 60f), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, camera = camera };
            Graphics.RenderMesh(rp, _mesh, WeatherCardRange.Submesh(amount), Matrix4x4.identity);
        }
    }
}
