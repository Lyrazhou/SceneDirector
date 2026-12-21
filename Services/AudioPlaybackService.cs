using System.Collections.Concurrent;
using System.IO;
using LibVLCSharp.Shared;
using SceneDirector.Models;

namespace SceneDirector.Services;

public readonly record struct AudioPlaybackSnapshot(
    long TimeMs,
    long LengthMs,
    bool IsPlaying,
    bool IsLoading,
    bool HasPlayer,
    VLCState State);

public sealed record AudioPlaybackFailure(string SceneId, string Source, string Message);

/// <summary>
/// 单一 PGM 音频播放器。所有可能阻塞的 LibVLC 调用都在专用后台线程执行：
/// - 播放、暂停、定位、音量、输出设备设置走串行命令队列；
/// - Stop/Dispose 走独立清理队列，旧播放器即使卡住也不会拖死 UI 或下一次播放；
/// - 时间、时长、状态由事件缓存，UI 不直接查询 LibVLC。
/// </summary>
public sealed class AudioPlaybackService : IDisposable
{
    private readonly LibVLC _libVlc;
    private readonly Func<AppSettings> _settingsProvider;
    private MediaPlayerStateCache _state = new();
    private readonly BlockingCollection<Action> _commands = new(new ConcurrentQueue<Action>());
    private readonly Thread _commandThread;
    private MediaPlayer? _player;
    private string? _currentSceneId;
    private int _generation;
    private int _isLoading;
    private long _pendingSeekMs = -1;
    private double _volume = 1.0;
    private bool _disposed;
    private Task _previousRelease = Task.CompletedTask;

    public AudioPlaybackService(LibVLC libVlc, Func<AppSettings> settingsProvider)
    {
        _libVlc = libVlc;
        _settingsProvider = settingsProvider;
        _commandThread = new Thread(ProcessCommands)
        {
            IsBackground = true,
            Name = "SceneDirector audio commands"
        };
        _commandThread.Start();
    }

    public event EventHandler<string>? PlaybackEnded;
    public event EventHandler<AudioPlaybackFailure>? PlaybackFailed;
    public event EventHandler? SnapshotChanged;

    public string? CurrentSceneId => Volatile.Read(ref _currentSceneId);
    public bool HasPlayer => Volatile.Read(ref _player) is not null;
    public bool IsLoading => Volatile.Read(ref _isLoading) != 0;
    public bool IsPlaying => _state.IsPlaying;

    public AudioPlaybackSnapshot Snapshot => new(
        _state.TimeMs,
        _state.LengthMs,
        _state.IsPlaying,
        IsLoading,
        HasPlayer,
        _state.State);

    public void Play(string sceneId, string path, double volume, TimeSpan? startPosition)
    {
        if (_disposed) return;
        var generation = Interlocked.Increment(ref _generation);
        Volatile.Write(ref _currentSceneId, sceneId);
        Volatile.Write(ref _isLoading, 1);
        _volume = Math.Clamp(volume, 0, 1);
        _pendingSeekMs = startPosition is { } start ? Math.Max(0, (long)start.TotalMilliseconds) : -1;
        _state = new MediaPlayerStateCache();
        DetachCurrentPlayer();
        EnqueueCommand(() => PlayCore(generation, sceneId, path, _volume));
        RaiseSnapshotChanged();
    }

    public void Stop()
    {
        if (_disposed) return;
        Interlocked.Increment(ref _generation);
        Volatile.Write(ref _currentSceneId, null);
        Volatile.Write(ref _isLoading, 0);
        _pendingSeekMs = -1;
        _state = new MediaPlayerStateCache();
        DetachCurrentPlayer();
        RaiseSnapshotChanged();
    }

    public void TogglePause()
    {
        var player = Volatile.Read(ref _player);
        if (player is null || _disposed) return;
        var generation = Volatile.Read(ref _generation);
        EnqueueCommand(() =>
        {
            if (generation != Volatile.Read(ref _generation)) return;
            try
            {
                player.Pause();
                RaiseSnapshotChanged();
            }
            catch (Exception ex)
            {
                MediaLogService.Write($"音频暂停/继续失败：{ex.GetType().Name}: {ex.Message}");
            }
        });
    }

