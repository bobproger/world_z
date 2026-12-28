using Flax.Build;

/// <summary>Сборка для редактора: игра и инструменты импорта контента.</summary>
public class GameEditorTarget : GameProjectEditorTarget
{
    /// <inheritdoc />
    public override void Init()
    {
        base.Init();
        Modules.Add(nameof(ShashkiCore));
        Modules.Add(nameof(Game));
        Modules.Add(nameof(GameEditor));
    }
}
