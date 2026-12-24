using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EngHelper.Core;
using EngHelper.Windows;
using Microsoft.Win32;

namespace EngHelper.App;

/// <summary>All saved words: search, edit, export and backup.</summary>
public partial class VocabularyWindow : Window
{
    private const string BackupFilter = "Копія словника (*.db)|*.db";

    private readonly VocabularyStore _store;
    private readonly Speech _speech;
    private readonly Action _startLesson;
    private SavedWord? _shown;
    private bool _filling;

    public VocabularyWindow(VocabularyStore store, Speech speech, Action startLesson)
    {
        InitializeComponent();
        _store = store;
        _speech = speech;
        _startLesson = startLesson;
        store.Changed += ShowWords;
        Closed += (_, _) => store.Changed -= ShowWords;
        ShowWords();
        SearchBox.Focus();
    }

    private bool IsEdited => _shown is { } word
        && (TermBox.Text != word.Term || TranslationBox.Text.ReplaceLineEndings("\n") != word.Translation
            || DefinitionBox.Text != word.Definition);

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        // Edits are kept without asking. The window stays open only when they cannot be saved.
        e.Cancel = !SaveEdits();
    }

    private void ShowWords()
    {
        var words = _store.Search(SearchBox.Text);
        var selected = _shown?.Id;
        _filling = true;
        Words.ItemsSource = words;
        Words.SelectedItem = words.FirstOrDefault(word => word.Id == selected);
        _filling = false;
        if (!IsEdited || Words.SelectedItem is null)
        {
            ShowDetails(Words.SelectedItem as SavedWord);
        }

        var statistics = _store.GetStatistics();
        EmptyText.Text = words.Count > 0 ? ""
            : statistics.Words == 0 ? "Тут будуть слова, які ви збережете кнопкою ＋ у вікні перекладу."
            : "Нічого не знайдено.";
        LessonButton.Content = statistics.Due > 0 ? $"Повторити слова ({statistics.Due})" : "Повторити слова";
        LessonButton.IsEnabled = statistics.Due > 0;
        Status.Text = $"Усього слів: {statistics.Words}. Відповідей сьогодні: {statistics.AnsweredToday}."
            + (statistics.Remembered is { } share ? $" Правильних за 30 днів: {share}%." : "");
    }

    private void ShowDetails(SavedWord? word)
    {
        _filling = true;
        _shown = word;
        Details.Visibility = word is null ? Visibility.Collapsed : Visibility.Visible;
        if (word is not null)
        {
            TermBox.Text = word.Term;
            TranslationBox.Text = word.Translation;
            DefinitionBox.Text = word.Definition;
            Schedule.Text = $"{(word.PartOfSpeech.Length > 0 ? $"{word.PartOfSpeech}, " : "")}"
                + $"збережено {word.Created.ToLocalTime():d}. "
                + (word.Due <= DateTime.UtcNow ? "Час повторити." : $"Наступне повторення: {word.Due.ToLocalTime():g}.");
            var contexts = _store.GetContexts(word.Id);
            Contexts.ItemsSource = contexts;
            ContextsTitle.Visibility = contexts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        ShowProblem(null);
        SaveButton.IsEnabled = false;
        _filling = false;
    }

    /// <returns>False when the edits cannot be saved. The message says why.</returns>
    private bool SaveEdits()
    {
        if (_shown is not { } word || !IsEdited)
        {
            return true;
        }

        try
        {
            var (term, translation, definition) = (TermBox.Text, TranslationBox.Text, DefinitionBox.Text);
            // From here the boxes hold what is in the store, so the refresh may fill them again.
            _shown = word with
            {
                Term = term, Translation = translation.ReplaceLineEndings("\n"), Definition = definition,
            };
            _store.Update(word.Id, term, translation, definition);
            return true;
        }
        catch (VocabularyException e)
        {
            _shown = word;
            ShowProblem(e.Message);
            return false;
        }
    }

    private void OnSelect(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || Words.SelectedItem is not SavedWord next)
        {
            return;
        }

        var previous = _shown;
        if (SaveEdits())
        {
            // Saving has loaded the list again, with new objects in it.
            _filling = true;
            Words.SelectedItem = Words.Items.Cast<SavedWord>().FirstOrDefault(word => word.Id == next.Id);
            _filling = false;
            ShowDetails(_store.Get(next.Id));
            Details.ScrollToTop();
        }
        else
        {
            _filling = true;
            Words.SelectedItem = Words.Items.Cast<SavedWord>().FirstOrDefault(word => word.Id == previous?.Id);
            _filling = false;
        }
    }

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        if (SaveEdits())
        {
            ShowWords();
        }
    }

    private void OnEdit(object sender, TextChangedEventArgs e)
    {
        if (!_filling)
        {
            SaveButton.IsEnabled = IsEdited;
        }
    }

    private void OnFind(object sender, ExecutedRoutedEventArgs e) => SearchBox.Focus();

    private void OnSave(object sender, ExecutedRoutedEventArgs e) => SaveEdits();

    private void OnLesson(object sender, RoutedEventArgs e)
    {
        if (SaveEdits())
        {
            _startLesson();
        }
    }

    private async void OnSay(object sender, RoutedEventArgs e)
    {
        try
        {
            await _speech.SayAsync(TermBox.Text);
        }
        catch (Exception exception)
        {
            // Windows reports sound problems with many exception types.
            ShowProblem(exception is SpeechUnavailableException
                ? exception.Message
                : $"Не вдалося озвучити: {exception.Message}");
        }
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (_shown is { } word && Ask($"Видалити «{word.Term}» разом з історією повторень?"))
        {
            _shown = null;
            _store.Delete(word.Id);
        }
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { FileName = "EngHelperAV.csv", Filter = "Таблиця (*.csv)|*.csv" };
        if (SaveEdits() && dialog.ShowDialog(this) == true)
        {
            Run(() => _store.Export(dialog.FileName), $"Слова збережено у файл {dialog.FileName}");
        }
    }

    private void OnBackUp(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { FileName = $"EngHelperAV {DateTime.Now:yyyy-MM-dd}.db", Filter = BackupFilter };
        if (SaveEdits() && dialog.ShowDialog(this) == true)
        {
            Run(() => _store.BackUp(dialog.FileName), $"Копію збережено: {dialog.FileName}");
        }
    }

    private void OnRestore(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = BackupFilter };
        if (!SaveEdits() || dialog.ShowDialog(this) != true
            || !Ask("Слова з копії замінять усі теперішні слова. Продовжити?"))
        {
            return;
        }

        // In case it was the wrong copy.
        var previous = Path.Combine(Path.GetDirectoryName(VocabularyStore.DefaultPath)!, "vocabulary-before-restore.db");
        Run(() =>
        {
            if (!string.Equals(Path.GetFullPath(dialog.FileName), previous, StringComparison.OrdinalIgnoreCase))
            {
                _store.BackUp(previous);
            }

            _shown = null;
            _store.Restore(dialog.FileName);
        }, $"Словник відновлено. Попередні слова лежать у {previous}");
    }

    private void Run(Action action, string success)
    {
        try
        {
            action();
            Status.Text = success;
        }
        catch (Exception e) when (e is VocabularyException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, e.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private bool Ask(string question) =>
        MessageBox.Show(this, question, Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            == MessageBoxResult.Yes;

    private void ShowProblem(string? message)
    {
        Problem.Text = message ?? "";
        Problem.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
