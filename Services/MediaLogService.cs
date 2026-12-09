using System.IO;
using System.Text;

namespace SceneDirector.Services;

/// <summary>把音频输出、播放器状态和 LibVLC 错误写入本机 media.log，不上传网络。</summary>
public static class MediaLogService
{
    private static readonly object Gate = new();
    private static readonly string LogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SceneDirector");
    private static readonly string LogPath = Path.Combine(LogDirectory, "media.log");

    public static string FilePath => LogPath;

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(LogDirectory);
                var info = new FileInfo(LogPath);
                if (info.Exists && info.Length > 2 * 1024 * 1024)
                {
                    var oldPath = Path.Combine(LogDirectory, "media.old.log");
                    File.Delete(oldPath);
                    File.Move(LogPath, oldPath);
                }
                var line = $"{DateTime.Now:yyyy-MM-ddTHH:mm:ss.fff}{Environment.NewLine}{message}{Environment.NewLine}";
                File.AppendAllText(LogPath, line, Encoding.UTF8);
            }
        }
        catch
        {
            // 日志失败不能影响播放。
        }
    }
}
