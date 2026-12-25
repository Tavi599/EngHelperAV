using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EngHelper.Core;

/// <param name="PartOfSpeech">In Ukrainian.</param>
/// <param name="Translations">Ukrainian words separated by commas.</param>
/// <param name="Sense">When this meaning applies, in English. Empty when the dictionary does not say.</param>
public sealed record Meaning(string PartOfSpeech, string Translations, string Sense);

/// <param name="Text">The word or set expression as it is written in the text.</param>
/// <param name="BaseForm">Its dictionary form.</param>
public sealed record WordEntry(string Text, string BaseForm, IReadOnlyList<Meaning> Meanings)
{
    public bool IsExpression => BaseForm.Contains(' ') && !IsExplanation;

    /// <summary>The dictionary has no translation, only a definition that was translated by a machine.</summary>
    public bool IsExplanation { get; init; }
}

/// <summary>Finds the words and set expressions of a text in the dictionary that comes with the program.</summary>
public sealed partial class PhraseBook
{
    private const int LongestPhrase = 11;

    /// <summary>These words have little meaning of their own, so in a longer text they would only be in the way.</summary>
    private static readonly HashSet<string> MinorKinds =
        ["determiner", "preposition", "pronoun", "conjunction", "particle", "auxiliary", "contraction"];

    private static readonly HashSet<string> MinorWords =
        ["be", "am", "is", "are", "was", "were", "been", "being", "have", "has", "had", "do", "does", "did", 
         "will", "would", "can", "could", "shall", "should", "may", "might", "must", "not", "to", "as"];

    private static readonly Dictionary<string, string> Kinds = new()
    {
        ["noun"] = "іменник",
        ["verb"] = "дієслово",
        ["adjective"] = "прикметник",
        ["adverb"] = "прислівник",
        ["proper noun"] = "власна назва",
        ["abbreviation"] = "скорочення",
        ["interjection"] = "вигук",
        ["preposition"] = "прийменник",
        ["pronoun"] = "займенник",
        ["conjunction"] = "сполучник",
        ["numeral"] = "числівник",
        ["determiner"] = "означник",
        ["proverb"] = "прислів'я",
        ["particle"] = "частка",
        ["phrase"] = "вислів",
        ["prepositional phrase"] = "вислів",
    };

    private readonly Dictionary<string, string[][]> _entries;
    private readonly Dictionary<string, string[]> _definitions;
    private readonly ExpressionBook _expressions;

    private PhraseBook(
        Dictionary<string, string[][]> entries, Dictionary<string, string[]> definitions, ExpressionBook expressions) =>
        (_entries, _definitions, _expressions) = (entries, definitions, expressions);

    public static PhraseBook Load() => Load(ExpressionBook.Load());

    public static PhraseBook Load(ExpressionBook expressions) => new(
        Read<Dictionary<string, string[][]>>("en-uk.json.gz"),
        Read<Dictionary<string, string[]>>("definitions.json.gz"),
        expressions);

