namespace EngHelper.Core;

public enum QuestionKind
{
    /// <summary>The English word in its sentence: remember the meaning.</summary>
    Recognize,

    /// <summary>The Ukrainian translation: remember the English word.</summary>
    Recall,

    /// <summary>The sentence without the word: remember what was there.</summary>
    FillGap,
}

/// <param name="Prompt">What to show before the answer.</param>
/// <param name="Hint">A smaller text under it, or empty.</param>
public sealed record Question(SavedWord Word, QuestionKind Kind, string Prompt, string Hint, WordContext? Context);

/// <summary>One sitting: asks the words that are due and brings back the ones that need it again soon.</summary>
public sealed class Lesson
{
    private const string Gap = "_____";

    /// <summary>A word due within this time is asked again in the same sitting instead of making the user wait.</summary>
    private static readonly TimeSpan SameSitting = TimeSpan.FromMinutes(20);

    private readonly VocabularyStore _store;
    private readonly Queue<long> _queue;

    public Lesson(VocabularyStore store, DateTime? now = null)
    {
        _store = store;
        _queue = new(store.GetDue(now).Select(word => word.Id));
        MoveToNext();
    }

    /// <summary>Null when the sitting is over.</summary>
    public Question? Current { get; private set; }

    /// <summary>Including the current one.</summary>
    public int Left => _queue.Count + (Current is null ? 0 : 1);

    public int Answered { get; private set; }

    /// <returns>When the word comes back, UTC.</returns>
    public DateTime Answer(Answer answer, DateTime? now = null)
    {
        var word = Current?.Word ?? throw new InvalidOperationException("The sitting is over.");
        var time = now ?? DateTime.UtcNow;
        var due = _store.Review(word.Id, answer, time);
        if (due - time.ToUniversalTime() <= SameSitting)
        {
            _queue.Enqueue(word.Id);
        }

        Answered++;
        MoveToNext();
        return due;
    }

    /// <summary>Goes on without an answer, for example when the word has been deleted meanwhile.</summary>
    public void Skip() => MoveToNext();

    private void MoveToNext()
    {
        Current = null;
        while (Current is null && _queue.TryDequeue(out var id))
        {
            // Read it again: the user may have edited or deleted the word since the start.
            if (_store.Get(id) is { } word)
            {
                Current = CreateQuestion(word, _store.GetContexts(id));
            }
        }
    }

    internal static Question CreateQuestion(SavedWord word, IReadOnlyList<WordContext> contexts)
    {
        // Another sentence each time, so that the word is learned and not the sentence.
        var context = contexts.Count == 0 ? null : contexts[word.ReviewCount % contexts.Count];
        var kind = (QuestionKind)(word.ReviewCount % 3);
        if (kind == QuestionKind.FillGap)
        {
            if (context is not null && HideWord(context) is { } sentence)
            {
                return new(word, kind, sentence, word.ShortTranslation, context);
            }

            kind = QuestionKind.Recall;
        }

        // A word saved without a translation can only be asked by its own spelling.
        return kind == QuestionKind.Recall && word.Translation.Length > 0
            ? new(word, kind, word.ShortTranslation, word.PartOfSpeech, context)
            : new(word, QuestionKind.Recognize, word.Term, context?.Sentence ?? "", context);
    }

    private static string? HideWord(WordContext context)
    {
        var start = context.Written.Length == 0 ? -1 : Sentences.IndexOf(context.Sentence, context.Written);
        return start < 0
            ? null
            : context.Sentence[..start] + Gap + context.Sentence[(start + context.Written.Length)..];
    }
}
