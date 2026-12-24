using System.Text;

namespace EngHelper.Core;

/// <summary>One recognized line and its position in the image, in pixels.</summary>
public sealed record OcrLine(string Text, double Top, double Height);

public static class OcrText
{
    /// <summary>
    /// Joins recognized lines into paragraphs. Lines on screen are wrapped by the width of a window,
    /// so translating them one by one would cut sentences in half.
    /// </summary>
    public static string ToParagraphs(IReadOnlyList<OcrLine> lines)
    {
        var result = new StringBuilder();
        OcrLine? previous = null;

        foreach (var line in lines)
        {
            var text = line.Text.Trim();
            if (text.Length == 0)
            {
                continue;
            }

            if (previous is not null)
            {
                if (StartsParagraph(previous, line))
                {
                    result.Append("\n\n");
                }
                else if (IsHyphenated(result, text))
                {
                    result.Length--;
                }
                else
                {
                    result.Append(' ');
                }
            }

            result.Append(text);
            previous = line;
        }

        return result.ToString();
    }

    private static bool StartsParagraph(OcrLine previous, OcrLine line)
    {
        var gap = line.Top - (previous.Top + previous.Height);
        return gap > 1.1 * Math.Max(previous.Height, line.Height);
    }

    private static bool IsHyphenated(StringBuilder text, string next) =>
        text.Length > 1 && text[^1] == '-' && char.IsLower(text[^2]) && char.IsLower(next[0]);
}