    private static T Read<T>(string name)
    {
        using var file = typeof(PhraseBook).Assembly.GetManifestResourceStream(name)!;
        using var json = new GZipStream(file, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<T>(json)!;
    }

    /// <returns>Each word or expression once, in the order of the text.</returns>
    public IReadOnlyList<WordEntry> Find(string text)
    {
        var words = ExpressionBook.Words(text);
        var expressions = _expressions.Find(text, words).ToDictionary(match => match.Start);
        var taken = new HashSet<int>();
        var found = new List<WordEntry>();
        var seen = new HashSet<string>();

        for (var i = 0; i < words.Count;)
        {
            if (taken.Contains(i))
            {
                i++;
                continue;
            }

            var (entry, length) = FindLongest(text, words, i, taken);
            if (Enumerable.Range(i + 1, length - 1).Select(expressions.GetValueOrDefault).FirstOrDefault(next => next?.Words.Count >= length) is { } inside)
            {
                // "were bored to tears" is "be" and "bored to tears", not "be bored" and "to tears".
                (entry, length) = FindLongest(text, words, i, inside.Words);
            }

            if (expressions.TryGetValue(i, out var expression) && expression.Words.Count >= length)
            {
                // The words that stand for "someone" are looked up on their own.
                taken.UnionWith(expression.Words);
                length = 1;
                var (written, _) = Take(text, words, i, expression.End - i);
                entry = new(written, expression.BaseForm, [new(Kinds["phrase"], expression.Meaning, expression.Hint)]);
            }
            else if (FindExplanation(text, words, i, entry is null ? 1 : length + 1, taken) is { } explanation)
            {
                // It does not replace the words, because their translations are more reliable.
                found.AddRange(seen.Add(explanation.BaseForm) ? [explanation] : []);
            }

            if (entry is not null && (words.Count == 1 || !IsMinor(entry)) && seen.Add(entry.BaseForm))
            {
                found.Add(entry);
            }

            i += length;
        }

        return found;
    }

    private WordEntry? FindExplanation(string text, MatchCollection words, int start, int shortest, IReadOnlySet<int> taken)
    {
        for (var length = PhraseLength(text, words, start, taken); length >= shortest; length--)
        {
            var (written, parts) = Take(text, words, start, length);
            if (FindBaseForm(parts, _definitions.ContainsKey) is { } key)
            {
                var item = _definitions[key];
                return new(written, key, [new(Kinds.GetValueOrDefault(item[0], ""), item[1], $"машинний переклад тлумачення: {item[2]}")]) { IsExplanation = true };
            }
        }

        return null;
    }

    private static (string Written, string[] Parts) Take(string text, MatchCollection words, int start, int length)
    {
        var last = words[start + length - 1];
        return (
            CollapseSpaces().Replace(text[words[start].Index..(last.Index + last.Length)], " "),
            [.. words.Skip(start).Take(length).Select(word => word.Value.ToLowerInvariant())]);
    }

    private (WordEntry? Entry, int Length) FindLongest(string text, MatchCollection words, int start, IReadOnlySet<int> taken)
    {
        for (var length = PhraseLength(text, words, start, taken); length > 0; length--)
        {
            var (written, parts) = Take(text, words, start, length);
            if ((FindName(written, words.Count == length || !StartsSentence(text, words[start].Index)) ?? FindBaseForm(parts, _entries.ContainsKey))
                is { } key)
            {
                return (new(written, key, ToMeanings(_entries[key])), length);
            }
        }

        return (null, 1);
    }

    /// <returns>How many words follow each other with only spaces between them.</returns>
    private static int PhraseLength(string text, MatchCollection words, int start, IReadOnlySet<int> taken)
    {
        var length = 1;
        while (length < LongestPhrase && start + length < words.Count && !taken.Contains(start + length))
        {
            var previous = words[start + length - 1];
            var gap = text.AsSpan(previous.Index + previous.Length, words[start + length].Index - previous.Index - previous.Length);
            if (!gap.IsWhiteSpace())
            {
                break;
            }

            length++;
        }

        return length;
    }

    /// <summary>"March" is a month, "march" is not. At the start of a sentence the capital letter says nothing.</summary>
    private string? FindName(string written, bool capitalCounts) =>
        char.IsUpper(written[0]) && _entries.ContainsKey(written)
            && (capitalCounts || !_entries.ContainsKey(written.ToLowerInvariant()))
            ? written
            : null;

    private static bool StartsSentence(string text, int index)
    {
        var before = text.AsSpan(0, index).TrimEnd(" \t\r\n\"“‘(");
        return before.IsEmpty || before[^1] is '.' or '!' or '?' or ':' or '…';
    }

    /// <summary>In an expression only one word usually changes its form: "gave up", "bank loans".</summary>
    private static string? FindBaseForm(string[] parts, Func<string, bool> isKnown)
    {
        var phrase = string.Join(' ', parts);
        if (isKnown(phrase) && !IsPlainArticle(parts))
        {
            return phrase;
        }

        for (var i = 0; i < parts.Length; i++)
        {
            foreach (var form in WordForms.BaseForms(parts[i]))
            {
                var candidate = string.Join(' ', [.. parts[..i], form, .. parts[(i + 1)..]]);
                if (isKnown(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    /// <summary>"The end" has an entry for its slang meaning, but in a text it is nearly always just "end".</summary>
    private static bool IsPlainArticle(string[] parts) => parts.Length == 2 && parts[0] is "the";

    private bool IsMinor(WordEntry entry) =>
        !entry.IsExpression
        && !entry.IsExplanation
        && (MinorWords.Contains(entry.BaseForm) || (_entries.TryGetValue(entry.BaseForm, out var items) && MinorKinds.Contains(items[0][0])));

    /// <summary>Meanings that the dictionary does not tell apart go on one line.</summary>
    private static Meaning[] ToMeanings(string[][] items) =>
    [
        .. items
            .Select(item => (Kind: Kinds.GetValueOrDefault(item[0], ""), Text: item[1], Sense: item.Length > 2 ? item[2] : ""))
            .GroupBy(item => (item.Kind, item.Sense))
            .Select(group => new Meaning(group.Key.Kind, string.Join(", ", group.Select(item => item.Text)), group.Key.Sense)),
    ];

    [GeneratedRegex(@"\s+")]
    private static partial Regex CollapseSpaces();
}
