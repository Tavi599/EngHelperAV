using System.Text;
using System.Text.RegularExpressions;

namespace EngHelper.Core;

/// <param name="Start">Index of the first word in the list of words.</param>
/// <param name="Words">Indices of the words that belong to the expression, without those that stand for "someone".</param>
/// <param name="Plain">The same in plain English, ready to put into the text. Null when the text should stay as it is.</param>
internal sealed record ExpressionMatch(int Start, int End, IReadOnlySet<int> Words, string BaseForm, string Hint, string Meaning, string? Plain);

/// <summary>
/// Set expressions with Ukrainian equivalents. The offline model translates them word for word, so before translation
/// they are replaced with plain English: "She was pulling my leg" becomes "She was joking with me".
/// </summary>
public sealed partial class ExpressionBook
{
    private const int LongestSlot = 3;

    /// <summary>These cannot stand for "someone" or "something" in the middle of an expression.</summary>
    private static readonly HashSet<string> NotInSlot =
        ["and", "or", "but", "not", "as", "by", "of", "from", "about", "into", "to", "in", "on", "at", "for", "with", "that", "which", "who", "if", "when", "is", "are", "was", "were"];

    /// <summary>"a", "the best" and "my" need one more word to be "someone".</summary>
    private static readonly HashSet<string> Unfinished =
        ["a", "an", "the", "my", "your", "his", "its", "our", "their", "this", "that", "very", "so", "too", "more", "no", "some", "any", "all"];

    private static readonly HashSet<string> Prepositions =
        ["of", "to", "in", "on", "at", "for", "from", "with", "about", "between", "through", "that", "who", "where", "after"];

    private readonly ILookup<string, Pattern> _patterns;

    private ExpressionBook(IEnumerable<Pattern> patterns) => _patterns = patterns.ToLookup(pattern => pattern.Parts[0].Text);

    private enum Kind
    {
        Verb,
        Noun,
        Other,
    }

    private enum PartKind
    {
        Word,
        Inflected,

        /// <summary>"someone" or "something": a pronoun or a few words.</summary>
        Someone,

        /// <summary>"one's" or "someone's": "my", "John's", "my brother's".</summary>
        Owner,

        /// <summary>"oneself": "myself".</summary>
        Self,
    }

    /// <param name="AfterComma">"out of sight, out of mind".</param>
    private sealed record Part(PartKind Kind, string Text, bool AfterComma);

    private sealed record Pattern(Kind Kind, string BaseForm, Part[] Parts, string Plain, string Meaning);

    /// <summary>What the words of the text say in the changing places of an expression.</summary>
    private sealed record Slots(int End, HashSet<int> Words, string? Someone, string? Owner, string? Self);

    public static ExpressionBook Load()
    {
        using var file = typeof(ExpressionBook).Assembly.GetManifestResourceStream("expressions.txt")!;
        using var reader = new StreamReader(file, Encoding.UTF8);
        return new(Parse(reader.ReadToEnd()));
    }

    /// <summary>All dictionary forms, for the checks of the list.</summary>
    internal IEnumerable<(string BaseForm, string Plain, string Meaning)> Entries =>
        _patterns.SelectMany(group => group).Select(pattern => (pattern.BaseForm, pattern.Plain, pattern.Meaning));

    /// <summary>Replaces the expressions with plain English where the list has it.</summary>
    /// <returns>The same text when there is nothing to replace.</returns>
    public string Simplify(string text)
    {
        var words = Words(text);
        var result = new StringBuilder();
        var done = 0;
        foreach (var match in Find(text, words).Where(match => match.Plain is not null))
        {
            var start = words[match.Start].Index;
            var plain = match.Plain!;
            if (match.Start > 0 && words[match.Start - 1] is { Value: "a" or "an" or "A" or "An" } article)
            {
                start = article.Index;
                plain = $"{article.Value[0]}{(StartsWithVowel(plain) ? "n" : "")} {plain}";
            }
            else if (char.IsUpper(text[start]) && StartsSentence(text, start))
            {
                plain = char.ToUpperInvariant(plain[0]) + plain[1..];
            }

            result.Append(text, done, start - done).Append(plain);
            done = words[match.End - 1].Index + words[match.End - 1].Length;
        }

        return result.Append(text, done, text.Length - done).ToString();
    }

    /// <returns>The Ukrainian equivalent when the text is one expression and nothing else, otherwise null.</returns>
    public string? Translate(string text)
    {
        var words = Words(text);
        // "a piece of cake" and "to give up" are also looked up as they are.
        var first = words.Count > 1 && words[0].Value.ToLowerInvariant() is "a" or "an" or "the" or "to" ? 1 : 0;
        return Find(text, words) is [var match] && match.Start <= first && match.End == words.Count && match.Words.Count == match.End - match.Start
            ? match.Meaning
            : null;
    }

