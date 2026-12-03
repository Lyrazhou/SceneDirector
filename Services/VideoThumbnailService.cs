using System.IO;
using System.Security.Cryptography;
using System.Text;
using LibVLCSharp.Shared;

namespace SceneDirector.Services;

/// <summary>
/// 为视频节目生成并缓存静态缩略图，供 PVW/PGM 面板显示。
/// 缩略图只在节目被选中时生成一次，播放期间不重复解码。
/// </summary>
public sealed class VideoThumbnailService
{
    private readonly LibVLC _libVlc;
    private readonly string _cacheDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SceneDirector", "thumbnails");

    public VideoThumbnailService(LibVLC libVlc) => _libVlc = libVlc;

    public Task<string?> GetThumbnailAsync(string videoPath) => Task.Run(() => Capture(videoPath));

    public Task<TimeSpan?> GetDurationAsync(string mediaPath) => Task.Run(() => ParseDuration(mediaPath));

    private TimeSpan? ParseDuration(string mediaPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(mediaPath) || !File.Exists(mediaPath)) return null;
            using var media = new Media(_libVlc, mediaPath, FromType.FromPath);
            media.Parse(MediaParseOptions.ParseLocal, 3000).GetAwaiter().GetResult();
            return media.Duration > 0 ? TimeSpan.FromMilliseconds(media.Duration) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private string? Capture(string videoPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return null;
            Directory.CreateDirectory(_cacheDirectory);
            var target = Path.Combine(_cacheDirectory, BuildKey(videoPath) + ".jpg");
            if (File.Exists(target)) return target;

            using var player = new MediaPlayer(_libVlc) { Mute = true };
            using var media = new Media(_libVlc, videoPath, FromType.FromPath);
            media.AddOption(":no-audio");
            media.AddOption(":no-spu");

            using var completed = new ManualResetEventSlim(false);
            var snapshotRequested = false;

            player.TimeChanged += (_, args) =>
            {
                if (snapshotRequested || args.Time < 700) return;
                snapshotRequested = true;
                var temp = target + ".tmp.jpg";
                if (player.TakeSnapshot(0, temp, 640, 0))
                {
                    for (var attempt = 0; attempt < 30; attempt++)
                    {
                        if (File.Exists(temp) && new FileInfo(temp).Length > 0)
                        {
                            File.Move(temp, target, true);
                            break;
                        }
                        Thread.Sleep(50);
                    }
                }
                completed.Set();
            };
            player.EndReached += (_, _) => completed.Set();
            player.EncounteredError += (_, _) => completed.Set();

            if (!player.Play(media)) return null;
            completed.Wait(TimeSpan.FromSeconds(6));
            try { player.Stop(); } catch (Exception) { }
            return File.Exists(target) ? target : null;
        }
        catch (Exception)
        {
            // 缩略图失败不应影响导播台使用。
            return null;
        }
    }

    private static string BuildKey(string videoPath)
    {
        var info = new FileInfo(videoPath);
        var raw = $"{info.FullName.ToLowerInvariant()}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash)[..24].ToLowerInvariant();
    }
}
