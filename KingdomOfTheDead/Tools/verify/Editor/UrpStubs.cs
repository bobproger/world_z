// Заглушки двух типов URP: пакета нет на nuget.org. Только для проверки компиляции вне редактора, в игру не входят.
namespace UnityEngine.Rendering.Universal
{
    public abstract class ScriptableRendererData : ScriptableObject { }
    public class UniversalRendererData : ScriptableRendererData { }
    public class PostProcessData : ScriptableObject { }
    public class UniversalRenderPipelineAsset : RenderPipelineAsset
    {
        public static UniversalRenderPipelineAsset Create(ScriptableRendererData rendererData = null) => CreateInstance<UniversalRenderPipelineAsset>();
        protected override RenderPipeline CreatePipeline() => null;
    }
}
