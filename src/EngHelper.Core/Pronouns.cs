namespace EngHelper.Core;

/// <summary>Changes "my" into "me" and "myself" when an expression is said in other words.</summary>
internal static class Pronouns
{
    private static readonly (string Object, string Owner, string Self)[] Forms =
    [
        ("me", "my", "myself"), ("you", "your", "yourself"), ("him", "his", "himself"), ("her", "her", "herself"),
        ("it", "its", "itself"), ("us", "our", "ourselves"), ("them", "their", "themselves"), ("one", "one's", "oneself"),
    ];

    public static readonly HashSet<string> Reflexive = [.. Forms.Select(form => form.Self), "yourselves"];

    public static bool IsOwner(string word) => Forms.Any(form => form.Owner == word);

    public static bool IsPronoun(string word) => Forms.Any(form => form.Owner == word || form.Object == word);

    /// <summary>"my" is "me", "John's" is "John".</summary>
    public static string? ToObject(string? owner) =>
        owner is null ? null
        : Forms.FirstOrDefault(form => Is(form.Owner, owner)).Object
            ?? (owner.EndsWith("'s", StringComparison.Ordinal) ? owner[..^2] : owner);

    public static string? ToOwner(string? someone) =>
        someone is null ? null : Forms.FirstOrDefault(form => Is(form.Object, someone)).Owner ?? $"{someone}'s";

    public static string ToReflexive(string? owner) =>
        Forms.FirstOrDefault(form => owner is not null && Is(form.Owner, owner)).Self ?? "themselves";

    private static bool Is(string form, string word) => form.Equals(word, StringComparison.OrdinalIgnoreCase);
}
