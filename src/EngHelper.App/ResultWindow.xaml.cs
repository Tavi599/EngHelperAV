using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using EngHelper.Core;
using EngHelper.Windows;

namespace EngHelper.App;

/// <summary>Shows the translation next to the text it came from.</summary>
public partial class ResultWindow : Window
{
    private const uint KeepSizeOrderAndFocus = 0x0001 | 0x0004 | 0x0010;

    private static readonly SolidColorBrush StatusColor = new(System.Windows.Media.Color.FromRgb(0x5C, 0x5C, 0x5C));
    private static readonly SolidColorBrush ProblemColor = new(System.Windows.Media.Color.FromRgb(0xA8, 0x1C, 0x1C));

    /// <summary>More words than this would hide the translation behind a long list.</summary>
    private const int WordsAtFirst = 5;

    /// <summary>A text of up to this many words can itself be saved as an expression.</summary>
    private const int LongestExpression = 8;

    private readonly TranslationService _service;
    private readonly VocabularyStore _store;
    private readonly Speech _speech;
    private readonly PhraseBook _phraseBook = PhraseBook.Load();
    private readonly Settings _settings;
    private CancellationTokenSource _translation = new();
    private Rectangle? _selection;
    private string _translatedText = "";
    private IReadOnlyList<WordEntry> _words = [];

    public ResultWindow(TranslationService service, VocabularyStore store, Speech speech, Settings settings)
    {
        InitializeComponent();
        _service = service;
        _store = store;
        _speech = speech;
        _settings = settings;
        settings.Changed += ShowMode;
        SizeChanged += (_, _) => MoveToSelection();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(MoveToSelection);
        ShowMode();
    }

    /// <summary>Hides the window and waits until it is really gone, so that it does not get into the capture.</summary>
    public void HideNow()
    {
        _translation.Cancel();
        if (IsVisible)
        {
            _speech.Stop();
            Hide();
            _ = DwmFlush();
            _ = DwmFlush();
        }
    }

    public void ShowBusy(Rectangle selection)
    {
        _selection = selection;
        Clear();
        ShowStatus("Розпізнаю текст…");
        Appear();
    }

    public void ShowProblem(string message)
    {
        Clear();
        ShowStatus(message, isProblem: true);
        Appear();
    }

    public async void ShowText(string text, bool useClaude)
    {
        SourceText.Text = text;
        if (text.Length == 0)
        {
            ShowStatus("Тут не знайдено англійського тексту. Спробуйте обвести трохи ширше.", isProblem: true);
            return;
        }

        await TranslateAsync(useClaude);
    }

    public void ShowForTyping()
    {
        _selection = null;
        Clear();
        ShowStatus("Вставте або введіть англійський текст.");
        ShowEditor(true);
        Appear();
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Top + (area.Height - ActualHeight) / 3;
        SourceText.Focus();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Alt+F4 only hides the window: the program lives in the tray.
        e.Cancel = true;
        HideNow();
    }

    private void Appear()
    {
        Show();
        MoveToSelection();
        Activate();
    }

    private void Clear()
    {
        _translation.Cancel();
        SourceText.Clear();
        ShowEditor(false);
        ShowResult(null);
        ShowWords([]);
        Scroller.ScrollToTop();
        _translatedText = "";
        ShowButtons();
    }

    private void MoveToSelection()
    {
        if (_selection is not { } selection || !IsVisible)
        {
            return;
        }

        var area = System.Windows.Forms.Screen.FromRectangle(selection).WorkingArea;
        var handle = new WindowInteropHelper(this).Handle;
        // The scaling of the monitor where the text is, which can differ from where the window is now.
        var scale = GetScale(selection);
        var (left, top) = Placement.Near(
            new(selection.X, selection.Y, selection.Width, selection.Height),
            (int)Math.Ceiling(ActualWidth * scale),
            (int)Math.Ceiling(ActualHeight * scale),
            new(area.X, area.Y, area.Width, area.Height));
        SetWindowPos(handle, IntPtr.Zero, left, top, 0, 0, KeepSizeOrderAndFocus);
    }

    private double GetScale(Rectangle selection)
    {
        var center = new NativePoint(selection.X + selection.Width / 2, selection.Y + selection.Height / 2);
        const uint nearest = 2;
        return GetDpiForMonitor(MonitorFromPoint(center, nearest), 0, out var dpi, out _) == 0
            ? dpi / 96.0
            : VisualTreeHelper.GetDpi(this).DpiScaleX;
    }

    private async Task TranslateAsync(bool useClaude)
    {
        var text = SourceText.Text.Trim();
        if (text.Length == 0)
        {
            return;
        }

        _translation.Cancel();
        _translation = new CancellationTokenSource();
        _translatedText = SourceText.Text;
        ShowResult(null);
        ShowWords(_phraseBook.Find(text));
        ShowButtons();
        ShowStatus("Перекладаю…");
        try
        {
            await _service.TranslateAsync(text, useClaude, ShowUpdate, _translation.Token);
        }
        catch (OperationCanceledException)
        {
            // Another text has replaced this one, or the window was closed.
        }
    }

    private void ShowUpdate(TranslationUpdate update)
    {
        ShowResult(update.Result);
        var status = update switch
        {
            { Waiting: true } => "Безкоштовний переклад. Чекаю на Claude…",
            { Problem: { } problem, Result: not null } => $"{problem} Показано безкоштовний переклад.",
            { Problem: { } problem } => problem,
            { FromClaude: true } when !_settings.UseClaude => "Цей текст переклав Claude. Наступні будуть безкоштовні.",
            { FromClaude: true } => "Переклад Claude",
            _ => "Безкоштовний переклад буває дослівним.",
        };
        ShowStatus(status, isProblem: update.Problem is not null);
        ShowButtons(canExplain: !update.FromClaude && !update.Waiting);
    }

