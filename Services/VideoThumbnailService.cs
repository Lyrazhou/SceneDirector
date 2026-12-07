using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using LibVLCSharp.Shared;

namespace SceneDirector.Services;

/// <summary>
/// 为视频节目生成并缓存静态缩略图，供 PVW/PGM 面板显示。
///
/// 关键约束：
/// - 使用独立的 LibVLC 实例和 dummy 视频输出，避免与正式播放器争用视频输出窗口；
/// - 所有截图任务串行执行，同一个文件只允许一个进行中的任务；
/// - 取消任务时主动停止播放器，避免残留 VLC 窗口或后台解码线程。
/// </summary>
public sealed class VideoThumbnailService : IDisposable
{
    private readonly Lazy<LibVLC> _libVlc;
    private readonly SemaphoreSlim _captureGate = new(1, 1);
    private readonly ConcurrentDictionary<string, Task<string?>> _inFlight = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _cancellationLock = new();
    private readonly string _cacheDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SceneDirector", "thumbnails");
    private CancellationTokenSource _captureCts = new();
    private bool _disposed;

    public VideoThumbnailService()
    {
        // 延迟到首次截图时再初始化 LibVLC：避免启动阶段在 UI 线程加载插件。
        _libVlc = new Lazy<LibVLC>(CreateLibVlc);
    }

    private static LibVLC CreateLibVlc()
    {
        // dummy 输出让 LibVLC 正常解码视频帧，但不会创建可见的视频窗口。
        // 独立实例避免缩略图解码与正式视频播放共享输出资源。
        return new LibVLC(
            "--no-video-title-show",
            "--quiet",
            "--intf=dummy",
            "--vout=dummy",
            "--no-audio",
            "--no-spu",
            "--no-snapshot-preview",
            "--no-stats",
            "--no-sub-autodetect-file",
            "--avcodec-hw=none");
    }

    public Task<string?> GetThumbnailAsync(string videoPath)
    {
        if (_disposed || string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath))
            return Task.FromResult<string?>(null);

        string target;
        try
        {
            Directory.CreateDirectory(_cacheDirectory);
            target = Path.Combine(_cacheDirectory, BuildKey(videoPath) + ".jpg");
        }
        catch (Exception)
        {
            return Task.FromResult<string?>(null);
        }
        if (File.Exists(target) && new FileInfo(target).Length > 0)
            return Task.FromResult<string?>(target);

        // 注意：不能直接调用 CaptureQueuedAsync。它在首个未完成 await 之前会同步执行
        // MediaPlayer.Play()；如果从 UI 线程调用，启动阶段可能卡住窗口创建。
        var task = _inFlight.GetOrAdd(target, _ => Task.Run(() => CaptureQueuedAsync(videoPath, target)));
        return AwaitAndRemoveAsync(target, task);
    }

    public Task<TimeSpan?> GetDurationAsync(string mediaPath)
    {
        if (_disposed) return Task.FromResult<TimeSpan?>(null);
        return Task.Run(() => ParseDuration(mediaPath));
    }

    /// <summary>取消当前缩略图任务；正式视频推入前调用，确保不抢占播放资源。</summary>
    public void CancelPendingCaptures()
    {
        lock (_cancellationLock)
        {
            if (_disposed) return;
            _captureCts.Cancel();
            _captureCts.Dispose();
            _captureCts = new CancellationTokenSource();
        }
    }

    private async Task<string?> AwaitAndRemoveAsync(string key, Task<string?> task)
    {
        try
        {
            return await task.ConfigureAwait(false);
        }
        finally
        {
            _inFlight.TryRemove(key, out _);
        }
    }

    private async Task<string?> CaptureQueuedAsync(string videoPath, string target)
    {
        CancellationToken token;
        lock (_cancellationLock)
        {
            if (_disposed) return null;
            token = _captureCts.Token;
        }

        var gateTaken = false;
        try
        {
            await _captureGate.WaitAsync(token).ConfigureAwait(false);
            gateTaken = true;
            token.ThrowIfCancellationRequested();
            if (File.Exists(target) && new FileInfo(target).Length > 0)
                return target;
            return await CaptureAsync(videoPath, target, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception)
        {
            // 缩略图失败不应影响导播台使用。
            return null;
        }
        finally
        {
            if (gateTaken) _captureGate.Release();
        }
    }

    private async Task<string?> CaptureAsync(string videoPath, string target, CancellationToken token)
    {
        MediaPlayer? player = null;
        try
        {
            using var media = new Media(_libVlc.Value, videoPath, FromType.FromPath);
            media.AddOption(":no-audio");
            media.AddOption(":no-spu");
            media.AddOption(":avcodec-hw=none");

            player = new MediaPlayer(_libVlc.Value) { Mute = true };

            var snapshotResult = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var snapshotRequested = 0;

            player.TimeChanged += (_, args) =>
            {
                if (args.Time < 700 || Interlocked.Exchange(ref snapshotRequested, 1) != 0) return;
                try
                {
                    if (player.TakeSnapshot(0, target + ".tmp.jpg", 640, 0))
                        snapshotResult.TrySetResult(true);
                    else
                        Interlocked.Exchange(ref snapshotRequested, 0);
                }
                catch (Exception)
                {
                    Interlocked.Exchange(ref snapshotRequested, 0);
                }
            };
            player.EndReached += (_, _) => snapshotResult.TrySetResult(false);
            player.EncounteredError += (_, _) => snapshotResult.TrySetResult(false);

            if (!player.Play(media)) return null;

            var timeout = Task.Delay(TimeSpan.FromSeconds(8), token);
            var completed = await Task.WhenAny(snapshotResult.Task, timeout).ConfigureAwait(false);
            if (completed != snapshotResult.Task || !await snapshotResult.Task.ConfigureAwait(false))
                return null;

            var temp = target + ".tmp.jpg";
            for (var attempt = 0; attempt < 100; attempt++)
            {
                token.ThrowIfCancellationRequested();
                if (File.Exists(temp) && new FileInfo(temp).Length > 0)
                {
                    File.Move(temp, target, true);
                    return target;
                }
                await Task.Delay(50, token).ConfigureAwait(false);
            }
            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (player is not null)
            {
                try { player.Stop(); }
                catch (Exception) { }
                player.Dispose();
            }
        }
    }

    private TimeSpan? ParseDuration(string mediaPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(mediaPath) || !File.Exists(mediaPath)) return null;
            using var media = new Media(_libVlc.Value, mediaPath, FromType.FromPath);
            media.Parse(MediaParseOptions.ParseLocal, 3000).GetAwaiter().GetResult();
            return media.Duration > 0 ? TimeSpan.FromMilliseconds(media.Duration) : null;
        }
        catch (Exception)
        {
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

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelPendingCaptures();
        if (_libVlc.IsValueCreated)
        {
            try { _libVlc.Value.Dispose(); }
            catch (Exception) { }
        }
        _captureGate.Dispose();
    }
}
