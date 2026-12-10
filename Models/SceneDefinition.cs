using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;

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

/// <summary>节目在 PGM/PVW 预览和正式输出中的画面比例。</summary>
public enum SceneAspectRatio
{
    Ratio16x9 = 0,
    Ratio4x3 = 1,
    Ratio9x16 = 2,
    Ratio1x1 = 3,
    FollowSource = 4
}

public static class SceneAspectRatioInfo
{
    public static string GetLabel(SceneAspectRatio ratio) => ratio switch
    {
        SceneAspectRatio.Ratio4x3 => "4:3",
        SceneAspectRatio.Ratio9x16 => "9:16",
        SceneAspectRatio.Ratio1x1 => "1:1",
        SceneAspectRatio.FollowSource => "按素材",
        _ => "16:9"
    };
}

public sealed record SceneDefinition(
    string Id,
    string Name,
    string Shortcut,
    SceneSourceKind SourceKind,
    string Source,
    string Description) : INotifyPropertyChanged
{
    private static readonly string[] AudioExtensions = [".mp3", ".wav", ".aac", ".m4a", ".wma", ".flac"];
    private double _volume = 1.0;
    private ImageSource? _thumbnail;
    private MediaBrush? _cardBackground;
    private bool _isOnAir;
    private bool _isMissing;
    private string _missingReason = string.Empty;

    public double Volume
    {
        get => _volume;
        set
        {
            if (Math.Abs(_volume - value) < 0.0001) return;
            _volume = value;
            OnPropertyChanged();
        }
    }

    /// <summary>节目条缩略图，仅用于界面显示，不写入配置文件。</summary>
    [JsonIgnore]
    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        set
        {
            _thumbnail = value;
            OnPropertyChanged();
        }
    }

    /// <summary>节目条背景色，仅用于主控台区分节目，不写入 Profile。</summary>
    [JsonIgnore]
    public MediaBrush? CardBackground
    {
        get => _cardBackground;
        set
        {
            if (ReferenceEquals(_cardBackground, value)) return;
            _cardBackground = value;
            OnPropertyChanged();
        }
    }

    /// <summary>节目当前是否在 PGM 或正在推入，仅用于界面显示。</summary>
    [JsonIgnore]
    public bool IsOnAir
    {
        get => _isOnAir;
        set
        {
            if (_isOnAir == value) return;
            _isOnAir = value;
            OnPropertyChanged();
        }
    }

    /// <summary>节目引用的文件或窗口当前是否不可用；仅用于界面提示，不写入 Profile。</summary>
    [JsonIgnore]
    public bool IsMissing
    {
        get => _isMissing;
        set
        {
            if (_isMissing == value) return;
            _isMissing = value;
            OnPropertyChanged();
        }
    }

    /// <summary>不可用原因，例如“文件不存在”或“未找到窗口”。</summary>
    [JsonIgnore]
    public string MissingReason
    {
        get => _missingReason;
        set
        {
            if (string.Equals(_missingReason, value, StringComparison.Ordinal)) return;
            _missingReason = value;
            OnPropertyChanged();
        }
    }

    /// <summary>节目条类型图标，使用简单矢量字符，避免依赖图片资源。</summary>
    [JsonIgnore]
    public string TypeGlyph => SourceKind switch
    {
        SceneSourceKind.LocalMedia => IsAudioScene ? "♪" : "▶",
        SceneSourceKind.Image => "▣",
        SceneSourceKind.Text => "T",
        SceneSourceKind.Url => "◈",
        SceneSourceKind.ExternalWindow => "▤",
        SceneSourceKind.Application => "▦",
        _ => "·"
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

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

    /// <summary>节目画面比例；旧 Profile 没有该字段时按 16:9 处理。</summary>
    public SceneAspectRatio AspectRatio { get; init; } = SceneAspectRatio.Ratio16x9;

    public bool IsAudioScene =>
        SourceKind == SceneSourceKind.LocalMedia &&
        AudioExtensions.Contains(Path.GetExtension(Source).ToLowerInvariant());

    public bool IsVideoScene => SourceKind == SceneSourceKind.LocalMedia && !IsAudioScene;

    public bool IsMediaScene => SourceKind == SceneSourceKind.LocalMedia;

    public bool CanAutoAdvance => IsAudioScene || IsVideoScene;

    public string IdLabel => $"#{Id}";
}
