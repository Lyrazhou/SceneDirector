using System.IO;
using System.Reflection;
using System.Text.Json;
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
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsPath), Options) ?? new AppSettings();
        }
        catch (JsonException) { }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return new AppSettings();
    }

    public void SaveSettings(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        File.WriteAllText(_settingsPath, JsonSerializer.Serialize(settings, Options));
    }

    public IReadOnlyList<SceneDefinition> LoadOrCreate(IReadOnlyList<SceneDefinition> defaults)
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var scenes = JsonSerializer.Deserialize<List<SceneDefinition>>(File.ReadAllText(_filePath), Options);
                if (scenes is { Count: > 0 }) return scenes;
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
        var profile = new SceneProfile(
            name,
            Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown",
            DateTime.Now,
            "主屏模式",
            safeBackground,
            scenes.ToList());
        File.WriteAllText(filePath, JsonSerializer.Serialize(profile, Options));
    }

    public IReadOnlyList<SceneDefinition> ImportProfile(string filePath)
    {
        var profile = ImportProfileDocument(filePath);
        if (profile.Scenes is not { Count: > 0 }) throw new InvalidDataException("Profile 中没有场景。");
        return profile.Scenes;
    }

    public SceneProfile ImportProfileDocument(string filePath) =>
        JsonSerializer.Deserialize<SceneProfile>(File.ReadAllText(filePath), Options)
        ?? throw new InvalidDataException("Profile 文件为空或格式不正确。");
}
