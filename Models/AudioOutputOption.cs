namespace SceneDirector.Models;

/// <summary>音频输出模块或具体设备。Module 为 auto 时表示使用 LibVLC 默认输出。</summary>
public sealed record AudioOutputOption(string Module, string DeviceId, string DisplayName)
{
    public bool IsAuto => string.Equals(Module, "auto", StringComparison.OrdinalIgnoreCase) &&
                          string.IsNullOrWhiteSpace(DeviceId);
}
