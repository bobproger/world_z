using System;
using System.Collections.Generic;

namespace Kotd.EditorTools
{
    /// <summary>Editor-only short-range sky visibility. No scene objects, physics or lightmaps.
    /// Calculated in model metres, independently at every LOD; untouched by NPCs and moving props.</summary>
    internal static class RealmAmbientBake
    {
        internal const float Radius = 1.0f;
        const float Offset = .018f, HitEpsilon = .002f;
        const int Samples = 20, Leaf = 8;
        internal static bool Applies(string n)
        {
            if (!(n.StartsWith("KD_North_", StringComparison.Ordinal) || n.StartsWith("KD_Gold_", StringComparison.Ordinal))) return false;
            return n.Contains("_Body_LOD") && !n.Contains("_Banner_");
        }

        struct V
        {
            public float x,y,z;
            public V(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
            public float At(int k)=> k==0?x:k==1?y:z;
            public static V operator +(V a,V b)=>new V(a.x+b.x,a.y+b.y,a.z+b.z);
            public static V operator -(V a,V b)=>new V(a.x-b.x,a.y-b.y,a.z-b.z);
            public static V operator *(V a,float f)=>new V(a.x*f,a.y*f,a.z*f);
            public static float Dot(V a,V b)=>a.x*b.x+a.y*b.y+a.z*b.z;
            public static V Cross(V a,V b)=>new V(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
            public float Norm()=> (float)Math.Sqrt(Dot(this,this));
            public V Unit(){float l=Norm();return l>1e-7f?this*(1f/l):new V(0f,1f,0f);}
            public static V Min(V a,V b)=>new V(Math.Min(a.x,b.x),Math.Min(a.y,b.y),Math.Min(a.z,b.z));
            public static V Max(V a,V b)=>new V(Math.Max(a.x,b.x),Math.Max(a.y,b.y),Math.Max(a.z,b.z));
            public static V From(float[] f,int i)=>new V(f[i*3],f[i*3+1],f[i*3+2]);
        }

        struct Tri { public V a,e1,e2,lo,hi,c; }
        struct Box {public V lo,hi;public int start,count,left,right;}
        sealed class Tree
        {
            readonly Tri[] tris;
            readonly int[] ids;
            readonly List<Box> nodes=new List<Box>();
            readonly IComparer<int>[] sort=new IComparer<int>[3];
            public Tree(Tri[] t)
            {
                tris=t;ids=new int[t.Length];for(int j=0;j<ids.Length;j++)ids[j]=j;
                for(int k=0;k<3;k++){int ax=k;sort[k]=Comparer<int>.Create((a,b)=>{int s=tris[a].c.At(ax).CompareTo(tris[b].c.At(ax));return s==0?a.CompareTo(b):s;});}
                Make(0,t.Length);
            }
            int Make(int start,int count)
            {
                Tri f=tris[ids[start]];var b=new Box{lo=f.lo,hi=f.hi,start=start,count=count};V c0=f.c,c1=f.c;
                for(int i=start+1;i<start+count;i++){var t=tris[ids[i]];b.lo=V.Min(b.lo,t.lo);b.hi=V.Max(b.hi,t.hi);c0=V.Min(c0,t.c);c1=V.Max(c1,t.c);}
                int me=nodes.Count;nodes.Add(b);
                if(count<=Leaf)return me;
                var e=c1-c0;int axis=e.x>=e.y&&e.x>=e.z?0:e.y>=e.z?1:2;
                Array.Sort(ids,start,count,sort[axis]);int n=count/2;b.count=0;
                b.left=Make(start,n);b.right=Make(start+n,count-n);nodes[me]=b;return me;
            }
            static bool Slab(float lo,float hi,float o,float d,ref float near,ref float far)
            {
                if(Math.Abs(d)<.000001f)return o>=lo&&o<=hi;
                float a=(lo-o)/d,b=(hi-o)/d;
                if(a>b){float k=a;a=b;b=k;} near=Math.Max(near,a);far=Math.Min(far,b);return near<=far;
            }
            public float Cast(V o,V d){float best=Radius;Visit(0,o,d,ref best);return best;}
            void Visit(int j,V o,V d,ref float best)
            {
                Box b=nodes[j];float n=HitEpsilon,f=best;
                if(!Slab(b.lo.x,b.hi.x,o.x,d.x,ref n,ref f)||!Slab(b.lo.y,b.hi.y,o.y,d.y,ref n,ref f)||!Slab(b.lo.z,b.hi.z,o.z,d.z,ref n,ref f))return;
                if(b.count==0){Visit(b.left,o,d,ref best);Visit(b.right,o,d,ref best);return;}
                for(int i=b.start;i<b.start+b.count;i++){
                    Tri t=tris[ids[i]];var p=V.Cross(d,t.e2);float det=V.Dot(t.e1,p);if(Math.Abs(det)<.0000001f)continue;
                    float inv=1f/det;var v=o-t.a;float u=V.Dot(v,p)*inv;if(u<0||u>1)continue;
                    var q=V.Cross(v,t.e1);float w=V.Dot(d,q)*inv;if(w<0||u+w>1)continue;
                    float ray=V.Dot(t.e2,q)*inv;if(ray>HitEpsilon&&ray<best)best=ray;
                }
            }
        }

        /// <summary>То же, но посчитанное однажды лежит в Library: одинаковая сетка второй раз не считается.</summary>
        internal static byte[] Remembered(float[] xyz, float[] nrm, int[] ii)
        {
            const string folder = "Library/KotdAmbient/";
            var raw = new byte[(xyz.Length + nrm.Length + ii.Length) * 4 + 8];
            Buffer.BlockCopy(xyz, 0, raw, 0, xyz.Length * 4); Buffer.BlockCopy(nrm, 0, raw, xyz.Length * 4, nrm.Length * 4); Buffer.BlockCopy(ii, 0, raw, (xyz.Length + nrm.Length) * 4, ii.Length * 4);
            raw[raw.Length - 1] = Samples; raw[raw.Length - 2] = (byte)(Radius * 20f);
            string key; using (var md5 = System.Security.Cryptography.MD5.Create()) key = BitConverter.ToString(md5.ComputeHash(raw)).Replace("-", "");
            string file = folder + key + ".bytes";
            if (System.IO.File.Exists(file)) { var old = System.IO.File.ReadAllBytes(file); if (old.Length == xyz.Length / 3) return old; }
            var fresh = Compute(xyz, nrm, ii);
            System.IO.Directory.CreateDirectory(folder); System.IO.File.WriteAllBytes(file, fresh);
            return fresh;
        }

        // Dimensionless amount blocked in [0,1]. The shader scales this only on indirect ambient light.
        internal static byte[] Compute(float[] xyz,float[] nrm,int[] ii)
        {
            if(xyz==null||nrm==null||ii==null||xyz.Length%3!=0||nrm.Length!=xyz.Length||ii.Length%3!=0)throw new ArgumentException("Invalid mesh data");
            int nv=xyz.Length/3;var values=new byte[nv];if(ii.Length==0)return values;
            var tris=new Tri[ii.Length/3];var longEdge=new float[nv];
            for(int i=0;i<tris.Length;i++){
                int ia=ii[3*i],ib=ii[3*i+1],ic=ii[3*i+2];var a=V.From(xyz,ia);var b=V.From(xyz,ib);var c=V.From(xyz,ic);
                tris[i]=new Tri{a=a,e1=b-a,e2=c-a,lo=V.Min(a,V.Min(b,c)),hi=V.Max(a,V.Max(b,c)),c=(a+b+c)*(1f/3f)};
                float ab=(a-b).Norm(),bc=(b-c).Norm(),ca=(c-a).Norm();
                longEdge[ia]=Math.Max(longEdge[ia],Math.Max(ab,ca));longEdge[ib]=Math.Max(longEdge[ib],Math.Max(ab,bc));longEdge[ic]=Math.Max(longEdge[ic],Math.Max(bc,ca));
            }
            var accel=new Tree(tris);var dirs=new V[Samples];
            // Deterministic cosine-weighted equal-area disk mapped to hemisphere.
            for(int k=0;k<Samples;k++){double s=(k+.5)/Samples,r=Math.Sqrt(s),a=k*2.399963229728653;dirs[k]=new V((float)(r*Math.Cos(a)),(float)(r*Math.Sin(a)),(float)Math.Sqrt(1-s));}
            for(int i=0;i<nv;i++){
                V N=V.From(nrm,i);if(N.Norm()<.01f)continue;N=N.Unit();
                var T=V.Cross(Math.Abs(N.y)<.90f?new V(0,1,0):new V(1,0,0),N).Unit();var B=V.Cross(N,T);
                var origin=V.From(xyz,i)+N*Offset;float blocked=0;
                for(int k=0;k<Samples;k++){var d=dirs[k];float hit=accel.Cast(origin,T*d.x+B*d.y+N*d.z);
                    float close=1f-hit/Radius;blocked+=close*close;}
                // Very large low-poly walls must not smear vertex contact shadows across entire faces.
                float u=Math.Max(0f,Math.Min(1f,(longEdge[i]-1.25f)/2.25f));
                float guard=1f-u*u*(3f-2f*u);
                values[i]=(byte)Math.Min(255,Math.Max(0,(int)Math.Round(255f*blocked*guard/Samples)));
            }
            return values;
        }
    }
}
