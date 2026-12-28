using Flax.Build;
using Flax.Build.NativeCpp;

/// <summary>Инструменты редактора: импорт ассетов, сборка сцен, настройки проекта.</summary>
public class GameEditor : GameEditorModule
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
        options.PublicDependencies.Add(nameof(Game));
        options.ScriptingAPI.IgnoreMissingDocumentationWarnings = true;
        options.ScriptingAPI.IgnoreSpecificWarnings.Add("1573"); // в комментариях описаны только неочевидные параметры
    }
}
