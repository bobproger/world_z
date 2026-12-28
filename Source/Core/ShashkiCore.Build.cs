using Flax.Build;
using Flax.Build.NativeCpp;

/// <summary>Логика игры без обращений к движку. Те же файлы компилирует Tests/Core.Tests.</summary>
public class ShashkiCore : GameModule
{
    /// <inheritdoc />
    public override void Init()
    {
        base.Init();
        BuildNativeCode = false;
    }

    /// <inheritdoc />
    public override void Setup(BuildOptions options)
    {
        base.Setup(options);
        options.ScriptingAPI.IgnoreMissingDocumentationWarnings = true;
        options.ScriptingAPI.IgnoreSpecificWarnings.Add("1573"); // в комментариях описаны только неочевидные параметры
    }
}
