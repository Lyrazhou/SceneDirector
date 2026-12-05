using System.Windows;
using System.Windows.Controls;
using Size = System.Windows.Size;

namespace SceneDirector.Controls;

/// <summary>
/// 在可用空间内为子元素分配一个固定宽高比、居中的区域。
/// 用于 PGM/PVW 预览框，避免预览区域被父容器拉成竖屏。
/// </summary>
public sealed class AspectRatioDecorator : Decorator
{
    public static readonly DependencyProperty AspectRatioProperty = DependencyProperty.Register(
        nameof(AspectRatio),
        typeof(double),
        typeof(AspectRatioDecorator),
        new FrameworkPropertyMetadata(
            16d / 9d,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public double AspectRatio
    {
        get => (double)GetValue(AspectRatioProperty);
        set => SetValue(AspectRatioProperty, value);
    }

    private double EffectiveRatio =>
        double.IsFinite(AspectRatio) && AspectRatio > 0 ? AspectRatio : 16d / 9d;

    protected override Size MeasureOverride(Size constraint)
    {
        var child = Child;
        if (child is null) return default;

        var size = Fit(constraint);
        child.Measure(size);
        return size;
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var child = Child;
        if (child is null) return arrangeSize;

        var size = Fit(arrangeSize);
        var left = Math.Max(0, (arrangeSize.Width - size.Width) / 2);
        var top = Math.Max(0, (arrangeSize.Height - size.Height) / 2);
        child.Arrange(new Rect(left, top, size.Width, size.Height));
        return arrangeSize;
    }

    private Size Fit(Size available)
    {
        var ratio = EffectiveRatio;
        if (double.IsInfinity(available.Width) && double.IsInfinity(available.Height))
            return new Size(ratio * 100, 100);
        if (double.IsInfinity(available.Width))
            return new Size(Math.Max(0, available.Height) * ratio, Math.Max(0, available.Height));
        if (double.IsInfinity(available.Height))
            return new Size(Math.Max(0, available.Width), Math.Max(0, available.Width) / ratio);

        var width = Math.Max(0, available.Width);
        var height = Math.Max(0, available.Height);
        if (width <= 0 || height <= 0) return default;

        if (width / height > ratio)
            width = height * ratio;
        else
            height = width / ratio;

        return new Size(width, height);
    }
}
