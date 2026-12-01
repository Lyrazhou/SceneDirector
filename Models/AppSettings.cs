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
    public string CaptureScreenShortcut { get; set; } = "Ctrl + Shift + S";
    public string PresentationMonitorDeviceName { get; set; } = string.Empty;
}
