using System.Windows;
using System.Windows.Controls;
using SceneDirector.Controls;

namespace SceneDirector;

public partial class PresentationWindow : Window
{
    public Grid OutputHost => OutputContentHost;
    public AspectRatioDecorator OutputAspect => OutputAspectHost;
    public Grid OutputBackground => OutputHostGrid;

    public event EventHandler? OutputClosed;

    public PresentationWindow()
    {
        InitializeComponent();
        Closed += (_, _) => OutputClosed?.Invoke(this, EventArgs.Empty);
    }
}
