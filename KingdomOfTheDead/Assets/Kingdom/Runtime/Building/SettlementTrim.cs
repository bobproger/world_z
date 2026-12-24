using System.Collections.Generic;
using Kotd.Core;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Visible medieval reinforcement for upgrades; all added triangles share the settlement atlas.
    /// Footprints and doorways remain exactly where players placed them. One combined mesh per type and level.</summary>
    sealed class SettlementTrim
    {
        readonly Dictionary<int, Mesh> _levels = new Dictionary<int, Mesh>();
        readonly List<Vector3> _vertices = new List<Vector3>();
        readonly List<Vector2> _uv = new List<Vector2>();
        readonly List<int> _triangles = new List<int>();

        // Color atlas: 8x8 tiles, four pigments per material. Warm stone, light stone, iron.
        const int Stone = 16, Coping = 20, Iron = 24, Wood = 4;
        /// <summary>top — верх модели: по нему ложатся скобы стены.</summary>
        public Mesh For(Building b, float top)
        {
            int look = Levels.Look(b.Level), extra = look - 3;
            bool own = GameContent.Tiered(b.Def.Type), wall = b.Def.Type == BuildingType.Palisade || b.Def.Type == BuildingType.StoneWall;
            // У стен, башен, хижин и лагеря первые уровни — отдельные модели; крепления появляются, когда модели кончились.
            if (b.Level <= 1 || own && look <= GameContent.Shapes(b.Def.Type) + (b.Def.Type == BuildingType.StoneWall ? 2 : 0)) return null;
            int key = 16 * (int)b.Def.Type + look;
            if (_levels.TryGetValue(key, out var cached)) return cached;
            _vertices.Clear(); _uv.Clear(); _triangles.Clear();
            float w = b.Def.Width, d = b.Def.Depth;
            bool high = look >= 3;
            void Box(float x, float y, float z, float a, float h, float c, int tile) => Add(new Vector3(x,y,z), new Vector3(a,h,c),tile);
            void CornerPosts(float h, float size, int tile)
            {
                // С четвёртого вида столбы выше и окованы железом, с шестого — с каменными шапками.
                h *= 1f + 0.12f * Mathf.Max(0, extra);
                for (int x=-1;x<=1;x+=2) for(int z=-1;z<=1;z+=2)
                {
                    Box(x*(w-size)*.5f,h*.5f,z*(d-size)*.5f,size,h,size,tile);
                    Box(x*(w-size)*.5f,h+.07f,z*(d-size)*.5f,size+.04f,.14f,size+.04f,Coping);
                    for (int i=0;i<Mathf.Min(extra,3);i++) Box(x*(w-size)*.5f,h*(.28f+.26f*i),z*(d-size)*.5f,size+.05f,.07f,size+.05f,Iron);
                    if (extra>=3) Box(x*(w-size)*.5f,h+.26f,z*(d-size)*.5f,size*.62f,.26f,size*.62f,Stone);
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
            _vertices.Clear(); _uv.Clear(); _triangles.Clear();
            foreach(var box in boxes) Add(box.At,box.Size,box.Tile);
            return Bake(name);
        }

        Mesh Bake(string name)
        {
            var mesh=new Mesh {name=name};
            mesh.SetVertices(_vertices); mesh.SetUVs(0,_uv); mesh.SetTriangles(_triangles,0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        void Add(Vector3 c,Vector3 s,int tile)
        {
            var h=s*.5f;
            var v=new[] {
                c+new Vector3(-h.x,-h.y,-h.z),c+new Vector3(h.x,-h.y,-h.z),
                c+new Vector3(h.x,h.y,-h.z),c+new Vector3(-h.x,h.y,-h.z),
                c+new Vector3(-h.x,-h.y,h.z),c+new Vector3(h.x,-h.y,h.z),
                c+new Vector3(h.x,h.y,h.z),c+new Vector3(-h.x,h.y,h.z)};
            int[,] faces={{0,3,2,1},{4,5,6,7},{0,4,7,3},{1,2,6,5},{3,7,6,2},{0,1,5,4}};
            for(int f=0;f<6;f++)
            {
                int start=_vertices.Count, color=tile+f%4;
                float u=(color%8+.5f)/8f,w=(color/8+.5f)/8f;
                for(int i=0;i<4;i++) _vertices.Add(v[faces[f,i]]);
                _uv.Add(new Vector2(u-.02f,w-.02f));_uv.Add(new Vector2(u+.02f,w-.02f));
                _uv.Add(new Vector2(u+.02f,w+.02f));_uv.Add(new Vector2(u-.02f,w+.02f));
                _triangles.AddRange(new[]{start,start+1,start+2,start,start+2,start+3});
            }
        }
    }
}
