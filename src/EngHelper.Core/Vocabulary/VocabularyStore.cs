using System.Globalization;
using System.Text;
using System.Text.Json;
using FSRS.Core.Enums;
using FSRS.Core.Models;
using FSRS.Core.Services;
using Microsoft.Data.Sqlite;

namespace EngHelper.Core;

public sealed class VocabularyException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The user's words, the sentences they come from and the schedule of repetitions, in one SQLite file.</summary>
public sealed class VocabularyStore : IDisposable
{
    private const int SchemaVersion = 1;

    private const string Schema =
        """
        CREATE TABLE words (
            id INTEGER PRIMARY KEY,
            term TEXT NOT NULL COLLATE NOCASE UNIQUE,
            part_of_speech TEXT NOT NULL,
            translation TEXT NOT NULL,
            definition TEXT NOT NULL DEFAULT '',
            created TEXT NOT NULL,
            due TEXT NOT NULL,
            schedule TEXT NOT NULL
        );
        CREATE INDEX words_due ON words (due);
        CREATE TABLE contexts (
            id INTEGER PRIMARY KEY,
            word_id INTEGER NOT NULL REFERENCES words (id) ON DELETE CASCADE,
            written TEXT NOT NULL,
            sentence TEXT NOT NULL,
            translation TEXT NOT NULL,
            created TEXT NOT NULL,
            UNIQUE (word_id, sentence)
        );
        CREATE TABLE reviews (
            id INTEGER PRIMARY KEY,
            word_id INTEGER NOT NULL REFERENCES words (id) ON DELETE CASCADE,
            answer INTEGER NOT NULL,
            answered TEXT NOT NULL
        );
        CREATE INDEX reviews_answered ON reviews (answered);
        """;

    private const string SelectWords =
        """
        SELECT id, term, part_of_speech, translation, definition, created, due,
               (SELECT count(*) FROM reviews WHERE word_id = words.id)
        FROM words
        """;

    private readonly SqliteConnection _database;
    private readonly Scheduler _scheduler = new();

