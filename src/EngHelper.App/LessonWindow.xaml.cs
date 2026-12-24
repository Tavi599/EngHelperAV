using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EngHelper.Core;
using EngHelper.Windows;

namespace EngHelper.App;

/// <summary>Asks the words that are due, one at a time.</summary>
public partial class LessonWindow : Window
{
    private readonly VocabularyStore _store;
    private readonly Speech _speech;
    private readonly Lesson _lesson;

    public LessonWindow(VocabularyStore store, Speech speech)
    {
        InitializeComponent();
        _store = store;
        _speech = speech;
        _lesson = new Lesson(store);
        ShowQuestion();
    }

    private bool IsAnswerShown => AnswerPanel.Visibility == Visibility.Visible;

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        SaveDefinition();
        base.OnClosing(e);
    }

    private void ShowQuestion()
    {
        var question = _lesson.Current;
        Show(AnswerPanel, false);
        Show(AnswerButtons, false);
        Show(ShowButton, question is not null);
        Show(CloseButton, question is null);
        if (question is null)
        {
            ShowEnd();
            return;
        }

        LeftText.Text = $"Залишилося: {_lesson.Left}";
        Task.Text = question.Kind switch
        {
            QuestionKind.Recall => "Згадайте англійське слово",
            QuestionKind.FillGap => "Яке слово пропущено?",
            _ => "Згадайте значення",
        };
        Prompt.Text = question.Prompt;
        Hint.Text = question.Hint;
        Show(Hint, question.Hint.Length > 0);
        Show(SoundProblem, false);

        var word = question.Word;
        Term.Text = word.Term;
        Show(Term, question.Kind != QuestionKind.Recognize);
        Meaning.Text = word.Translation;
        Definition.Text = word.Definition;
        Sentence.Text = question.Context?.Sentence ?? "";
        SentenceTranslation.Text = question.Context?.Translation ?? "";
        DefinitionBox.Clear();
        Show(Definition, word.Definition.Length > 0);
        Show(Sentence, Sentence.Text.Length > 0);
        Show(SentenceTranslation, SentenceTranslation.Text.Length > 0);
        // On the first meeting there is enough to do without it.
        Show(DefinitionEditor, word.Definition.Length == 0 && word.ReviewCount > 0);
        ShowButton.Focus();
    }

    private void ShowEnd()
    {
        var statistics = _store.GetStatistics();
        LeftText.Text = "";
        Task.Text = "";
        Prompt.Text = _lesson.Answered > 0 ? "На сьогодні все" : "Зараз повторювати нічого";
        Show(Hint, true);
        Hint.Text = _lesson.Answered > 0
            ? $"Відповідей: {_lesson.Answered}. Правильних за 30 днів: {statistics.Remembered}%."
            : "Збережіть слова кнопкою ＋ у вікні перекладу.";
        CloseButton.Focus();
    }

    private void ShowAnswer()
    {
        Show(AnswerPanel, true);
        Show(AnswerButtons, true);
        Show(ShowButton, false);
        // The answer has the same sentence with its translation, and the same meaning.
        Show(Hint, false);
        // This is the most common answer, so Enter gives it.
        AnswerButtons.Children[2].Focus();
    }

    private void Give(Answer answer)
    {
        SaveDefinition();
        try
        {
            _lesson.Answer(answer);
        }
        catch (VocabularyException)
        {
            // The word was deleted in the vocabulary window while it was on the screen.
            _lesson.Skip();
        }

        ShowQuestion();
    }

    private void SaveDefinition()
    {
        // Read the word again: it may have been edited in the vocabulary window meanwhile.
        if (DefinitionBox.Text.Trim().Length > 0 && _lesson.Current is { } question
            && _store.Get(question.Word.Id) is { } word)
        {
            _store.Update(word.Id, word.Term, word.Translation, DefinitionBox.Text);
            DefinitionBox.Clear();
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (IsAnswerShown && !DefinitionBox.IsKeyboardFocusWithin && ToAnswer(e.Key) is { } answer)
        {
            e.Handled = true;
            Give(answer);
        }
    }

    private static Answer? ToAnswer(Key key) => key switch
    {
        Key.D1 or Key.NumPad1 => Answer.Forgot,
        Key.D2 or Key.NumPad2 => Answer.Hard,
        Key.D3 or Key.NumPad3 => Answer.Good,
        Key.D4 or Key.NumPad4 => Answer.Easy,
        _ => null,
    };

    private void OnShow(object sender, RoutedEventArgs e) => ShowAnswer();

    private void OnAnswer(object sender, RoutedEventArgs e) =>
        Give(Enum.Parse<Answer>((string)((Button)sender).Tag));

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private async void OnSay(object sender, RoutedEventArgs e)
    {
        try
        {
            await _speech.SayAsync(Term.Text);
        }
        catch (Exception exception)
        {
            // Windows reports sound problems with many exception types. The lesson goes on without sound.
            SoundProblem.Text = exception is SpeechUnavailableException
                ? exception.Message
                : $"Не вдалося озвучити: {exception.Message}";
            Show(SoundProblem, true);
        }
    }

    private static void Show(UIElement element, bool visible) =>
        element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
}