    private void ShowResult(TranslationResult? result)
    {
        Translation.Text = result?.Translation ?? "";
        Variants.ItemsSource = result?.Variants;
        Expressions.ItemsSource = result?.Expressions
            .Select(item => CreateRow(item.BaseForm, item.Phrase, new("вислів", item.Meaning, ""))).ToList();
        Show(TranslationPanel, result is not null);
        ShowSaveAll(result);
        Show(VariantsPanel, result?.Variants.Count > 0);
        Show(ExpressionsPanel, result?.Expressions.Count > 0);
    }

    private void ShowSaveAll(TranslationResult? result)
    {
        var text = SourceText.Text.Trim();
        var wordCount = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        var canSave = result is not null && wordCount <= LongestExpression;
        SaveAllButton.DataContext = canSave ? CreateRow(text, text, new("", result!.Translation, "")) : null;
        Show(SaveAllButton, canSave);
    }

    private SaveRow CreateRow(string term, string written, Meaning meaning) =>
        new(term, written, meaning, _store.HasMeaning(term, meaning.Translations));

    private void ShowWords(IReadOnlyList<WordEntry> words, bool all = false)
    {
        _words = words;
        // Set expressions are the hardest to guess, so they come first.
        var sorted = words.OrderByDescending(word => word.IsExpression).ToList();
        Words.ItemsSource = sorted
            .Take(all ? sorted.Count : WordsAtFirst)
            .Select(word => new WordRow(
                word.BaseForm, [.. word.Meanings.Select(meaning => CreateRow(word.BaseForm, word.Text, meaning))]))
            .ToList();
        AllWordsButton.Content = $"Показати всі ({words.Count})";
        Show(AllWordsButton, !all && words.Count > WordsAtFirst);
        Show(WordsPanel, words.Count > 0);
    }

    private void ShowEditor(bool editing)
    {
        Show(SourceEditor, editing);
        Show(SourceView, !editing);
    }

    private static void Show(UIElement element, bool visible) =>
        element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    private void ShowStatus(string status, bool isProblem = false)
    {
        Status.Text = status;
        Status.FontSize = isProblem ? 14 : 12;
        Status.Foreground = isProblem ? ProblemColor : StatusColor;
    }

    private void ShowMode()
    {
        FreeMode.IsChecked = !_settings.UseClaude;
        ClaudeMode.IsChecked = _settings.UseClaude;
    }

    private void ShowButtons(bool canExplain = false)
    {
        Show(ExplainButton, canExplain);
        RetryButton.IsEnabled = SourceText.Text.Trim().Length > 0 && SourceText.Text != _translatedText;
    }

    private async void OnModeClick(object sender, RoutedEventArgs e)
    {
        var useClaude = ClaudeMode.IsChecked == true;
        if (useClaude == _settings.UseClaude)
        {
            return;
        }

        _settings.UseClaude = useClaude;
        _settings.Save();
        await TranslateAsync(useClaude);
    }

    private async void OnExplain(object sender, RoutedEventArgs e) => await TranslateAsync(useClaude: true);

    private async void OnSay(object sender, RoutedEventArgs e)
    {
        try
        {
            await _speech.SayAsync((string)((Button)sender).Tag);
        }
        catch (Exception exception)
        {
            // Windows reports sound problems with many exception types.
            ShowStatus(
                exception is SpeechUnavailableException
                    ? exception.Message
                    : $"Не вдалося озвучити: {exception.Message}",
                isProblem: true);
        }
    }

    private async void OnSaveRow(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not SaveRow { IsSaved: false } row)
        {
            return;
        }

        row.IsSaved = true;
        var sentence = Sentences.Around(_translatedText, row.Written);
        // A word on its own is not an example of anything.
        var (example, translation) = sentence.Equals(row.Written, StringComparison.OrdinalIgnoreCase)
            ? ("", "")
            : (sentence, await TranslateSentenceAsync(sentence));
        _store.Save(new(row.Term, row.PartOfSpeech, row.Translation, row.Written, example, translation));
        ShowStatus($"Збережено до словника: {row.Term}");
    }

    private async Task<string> TranslateSentenceAsync(string sentence)
    {
        if (sentence == _translatedText.Trim())
        {
            return Translation.Text;
        }

        var translation = "";
        await _service.TranslateAsync(
            sentence, useClaude: false, update => translation = update.Result?.Translation ?? "");
        return translation;
    }

    private async void OnRetry(object sender, RoutedEventArgs e) => await TranslateAsync(_settings.UseClaude);

    private void OnEdit(object sender, RoutedEventArgs e)
    {
        ShowEditor(true);
        SourceText.Focus();
    }

    private void OnAllWords(object sender, RoutedEventArgs e) => ShowWords(_words, all: true);

    private void OnSourceChanged(object sender, TextChangedEventArgs e)
    {
        SourceLine.Text = SourceText.Text;
        ShowButtons(ExplainButton.Visibility == Visibility.Visible);
    }

    private void OnClose(object sender, ExecutedRoutedEventArgs e) => HideNow();

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        // From now on the window stays where the user puts it.
        _selection = null;
        DragMove();
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativePoint(int X, int Y);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmFlush();

    [LibraryImport("user32.dll")]
    private static partial IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(
        IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
