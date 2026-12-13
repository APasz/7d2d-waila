using System;
using System.Collections.ObjectModel;

namespace Platform;

public static class PlatformManager
{
    public static PlatformBackend NativePlatform { get; } = new PlatformBackend();
}

public sealed class PlatformBackend
{
    public PlayerInputManager Input { get; } = new PlayerInputManager();
}

public sealed class PlayerInputManager
{
    public ReadOnlyCollection<PlayerActionsBase> ActionSets { get; } = Array.AsReadOnly(new[]
    {
        new PlayerActionsBase(), new PlayerActionsBase { Enabled = false }
    });
}
