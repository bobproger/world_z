class CityProbeMain { static int Main(string[] args) => Kotd.DryRun.CityLivingProbe.Run(); }
namespace UnityEditor { public static class MeshUtility { public static void SetMeshCompression(UnityEngine.Mesh m, ModelImporterMeshCompression c) {} } }
namespace UnityEditor { sealed class ProbeImports : AssetPostprocessor { void OnPreprocessModel(){ var m=(ModelImporter)assetImporter; m.preserveHierarchy=true; m.isReadable=true; } } }
