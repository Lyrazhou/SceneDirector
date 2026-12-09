using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using SceneDirector.Models;

namespace SceneDirector.Services;

public sealed class SceneStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _filePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SceneDirector", "scenes.json");
    private readonly string _settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SceneDirector", "settings.json");

    public AppSettings LoadSettings()
    {
        try
        {
            if (File.Exists(_settingsPath))
                return NormalizeSettings(JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsPath), Options));
        }
        catch (JsonException) { }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return new AppSettings();
    }

    public void SaveSettings(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        File.WriteAllText(_settingsPath, JsonSerializer.Serialize(NormalizeSettings(settings), Options));
    }

    public IReadOnlyList<SceneDefinition> LoadOrCreate(IReadOnlyList<SceneDefinition> defaults)
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var scenes = JsonSerializer.Deserialize<List<SceneDefinition>>(File.ReadAllText(_filePath), Options);
                // 用户主动“清除所有”后保存的是空数组，重新启动时应保持空白方案，而不是回退到内置默认场景。
                if (scenes is not null) return NormalizeScenes(scenes);
            }
        }
        catch (JsonException)
        {
            // 配置损坏时回退到内置默认场景，避免阻止程序启动。
        }

        Save(defaults);
        return defaults.ToList();
    }

    public void Save(IEnumerable<SceneDefinition> scenes)
    {
        var directory = Path.GetDirectoryName(_filePath)!;
        Directory.CreateDirectory(directory);
        File.WriteAllText(_filePath, JsonSerializer.Serialize(scenes, Options));
    }

    public void ExportProfile(string filePath, string name, IEnumerable<SceneDefinition> scenes, string safeBackground = "")
    {
        var settings = new AppSettings
        {
            SafeBackgroundPath = safeBackground ?? string.Empty
        };
        ExportProfile(filePath, name, scenes, settings);
    }

    public void ExportProfile(string filePath, string name, IEnumerable<SceneDefinition> scenes, AppSettings settings)
    {
        var normalizedSettings = NormalizeSettings(settings);
        var profile = new SceneProfile(
            string.IsNullOrWhiteSpace(name) ? "未命名配置" : name,
            Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown",
            DateTime.Now,
            "主屏模式",
            normalizedSettings.SafeBackgroundPath,
            NormalizeScenes(scenes))
        {
            Settings = normalizedSettings
        };
        File.WriteAllText(filePath, JsonSerializer.Serialize(profile, Options));
    }

    public IReadOnlyList<SceneDefinition> ImportProfile(string filePath)
    {
        var profile = ImportProfileDocument(filePath);
        if (profile.Scenes is not { Count: > 0 }) throw new InvalidDataException("Profile 中没有场景。");
        return profile.Scenes;
    }

    public SceneProfile ImportProfileDocument(string filePath)
    {
        var profile = JsonSerializer.Deserialize<SceneProfile>(File.ReadAllText(filePath), Options)
            ?? throw new InvalidDataException("Profile 文件为空或格式不正确。");

        var settings = NormalizeSettings(profile.Settings);
        var legacySafeBackground = profile.SafeBackground ?? string.Empty;
        if (string.IsNullOrWhiteSpace(settings.SafeBackgroundPath) && !string.IsNullOrWhiteSpace(legacySafeBackground))
            settings.SafeBackgroundPath = legacySafeBackground;

        var scenes = NormalizeScenes(profile.Scenes);
        return profile with
        {
            Name = string.IsNullOrWhiteSpace(profile.Name) ? "未命名配置" : profile.Name,
            ProductVersion = string.IsNullOrWhiteSpace(profile.ProductVersion) ? "unknown" : profile.ProductVersion,
            SavedAt = profile.SavedAt == default ? DateTime.Now : profile.SavedAt,
            DisplayMode = string.IsNullOrWhiteSpace(profile.DisplayMode) ? "主屏模式" : profile.DisplayMode,
            SafeBackground = legacySafeBackground,
            Scenes = scenes,
            Settings = settings
        };
    }

    private static AppSettings NormalizeSettings(AppSettings? settings)
    {
        settings ??= new AppSettings();
        var transitionSeconds = settings.SafeBackgroundTransitionSeconds;
        if (double.IsNaN(transitionSeconds) || double.IsInfinity(transitionSeconds))
            transitionSeconds = 1.0;
        else
            transitionSeconds = Math.Clamp(transitionSeconds, 0, 30);

        var spotlightRadius = double.IsFinite(settings.SpotlightRadius) ? Math.Clamp(settings.SpotlightRadius, 40, 800) : 160;
        var spotlightDim = double.IsFinite(settings.SpotlightDimOpacity) ? Math.Clamp(settings.SpotlightDimOpacity, 0.15, 0.95) : 0.75;
        var markerThickness = double.IsFinite(settings.MarkerThickness) ? Math.Clamp(settings.MarkerThickness, 1, 30) : 6;
        var markerTemporarySeconds = double.IsFinite(settings.MarkerTemporarySeconds)
            ? Math.Clamp(settings.MarkerTemporarySeconds, 0, 30)
            : 3;
        var titleSeconds = double.IsFinite(settings.SceneTitleSeconds) ? Math.Clamp(settings.SceneTitleSeconds, 1, 30) : 5;

        return new AppSettings
        {
            SafeBackgroundPath = settings.SafeBackgroundPath ?? string.Empty,
            SafeBackgroundTransitionSeconds = transitionSeconds,
            BlackoutShortcut = string.IsNullOrWhiteSpace(settings.BlackoutShortcut) ? "Ctrl + Shift + B" : settings.BlackoutShortcut,
            ReturnToDirectorShortcut = string.IsNullOrWhiteSpace(settings.ReturnToDirectorShortcut) ? "Ctrl + `" : settings.ReturnToDirectorShortcut,
            ToolboxShortcut = string.IsNullOrWhiteSpace(settings.ToolboxShortcut) ? "Ctrl + Shift + T" : settings.ToolboxShortcut,
            SpotlightShortcut = string.IsNullOrWhiteSpace(settings.SpotlightShortcut) ? "Ctrl + Shift + L" : settings.SpotlightShortcut,
            MarkerShortcut = string.IsNullOrWhiteSpace(settings.MarkerShortcut) ? "Ctrl + Shift + M" : settings.MarkerShortcut,
            MarkerClearShortcut = string.IsNullOrWhiteSpace(settings.MarkerClearShortcut) ? "Ctrl + Shift + C" : settings.MarkerClearShortcut,
            CaptureScreenShortcut = string.IsNullOrWhiteSpace(settings.CaptureScreenShortcut) ? "Ctrl + Shift + S" : settings.CaptureScreenShortcut,
            PushPreviewShortcut = string.IsNullOrWhiteSpace(settings.PushPreviewShortcut) ? "Ctrl + Enter" : settings.PushPreviewShortcut,
            ShowSceneTitle = settings.ShowSceneTitle,
            SceneTitleSeconds = titleSeconds,
            PresentationMonitorDeviceName = settings.PresentationMonitorDeviceName ?? string.Empty,
            SpotlightRadius = spotlightRadius,
            SpotlightDimOpacity = spotlightDim,
            MarkerColor = NormalizeColor(settings.MarkerColor),
            MarkerThickness = markerThickness,
            MarkerTemporarySeconds = markerTemporarySeconds,
            ScreenshotFolder = settings.ScreenshotFolder ?? string.Empty,
            AudioOutputModule = string.IsNullOrWhiteSpace(settings.AudioOutputModule) ? "auto" : settings.AudioOutputModule,
            AudioOutputDevice = settings.AudioOutputDevice ?? string.Empty,
            AudioOutputDeviceName = string.IsNullOrWhiteSpace(settings.AudioOutputDeviceName)
                ? "系统默认"
                : settings.AudioOutputDeviceName
        };
    }

    private static string NormalizeColor(string? color)
    {
        if (string.IsNullOrWhiteSpace(color)) return "#FFFF4500";
        var trimmed = color.Trim();
        return Regex.IsMatch(trimmed, "^#(?:[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$")
            ? trimmed.ToUpperInvariant()
            : "#FFFF4500";
    }

    private static List<SceneDefinition> NormalizeScenes(IEnumerable<SceneDefinition>? scenes)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return scenes?.Where(scene => scene is not null)
            .Select(scene =>
            {
                var id = scene.Id;
                if (string.IsNullOrWhiteSpace(id) || !ids.Add(id))
                {
                    do id = Guid.NewGuid().ToString("N"); while (!ids.Add(id));
                }

                return scene with
                {
                    Id = id,
                    Name = scene.Name ?? string.Empty,
                    Shortcut = scene.Shortcut ?? string.Empty,
                    Source = scene.Source ?? string.Empty,
                    Description = scene.Description ?? string.Empty,
                    Volume = double.IsFinite(scene.Volume) ? Math.Clamp(scene.Volume, 0, 1) : 1.0,
                    ExternalWindowProcessName = scene.ExternalWindowProcessName ?? string.Empty,
                    NextSceneId = scene.NextSceneId ?? string.Empty,
                    TextColor = NormalizeColor(scene.TextColor),
                    TextFontSize = double.IsFinite(scene.TextFontSize) ? Math.Clamp(scene.TextFontSize, 10, 200) : 36,
                    AspectRatio = Enum.IsDefined(typeof(SceneAspectRatio), scene.AspectRatio)
                        ? scene.AspectRatio
                        : SceneAspectRatio.Ratio16x9
                };
            })
            .ToList() ?? new List<SceneDefinition>();
    }
}
