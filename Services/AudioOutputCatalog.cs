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

    public static bool Apply(MediaPlayer player, AppSettings settings, string owner)
    {
        var module = string.IsNullOrWhiteSpace(settings.AudioOutputModule) ? "auto" : settings.AudioOutputModule;
        var applied = true;
        try
        {
            if (!string.Equals(module, "auto", StringComparison.OrdinalIgnoreCase))
            {
                applied = player.SetAudioOutput(module);
                MediaLogService.Write($"音频输出设置：{owner} module={module} result={applied}");
            }
            if (!string.IsNullOrWhiteSpace(settings.AudioOutputDevice))
            {
                player.SetOutputDevice(settings.AudioOutputDevice,
                    string.Equals(module, "auto", StringComparison.OrdinalIgnoreCase) ? null : module);
                MediaLogService.Write($"音频设备设置：{owner} module={module} device={settings.AudioOutputDevice}");
            }
        }
        catch (Exception ex)
        {
            applied = false;
            MediaLogService.Write($"音频输出设置异常：{owner} module={module} device={settings.AudioOutputDevice}，" +
                                  $"{ex.GetType().Name}: {ex.Message}");
        }

        try
        {
            MediaLogService.Write($"播放器状态：{owner} volume={player.Volume} mute={player.Mute} " +
                                  $"state={player.State} outputDevice={player.OutputDevice ?? "(null)"}");
        }
        catch (Exception ex)
        {
            MediaLogService.Write($"播放器状态读取失败：{owner} {ex.GetType().Name}: {ex.Message}");
        }
        return applied;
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
