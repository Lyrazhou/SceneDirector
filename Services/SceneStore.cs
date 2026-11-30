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

    public void ExportProfile(string filePath, string name, IEnumerable<SceneDefinition> scenes)
    {
        var profile = new SceneProfile(
            name,
            Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown",
            DateTime.Now,
            "主屏模式",
            "未设置",
            scenes.ToList());
        File.WriteAllText(filePath, JsonSerializer.Serialize(profile, Options));
    }

    public IReadOnlyList<SceneDefinition> ImportProfile(string filePath)
    {
        var profile = JsonSerializer.Deserialize<SceneProfile>(File.ReadAllText(filePath), Options)
            ?? throw new InvalidDataException("Profile 文件为空或格式不正确。");
        if (profile.Scenes is not { Count: > 0 }) throw new InvalidDataException("Profile 中没有场景。");
        return profile.Scenes;
    }
}
