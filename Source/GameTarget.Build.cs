using Flax.Build;

/// <summary>Сборка игры для устройств.</summary>
public class GameTarget : GameProjectTarget
{
    /// <inheritdoc />
    public override void Init()
    {
        base.Init();
        Modules.Add(nameof(ShashkiCore));
        Modules.Add(nameof(Game));
    }
}
