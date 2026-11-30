using System.IO;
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
}
