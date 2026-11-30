using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SceneDirector.Services;

namespace SceneDirector;

/// <summary>
/// A reusable modal picker for visible top-level windows.
/// SelectedWindow is non-null only when a window is confirmed.
/// </summary>
public partial class WindowPickerWindow : Window
{
    public VisibleWindowInfo? SelectedWindow { get; private set; }

    public WindowPickerWindow(IEnumerable<VisibleWindowInfo>? windows = null)
    {
        InitializeComponent();

        var availableWindows = windows ?? new ExternalWindowService().ListVisibleWindows();
        var items = availableWindows as IList<VisibleWindowInfo> ?? availableWindows.ToList();
        WindowList.ItemsSource = items;
        StatusText.Text = items.Count == 0 ? "未找到可选择的窗口。" : $"共找到 {items.Count} 个窗口；双击窗口即可选择。";
    }

    private void WindowList_OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (WindowList.SelectedItem is VisibleWindowInfo selected)
            ConfirmSelection(selected);
    }

    private void ConfirmButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (WindowList.SelectedItem is VisibleWindowInfo selected)
        {
            ConfirmSelection(selected);
            return;
        }

        StatusText.Text = "请先选择一个窗口。";
    }

    private void ConfirmSelection(VisibleWindowInfo selected)
    {
        SelectedWindow = selected;
        DialogResult = true;
    }
}
