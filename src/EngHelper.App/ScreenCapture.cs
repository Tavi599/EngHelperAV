using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace EngHelper.App;

/// <summary>A picture of all monitors. It stays in memory and is never written to disk.</summary>
public sealed class ScreenCapture : IDisposable
{
    /// <summary>The recognizer needs some space around the text and refuses very small images.</summary>
    private const int Margin = 24;

    private ScreenCapture(Bitmap image, Rectangle bounds)
    {
        Image = image;
        Bounds = bounds;
    }

    public Bitmap Image { get; }

    /// <summary>The area of all monitors in screen pixels. The main monitor starts at 0, 0.</summary>
    public Rectangle Bounds { get; }

    public static ScreenCapture TakeAll()
    {
        var bounds = SystemInformation.VirtualScreen;
        var image = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
        using var graphics = Graphics.FromImage(image);
        graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
        return new ScreenCapture(image, bounds);
    }

    /// <returns>A PNG of the area, with a margin in the color of its corner.</returns>
    public Stream Crop(Rectangle area)
    {
        var source = area with { X = area.X - Bounds.X, Y = area.Y - Bounds.Y };
        using var crop = new Bitmap(area.Width + 2 * Margin, area.Height + 2 * Margin, PixelFormat.Format32bppRgb);
        using (var graphics = Graphics.FromImage(crop))
        {
            graphics.Clear(Image.GetPixel(source.X, source.Y));
            graphics.DrawImage(
                Image, new Rectangle(Margin, Margin, area.Width, area.Height), source, GraphicsUnit.Pixel);
        }

        var stream = new MemoryStream();
        crop.Save(stream, ImageFormat.Png);
        stream.Position = 0;
        return stream;
    }

    public void Dispose() => Image.Dispose();
}
