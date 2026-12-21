using LibVLCSharp.Shared;

namespace SceneDirector.Services;

/// <summary>
/// 所有内部播放器退出总线时先静音，再交给独立线程 Stop/Dispose。
/// Stop 可能长时间阻塞，但绝不能阻塞 UI；静音完成信号供下一次音频启动前做短时间等待。
/// </summary>
public static class MediaPlayerRelease
{
    public static Task Release(MediaPlayer player, string owner)
    {
        var silenced = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                try { player.Volume = 0; }
                catch (Exception ex) { MediaLogService.Write($"{owner} 释放前静音失败：{ex.GetType().Name}: {ex.Message}"); }
                try { player.Mute = true; }
                catch (Exception ex) { MediaLogService.Write($"{owner} 释放前静音失败：{ex.GetType().Name}: {ex.Message}"); }
                MediaLogService.Write($"{owner} 已退出音频总线，开始释放");
            }
            finally
            {
                silenced.TrySetResult(null);
            }

            try
            {
                player.Stop();
            }
            catch (Exception ex)
            {
                MediaLogService.Write($"{owner} Stop 异常：{ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                try { player.Dispose(); }
                catch (Exception ex) { MediaLogService.Write($"{owner} Dispose 异常：{ex.GetType().Name}: {ex.Message}"); }
                MediaLogService.Write($"{owner} 释放完成");
            }
        })
        {
            IsBackground = true,
            Name = "SceneDirector media release"
        };
        thread.Start();
        return silenced.Task;
    }
}