    internal static MatchCollection Words(string text) => Word().Matches(text.Replace('’', '\''));

    /// <returns>The longest expression at each place, in the order of the text.</returns>
    internal IReadOnlyList<ExpressionMatch> Find(string text, MatchCollection words)
    {
        var found = new List<ExpressionMatch>();
        for (var i = 0; i < words.Count; i++)
        {
            if (FindAt(text, words, i) is { } match)
            {
                found.Add(match);
                i = match.End - 1;
            }
        }

        return found;
    }

    private ExpressionMatch? FindAt(string text, MatchCollection words, int start)
    {
        var word = words[start].Value.ToLowerInvariant();
        IEnumerable<string> keys = [word, .. WordForms.BaseForms(word), .. IsOwner(word) ? ["one's"] : Array.Empty<string>()];
        return keys.Distinct()
            .SelectMany(key => _patterns[key])
            .Select(pattern => (Pattern: pattern, Slots: Match(pattern, text, words, start)))
            .Where(item => item.Slots is not null)
            .OrderByDescending(item => item.Slots!.Words.Count)
            .Select(item => new ExpressionMatch(
                start, item.Slots!.End, item.Slots.Words, item.Pattern.BaseForm, item.Pattern.Plain, item.Pattern.Meaning,
                ToPlain(item.Pattern, item.Slots, words, start)))
            .FirstOrDefault();
    }

    private static Slots? Match(Pattern pattern, string text, MatchCollection words, int start)
    {
        return Next(0, start, new(start, [], null, null, null));

        Slots? Next(int part, int position, Slots slots)
        {
            if (part == pattern.Parts.Length)
            {
                return slots with { End = position };
            }

            var expected = pattern.Parts[part];
            if (position >= words.Count || (position > start && !AreTogether(text, words, position, expected.AfterComma)))
            {
                return null;
            }

            var word = words[position].Value.ToLowerInvariant();
            switch (expected.Kind)
            {
                case PartKind.Word when word == expected.Text:
                case PartKind.Inflected when word == expected.Text || WordForms.BaseForms(word).Contains(expected.Text):
                    return Next(part + 1, position + 1, slots with { Words = [.. slots.Words, position] });
                case PartKind.Self when Pronouns.Reflexive.Contains(word):
                    return Next(part + 1, position + 1, slots with { Self = word, Words = [.. slots.Words, position] });
                case PartKind.Owner or PartKind.Someone:
                    for (var length = 1; length <= LongestSlot && position + length <= words.Count; length++)
                    {
                        var last = position + length - 1;
                        var lastWord = words[last].Value.ToLowerInvariant();
                        if ((last > position && !AreTogether(text, words, last)) || NotInSlot.Contains(lastWord))
                        {
                            return null;
                        }

                        var written = string.Join(' ', words.Skip(position).Take(length).Select(item => item.Value));
                        // The words of "my brother's" are not a part of the expression, "my" alone is.
                        HashSet<int> own = length == 1 && (Pronouns.IsPronoun(lastWord) || lastWord.StartsWith("some", StringComparison.Ordinal)) ? [.. slots.Words, position] : slots.Words;
                        var rest = expected.Kind switch
                        {
                            PartKind.Someone when Unfinished.Contains(lastWord) => null,
                            PartKind.Someone => Next(part + 1, last + 1, slots with { Someone = written, Words = own }),
                            _ when IsOwner(lastWord) => Next(part + 1, last + 1, slots with { Owner = written, Words = own }),
                            _ => null,
                        };
                        if (rest is not null)
                        {
                            return rest;
                        }
                    }

                    return null;
                default:
                    return null;
            }
        }
    }