    public void Seek(TimeSpan position)
    {
        if (_disposed) return;
        var target = Math.Max(0, (long)position.TotalMilliseconds);
        Interlocked.Exchange(ref _pendingSeekMs, target);
        var player = Volatile.Read(ref _player);
        if (player is null) return;
        var generation = Volatile.Read(ref _generation);
        EnqueueCommand(() => SeekCore(player, target, generation));
    }

    public void SetVolume(double volume)
    {
        _volume = Math.Clamp(volume, 0, 1);
        var player = Volatile.Read(ref _player);
        if (player is null || _disposed) return;
        var generation = Volatile.Read(ref _generation);
        EnqueueCommand(() =>
        {
            if (generation != Volatile.Read(ref _generation)) return;
            try
            {
                player.Volume = ToVlcVolume(_volume);
                RaiseSnapshotChanged();
            }
            catch (Exception ex)
            {
                MediaLogService.Write($"音频音量设置失败：{ex.GetType().Name}: {ex.Message}");
            }
        });
    }

    public void ApplySettings(AppSettings settings)
    {
        // 当前素材已经在播放，不能靠 SetOutputDevice 热切换来抢总线。
        // 新设置只影响下一首音频或下一次视频绑定。
        MediaLogService.Write($"音频输出设置已更新，等待下一次媒体绑定：{AudioOutputCatalog.Describe(settings)}");
    }

    private void PlayCore(int generation, string sceneId, string path, double volume)
    {
        if (generation != Volatile.Read(ref _generation)) return;
        WaitForPreviousSilence();
        MediaPlayer? player = null;
        var attached = false;
        var state = _state;
        try
        {
            MediaLogService.Write($"音频开始：{path} · 输出={AudioOutputCatalog.Describe(_settingsProvider())} · " +
                                  $"volume={ToVlcVolume(volume)} state=loading");
            player = new MediaPlayer(_libVlc) { Volume = ToVlcVolume(volume) };
            state.Attach(player);

            var pendingApplied = 0;
            player.Playing += (_, _) =>
            {
                if (generation != Volatile.Read(ref _generation)) return;
                var pending = Interlocked.Read(ref _pendingSeekMs);
                if (pending >= 0 && Interlocked.Exchange(ref pendingApplied, 1) == 0)
                    EnqueueCommand(() => SeekCore(player, pending, generation));
            };
            player.EndReached += (_, _) =>
            {
                if (generation != Volatile.Read(ref _generation)) return;
                state.SetState(VLCState.Ended);
                PlaybackEnded?.Invoke(this, sceneId);
                RaiseSnapshotChanged();
            };
            player.EncounteredError += (_, _) =>
            {
                if (generation != Volatile.Read(ref _generation)) return;
                state.SetState(VLCState.Error);
                PlaybackFailed?.Invoke(this, new AudioPlaybackFailure(sceneId, path, "LibVLC 解码或音频输出失败"));
                RaiseSnapshotChanged();
            };

            using var media = new Media(_libVlc, path, FromType.FromPath);
            AudioOutputCatalog.ConfigureMedia(media, _settingsProvider(), $"PGM音频 · {sceneId}");
            if (generation != Volatile.Read(ref _generation))
            {
                _ = MediaPlayerRelease.Release(player, $"过期音频 · {sceneId}");
                return;
            }

            // 先把播放器挂到服务上，Stop() 才能在这个可能阻塞的 Play 调用期间
            // 立刻把旧播放器摘走并交给清理线程；否则用户点 STOP 时服务看不到它，
            // Play 返回后又会把已经过期的播放器重新挂上。
            Volatile.Write(ref _player, player);
            attached = true;
            if (!player.Play(media))
                throw new InvalidOperationException("音频无法开始播放");

            if (generation != Volatile.Read(ref _generation))
            {
                // Stop() 可能已经摘走并排队清理；只有仍由本代次持有时才补一次清理。
                if (ReferenceEquals(Interlocked.CompareExchange(ref _player, null, player), player))
                    _ = MediaPlayerRelease.Release(player, $"过期音频 · {sceneId}");
                return;
            }
            Volatile.Write(ref _isLoading, 0);
            var pendingSeek = Interlocked.Read(ref _pendingSeekMs);
            if (pendingSeek >= 0) SeekCore(player, pendingSeek, generation);
            MediaLogService.Write($"音频命令完成：{path}");
            RaiseSnapshotChanged();
        }
        catch (Exception ex)
        {
            if (player is not null)
            {
                var owned = ReferenceEquals(Interlocked.CompareExchange(ref _player, null, player), player);
                if (owned || !attached) _ = MediaPlayerRelease.Release(player, $"异常音频 · {sceneId}");
            }
            if (generation != Volatile.Read(ref _generation)) return;
            Volatile.Write(ref _isLoading, 0);
            state.SetState(VLCState.Error);
            MediaLogService.Write($"音频播放异常：{path} {ex.GetType().Name}: {ex.Message}");
            PlaybackFailed?.Invoke(this, new AudioPlaybackFailure(sceneId, path, ex.Message));
            RaiseSnapshotChanged();
        }
    }

