namespace SceneDirector.Models;

public sealed record SceneProfile(
    string Name,
    string ProductVersion,
    DateTime SavedAt,
    string DisplayMode,
    string SafeBackground,
    IReadOnlyList<SceneDefinition> Scenes)
{
    // 保留旧字段与 positional 构造函数，同时让新 Profile 携带完整应用设置。
    public AppSettings Settings { get; init; } = new();
}
