using System.IO;
using SceneDirector.Models;

namespace SceneDirector.Services;

public readonly record struct SceneAvailability(bool IsMissing, string Reason);

/// <summary>在载入/编辑节目后检查本地文件和外部窗口是否存在，不写入 Profile。</summary>
public static class SceneAvailabilityService
{
    public static SceneAvailability Evaluate(SceneDefinition scene, ExternalWindowService externalWindows,
        IReadOnlyList<VisibleWindowInfo>? visibleWindows = null)
    {
        try
        {
            switch (scene.SourceKind)
            {
                case SceneSourceKind.LocalMedia:
                case SceneSourceKind.Image:
                {
                    if (string.IsNullOrWhiteSpace(scene.Source))
                        return new SceneAvailability(true, "未设置文件路径");
                    var path = Path.GetFullPath(scene.Source);
                    return File.Exists(path)
                        ? new SceneAvailability(false, string.Empty)
                        : new SceneAvailability(true, $"文件不存在：{path}");
                }
                case SceneSourceKind.ExternalWindow:
                {
                    if (string.IsNullOrWhiteSpace(scene.Source))
                        return new SceneAvailability(true, "未设置窗口标题");
                    return externalWindows.Exists(scene.Source, scene.ExternalWindowProcessName, visibleWindows)
                        ? new SceneAvailability(false, string.Empty)
                        : new SceneAvailability(true,
                            $"未找到窗口：{scene.Source}" +
                            (string.IsNullOrWhiteSpace(scene.ExternalWindowProcessName)
                                ? string.Empty
                                : $"（进程 {scene.ExternalWindowProcessName}）"));
                }
                case SceneSourceKind.Application:
                {
                    if (string.IsNullOrWhiteSpace(scene.Source))
                        return new SceneAvailability(true, "未设置应用窗口");
                    return externalWindows.Exists(scene.Source, scene.ExternalWindowProcessName, visibleWindows)
                        ? new SceneAvailability(false, string.Empty)
                        : new SceneAvailability(true, $"未找到应用窗口：{scene.Source}");
                }
                default:
                    return new SceneAvailability(false, string.Empty);
            }
        }
        catch (Exception ex)
        {
            return new SceneAvailability(true, $"无法检查节目：{ex.Message}");
        }
    }
}
