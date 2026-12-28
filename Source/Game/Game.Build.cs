using Flax.Build;
using Flax.Build.NativeCpp;

/// <summary>Игра: мосты между логикой ShashkiCore и Flax Engine.</summary>
public class Game : GameModule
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
        options.PublicDependencies.Add(nameof(ShashkiCore));
        options.ScriptingAPI.IgnoreMissingDocumentationWarnings = true;
        options.ScriptingAPI.IgnoreSpecificWarnings.Add("1573"); // в комментариях описаны только неочевидные параметры
    }
}
