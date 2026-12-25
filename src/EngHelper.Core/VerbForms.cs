using System.Text.RegularExpressions;

namespace EngHelper.Core;

internal enum VerbForm
{
    Base,
    Third,
    Past,
    Participle,
    Ing,
}

/// <summary>Puts one verb into the form of another: "bit" and "accept" give "accepted".</summary>
internal static class VerbForms
{
    private static readonly HashSet<string> NotAdverbs = ["apply", "fly", "rely", "reply", "supply", "multiply", "comply", "bully", "rally"];

    private static readonly HashSet<string> Unchanged =
        ["put", "cut", "hit", "let", "set", "cost", "hurt", "shut", "spread", "burst", "bet", "quit", "read", "cast", "shed", "split", "rid", "beat", "upset"];

    private static readonly HashSet<string> Doubled = ["admit", "prefer", "occur", "regret", "commit", "forget", "begin", "upset"];

    private static readonly HashSet<string> Perfect =
        ["have", "has", "had", "having", "be", "been", "being", "am", "is", "are", "was", "were", "get", "got", "getting"];

    private static readonly HashSet<string> BeforeBase =
        ["to", "will", "would", "can", "could", "shall", "should", "may", "might", "must", "let", "let's", "please", "cannot", "won't",
         "can't", "couldn't", "wouldn't", "shouldn't", "mustn't", "i'll", "you'll", "he'll", "she'll", "it'll", "we'll", "they'll"];

    /// <summary>After these "put" is not the past form.</summary>
    private static readonly HashSet<string> BeforePresent =
        [.. BeforeBase, "do", "does", "did", "don't", "doesn't", "didn't", "and", "not", "if", "when", "who", "that", "always", "never", "often", "usually"];

    private static readonly HashSet<string> Have = ["have", "has", "had", "haven't", "hasn't", "hadn't", "i've", "we've", "you've", "they've"];

    private static readonly HashSet<string> Do = ["do", "does", "did", "don't", "doesn't", "didn't"];

    /// <summary>"suddenly" in "suddenly stop".</summary>
    public static bool IsAdverb(string word) =>
        word is "always" or "never" or "just" or "also" or "often" or "only" or "not" or "even" or "really"
        || (word.EndsWith("ly", StringComparison.Ordinal) && !NotAdverbs.Contains(word));

    /// <summary>Tells the form of a verb by its ending and by the words before it.</summary>
    public static VerbForm Recognize(string verb, MatchCollection words, int index)
    {
        var written = words[index].Value.ToLowerInvariant();
        var before = Before(words, index);
        if (written.EndsWith("ing", StringComparison.Ordinal) && written != verb)
        {
            return VerbForm.Ing;
        }

        var isAfterPerfect = Perfect.Contains(before) || before.EndsWith("'ve", StringComparison.Ordinal)
            || before.EndsWith("'d", StringComparison.Ordinal) || before is "he's" or "she's" or "it's" or "hasn't" or "haven't" or "hadn't"
                or "wasn't" or "isn't" or "aren't" or "weren't";
        if (written == verb)
        {
            // "He has cut corners", "He cut corners", "He will cut corners".
            // "He still has not come clean": "come" is also the participle.
            var isParticiple = PastForms(verb).Participle == verb && HasBefore(words, index, Have);
            return isParticiple ? VerbForm.Participle
                : !Unchanged.Contains(verb) ? isAfterPerfect && PastForms(verb).Participle == verb ? VerbForm.Participle : VerbForm.Base
                : isAfterPerfect ? VerbForm.Participle
                : before.Length == 0 || HasBefore(words, index, BeforePresent) ? VerbForm.Base
                : VerbForm.Past;
        }

        if (written == Third(verb) || written == AddS(verb))
        {
            return VerbForm.Third;
        }

        var (past, participle) = PastForms(verb);
        return past != participle
            ? written == participle ? VerbForm.Participle : VerbForm.Past
            : isAfterPerfect ? VerbForm.Participle : VerbForm.Past;
    }

