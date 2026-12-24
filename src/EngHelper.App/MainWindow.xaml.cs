using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using EngHelper.Core;
using EngHelper.Windows;
using Microsoft.Win32;

namespace EngHelper.App;

public partial class MainWindow : Window
{
    private readonly HttpClient _http = new();
    private readonly OfflineTranslator _offline;
    private readonly ClaudeCodeTranslator _claude = new(ClaudeCodeLocator.Find());
    private WindowsOcr? _ocr;

    public MainWindow()
    {
        InitializeComponent();
        _offline = new OfflineTranslator(new OfflineModel(OfflineModel.DefaultFolder, _http));
        PreviewKeyDown += OnPreviewKeyDown;
        Closed += (_, _) =>
        {
            _offline.Dispose();
            _http.Dispose();
        };
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Text is pasted into the text box as usual. Only an image starts recognition.
        if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control
            && Clipboard.ContainsImage() && !Clipboard.ContainsText())
        {
            e.Handled = true;
            OnPasteImage(sender, e);
        }
    }

    private async void OnPasteImage(object sender, RoutedEventArgs e)
    {
        if (Clipboard.GetImage() is not { } image)
        {
            Status.Text = "У буфері обміну немає знімка. Зробіть його клавішами Win+Shift+S.";
            return;
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;
        await RecognizeAsync(stream);
    }

    private async void OnOpen(object sender, ExecutedRoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Зображення|*.png;*.jpg;*.jpeg;*.bmp" };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            await using var stream = File.OpenRead(dialog.FileName);
            await RecognizeAsync(stream);
        }
        catch (IOException error)
        {
            Status.Text = error.Message;
        }
    }

    private async void OnTranslateOffline(object sender, RoutedEventArgs e) =>
        await TranslateAsync(_offline, "Безкоштовний переклад");

    private async void OnTranslateWithClaude(object sender, RoutedEventArgs e) =>
        await TranslateAsync(_claude, "Переклад Claude");

    private async Task RecognizeAsync(Stream image)
    {
        Status.Text = "Розпізнаю текст…";
        var watch = Stopwatch.StartNew();
        try
        {
            _ocr ??= new WindowsOcr();
            SourceText.Text = await _ocr.RecognizeAsync(image);
        }
        catch (Exception error)
        {
            // The Windows decoder and recognizer report problems with many exception types.
            Status.Text = error is OcrUnavailableException
                ? error.Message
                : $"Не вдалося розпізнати зображення: {error.Message}";
            return;
        }

        if (SourceText.Text.Length == 0)
        {
            TranslationText.Clear();
            Status.Text = "На знімку не знайдено тексту.";
            return;
        }

        await TranslateAsync(_offline, $"Розпізнавання: {watch.ElapsedMilliseconds} мс. Безкоштовний переклад");
    }

    private async Task TranslateAsync(ITranslator translator, string label)
    {
        var text = SourceText.Text.Trim();
        if (text.Length == 0)
        {
            Status.Text = "Спершу вставте знімок або текст.";
            return;
        }

        OfflineButton.IsEnabled = ClaudeButton.IsEnabled = false;
        Status.Text = "Перекладаю…";
        var watch = Stopwatch.StartNew();
        try
        {
            var result = await translator.TranslateAsync(text);
            TranslationText.Text = Format(result);
            Status.Text = $"{label}: {watch.ElapsedMilliseconds} мс.";
        }
        catch (TranslatorException error)
        {
            Status.Text = error.Message;
        }
        finally
        {
            OfflineButton.IsEnabled = ClaudeButton.IsEnabled = true;
        }
    }

    private static string Format(TranslationResult result) =>
        result.Expressions.Count == 0
            ? result.Translation
            : result.Translation + "\n\nВислови:\n" + string.Join(
                "\n", result.Expressions.Select(e => $"• {e.Phrase}: {e.Meaning}"));
}
