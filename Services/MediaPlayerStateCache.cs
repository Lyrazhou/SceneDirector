using LibVLCSharp.Shared;

namespace SceneDirector.Services;

/// <summary>
/// 缓存 LibVLC 的播放时间、时长和状态。
/// LibVLC 的 Time/Length/IsPlaying 都是同步 P/Invoke，播放器卡住时会把调用线程一起拖死；
/// UI 只读这里的缓存，事件线程只写缓存，不执行任何可能阻塞的操作。
/// </summary>
public sealed class MediaPlayerStateCache
{
    private long _timeMs;
    private long _lengthMs;
    private int _isPlaying;
    private int _state = (int)VLCState.NothingSpecial;

    public long TimeMs => Interlocked.Read(ref _timeMs);
    public long LengthMs => Interlocked.Read(ref _lengthMs);
    public bool IsPlaying => Volatile.Read(ref _isPlaying) != 0;
    public VLCState State => (VLCState)Volatile.Read(ref _state);

    public void Attach(MediaPlayer player)
    {
        player.TimeChanged += (_, args) => Interlocked.Exchange(ref _timeMs, args.Time);
        player.LengthChanged += (_, args) => Interlocked.Exchange(ref _lengthMs, args.Length);
        player.Playing += (_, _) => SetState(VLCState.Playing);
        player.Paused += (_, _) => SetState(VLCState.Paused);
        player.Stopped += (_, _) => SetState(VLCState.Stopped);
        player.EndReached += (_, _) => SetState(VLCState.Ended);
        player.EncounteredError += (_, _) => SetState(VLCState.Error);
    }

    public void SetState(VLCState state)
    {
        Volatile.Write(ref _state, (int)state);
        Volatile.Write(ref _isPlaying, state == VLCState.Playing ? 1 : 0);
    }

    public void Reset()
    {
        Interlocked.Exchange(ref _timeMs, 0);
        Interlocked.Exchange(ref _lengthMs, 0);
        Volatile.Write(ref _isPlaying, 0);
        Volatile.Write(ref _state, (int)VLCState.NothingSpecial);
    }
}
