namespace EngHelper.Core;

/// <param name="Result">The translation to show, or null when there is none.</param>
/// <param name="FromClaude">Whether Claude made this translation.</param>
/// <param name="Waiting">A better translation is on its way.</param>
/// <param name="Problem">What went wrong, for the user.</param>
public sealed record TranslationUpdate(TranslationResult? Result, bool FromClaude, bool Waiting, string? Problem);

/// <summary>
/// Shows the free translation at once. Claude is asked only when the caller says so, and when it cannot answer,
/// for example because the limit is used up, the free translation stays.
/// </summary>
public sealed class TranslationService(ITranslator offline, ITranslator claude)
{
    private readonly Dictionary<string, TranslationResult> _claudeAnswers = [];

    public async Task TranslateAsync(
        string text, bool useClaude, Action<TranslationUpdate> show, CancellationToken cancellationToken = default)
    {
        // The same text again must not spend the limit twice.
        if (useClaude && _claudeAnswers.TryGetValue(text, out var known))
        {
            show(new(known, FromClaude: true, Waiting: false, Problem: null));
            return;
        }

        var (free, freeProblem) = await TryAsync(offline, text, cancellationToken);
        show(new(free, FromClaude: false, Waiting: useClaude, freeProblem));
        if (!useClaude)
        {
            return;
        }

        var (answer, claudeProblem) = await TryAsync(claude, text, cancellationToken);
        if (answer is null)
        {
            show(new(free, FromClaude: false, Waiting: false, claudeProblem));
            return;
        }

        _claudeAnswers[text] = answer;
        show(new(answer, FromClaude: true, Waiting: false, Problem: null));
    }

    private static async Task<(TranslationResult? Result, string? Problem)> TryAsync(
        ITranslator translator, string text, CancellationToken cancellationToken)
    {
        try
        {
            var result = await translator.TranslateAsync(text, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return (result, null);
        }
        catch (TranslatorException e)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return (null, e.Message);
        }
    }
}
