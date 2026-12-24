using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Visible medieval reinforcement for upgrades: masonry, iron and timber from the same atlas as the houses.
    /// Footprints and doorways remain exactly where players placed them. One combined mesh per type and level.</summary>
    sealed class SettlementTrim
    {
        readonly Dictionary<int, Mesh> _levels = new Dictionary<int, Mesh>();
        readonly List<Vector3> _vertices = new List<Vector3>();
        readonly List<Vector2> _uv = new List<Vector2>();
        readonly List<int> _triangles = new List<int>();
        /// <summary>Что это за кусок и где на нём брать фактуру — то же, что редактор пишет моделям (SurfaceGrain).</summary>
        readonly List<Vector2> _mark = new List<Vector2>(), _grain = new List<Vector2>();

        /// <summary>Клетка атласа Veyrholm_BuiltHeritage 4×4 — столбец и строка сверху; Kind: 1 дерево, 2 камень, 0 — гладкое.</summary>
        readonly struct Paint { public readonly int X, Y, Kind; public Paint(int x, int y, int kind) { X = x; Y = y; Kind = kind; } }
        static readonly Paint Masonry = new Paint(2, 1, 2), Slab = new Paint(0, 2, 2), Metal = new Paint(3, 1, 0), Beam = new Paint(2, 3, 1);
        static Paint Of(int tile) => tile >= Iron ? Metal : tile >= Coping ? Slab : tile >= Stone ? Masonry : Beam;
        /// <summary>Метров кладки в одной клетке, как у цоколя.</summary>
        const float Course = 1.5f;

        // Номера красок прежние: по ним же подобраны знамёна и факелы.
        const int Stone = 16, Coping = 20, Iron = 24, Wood = 4;
        /// <summary>top — верх модели: по нему ложатся скобы стены.</summary>
        public Mesh For(Building b, ModelEntry model)
        {
            float top = model.Bounds.max.y;
            int look = Levels.Look(b.Level), extra = look - 3;
            bool own = GameContent.Tiered(b.Def.Type), wall = b.Def.Type == BuildingType.Palisade || b.Def.Type == BuildingType.StoneWall;
            // У стен, башен, хижин и лагеря первые уровни — отдельные модели; крепления появляются, когда модели кончились.
            if (b.Level <= 1 || own && look <= GameContent.Shapes(b.Def.Type) + (b.Def.Type == BuildingType.StoneWall ? 2 : 0)) return null;
            int key = 16 * (int)b.Def.Type + look;
            if (_levels.TryGetValue(key, out var cached)) return cached;
            Clear();
            float w = b.Def.Width, d = b.Def.Depth;
            // Столбы дома и башни обнимают углы самих стен, а не углы участка: у тех бывает свес крыши и крыльцо.
            var walls = (b.Def.Type == BuildingType.Hut || b.Def.Type == BuildingType.Storage || b.Def.Type == BuildingType.Tower) && model.Walls.width > 1.5f ? model.Walls : new Rect(-w * .5f, -d * .5f, w, d);
            float hug = walls.width < w - .02f || walls.height < d - .02f ? .07f : 0f;
            bool high = look >= 3;
            void Box(float x, float y, float z, float a, float h, float c, int tile) => Add(new Vector3(x,y,z), new Vector3(a,h,c),tile);
            void CornerPosts(float h, float size, int tile)
            {
                // С четвёртого вида столбы выше и окованы железом, с шестого — с каменными шапками.
                h *= 1f + 0.12f * Mathf.Max(0, extra);
                for (int x=-1;x<=1;x+=2) for(int z=-1;z<=1;z+=2)
                {
                    float px = walls.center.x + x*((walls.width-size)*.5f+hug), pz = walls.center.y + z*((walls.height-size)*.5f+hug);
                    Box(px,h*.5f,pz,size,h,size,tile);
                    Box(px,h+.07f,pz,size+.06f,.14f,size+.06f,Coping);
                    for (int i=0;i<Mathf.Min(extra,3);i++) Box(px,h*(.28f+.26f*i),pz,size+.03f,.06f,size+.03f,Iron);
                    if (extra>=3) Box(px,h+.26f,pz,size*.62f,.26f,size*.62f,Stone);
                }
            }
            if (wall)
            {
                // Крепость растёт: железные полосы, потом контрфорсы, потом каменный гребень с зубцами.
                int step = look - (b.Def.Type == BuildingType.StoneWall ? 4 : 5);
                foreach (int z in new[] {-1,1})
                {
                    Box(0f,top*.36f,z*(d*.5f+.02f),w,.11f,.05f,Iron);
                    Box(0f,top*.72f,z*(d*.5f+.02f),w,.11f,.05f,Iron);
                    if (step>=2) for(int x=-1;x<=1;x+=2) Box(x*(w*.5f-.22f),top*.3f,z*(d*.5f+.07f),.3f,top*.6f,.18f,Stone);
                }
                if (step>=3)
                {
                    Box(0f,top+.05f,0f,w,.14f,d+.1f,Coping);
                    for(int x=-1;x<=1;x++) Box(x*w*.33f,top+.27f,0f,w*.17f,.32f,d*.7f,Stone);
                }
            }
            else if (b.Def.Type == BuildingType.Camp) CornerPosts(1.5f,.34f,Stone);
            else switch(b.Def.Type)
            {
                case BuildingType.Heart:
                    CornerPosts(high ? 1.2f : .65f, .42f, Stone);
                    break;
                case BuildingType.Tower:
                    CornerPosts(high ? 2.1f : 1.05f,.46f,Stone);
                    break;
                case BuildingType.Gate:
                    // Two stationary piers; the moving gate leaf keeps its clear center.
                    float pier = high ? .34f : .25f;
                    for(int x=-1;x<=1;x+=2)
                    {
                        Box(x*(w-pier)*.5f,1.16f,0f,pier,2.32f,d+.04f,Stone);
                        Box(x*(w-pier)*.5f,2.39f,0f,pier+.08f,.14f,d+.08f,Coping);
                    }
                    break;
                case BuildingType.Hut:
                case BuildingType.Storage:
                    // Short stone quoins at four corners, no stone across the entrance.
                    CornerPosts(high ? 1.65f : .85f,.30f,Stone);
                    break;
                case BuildingType.Farm:
                    // Low curb with an open front; no invisible collider across crops.
                    float hgt=high ? .36f : .19f;
                    // Каменный бордюр вокруг плетня; у обеих калиток проход свободен.
                    for(int x=-1;x<=1;x+=2)
                    {
                        Box(x*(w*.5f+.02f),hgt*.5f,0f,.16f,hgt,d+.2f,Stone);
                        for(int z=-1;z<=1;z+=2) Box(x*(w*.5f+.72f)*.5f,hgt*.5f,z*(d*.5f+.02f),w*.5f-.72f,hgt,.16f,Stone);
                    }
                    break;
                case BuildingType.Chest:
                    for(int x=-1;x<=1;x+=2)
                        Box(x*(w*.5f-.06f),.30f,0f,.10f,.55f,d+.025f,Iron);
                    break;
                case BuildingType.Mine:
                    // Outer supports placed against the rock sides (not across the opening).
                    for(int x=-1;x<=1;x+=2)
                        Box(x*(w*.5f-.18f),high?.82f:.48f,-d*.25f,.34f,high?1.64f:.96f,.46f,Stone);
                    break;
            }
            if(_vertices.Count==0) return null;
            return _levels[key]=Bake(b.Def.Type+" reinforcement "+look);
        }

        /// <summary>Одна сетка из брусков в красках общей палитры.</summary>
        public Mesh Boxes(string name, List<(Vector3 At, Vector3 Size, int Tile)> boxes)
        {
            Clear();
            foreach(var box in boxes) Add(box.At,box.Size,box.Tile);
            return Bake(name);
        }

        void Clear() { _vertices.Clear(); _uv.Clear(); _triangles.Clear(); _mark.Clear(); _grain.Clear(); }

        Mesh Bake(string name)
        {
            var mesh=new Mesh {name=name};
            mesh.SetVertices(_vertices); mesh.SetUVs(0,_uv); mesh.SetUVs(1,_mark); mesh.SetUVs(2,_grain); mesh.SetTriangles(_triangles,0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); mesh.RecalculateTangents();
            return mesh;
        }

        static float Chance(float x) { x = Mathf.Sin(x) * 43758.547f; return x - Mathf.Floor(x); }

        /// <summary>Брусок. Длинные стороны режутся по клеткам атласа, чтобы кладка и волокно не тянулись.</summary>
        void Add(Vector3 c, Vector3 s, int tile)
        {
            var paint = Of(tile);
            float seed = c.x * 12.99f + c.y * 78.23f + c.z * 37.72f + s.y;
            // Дерево: волокно вдоль самой длинной стороны.
            var along = s.y >= s.x && s.y >= s.z ? Vector3.up : s.x >= s.z ? Vector3.right : Vector3.forward;
            foreach (var n in new[] { Vector3.back, Vector3.forward, Vector3.left, Vector3.right, Vector3.up, Vector3.down })
            {
                if (n == Vector3.down && c.y - s.y * .5f < .3f) continue;
                var up = n.y != 0f ? Vector3.forward : Vector3.up;
                var right = Vector3.Cross(up, -n);
                float a = Mathf.Abs(Vector3.Dot(right, s)), h = Mathf.Abs(Vector3.Dot(up, s)), deep = Mathf.Abs(Vector3.Dot(n, s)) * .5f;
                bool turned = paint.Kind == 1 && Mathf.Abs(Vector3.Dot(up, along)) > .5f;
                // Шесть рядов кладки из семи на картинке: ряд у стыка кусков остаётся целым.
                const float piece = Course * 6f / 7f;
                int nx = Mathf.Max(1, Mathf.CeilToInt(a / piece - .01f)), ny = Mathf.Max(1, Mathf.CeilToInt(h / piece - .01f));
                for (int i = 0; i < nx; i++) for (int k = 0; k < ny; k++)
                {
                    float x0 = i * piece, x1 = Mathf.Min(a, x0 + piece), y0 = k * piece, y1 = Mathf.Min(h, y0 + piece);
                    float u = Chance(seed + n.x * 3.1f + n.z * 5.3f + i * 1.9f + k * .7f) * Mathf.Max(0f, 1f - (x1 - x0) / Course);
                    int start = _vertices.Count;
                    Corner(x0, y1); Corner(x1, y1); Corner(x1, y0); Corner(x0, y0);
                    _triangles.Add(start); _triangles.Add(start + 1); _triangles.Add(start + 2);
                    _triangles.Add(start); _triangles.Add(start + 2); _triangles.Add(start + 3);

                    void Corner(float x, float y)
                    {
                        var p = c + n * deep + right * (x - a * .5f) + up * (y - h * .5f);
                        _vertices.Add(p);
                        float su = u + (x - x0) / Course, sv = (y - y0) / Course;
                        if (turned) (su, sv) = (sv, su);
                        _uv.Add(new Vector2((paint.X + Mathf.Clamp(su, .02f, .98f)) * .25f, 1f - (paint.Y + 1f - Mathf.Clamp(sv, .02f, .98f)) * .25f));
                        _mark.Add(new Vector2(0f, paint.Kind == 0 ? 0f : paint.Kind + .06f + .88f * Chance(seed)));
                        var q = p - c;
                        _grain.Add(paint.Kind == 1
                            ? new Vector2(Vector3.Dot(q, along) / 2.6f + Chance(seed + 1.7f), (q.x + q.y + 1.3f * q.z - Vector3.Dot(q, along)) / .95f + Chance(seed + 4.1f))
                            : new Vector2((p.x - p.z * .77f) / 1.7f, (p.y - .36f * p.x - .28f * p.z) / 1.7f));
                    }
                }
            }
        }
    }
}