    private static string? ToPlain(Pattern pattern, Slots slots, MatchCollection words, int start)
    {
        if (pattern.Plain.Length == 0)
        {
            return null;
        }

        var plain = pattern.Plain.Split(' ');
        if (slots.Someone is not null && !plain.Any(word => word is "someone" or "something" or "someone's"))
        {
            // The sentence would lose the one it is about.
            return null;
        }

        if (pattern.Kind == Kind.Verb)
        {
            var form = VerbForms.Recognize(pattern.Parts[0].Text, words, start);
            var head = Array.FindIndex(plain, word => !VerbForms.IsAdverb(word));
            if (VerbForms.Make(plain[head], form, words, start) is not { } verb)
            {
                return null;
            }

            plain[head] = verb;
        }
        else if (pattern.Kind == Kind.Noun)
        {
            var head = Array.FindIndex(pattern.Parts, part => part.Kind == PartKind.Inflected);
            var isPlural = head >= 0 && !HasWord(pattern.Parts[head].Text);
            if (isPlural && plain[HeadOfNoun(plain)] is var noun && !noun.EndsWith('s'))
            {
                plain[HeadOfNoun(plain)] = VerbForms.AddS(noun);
            }
        }

        for (var i = 0; i < plain.Length; i++)
        {
            plain[i] = plain[i] switch
            {
                "someone" => slots.Someone ?? Pronouns.ToObject(slots.Owner) ?? plain[i],
                "something" => slots.Someone ?? plain[i],
                "someone's" => slots.Owner ?? Pronouns.ToOwner(slots.Someone) ?? plain[i],
                "one's" => slots.Owner ?? "their",
                "one" when slots.Owner is not null => Pronouns.ToObject(slots.Owner)!,
                "oneself" => slots.Self ?? Pronouns.ToReflexive(slots.Owner),
                _ => plain[i],
            };
        }

        return string.Join(' ', plain);

        bool HasWord(string word) => slots.Words.Any(i => words[i].Value.Equals(word, StringComparison.OrdinalIgnoreCase));
    }

    private static bool AreTogether(string text, MatchCollection words, int second, bool mayHaveComma = false)
    {
        var end = words[second - 1].Index + words[second - 1].Length;
        var gap = text.AsSpan(end, words[second].Index - end);
        if (words[second - 1].Value.EndsWith('s') && gap is ['\'' or '’', ..])
        {
            // "old wives' tale"
            gap = gap[1..];
        }

        return (mayHaveComma ? gap.TrimStart(',') : gap).IsWhiteSpace();
    }

    private static bool IsOwner(string word) =>
        Pronouns.IsOwner(word) || (word.EndsWith("'s", StringComparison.Ordinal) && !Contractions.Contains(word));

    private static readonly HashSet<string> Contractions =
        ["it's", "he's", "she's", "that's", "what's", "there's", "here's", "who's", "let's", "where's", "how's"];

    private static bool StartsWithVowel(string text) =>
        "aeiou".Contains(char.ToLowerInvariant(text[0])) && !text.StartsWith("us", StringComparison.Ordinal) && !text.StartsWith("uni", StringComparison.Ordinal);

    private static bool StartsSentence(string text, int index)
    {
        var before = text.AsSpan(0, index).TrimEnd(" \t\r\n\"“‘(");
        return before.IsEmpty || before[^1] is '.' or '!' or '?' or ':' or '…';
    }

    /// <summary>"rule" in "rule of thumb", "duck" in "sitting duck".</summary>
    private static int HeadOfNoun(string[] words)
    {
        var preposition = Array.FindIndex(words, 1, Prepositions.Contains);
        return (preposition > 0 ? preposition : words.Length) - 1;
    }

    private static IEnumerable<Pattern> Parse(string list)
    {
        var kind = Kind.Other;
        foreach (var line in list.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line[0] == '#')
            {
                continue;
            }

            if (line[0] == '[')
            {
                kind = Enum.Parse<Kind>(line[1..^1], ignoreCase: true);
                continue;
            }

            if (line.Split('|', StringSplitOptions.TrimEntries) is not [var expressions, var plain, var meaning])
            {
                throw new FormatException($"Not \"expression | plain English | Ukrainian\": {line}");
            }

            foreach (var expression in expressions.Split(';', StringSplitOptions.TrimEntries))
            {
                yield return new(kind, expression, ToParts(kind, expression), plain, meaning);
            }
        }
    }

    private static Part[] ToParts(Kind kind, string expression)
    {
        var found = Words(expression);
        var words = found.Select(word => word.Value.ToLowerInvariant()).ToArray();
        var inflected = kind switch
        {
            Kind.Verb => 0,
            Kind.Noun => HeadOfNoun(words),
            _ => -1,
        };
        return
        [
            .. words.Select((word, i) => new Part(
                word switch
                {
                    "someone" or "something" when i > 0 => PartKind.Someone,
                    "someone's" or "one's" => PartKind.Owner,
                    "oneself" => PartKind.Self,
                    _ => i == inflected ? PartKind.Inflected : PartKind.Word,
                },
                word,
                AfterComma: i > 0 && expression[found[i].Index - 2] == ',')),
        ];
    }

    [GeneratedRegex(@"\p{L}+(?:['-]\p{L}+)*")]
    private static partial Regex Word();
}
