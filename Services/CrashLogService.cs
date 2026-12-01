using System.IO;
using System.Text;

namespace SceneDirector.Services;

public static class CrashLogService
{
    private static readonly object Sync = new();

    public static string LogDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SceneDirector", "crash-logs");

    public static string Write(Exception exception, string source)
    {
        lock (Sync)
        {
            Directory.CreateDirectory(LogDirectory);
            var path = Path.Combine(LogDirectory, $"crash-{DateTime.Now:yyyyMMdd-HHmmss-fff}.log");
            var builder = new StringBuilder();
            builder.AppendLine("SceneDirector crash report");
            builder.AppendLine($"Time: {DateTimeOffset.Now:O}");
            builder.AppendLine($"Source: {source}");
            builder.AppendLine($"OS: {Environment.OSVersion}");
            builder.AppendLine($"Runtime: {Environment.Version}");
            builder.AppendLine();
            builder.AppendLine(exception.ToString());
            File.WriteAllText(path, builder.ToString(), Encoding.UTF8);
            return path;
        }
    }
}
