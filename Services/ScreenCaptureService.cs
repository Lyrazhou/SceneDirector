using System.IO;
using System.Drawing;
using System.Drawing.Imaging;

namespace SceneDirector.Services;

public static class ScreenCaptureService
{
    public static string Capture(DisplayInfo display, string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var file = Path.Combine(outputDirectory, $"SceneDirector-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        using var bitmap = new Bitmap(display.Width, display.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.CopyFromScreen(display.Left, display.Top, 0, 0,
                new Size(display.Width, display.Height), CopyPixelOperation.SourceCopy);
        }
        bitmap.Save(file, ImageFormat.Png);
        return file;
    }
}
