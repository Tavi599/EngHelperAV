namespace EngHelper.Core;

/// <summary>
/// Translates set expressions by their meaning and leaves the rest to another translator. The word-for-word translation
/// stays as a variant, because sometimes the words are meant literally.
/// </summary>
public sealed class ExpressionTranslator(ITranslator inner, ExpressionBook expressions) : ITranslator
{
    public async Task<TranslationResult> TranslateAsync(string text, CancellationToken cancellationToken = default)
    {
        var literal = await inner.TranslateAsync(text, cancellationToken);
        if (expressions.Translate(text) is { } equivalent)
        {
            return WithLiteral(equivalent);
        }

        var plain = expressions.Simplify(text);
        return plain == text ? literal : WithLiteral((await inner.TranslateAsync(plain, cancellationToken)).Translation);

        TranslationResult WithLiteral(string translation) =>
            translation == literal.Translation ? literal : literal with
            {
                Translation = translation,
                Variants = [new(literal.Translation, "дослівно, якщо вислів ужито в прямому значенні")],
            };
    }
}
