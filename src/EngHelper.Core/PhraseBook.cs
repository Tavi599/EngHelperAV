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
    public bool IsExpression => BaseForm.Contains(' ');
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

    private PhraseBook(Dictionary<string, string[][]> entries) => _entries = entries;

    public static PhraseBook Load()
    {
        using var file = typeof(PhraseBook).Assembly.GetManifestResourceStream("en-uk.json.gz")!;
        using var json = new GZipStream(file, CompressionMode.Decompress);
        return new PhraseBook(JsonSerializer.Deserialize<Dictionary<string, string[][]>>(json)!);
    }

    /// <returns>Each word or expression once, in the order of the text.</returns>
    public IReadOnlyList<WordEntry> Find(string text)
    {
        var words = Word().Matches(text.Replace('’', '\''));
        var found = new List<WordEntry>();
        var seen = new HashSet<string>();

        for (var i = 0; i < words.Count;)
        {
            var (entry, length) = FindLongest(text, words, i);
            if (entry is not null && (words.Count == 1 || !IsMinor(entry)) && seen.Add(entry.BaseForm))
            {
                found.Add(entry);
            }

            i += length;
        }

        return found;
    }

    private (WordEntry? Entry, int Length) FindLongest(string text, MatchCollection words, int start)
    {
        for (var length = PhraseLength(text, words, start); length > 0; length--)
        {
            var last = words[start + length - 1];
            var parts = words.Skip(start).Take(length).Select(word => word.Value.ToLowerInvariant()).ToArray();
            var written = CollapseSpaces().Replace(text[words[start].Index..(last.Index + last.Length)], " ");
            if ((FindName(written, words.Count == length || !StartsSentence(text, words[start].Index)) ?? FindBaseForm(parts))
                is { } key)
            {
                return (new(written, key, ToMeanings(_entries[key])), length);
            }
        }

        return (null, 1);
    }

    /// <returns>How many words follow each other with only spaces between them.</returns>
    private static int PhraseLength(string text, MatchCollection words, int start)
    {
        var length = 1;
        while (length < LongestPhrase && start + length < words.Count)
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
    private string? FindBaseForm(string[] parts)
    {
        var phrase = string.Join(' ', parts);
        if (_entries.ContainsKey(phrase) && !IsPlainArticle(parts))
        {
            return phrase;
        }

        for (var i = 0; i < parts.Length; i++)
        {
            foreach (var form in WordForms.BaseForms(parts[i]))
            {
                var candidate = string.Join(' ', [.. parts[..i], form, .. parts[(i + 1)..]]);
                if (_entries.ContainsKey(candidate))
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
        && (MinorWords.Contains(entry.BaseForm) || MinorKinds.Contains(_entries[entry.BaseForm][0][0]));

    /// <summary>Meanings that the dictionary does not tell apart go on one line.</summary>
    private static Meaning[] ToMeanings(string[][] items) =>
    [
        .. items
            .Select(item => (Kind: Kinds.GetValueOrDefault(item[0], ""), Text: item[1], Sense: item.Length > 2 ? item[2] : ""))
            .GroupBy(item => (item.Kind, item.Sense))
            .Select(group => new Meaning(group.Key.Kind, string.Join(", ", group.Select(item => item.Text)), group.Key.Sense)),
    ];

    [GeneratedRegex(@"\p{L}+(?:['-]\p{L}+)*")]
    private static partial Regex Word();

    [GeneratedRegex(@"\s+")]
    private static partial Regex CollapseSpaces();
}
