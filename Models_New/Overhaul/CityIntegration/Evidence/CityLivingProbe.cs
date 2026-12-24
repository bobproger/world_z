using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Kotd.EditorTools;
using UnityEngine;
using UnityEditor;

namespace Kotd.DryRun
{
    static class CityLivingProbe
    {
        static Vector3 Game(JsonElement a) { var n = a.EnumerateArray().Select(v=>v.GetSingle()).ToArray(); return new Vector3(n[0],n[2],n[1]); }
        public static int Run()
        {
            var report = new Report("CityLiving import probe");
            var baker = MeshBaker.Create(report);
            if (baker == null) throw new Exception(string.Join(" | ", report.Failures));
            var calib = AssetDatabase.LoadAssetAtPath<GameObject>(Paths.Calibration);
            Vector3 At(string name)=>calib.GetComponentsInChildren<Transform>(true).Single(t=>t.name==name).position;
            var o=At("VH_ORIGIN_0_0_0"); var axes=Matrix4x4.identity;
            axes.SetColumn(0,(At("VH_EAST_100")-o)/100f);
            axes.SetColumn(1,(At("VH_ELEVATION_100")-o)/100f);
            axes.SetColumn(2,(At("VH_NORTH_100")-o)/100f);
            var inverse=axes.inverse;
            using var doc=JsonDocument.Parse(File.ReadAllText("../../CityLiving/CityLivingManifest.json"));
            int files = 0, pivots=0, anchors=0, triangles=0;
            float maxError=0f;
            foreach (var m in doc.RootElement.GetProperty("models").EnumerateObject())
            {
                var mdl=m.Value;
                foreach(var file in mdl.GetProperty("files").EnumerateArray())
                {
                    string path=Paths.Realms+file.GetProperty("file").GetString();
                    var nodes = baker.Read(path);
                    if (!nodes.Any(n=>n.Name=="Body")) throw new Exception(path + ": no Body");
                    int actual=nodes.Sum(n=>Enumerable.Range(0,n.Mesh.subMeshCount).Sum(s=>n.Mesh.GetTriangles(s).Length/3));
                    if(actual!=file.GetProperty("triangles").GetInt32()) throw new Exception(path+" triangle discrepancy "+actual);
                    triangles+=actual;
                    foreach(var p in mdl.GetProperty("pivots_blender_xyz").EnumerateObject())
                    {
                        var node=nodes.Single(x=>x.Name==p.Name);
                        float delta=(node.Origin-Game(p.Value)).magnitude;
                        maxError=Math.Max(delta,maxError);
                        if(delta>.002f) throw new Exception($"{path}/{p.Name} got {node.Origin}, expected {Game(p.Value)}");
                        pivots++;
                    }
                    var root=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    foreach(var a in mdl.GetProperty("anchors_blender_xyz").EnumerateObject())
                    {
                        var tf=root.GetComponentsInChildren<Transform>(true).Single(x=>x.name==a.Name);
                        float delta=(inverse.MultiplyPoint3x4(tf.position)-Game(a.Value)).magnitude;
                        maxError=Math.Max(delta,maxError);
                        if(delta>.002f) throw new Exception($"{path}/{a.Name} (anchor) got {tf.position}, expected {Game(a.Value)}");
                        anchors++;
                    }
                    files++; Console.WriteLine($"PASS {Path.GetFileName(path)} triangles={actual}");
                }
            }
            if (files != 45 || pivots != 18) throw new Exception("Missing files/pivots: "+files+"/"+pivots);
            if(report.Failures.Count>0) throw new Exception(string.Join(" | ",report.Failures));
            Console.WriteLine($"PASS: {files} FBX, {triangles} triangles across all LODs, {pivots} pivots, {anchors} anchors, max calibrated position error={maxError:0.000000}m.");
            return 0;
        }
    }
}
