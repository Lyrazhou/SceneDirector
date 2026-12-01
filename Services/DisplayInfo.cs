namespace SceneDirector.Services;

public sealed record DisplayInfo(
    string DeviceName,
    string DisplayName,
    int Left,
    int Top,
    int Width,
    int Height,
    bool IsPrimary)
{
    public override string ToString() => IsPrimary ? $"{DisplayName}（主屏）" : DisplayName;
}
