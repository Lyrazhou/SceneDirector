namespace SceneDirector.Models;

public enum SceneSourceKind
{
    Placeholder,
    LocalMedia,
    Url,
    ExternalWindow,
    Application
}

public sealed record SceneDefinition(
    string Id,
    string Name,
    string Shortcut,
    SceneSourceKind SourceKind,
    string Source,
    string Description);
