using System.Drawing;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using EngHelper.Core;
using EngHelper.Windows;
using Microsoft.Data.Sqlite;

namespace EngHelper.App;

/// <summary>Lives in the tray, waits for the hotkeys and takes the text from the screen to the translation.</summary>
public partial class App : Application
{
    private readonly Mutex _singleInstance = new(false, @"Local\EngHelperAV");
    private readonly HttpClient _http = new();
    private readonly Settings _settings = Settings.Load();
    private GlobalHotkeys _hotkeys = null!;
    private OfflineTranslator _offline = null!;
    private ResultWindow _result = null!;
    private TrayIcon _tray = null!;
    private VocabularyStore _store = null!;
    private Speech _speech = null!;
    private VocabularyWindow? _vocabulary;
    private LessonWindow? _lesson;
    private DispatcherTimer _reminder = null!;
    private WindowsOcr? _ocr;
    private bool _selecting;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Log.Write($"Started {Environment.ProcessPath}");
        // An end without any of these notes means that something else stopped the process.
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Write($"Crashed: {args.ExceptionObject}");
        SessionEnding += (_, args) => Log.Write($"Windows is closing: {args.ReasonSessionEnding}");
        if (!IsFirstInstance())
        {
            MessageBox.Show("EngHelperAV вже працює. Його значок є в треї, біля годинника.", "EngHelperAV");
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnUnhandledException;
        try
        {
            _store = new VocabularyStore(VocabularyStore.DefaultPath);
        }
        catch (VocabularyException exception)
        {
            MessageBox.Show($"{exception.Message}\n\nФайл: {VocabularyStore.DefaultPath}", "EngHelperAV");
            Shutdown();
            return;
        }

        _speech = new Speech();
        var model = new OfflineModel(OfflineModel.DefaultFolder, _http);
        _offline = new OfflineTranslator(model);
        var service = new TranslationService(
            new ExpressionTranslator(_offline, ExpressionBook.Load()), new ClaudeCodeTranslator(ClaudeCodeLocator.Find()));

        _result = new ResultWindow(service, _store, _speech, _settings);
        _tray = new TrayIcon(_settings);
        _tray.CaptureRequested += () => Capture(_settings.UseClaude);
        _tray.TextRequested += _result.ShowForTyping;
        _tray.LessonRequested += ShowLesson;
        _tray.VocabularyRequested += ShowVocabulary;
        _tray.SettingsRequested += ShowSettings;
        _tray.ExitRequested += () =>
        {
            Log.Write("Closed from the tray menu");
            Shutdown();
        };

        _hotkeys = new GlobalHotkeys();
        var problem = RegisterHotkeys();
        _tray.Notify(problem ?? $"Натисніть {_settings.Capture} і обведіть англійський текст.");

        _reminder = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
        _reminder.Tick += (_, _) => RemindOfWords();
        _reminder.Start();
        _store.Changed += ShowDue;
        ShowDue();

        await WarmUpAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Write("Exit");
        _tray?.Dispose();
        _hotkeys?.Dispose();
        _offline?.Dispose();
        _speech?.Dispose();
        _store?.Dispose();
        _http.Dispose();
        _singleInstance.Dispose();
        base.OnExit(e);
    }

    private bool IsFirstInstance()
    {
        try
        {
            return _singleInstance.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            return true;
        }
    }

    /// <summary>Loads the model now, so that the first translation is as fast as the next ones.</summary>
    private async Task WarmUpAsync()
    {
        try
        {
            await _offline.TranslateAsync("Hello.");
        }
        catch (TranslatorException e)
        {
            _tray.Notify(e.Message);
        }
    }

    /// <returns>What to tell the user when a hotkey is taken by another program, otherwise null.</returns>
    private string? RegisterHotkeys()
    {
        _hotkeys.Clear();
        List<Hotkey> taken = [];
        if (!_hotkeys.TryAdd(_settings.Capture, () => Capture(_settings.UseClaude)))
        {
            taken.Add(_settings.Capture);
        }

        if (!_hotkeys.TryAdd(_settings.CaptureWithClaude, () => Capture(useClaude: true)))
        {
            taken.Add(_settings.CaptureWithClaude);
        }

        return taken.Count == 0
            ? null
            : $"Клавіші {string.Join(" і ", taken)} зайняті іншою програмою. Виберіть інші в налаштуваннях.";
    }

    private void ShowVocabulary()
    {
        if (_vocabulary is null)
        {
            _vocabulary = new VocabularyWindow(_store, _speech, ShowLesson);
            _vocabulary.Closed += (_, _) => _vocabulary = null;
            _vocabulary.Show();
        }

        BringToFront(_vocabulary);
    }

    private void ShowLesson()
    {
        if (_lesson is null)
        {
            _lesson = new LessonWindow(_store, _speech);
            _lesson.Closed += (_, _) => _lesson = null;
            _lesson.Show();
        }

        BringToFront(_lesson);
    }

    private static void BringToFront(Window window)
    {
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    private void ShowDue() => _tray.ShowDue(_store.GetStatistics().Due);

    private void RemindOfWords()
    {
        ShowDue();
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (!_settings.Remind || _settings.LastReminder == today || _lesson is not null)
        {
            return;
        }

        // Words saved today are still fresh, so they are no reason to interrupt.
        var count = _store.GetDue().Count(word => word.Created.ToLocalTime().Date < DateTime.Today);
        if (count > 0)
        {
            _settings.LastReminder = today;
            _settings.Save();
            _tray.Notify($"Час повторити слова: {count}. Натисніть, щоб почати.", ShowLesson);
        }
    }

    /// <summary>For example, the disk is full. The program goes on, because the translation still works.</summary>
    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (e.Exception is SqliteException exception)
        {
            e.Handled = true;
            MessageBox.Show($"Не вдалося записати словник: {exception.Message}", "EngHelperAV");
        }
    }

    private void ShowSettings()
    {
        // The hotkeys are off meanwhile, so that they can be typed into the window.
        _hotkeys.Clear();
        new SettingsWindow(_settings, RegisterHotkeys).ShowDialog();
        if (RegisterHotkeys() is { } problem)
        {
            _tray.Notify(problem);
        }

        _tray.Refresh();
    }

    private async void Capture(bool useClaude)
    {
        if (_selecting)
        {
            Log.Write("Ignored: a selection is already open");
            return;
        }

        _selecting = true;
        try
        {
            _result.HideNow();
            using var screen = ScreenCapture.TakeAll();
            Log.Write($"Screen captured: {screen.Bounds}");
            Rectangle? selected;
            using (var overlay = new SelectionOverlay(screen))
            {
                selected = overlay.SelectArea();
            }

            Log.Write(selected is null ? "Selection cancelled" : $"Selected {selected.Value.Size}");
            if (selected is not { } area)
            {
                return;
            }

            _result.ShowBusy(area);
            using var image = screen.Crop(area);
            _ocr ??= new WindowsOcr();
            var text = await _ocr.RecognizeAsync(image);
            Log.Write($"Recognized {text.Length} characters");
            _result.ShowText(text, useClaude);
        }
        catch (Exception e)
        {
            // Screen capture and the Windows recognizer report problems with many exception types.
            Log.Write($"Failed: {e.GetType().Name} {e.HResult:X8} {e.Message}");
            _result.ShowProblem(e is OcrUnavailableException ? e.Message : $"Не вдалося розпізнати текст: {e.Message}");
        }
        finally
        {
            _selecting = false;
        }
    }
}