    private void SeekCore(MediaPlayer player, long positionMs, int generation)
    {
        if (generation != Volatile.Read(ref _generation)) return;
        try
        {
            // 只在播放/暂停状态定位；其他状态保留 pending，等 Playing 事件再应用。
            var state = player.State;
            if (state is not (VLCState.Playing or VLCState.Paused)) return;
            player.Time = Math.Max(0, positionMs);
            Interlocked.Exchange(ref _pendingSeekMs, -1);
            RaiseSnapshotChanged();
        }
        catch (Exception ex)
        {
            MediaLogService.Write($"音频定位失败：{ex.GetType().Name}: {ex.Message}");
        }
    }

    private void DetachCurrentPlayer()
    {
        var player = Interlocked.Exchange(ref _player, null);
        if (player is not null)
            Volatile.Write(ref _previousRelease, MediaPlayerRelease.Release(player, "PGM音频旧播放器"));
    }

    private void WaitForPreviousSilence()
    {
        var release = Volatile.Read(ref _previousRelease);
        if (release.IsCompleted) return;
        MediaLogService.Write("音频切换：等待旧播放器静音");
        if (!release.Wait(TimeSpan.FromMilliseconds(350)))
        {
            // 不能为了等待静音把 UI 或命令线程永久堵死；旧播放器在独立线程退出。
            MediaLogService.Write("音频切换：旧播放器静音等待超时，继续启动新播放器；旧播放器独立释放");
        }
    }

    private void EnqueueCommand(Action command)
    {
        try
        {
            if (!_disposed && !_commands.IsAddingCompleted) _commands.Add(command);
        }
        catch
        {
            // 关闭过程中忽略新命令。
        }
    }

    private void ProcessCommands()
    {
        foreach (var command in _commands.GetConsumingEnumerable())
        {
            try { command(); }
            catch (Exception ex) { MediaLogService.Write($"音频命令异常：{ex.GetType().Name}: {ex.Message}"); }
        }
    }

    private void RaiseSnapshotChanged() => SnapshotChanged?.Invoke(this, EventArgs.Empty);

    private static int ToVlcVolume(double volume) => (int)Math.Round(Math.Clamp(volume, 0, 1) * 100);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Interlocked.Increment(ref _generation);
        Volatile.Write(ref _currentSceneId, null);
        Volatile.Write(ref _isLoading, 0);
        _state = new MediaPlayerStateCache();
        var player = Interlocked.Exchange(ref _player, null);
        if (player is not null) _ = MediaPlayerRelease.Release(player, "PGM音频退出");
        try { _commands.CompleteAdding(); } catch { }
    }
}
