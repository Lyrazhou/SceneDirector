using System.Windows;
using System.Windows.Controls;

namespace SceneDirector;

public partial class PresentationWindow : Window
{
    public Grid OutputHost => OutputHostGrid;

    public event EventHandler? OutputClosed;

    public PresentationWindow()
    {
        InitializeComponent();
        Closed += (_, _) => OutputClosed?.Invoke(this, EventArgs.Empty);
    }
}
