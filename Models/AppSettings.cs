namespace SceneDirector.Models;

public sealed class AppSettings
{
    public string SafeBackgroundPath { get; set; } = string.Empty;
    public double SafeBackgroundTransitionSeconds { get; set; } = 1.0;
    public string BlackoutShortcut { get; set; } = "Ctrl + Shift + B";
    public string ReturnToDirectorShortcut { get; set; } = "Ctrl + `";
    public string PresentationMonitorDeviceName { get; set; } = string.Empty;
}
