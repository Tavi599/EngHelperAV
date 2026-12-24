namespace EngHelper.Core;

/// <summary>A rectangle in screen pixels.</summary>
public readonly record struct ScreenRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;

    public int Bottom => Top + Height;
}

public static class Placement
{
    private const int Gap = 8;

    /// <summary>
    /// Finds a place for a window next to the selected text without covering it: below, above, right or left.
    /// When it fits nowhere, it goes to the bottom of the screen.
    /// </summary>
    public static (int Left, int Top) Near(ScreenRect selection, int width, int height, ScreenRect screen)
    {
        var left = Clamp(selection.Left, screen.Left, screen.Right - width);
        var top = Clamp(selection.Top, screen.Top, screen.Bottom - height);

        if (selection.Bottom + Gap + height <= screen.Bottom)
        {
            return (left, selection.Bottom + Gap);
        }

        if (selection.Top - Gap - height >= screen.Top)
        {
            return (left, selection.Top - Gap - height);
        }

        if (selection.Right + Gap + width <= screen.Right)
        {
            return (selection.Right + Gap, top);
        }

        if (selection.Left - Gap - width >= screen.Left)
        {
            return (selection.Left - Gap - width, top);
        }

        return (left, Math.Max(screen.Top, screen.Bottom - height));
    }

    private static int Clamp(int value, int min, int max) => Math.Max(min, Math.Min(value, max));
}
