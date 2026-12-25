namespace EngHelper.Core;

/// <summary>Finds the dictionary form of an English word: "graphs" is "graph", "went" is "go".</summary>
internal static class WordForms
{
    private const string Table =
        """
        be am is are was were been being|have has had|do does did done|go went gone goes|say said|make made
        get got gotten|know knew known|think thought|take took taken|see saw seen|come came|give gave given
        find found|tell told|feel felt|leave left|bring brought|begin began begun|keep kept|hold held
        write wrote written|stand stood|hear heard|mean meant|meet met|run ran|pay paid|sit sat
        speak spoke spoken|lead led|grow grew grown|lose lost|fall fell fallen|send sent|build built
        understand understood|misunderstand misunderstood|mislead misled|draw drew drawn|break broke broken|spend spent|rise rose risen|drive drove driven
        buy bought|wear wore worn|choose chose chosen|seek sought|throw threw thrown|catch caught|deal dealt
        win won|forget forgot forgotten|sleep slept|sell sold|fight fought|teach taught|eat ate eaten
        sing sang sung|fly flew flown flies|bite bit bitten|hide hid hidden|swim swam swum|shake shook shaken
        ride rode ridden|feed fed|shoot shot|drink drank drunk|hang hung|steal stole stolen|blow blew blown
        strike struck|wake woke woken|tear tore torn|freeze froze frozen|bend bent|lend lent|dig dug|stick stuck
        swing swung|spin spun|bind bound|wind wound|grind ground|shine shone|sink sank sunk|ring rang rung
        spring sprang sprung|shrink shrank shrunk|sweep swept|weep wept|creep crept|flee fled|breed bred
        lay laid|lie lay lain lying|die dying|tie tying|swear swore sworn|bear bore borne|weave wove woven
        arise arose arisen|become became|overcome overcame|withdraw withdrew withdrawn|undergo underwent undergone
        show showed shown|light lit|tread trod trodden|string strung|sling slung|wring wrung|stride strode|spit spat
        burn burnt|learn learnt
        man men|woman women|child children|person people|foot feet|tooth teeth|mouse mice|goose geese
        life lives|wife wives|knife knives|leaf leaves|half halves|self selves|shelf shelves|wolf wolves|thief thieves
        analysis analyses|basis bases|crisis crises|thesis theses|hypothesis hypotheses|axis axes
        phenomenon phenomena|criterion criteria|datum data|matrix matrices|vertex vertices|index indices
        good better best|bad worse worst|far further furthest
        """;

    private static readonly Dictionary<string, string[]> FormsOf = Rows().ToDictionary(row => row[0], row => row[1..].Where(form => !IsPresent(form)).ToArray());

    /// <summary>"dying" and "goes" are irregular too, but they are not past forms.</summary>
    private static bool IsPresent(string form) => form.EndsWith("ing", StringComparison.Ordinal) || form is "goes" or "does" or "has" or "flies";

    private static readonly Dictionary<string, string> Irregular = ReadIrregular();

    /// <returns>The past form and, when it is different, the participle: "bite" has "bit" and "bitten". Null for regular verbs.</returns>
    public static string[]? IrregularForms(string verb) => FormsOf.GetValueOrDefault(verb);

    /// <returns>Possible dictionary forms, the most likely first. Most are not words, so look them up.</returns>
    public static IEnumerable<string> BaseForms(string word)
    {
        if (word.EndsWith("'s", StringComparison.Ordinal))
        {
            word = word[..^2];
            yield return word;
        }

        if (Irregular.TryGetValue(word, out var known))
        {
            yield return known;
        }

        foreach (var (ending, replacements) in Endings)
        {
            if (word.Length < ending.Length + 2 || !word.EndsWith(ending, StringComparison.Ordinal))
            {
                continue;
            }

            var stem = word[..^ending.Length];
            // "stopped" and "running" double the last letter, "called" does not.
            if (ending is "ed" or "ing" or "er" or "est" && stem.Length > 2 && stem[^1] == stem[^2])
            {
                yield return stem[..^1];
            }

            foreach (var replacement in replacements)
            {
                yield return stem + replacement;
            }
        }
    }

    private static readonly (string Ending, string[] Replacements)[] Endings =
    [
        ("ies", ["y"]),
        ("ied", ["y"]),
        ("ier", ["y"]),
        ("iest", ["y"]),
        ("es", ["e", ""]),
        ("s", [""]),
        ("ed", ["", "e"]),
        ("ing", ["", "e"]),
        ("er", ["", "e"]),
        ("est", ["", "e"]),
    ];

    private static IEnumerable<string[]> Rows() =>
        Table.Split(['|', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(row => row.Split(' '));

    private static Dictionary<string, string> ReadIrregular()
    {
        var forms = new Dictionary<string, string>();
        foreach (var words in Rows())
        {
            foreach (var form in words[1..])
            {
                forms.TryAdd(form, words[0]);
            }
        }

        return forms;
    }
}
