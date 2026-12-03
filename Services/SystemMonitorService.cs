using System.Runtime.InteropServices;

namespace SceneDirector.Services;

/// <summary>
/// 通过 GetSystemTimes 和 GlobalMemoryStatusEx 读取系统整体 CPU、内存占用，
/// 采样频率低，避免影响演出流畅度。
/// </summary>
public sealed class SystemMonitorService
{
    private ulong _lastIdle;
    private ulong _lastKernel;
    private ulong _lastUser;
    private bool _hasSample;

    public int CpuPercent { get; private set; }

    public int MemoryPercent { get; private set; }

    public void Refresh()
    {
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            if (_hasSample)
            {
                var idleDelta = idle - _lastIdle;
                var kernelDelta = kernel - _lastKernel;
                var userDelta = user - _lastUser;
                var total = kernelDelta + userDelta;
                if (total > 0)
                {
                    var busy = total > idleDelta ? total - idleDelta : 0;
                    CpuPercent = (int)Math.Clamp(Math.Round(busy * 100.0 / total), 0, 100);
                }
            }
            _lastIdle = idle;
            _lastKernel = kernel;
            _lastUser = user;
            _hasSample = true;
        }

        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (GlobalMemoryStatusEx(ref status))
            MemoryPercent = (int)Math.Clamp(status.MemoryLoad, 0, 100);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out ulong idleTime, out ulong kernelTime, out ulong userTime);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
