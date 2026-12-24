namespace EngHelper.Core;

/// <summary>A word or expression to put into the vocabulary.</summary>
/// <param name="Term">Its dictionary form.</param>
/// <param name="Written">How it is written in the sentence.</param>
/// <param name="Sentence">Where the user met it. Empty when there is only the word itself.</param>
public sealed record NewWord(
    string Term, string PartOfSpeech, string Translation, string Written = "", string Sentence = "",
    string SentenceTranslation = "");

/// <param name="Translation">One meaning per line.</param>
/// <param name="Definition">The user's own explanation. Empty when there is none yet.</param>
/// <param name="Due">When to show the word next, UTC.</param>
/// <param name="ReviewCount">How many times the user has answered.</param>
public sealed record SavedWord(
    long Id, string Term, string PartOfSpeech, string Translation, string Definition, DateTime Created, DateTime Due,
    int ReviewCount)
{
    public string ShortTranslation => Translation.Replace("\n", "; ");
}

public sealed record WordContext(string Written, string Sentence, string Translation);

/// <param name="Due">Words to repeat now.</param>
/// <param name="AnsweredToday">Answers since midnight, local time.</param>
/// <param name="Remembered">Percentage of answers other than "forgot" in the last 30 days, or null without answers.</param>
public sealed record VocabularyStatistics(int Words, int Due, int AnsweredToday, int? Remembered);

public enum Answer
{
    Forgot = 1,
    Hard = 2,
    Good = 3,
    Easy = 4,
}