    /// <returns>Null when the form depends on words that are too far away.</returns>
    public static string? Make(string verb, VerbForm form, MatchCollection words, int index) => form switch
    {
        VerbForm.Base when verb == "be" => BaseOfBe(words, index),
        VerbForm.Base => verb,
        VerbForm.Third => Third(verb),
        VerbForm.Past when verb == "be" => IsPlural(Before(words, index)) ? "were" : "was",
        VerbForm.Past => PastForms(verb).Past,
        VerbForm.Participle => PastForms(verb).Participle,
        _ => Ing(verb),
    };

    public static string AddS(string word) =>
        word == "person" ? "people"
        : word.EndsWith('y') && !EndsWithVowelAndLetter(word) ? word[..^1] + "ies"
        : word.EndsWith('s') || word.EndsWith('x') || word.EndsWith("ch", StringComparison.Ordinal)
            || word.EndsWith("sh", StringComparison.Ordinal) || word is "go" or "do" ? word + "es"
        : word + "s";

    private static string Third(string verb) => verb switch
    {
        "be" => "is",
        "have" => "has",
        _ => AddS(verb),
    };

    private static (string Past, string Participle) PastForms(string verb)
    {
        if (verb == "be")
        {
            return ("was", "been");
        }

        if (verb is "have" or "do" or "beat")
        {
            return verb switch
            {
                "have" => ("had", "had"),
                "do" => ("did", "done"),
                _ => ("beat", "beaten"),
            };
        }

        if (Unchanged.Contains(verb))
        {
            return (verb, verb);
        }

        if (WordForms.IrregularForms(verb) is [var past, .. var rest])
        {
            return (past, rest is [var participle, ..] ? participle : past);
        }

        var regular = verb.EndsWith('e') ? verb + "d"
            : verb.EndsWith('y') && !EndsWithVowelAndLetter(verb) ? verb[..^1] + "ied"
            : Double(verb) + "ed";
        return (regular, regular);
    }

    private static string Ing(string verb) =>
        verb is "be" or "see" ? verb + "ing"
        : verb.EndsWith("ie", StringComparison.Ordinal) ? verb[..^2] + "ying"
        : verb.EndsWith('e') && !verb.EndsWith("ee", StringComparison.Ordinal) ? verb[..^1] + "ing"
        : Double(verb) + "ing";

    /// <summary>"stop" is "stopp" before "ed" and "ing".</summary>
    private static string Double(string verb)
    {
        var isShort = verb.Length is 3 or 4 && verb.Count("aeiou".Contains) == 1 && "aeiou".Contains(verb[^2]) && !"aeiouwxy".Contains(verb[^1]);
        return isShort || Doubled.Contains(verb) ? verb + verb[^1] : verb;
    }

    private static bool EndsWithVowelAndLetter(string word) => word.Length > 1 && "aeiou".Contains(word[^2]);

    /// <summary>"I have a sweet tooth" is "I am", "he may have" is "be", "do you have" cannot be said with "be".</summary>
    private static string? BaseOfBe(MatchCollection words, int index)
    {
        for (var i = index - 1; i >= Math.Max(0, index - 3); i--)
        {
            var word = words[i].Value.ToLowerInvariant();
            if (Do.Contains(word))
            {
                return null;
            }

            if (BeforeBase.Contains(word))
            {
                return "be";
            }
        }

        var before = Before(words, index);
        return before switch
        {
            "i" => "am",
            "" => "be",
            _ when IsPlural(before) => "are",
            _ => null,
        };
    }

    private static bool HasBefore(MatchCollection words, int index, HashSet<string> any) =>
        Enumerable.Range(1, Math.Min(3, index)).Any(back => any.Contains(words[index - back].Value.ToLowerInvariant()));

    private static bool IsPlural(string word) =>
        word is "we" or "you" or "they" or "who" or "people" or "children" or "men" or "women" or "these" or "those"
        || (word.EndsWith('s') && word is not ("this" or "his" or "its" or "boss" or "was" or "is"));

    /// <returns>The nearest word before that is not an adverb, or an empty string.</returns>
    private static string Before(MatchCollection words, int index)
    {
        do
        {
            index--;
        }
        while (index >= 0 && IsAdverb(words[index].Value.ToLowerInvariant()));

        return index < 0 ? "" : words[index].Value.ToLowerInvariant();
    }
}
