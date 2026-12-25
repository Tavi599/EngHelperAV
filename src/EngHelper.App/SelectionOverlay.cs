using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EngHelper.App;

/// <summary>
/// Covers all monitors with a darkened picture of the screen and lets the user draw a frame on it.
/// WinForms is used because one of its windows can span monitors with different scaling and still count in pixels.
/// </summary>
public sealed partial class SelectionOverlay : Form
{
    private const int WmDpiChanged = 0x02E0;
    private const int SmallestSide = 8;

    private readonly ScreenCapture _screen;
    private readonly Bitmap _dimmed;
    private Point? _start;
    private Rectangle _frame;

    public SelectionOverlay(ScreenCapture screen)
    {
        _screen = screen;
        _dimmed = Dim(screen.Image);

        Text = "EngHelperAV: обведіть текст";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = screen.Bounds;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        Cursor = Cursors.Cross;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    /// <returns>The selected area in screen pixels, or null when the user cancelled.</returns>
    public Rectangle? SelectArea()
    {
        if (ShowDialog() != DialogResult.OK)
        {
            return null;
        }

        return _frame with { X = _frame.X + _screen.Bounds.X, Y = _frame.Y + _screen.Bounds.Y };
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Bounds = _screen.Bounds;
        SetForegroundWindow(Handle);
        Activate();
        Log.Write($"Selection opened: {Bounds}, in front: {GetForegroundWindow() == Handle}");
    }

    protected override void WndProc(ref Message m)
    {
        // Windows would resize the overlay for the scaling of one monitor. It must keep covering all of them.
        if (m.Msg != WmDpiChanged)
        {
            base.WndProc(ref m);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.CompositingMode = CompositingMode.SourceCopy;
        graphics.DrawImage(_dimmed, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
        if (_frame.Width > 0 && _frame.Height > 0)
        {
            graphics.DrawImage(_screen.Image, _frame, _frame, GraphicsUnit.Pixel);
            using var pen = new Pen(Color.FromArgb(77, 148, 255), 2) { Alignment = PenAlignment.Outset };
            graphics.DrawRectangle(pen, _frame);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _start = e.Location;
        }
        else
        {
            DialogResult = DialogResult.Cancel;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_start is not { } start)
        {
            return;
        }

        var previous = _frame;
        _frame = Rectangle.Intersect(
            Rectangle.FromLTRB(
                Math.Min(start.X, e.X), Math.Min(start.Y, e.Y), Math.Max(start.X, e.X), Math.Max(start.Y, e.Y)),
            new Rectangle(Point.Empty, _screen.Bounds.Size));
        Invalidate(Rectangle.Inflate(previous, 4, 4));
        Invalidate(Rectangle.Inflate(_frame, 4, 4));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || _start is null)
        {
            return;
        }

        if (_frame.Width >= SmallestSide && _frame.Height >= SmallestSide)
        {
            DialogResult = DialogResult.OK;
            return;
        }

        // An accidental click: let the user try again.
        Invalidate(Rectangle.Inflate(_frame, 4, 4));
        _start = null;
        _frame = Rectangle.Empty;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _dimmed.Dispose();
        }

        base.Dispose(disposing);
    }

    private static Bitmap Dim(Bitmap image)
    {
        var dimmed = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppRgb);
        using var graphics = Graphics.FromImage(dimmed);
        graphics.DrawImageUnscaled(image, 0, 0);
        using var shade = new SolidBrush(Color.FromArgb(110, Color.Black));
        graphics.FillRectangle(shade, 0, 0, image.Width, image.Height);
        return dimmed;
    }

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr window);
}
