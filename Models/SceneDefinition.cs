namespace SceneDirector.Models;

public enum SceneSourceKind
{
    Placeholder,
    LocalMedia,
    Url,
    ExternalWindow,
    Application,
    Image,
    Text
}

public sealed record SceneDefinition(
    string Id,
    string Name,
    string Shortcut,
    SceneSourceKind SourceKind,
    string Source,
    string Description)
{
    public double Volume { get; init; } = 1.0;
    public bool ContinueAudioOnSceneSwitch { get; init; }
}
