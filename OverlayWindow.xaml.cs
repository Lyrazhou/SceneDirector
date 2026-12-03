using System.Windows;
using System.Windows.Controls;

namespace SceneDirector;

/// <summary>
/// 演出覆盖层窗口：独立透明置顶窗口，承载聚光灯、记号笔、标题与文字叠加。
/// 使用独立窗口而不是输出窗口内的元素，是为了绕开 LibVLC / WebView2 的 HwndHost 空域限制。
/// </summary>
public partial class OverlayWindow : Window
{
    public Grid OverlayHost => OverlayHostGrid;

    public OverlayWindow()
    {
        InitializeComponent();
    }
}
