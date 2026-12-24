using System.Text.RegularExpressions;

namespace EngHelper.Core;

public static partial class Sentences
{
    /// <returns>The sentence of the text where the word or expression first occurs, on one line.</returns>
    public static string Around(string text, string written)
    {
        var sentences = End().Split(text).Select(part => Spaces().Replace(part, " ").Trim());
        return sentences.FirstOrDefault(sentence => IndexOf(sentence, written) >= 0) ?? Spaces().Replace(text, " ").Trim();
    }

    /// <returns>Where the word starts, not counting places where it is a part of another word. -1 when it is absent.</returns>
    public static int IndexOf(string sentence, string written)
    {
        var match = Regex.Match(
            sentence.Replace('’', '\''),
            $@"(?<!\p{{L}}){Regex.Escape(written.Replace('’', '\''))}(?!\p{{L}})",
            RegexOptions.IgnoreCase);
        return match.Success ? match.Index : -1;
    }

    /// <summary>After . ! or ? when a new sentence follows, and between paragraphs.</summary>
    [GeneratedRegex(@"(?<=[.!?…][""”’)]?)\s+(?=[""“‘(]?\p{Lu})|\n\s*\n")]
    private static partial Regex End();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
