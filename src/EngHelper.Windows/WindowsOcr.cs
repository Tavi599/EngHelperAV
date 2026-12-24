using EngHelper.Core;
using global::Windows.Globalization;
using global::Windows.Graphics.Imaging;
using global::Windows.Media.Ocr;

namespace EngHelper.Windows;

public sealed class OcrUnavailableException() : Exception(
    "У Windows не встановлено розпізнавання англійської. " +
    "Відкрийте Параметри, Час і мова, Мова й регіон та додайте English (United States).");

/// <summary>Recognizes English text with the engine built into Windows. The image stays on this computer.</summary>
public sealed class WindowsOcr
{
    /// <summary>Screen text is often too small for the engine, so small images are enlarged this many times.</summary>
    private const double Enlargement = 2;

    private readonly OcrEngine _engine = CreateEngine();

    public string Language => _engine.RecognizerLanguage.LanguageTag;

    /// <param name="image">An image file: PNG, JPEG or BMP.</param>
    public async Task<string> RecognizeAsync(Stream image)
    {
        var decoder = await BitmapDecoder.CreateAsync(image.AsRandomAccessStream());
        var longest = Math.Max(decoder.PixelWidth, decoder.PixelHeight);
        var scale = Math.Min(Enlargement, (double)OcrEngine.MaxImageDimension / longest);

        using var bitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            new BitmapTransform
            {
                ScaledWidth = Math.Max(1, (uint)(decoder.PixelWidth * scale)),
                ScaledHeight = Math.Max(1, (uint)(decoder.PixelHeight * scale)),
                InterpolationMode = BitmapInterpolationMode.Cubic,
            },
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage);

        var result = await _engine.RecognizeAsync(bitmap);
        return OcrText.ToParagraphs([.. result.Lines.Select(ToLine)]);
    }

    private static OcrEngine CreateEngine()
    {
        var english = OcrEngine.AvailableRecognizerLanguages
            .Where(language => language.LanguageTag.StartsWith("en", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(language => language.LanguageTag == "en-US")
            .FirstOrDefault();
        return (english is null ? null : OcrEngine.TryCreateFromLanguage(english))
            ?? throw new OcrUnavailableException();
    }

    private static EngHelper.Core.OcrLine ToLine(global::Windows.Media.Ocr.OcrLine line)
    {
        var top = line.Words.Min(word => word.BoundingRect.Top);
        var bottom = line.Words.Max(word => word.BoundingRect.Bottom);
        return new(line.Text, top, bottom - top);
    }
}
