namespace SceneDirector.Models;

public sealed record SceneProfile(
    string Name,
    string ProductVersion,
    DateTime SavedAt,
    string DisplayMode,
    string SafeBackground,
    IReadOnlyList<SceneDefinition> Scenes);
