namespace EngHelper.Core;

/// <summary>Translates English text into Ukrainian.</summary>
public interface ITranslator
{
    Task<TranslationResult> TranslateAsync(string text, CancellationToken cancellationToken = default);
}

/// <param name="Expressions">Set expressions found in the text. Empty when the translator cannot find them.</param>
public sealed record TranslationResult(string Translation, IReadOnlyList<Expression> Expressions)
{
    /// <summary>Other ways to translate the whole text. Empty when the translator gives only one.</summary>
    public IReadOnlyList<Variant> Variants { get; init; } = [];
}

/// <param name="Note">When to choose this translation, in Ukrainian.</param>
public sealed record Variant(string Translation, string Note);

/// <param name="Phrase">The expression as it is written in the text.</param>
/// <param name="Meaning">What it means here, in Ukrainian.</param>
public sealed record Expression(string Phrase, string Meaning)
{
    /// <summary>The dictionary form: "bite the bullet" for "bit the bullet".</summary>
    public string BaseForm { get; init; } = Phrase;
}

public enum TranslatorProblem
{
    NotInstalled,
    NotSignedIn,
    LimitReached,
    Failed,
}

public sealed class TranslatorException(TranslatorProblem problem, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public TranslatorProblem Problem { get; } = problem;
}