    /// <param name="path">The file. It is created when there is none.</param>
    public VocabularyStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        // Without the pool the file is free as soon as the store is closed.
        _database = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            ForeignKeys = true,
            Pooling = false,
        }.ToString());
        // Search must ignore case in Ukrainian too, which SQLite does only for Latin letters.
        _database.CreateFunction("contains_text", (string text, string part) =>
            text.Contains(part, StringComparison.CurrentCultureIgnoreCase), isDeterministic: true);
        try
        {
            _database.Open();
            CreateSchema();
        }
        catch (SqliteException e)
        {
            _database.Dispose();
            throw new VocabularyException($"Не вдалося відкрити словник: {e.Message}", e);
        }
        catch
        {
            _database.Dispose();
            throw;
        }
    }

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EngHelperAV", "vocabulary.db");

    /// <summary>The words have changed.</summary>
    public event Action? Changed;

    /// <summary>Adds a word. A word that is already there gets the new meaning and sentence instead of a double.</summary>
    public long Save(NewWord word, DateTime? now = null)
    {
        var time = Utc(now);
        long id;
        using (var transaction = _database.BeginTransaction())
        {
            if (Find(word.Term) is { } known)
            {
                id = known.Id;
                if (!HasMeaning(known, word.Translation))
                {
                    Execute("UPDATE words SET translation = $translation WHERE id = $id",
                        ("$translation", $"{known.Translation}\n{word.Translation}".Trim()), ("$id", id));
                }
            }
            else
            {
                var card = new Card(due: time);
                id = (long)Scalar(
                    """
                    INSERT INTO words (term, part_of_speech, translation, created, due, schedule)
                    VALUES ($term, $part, $translation, $now, $now, $schedule) RETURNING id
                    """,
                    ("$term", word.Term.Trim()), ("$part", word.PartOfSpeech), ("$translation", word.Translation.Trim()),
                    ("$now", Text(time)), ("$schedule", Schedule.Write(card)))!;
            }

            if (word.Sentence.Length > 0)
            {
                Execute(
                    """
                    INSERT INTO contexts (word_id, written, sentence, translation, created)
                    VALUES ($id, $written, $sentence, $translation, $now)
                    ON CONFLICT (word_id, sentence) DO NOTHING
                    """,
                    ("$id", id), ("$written", word.Written), ("$sentence", word.Sentence),
                    ("$translation", word.SentenceTranslation), ("$now", Text(time)));
            }

            transaction.Commit();
        }

        Changed?.Invoke();
        return id;
    }

    public SavedWord? Find(string term) =>
        ReadWords($"{SelectWords} WHERE term = $term", ("$term", term.Trim())).FirstOrDefault();

    public SavedWord? Get(long id) => ReadWords($"{SelectWords} WHERE id = $id", ("$id", id)).FirstOrDefault();

    public bool HasMeaning(string term, string translation) =>
        Find(term) is { } word && HasMeaning(word, translation);

    /// <returns>The words that contain the text in any field, the newest first. All words for an empty text.</returns>
    public IReadOnlyList<SavedWord> Search(string text = "") =>
        ReadWords(
            $"""
            {SelectWords}
            WHERE $text = '' OR contains_text(term, $text) OR contains_text(translation, $text)
                OR contains_text(definition, $text)
            ORDER BY created DESC, id DESC
            """,
            ("$text", text.Trim()));

    /// <returns>The sentences with the word, the newest first.</returns>
    public IReadOnlyList<WordContext> GetContexts(long wordId)
    {
        using var command = Command(
            "SELECT written, sentence, translation FROM contexts WHERE word_id = $id ORDER BY id DESC", ("$id", wordId));
        using var reader = command.ExecuteReader();
        var contexts = new List<WordContext>();
        while (reader.Read())
        {
            contexts.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        }

        return contexts;
    }

    public void Update(long id, string term, string translation, string definition)
    {
        if (term.Trim().Length == 0)
        {
            throw new VocabularyException("Слово не може бути порожнім.");
        }

        if (Find(term) is { } other && other.Id != id)
        {
            throw new VocabularyException($"«{other.Term}» вже є у словнику.");
        }

        Execute("UPDATE words SET term = $term, translation = $translation, definition = $definition WHERE id = $id",
            ("$term", term.Trim()), ("$translation", translation.Trim().ReplaceLineEndings("\n")),
            ("$definition", definition.Trim()), ("$id", id));
        Changed?.Invoke();
    }

    public void Delete(long id)
    {
        Execute("DELETE FROM words WHERE id = $id", ("$id", id));
        Changed?.Invoke();
    }

    /// <returns>The words to repeat now, the most overdue first.</returns>
    public IReadOnlyList<SavedWord> GetDue(DateTime? now = null) =>
        ReadWords($"{SelectWords} WHERE due <= $now ORDER BY due, id", ("$now", Text(Utc(now))));

    /// <summary>Records the answer and moves the word to its next date.</summary>
    /// <returns>When to show the word again, UTC.</returns>
    public DateTime Review(long id, Answer answer, DateTime? now = null)
    {
        var time = Utc(now);
        var schedule = (string?)Scalar("SELECT schedule FROM words WHERE id = $id", ("$id", id))
            ?? throw new VocabularyException("Цього слова вже немає у словнику.");
        var (card, _) = _scheduler.ReviewCard(Schedule.Read(schedule), (Rating)(int)answer, time, null);

        using (var transaction = _database.BeginTransaction())
        {
            Execute("UPDATE words SET due = $due, schedule = $schedule WHERE id = $id",
                ("$due", Text(card.Due)), ("$schedule", Schedule.Write(card)), ("$id", id));
            Execute("INSERT INTO reviews (word_id, answer, answered) VALUES ($id, $answer, $now)",
                ("$id", id), ("$answer", (int)answer), ("$now", Text(time)));
            transaction.Commit();
        }

        Changed?.Invoke();
        return card.Due;
    }

    public VocabularyStatistics GetStatistics(DateTime? now = null)
    {
        var time = Utc(now);
        var midnight = time.ToLocalTime().Date.ToUniversalTime();
        using var command = Command(
            """
            SELECT (SELECT count(*) FROM words),
                   (SELECT count(*) FROM words WHERE due <= $now),
                   (SELECT count(*) FROM reviews WHERE answered >= $midnight),
                   (SELECT round(100.0 * avg(answer > 1)) FROM reviews WHERE answered >= $month)
            """,
            ("$now", Text(time)), ("$midnight", Text(midnight)), ("$month", Text(time.AddDays(-30))));
        using var reader = command.ExecuteReader();
        reader.Read();
        return new(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2),
            reader.IsDBNull(3) ? null : (int)reader.GetDouble(3));
    }

    /// <summary>Writes the words as a table that Excel and Anki can open.</summary>
    public void Export(string path)
    {
        var table = new StringBuilder();
        AppendRow(table, "Слово", "Переклад", "Тлумачення", "Речення", "Переклад речення", "Частина мови");
        foreach (var word in Search())
        {
            var context = GetContexts(word.Id).FirstOrDefault();
            AppendRow(table, word.Term, word.ShortTranslation, word.Definition, context?.Sentence ?? "",
                context?.Translation ?? "", word.PartOfSpeech);
        }

        // The mark at the start tells Excel that the text is UTF-8.
        File.WriteAllText(path, table.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    public void BackUp(string path)
    {
        // The backup replaces the content of an existing file, so an old file of another kind would get in the way.
        File.Delete(path);
        using var copy = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        copy.Open();
        _database.BackupDatabase(copy);
    }

    /// <summary>Replaces all words with the ones from a backup.</summary>
    public void Restore(string path)
    {
        try
        {
            using var copy = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false,
            }.ToString());
            copy.Open();
            // Check everything first: after this the current words are gone.
            using (var check = copy.CreateCommand())
            {
                check.CommandText = "PRAGMA user_version";
                var version = Convert.ToInt32(check.ExecuteScalar(), CultureInfo.InvariantCulture);
                check.CommandText = "PRAGMA integrity_check";
                if (version != SchemaVersion || check.ExecuteScalar() is not "ok")
                {
                    throw new VocabularyException("Цей файл не є копією словника EngHelperAV.");
                }

                check.CommandText = "SELECT count(schedule) FROM words, contexts, reviews LIMIT 1";
                check.ExecuteScalar();
            }

            copy.BackupDatabase(_database);
        }
        catch (SqliteException e)
        {
            throw new VocabularyException("Цей файл не є копією словника EngHelperAV.", e);
        }

        Changed?.Invoke();
    }

    public void Dispose() => _database.Dispose();

    private static bool HasMeaning(SavedWord word, string translation) =>
        word.Translation.Split('\n').Contains(translation.Trim(), StringComparer.CurrentCultureIgnoreCase);

    private void CreateSchema()
    {
        var version = Convert.ToInt32(Scalar("PRAGMA user_version"), CultureInfo.InvariantCulture);
        if (version > SchemaVersion)
        {
            throw new VocabularyException("Словник створено новішою версією EngHelperAV. Оновіть програму.");
        }

        if (version == 0)
        {
            using var transaction = _database.BeginTransaction();
            Execute($"{Schema} PRAGMA user_version = {SchemaVersion};");
            transaction.Commit();
        }
    }

    private List<SavedWord> ReadWords(string query, params (string Name, object Value)[] parameters)
    {
        using var command = Command(query, parameters);
        using var reader = command.ExecuteReader();
        var words = new List<SavedWord>();
        while (reader.Read())
        {
            words.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetString(4), Time(reader.GetString(5)), Time(reader.GetString(6)), reader.GetInt32(7)));
        }

        return words;
    }

    private void Execute(string query, params (string Name, object Value)[] parameters)
    {
        using var command = Command(query, parameters);
        command.ExecuteNonQuery();
    }

    private object? Scalar(string query, params (string Name, object Value)[] parameters)
    {
        using var command = Command(query, parameters);
        return command.ExecuteScalar();
    }

    private SqliteCommand Command(string query, params (string Name, object Value)[] parameters)
    {
        // The connection hands its current transaction to the command.
        var command = _database.CreateCommand();
        command.CommandText = query;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return command;
    }

    private static void AppendRow(StringBuilder table, params string[] cells) =>
        // Excel with Ukrainian settings expects semicolons, and Anki recognizes them.
        table.AppendJoin(';', cells.Select(cell => $"\"{cell.Replace("\"", "\"\"")}\"")).Append("\r\n");

    private static DateTime Utc(DateTime? time) => (time ?? DateTime.UtcNow).ToUniversalTime();

    /// <summary>A fixed width, so that the texts sort in the order of time.</summary>
    private static string Text(DateTime time) =>
        time.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static DateTime Time(string text) =>
        DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    /// <summary>What the scheduler remembers about a word.</summary>
    private sealed record Schedule(
        State State, int? Step, double? Stability, double? Difficulty, DateTime Due, DateTime? LastReview)
    {
        public static string Write(Card card) => JsonSerializer.Serialize(new Schedule(
            card.State, card.Step, card.Stability, card.Difficulty, card.Due, card.LastReview));

        public static Card Read(string json)
        {
            var saved = JsonSerializer.Deserialize<Schedule>(json)!;
            return new Card(null, saved.State, saved.Step, saved.Stability, saved.Difficulty, saved.Due, saved.LastReview);
        }
    }
}
