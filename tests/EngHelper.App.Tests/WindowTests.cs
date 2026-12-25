using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EngHelper.Core;
using EngHelper.Windows;

namespace EngHelper.App.Tests;

/// <summary>
/// Goes from a translation to a saved word and a lesson through the real windows, and leaves a picture of each step
/// in the folder from ENGHELPER_SCREENSHOTS.
/// </summary>
public class WindowTests
{
    private const string Text =
        "After months of beating around the bush, she finally told her boss. The committee postponed the decision until March.";

    [Fact]
    public void Saves_edits_and_repeats_words() => RunOnWindowThread(() =>
    {
        var folder = Directory.CreateTempSubdirectory("enghelper-windows").FullName;
        // Not the App class: it would start the real program with the real vocabulary.
        _ = new Application
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown,
            Resources = new() { Source = new Uri("pack://application:,,,/EngHelperAV;component/Styles.xaml") },
        };
        using var speech = new Speech();
        using (var store = new VocabularyStore(Path.Combine(folder, "vocabulary.db")))
        {
            SaveFromTranslation(store, speech);
            EditInVocabulary(store, speech);
            Repeat(store, speech);
        }

        Directory.Delete(folder, recursive: true);
    });

    private static void SaveFromTranslation(VocabularyStore store, Speech speech)
    {
        var claude = new TranslationResult("Вона наважилася.", [new("beating around the bush", "говорити натяками") { BaseForm = "beat around the bush" }])
        {
            Variants = [new("Вона нарешті зізналася.", "розмовний стиль")],
        };
        var service = new TranslationService(new Fake(text => new($"[{text}]", [])), new Fake(_ => claude));
        var window = new ResultWindow(service, store, speech, new Settings());

        window.ShowBusy(new(200, 200, 300, 40));
        window.ShowText("Graphs of the form", useClaude: false);
        WaitFor(() => window.Translation.Text.Length > 0);
        Save(window, "short");
        Assert.Equal(Visibility.Visible, window.SaveAllButton.Visibility);

        // With an English voice it plays, without one it explains how to add one. Neither may stop the program.
        Assert.Equal("Graphs of the form", window.SayButton.Tag);
        Click(window.SayButton);
        Assert.Equal(["graph", "form"], Buttons(window.Words).Where(b => b.Tag is string).Select(b => (string)b.Tag));

        window.ShowBusy(new(200, 200, 300, 40));
        window.ShowText(Text, useClaude: false);
        WaitFor(() => window.Translation.Text.Length > 0);
        Assert.Equal(Visibility.Collapsed, window.SaveAllButton.Visibility);
        Click(SaveButtons(window.Words).First());
        WaitFor(() => store.Search().Count == 1);
        Save(window, "saved");

        var word = Assert.Single(store.Search());
        Assert.Equal("beat around the bush", word.Term);
        var context = Assert.Single(store.GetContexts(word.Id));
        Assert.Equal("After months of beating around the bush, she finally told her boss.", context.Sentence);
        Assert.Equal($"[{context.Sentence}]", context.Translation);
        Assert.False(SaveButtons(window.Words).First().IsEnabled);

        window.ShowText(Text, useClaude: true);
        WaitFor(() => window.Translation.Text == claude.Translation);
        Save(window, "claude");
        Click(Buttons(window.Expressions).Single());
        WaitFor(() => window.Status.Text.Contains("beat around the bush"));
        Assert.Contains("говорити натяками", Assert.Single(store.Search()).Translation);
        window.HideNow();
    }

    private static void EditInVocabulary(VocabularyStore store, Speech speech)
    {
        var form = store.Save(new("form", "іменник", "форма", "form", "Fill in the form.", "Заповніть форму."));
        var window = new VocabularyWindow(store, speech, () => { });
        window.Show();
        Pump();
        store.Save(new("told", "дієслово", "сказала"));
        Pump();
        Assert.Equal(3, window.Words.Items.Count);

        window.Words.SelectedItem = window.Words.Items.Cast<SavedWord>().Single(word => word.Id == form);
        window.DefinitionBox.Text = "Папір, який треба заповнити";
        Save(window, "vocabulary");
        window.Words.SelectedItem = window.Words.Items.Cast<SavedWord>().Single(word => word.Term == "told");
        Assert.Equal("Папір, який треба заповнити", store.Get(form)!.Definition);
        Assert.Equal(((SavedWord)window.Words.SelectedItem).Term, window.TermBox.Text);

        window.TermBox.Text = "form";
        window.Close();
        Assert.True(window.IsVisible, "An edit that cannot be saved must keep the window open.");
        Assert.Equal(Visibility.Visible, window.Problem.Visibility);
        window.TermBox.Text = "changed";
        window.SearchBox.Text = "заповн";
        Assert.Single(window.Words.Items);
        Assert.NotNull(store.Find("changed"));
        window.Close();
        Assert.False(window.IsVisible);
    }

    private static void Repeat(VocabularyStore store, Speech speech)
    {
        var window = new LessonWindow(store, speech);
        window.Show();
        Pump();
        Save(window, "question");
        for (var i = 0; i < 3; i++)
        {
            Click(window.ShowButton);
            if (i == 0)
            {
                Save(window, "answer");
            }

            Click((Button)window.AnswerButtons.Children[3]);
        }

        Save(window, "end");
        Assert.Equal(Visibility.Visible, window.CloseButton.Visibility);
        Assert.Equal((0, 3), (store.GetStatistics().Due, store.GetStatistics().AnsweredToday));
        Click(window.CloseButton);
        Assert.False(window.IsVisible);

        new SettingsWindow(new Settings(), () => null).Show();
        Pump();
    }

    private static void Click(Button button)
    {
        Assert.True(button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump();
    }

    private static IEnumerable<Button> SaveButtons(DependencyObject parent) =>
        Buttons(parent).Where(button => button.DataContext is SaveRow);

    private static IEnumerable<Button> Buttons(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            foreach (var button in child is Button found ? [found] : Buttons(child))
            {
                yield return button;
            }
        }
    }

    private static void Save(Window window, string name)
    {
        Pump();
        if (Environment.GetEnvironmentVariable("ENGHELPER_SCREENSHOTS") is not { Length: > 0 } folder)
        {
            return;
        }

        const int scale = 2;
        var content = (FrameworkElement)window.Content;
        var image = new RenderTargetBitmap(
            (int)content.ActualWidth * scale, (int)content.ActualHeight * scale, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        image.Render(content);
        Directory.CreateDirectory(folder);
        using var file = File.Create(Path.Combine(folder, $"{name}.png"));
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
        encoder.Save(file);
    }

    private static void WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out");
            Pump();
            Thread.Sleep(10);
        }

        Pump();
    }

    /// <summary>Lets the windows do everything they have waiting.</summary>
    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void RunOnWindowThread(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            try
            {
                test();
            }
            catch (Exception e)
            {
                failure = e;
            }

            Dispatcher.CurrentDispatcher.InvokeShutdown();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            ExceptionDispatchInfo.Throw(failure);
        }
    }

    private sealed class Fake(Func<string, TranslationResult> answer) : ITranslator
    {
        public Task<TranslationResult> TranslateAsync(string text, CancellationToken cancellationToken = default) =>
            Task.FromResult(answer(text));
    }
}
