namespace SceneDirector.Models;

public sealed class AppSettings
{
    public string SafeBackgroundPath { get; set; } = string.Empty;
    public double SafeBackgroundTransitionSeconds { get; set; } = 1.0;
    public string BlackoutShortcut { get; set; } = "Ctrl + Shift + B";
    public string ReturnToDirectorShortcut { get; set; } = "Ctrl + `";
    public string ToolboxShortcut { get; set; } = "Ctrl + Shift + T";
    public string SpotlightShortcut { get; set; } = "Ctrl + Shift + L";
    public string MarkerShortcut { get; set; } = "Ctrl + Shift + M";
    public string MarkerClearShortcut { get; set; } = "Ctrl + Shift + C";
    public string CaptureScreenShortcut { get; set; } = "Ctrl + Shift + S";
    public string PushPreviewShortcut { get; set; } = "Ctrl + Enter";
    public string PresentationMonitorDeviceName { get; set; } = string.Empty;

    /// <summary>是否在场景切换时显示场景标题标签。</summary>
    public bool ShowSceneTitle { get; set; } = true;

    /// <summary>场景标题标签显示秒数。</summary>
    public double SceneTitleSeconds { get; set; } = 5;

    /// <summary>聚光灯亮区半径（像素）。</summary>
    public double SpotlightRadius { get; set; } = 160;

    /// <summary>聚光灯遮罩的不透明度，0.75 表示背景调暗到 25% 亮度。</summary>
    public double SpotlightDimOpacity { get; set; } = 0.75;

    /// <summary>记号笔颜色，使用 #RRGGBB 或 #AARRGGBB 格式。</summary>
    public string MarkerColor { get; set; } = "#FFFF4500";

    /// <summary>记号笔线条粗细（像素）。</summary>
    public double MarkerThickness { get; set; } = 6;

    /// <summary>左键临时标记自动消失前的停留秒数；0 表示不自动消失。</summary>
    public double MarkerTemporarySeconds { get; set; } = 3;

    /// <summary>截屏输出文件夹；为空时使用“图片\SceneDirector”。</summary>
    public string ScreenshotFolder { get; set; } = string.Empty;

    /// <summary>音频输出模块：auto / mmdevice / directsound / waveout。</summary>
    public string AudioOutputModule { get; set; } = "auto";

    /// <summary>音频输出设备标识；为空时使用该模块的默认设备。</summary>
    public string AudioOutputDevice { get; set; } = string.Empty;

    /// <summary>音频输出设备的可读名称，仅用于界面显示。</summary>
    public string AudioOutputDeviceName { get; set; } = "系统默认";
}
