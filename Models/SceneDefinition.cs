using System.IO;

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
    private static readonly string[] AudioExtensions = [".mp3", ".wav", ".aac", ".m4a", ".wma", ".flac"];

    public double Volume { get; set; } = 1.0;
    public bool ContinueAudioOnSceneSwitch { get; init; }
    public bool ContinueVideoOnSceneSwitch { get; init; }
    public bool VideoAudioToBus { get; init; } = true;
    public string ExternalWindowProcessName { get; init; } = string.Empty;

    /// <summary>播放完成后是否自动推入下一场景。</summary>
    public bool AutoAdvance { get; init; }

    /// <summary>下一场景的节目 ID。</summary>
    public string NextSceneId { get; init; } = string.Empty;

    /// <summary>文字场景是否叠加在当前画面上；关闭时为独占全屏输出。</summary>
    public bool TextOverlay { get; init; }

    /// <summary>文字场景是否按 Markdown 渲染。</summary>
    public bool TextMarkdown { get; init; }

    /// <summary>文字颜色，使用 #RRGGBB 或 #AARRGGBB。</summary>
    public string TextColor { get; init; } = "#FFFFFFFF";

    /// <summary>文字基础字号。</summary>
    public double TextFontSize { get; init; } = 36;

    public bool IsAudioScene =>
        SourceKind == SceneSourceKind.LocalMedia &&
        AudioExtensions.Contains(Path.GetExtension(Source).ToLowerInvariant());

    public bool IsVideoScene => SourceKind == SceneSourceKind.LocalMedia && !IsAudioScene;

    public bool IsMediaScene => SourceKind == SceneSourceKind.LocalMedia;

    public bool CanAutoAdvance => IsAudioScene || IsVideoScene;

    public string IdLabel => $"#{Id}";
}
