namespace SceneDirector.Services;

/// <summary>
/// Describes a top-level window that is suitable for display in the window picker.
/// </summary>
public sealed record VisibleWindowInfo(
    string Title,
    string ProcessName,
    uint ProcessId,
    IntPtr Handle);
