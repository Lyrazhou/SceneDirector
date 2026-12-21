using LibVLCSharp.Shared;
using SceneDirector.Models;

namespace SceneDirector.Services;

/// <summary>枚举 LibVLC 音频输出模块/设备，并把用户设置应用到单个播放器。</summary>
public static class AudioOutputCatalog
{
    private static readonly (string Module, string Label)[] Modules =
    [
        ("mmdevice", "WASAPI"),
        ("directsound", "DirectSound"),
        ("waveout", "WaveOut")
    ];

    public static IReadOnlyList<AudioOutputOption> Build(LibVLC libVlc)
    {
        var options = new List<AudioOutputOption>
        {
            new("auto", string.Empty, "系统默认（自动选择）")
        };

        foreach (var (module, label) in Modules)
        {
            options.Add(new AudioOutputOption(module, string.Empty, $"{label} 默认设备"));
            try
            {
                var devices = libVlc.AudioOutputDevices(module);
                if (devices is null) continue;
                foreach (var device in devices)
                {
                    var id = device.DeviceIdentifier ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    var description = string.IsNullOrWhiteSpace(device.Description) ? id : device.Description;
                    options.Add(new AudioOutputOption(module, id, $"{label} · {description}"));
                }
            }
            catch (Exception ex)
            {
                MediaLogService.Write($"音频设备枚举失败：module={module}，{ex.GetType().Name}: {ex.Message}");
            }
        }

        return options
            .GroupBy(option => $"{option.Module}|{option.DeviceId}", StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
    }

    public static string Describe(AppSettings settings)
    {
        if (string.Equals(settings.AudioOutputModule, "auto", StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrWhiteSpace(settings.AudioOutputDevice))
            return "系统默认";
        if (!string.IsNullOrWhiteSpace(settings.AudioOutputDeviceName))
            return settings.AudioOutputDeviceName;
        var module = string.IsNullOrWhiteSpace(settings.AudioOutputModule) ? "auto" : settings.AudioOutputModule;
        return string.IsNullOrWhiteSpace(settings.AudioOutputDevice)
            ? $"{ModuleLabel(module)} 默认设备"
            : $"{ModuleLabel(module)} · {settings.AudioOutputDevice}";
    }

    /// <summary>
    /// 输出设备只配置到新素材上，不修改当前播放器或全局音频状态。
    /// LibVLC 3 的 SetOutputDevice 会立即切换输出；PVW、续播视频和测试音
    /// 同时调用它时，可能抢占或重置 PGM 音频设备。
    /// </summary>
    public static void ConfigureMedia(Media media, AppSettings settings, string owner)
    {
        var module = string.IsNullOrWhiteSpace(settings.AudioOutputModule) ? "auto" : settings.AudioOutputModule;
        if (!string.Equals(module, "auto", StringComparison.OrdinalIgnoreCase))
        {
            if (Modules.Any(item => string.Equals(item.Module, module, StringComparison.OrdinalIgnoreCase)))
            {
                media.AddOption($":aout={module}");
            }
            else
            {
                MediaLogService.Write($"忽略未知音频输出模块：{owner} module={module}");
            }
        }
        if (!string.IsNullOrWhiteSpace(settings.AudioOutputDevice))
            media.AddOption($":audio-device={settings.AudioOutputDevice}");
        MediaLogService.Write($"音频输出配置（仅本素材）：{owner} module={module} " +
                              $"device={(string.IsNullOrWhiteSpace(settings.AudioOutputDevice) ? "默认" : settings.AudioOutputDevice)}");
    }

    public static string ModuleLabel(string module) => module.ToLowerInvariant() switch
    {
        "mmdevice" => "WASAPI",
        "directsound" => "DirectSound",
        "waveout" => "WaveOut",
        "auto" => "系统默认",
        _ => module
    };
}
