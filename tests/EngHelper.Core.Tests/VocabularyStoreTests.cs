using EngHelper.Core;

namespace EngHelper.Core.Tests;

public sealed class VocabularyStoreTests : IDisposable
{
    private static readonly DateTime Start = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _folder = Directory.CreateTempSubdirectory("enghelper-tests").FullName;
    private VocabularyStore _store;

    public VocabularyStoreTests() => _store = new VocabularyStore(FilePath);

    private string FilePath => Path.Combine(_folder, "vocabulary.db");

    public void Dispose()
    {
        _store.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Words_survive_a_restart()
    {
        _store.Save(new("give up", "дієслово", "здаватися", "gave up", "They gave up.", "Вони здалися."), Start);
        _store.Dispose();
        _store = new VocabularyStore(FilePath);

        var word = Assert.Single(_store.Search());
        Assert.Equal(("give up", "дієслово", "здаватися", Start), (word.Term, word.PartOfSpeech, word.Translation, word.Created));
        Assert.Equal([new WordContext("gave up", "They gave up.", "Вони здалися.")], _store.GetContexts(word.Id));
    }

    [Fact]
    public void Saving_a_known_word_adds_to_it()
    {
        var first = _store.Save(new("form", "іменник", "форма", "form", "The form is round."));
        var second = _store.Save(new("Form", "іменник", "бланк", "form", "Fill in the form."));
        _store.Save(new("form", "іменник", "бланк", "form", "Fill in the form."));

        Assert.Equal(first, second);
        Assert.Equal("форма\nбланк", Assert.Single(_store.Search()).Translation);
        Assert.Equal(2, _store.GetContexts(first).Count);
        Assert.True(_store.HasMeaning("form", "бланк"));
        Assert.False(_store.HasMeaning("form", "вигляд"));
    }

    [Fact]
    public void Searches_in_any_case_in_both_languages()
    {
        var id = _store.Save(new("graph", "іменник", "Графік"));
        _store.Save(new("bank", "іменник", "берег"));
        _store.Update(id, "graph", "Графік", "Лінія на осях");

        Assert.Equal(["graph"], _store.Search("ГРАФ").Select(word => word.Term));
        Assert.Equal(["graph"], _store.Search("лінія").Select(word => word.Term));
        Assert.Equal(["bank"], _store.Search("BAN").Select(word => word.Term));
        Assert.Equal(2, _store.Search().Count);
    }

    [Fact]
    public void Refuses_to_rename_a_word_to_another_one()
    {
        _store.Save(new("graph", "", "графік"));
        var id = _store.Save(new("form", "", "форма"));

        Assert.Throws<VocabularyException>(() => _store.Update(id, "Graph", "форма", ""));
        Assert.Throws<VocabularyException>(() => _store.Update(id, " ", "форма", ""));
        _store.Update(id, "Form", "форма", "");
    }

    [Fact]
    public void Deleting_a_word_deletes_everything_about_it()
    {
        var id = _store.Save(new("form", "", "форма", "form", "The form."));
        _store.Review(id, Answer.Good);
        _store.Delete(id);

        Assert.Empty(_store.Search());
        Assert.Empty(_store.GetContexts(id));
        Assert.Equal(new(0, 0, 0, null), _store.GetStatistics());
    }

    [Fact]
    public void The_next_date_depends_on_the_answers()
    {
        var easy = _store.Save(new("easy", "", "легкий"), Start);
        var hard = _store.Save(new("hard", "", "важкий"), Start);
        var time = Start;
        DateTime easyDue = default, hardDue = default;
        for (var i = 0; i < 3; i++)
        {
            easyDue = _store.Review(easy, Answer.Easy, time);
            hardDue = _store.Review(hard, i == 2 ? Answer.Forgot : Answer.Good, time);
            time = time.AddDays(3);
        }

        Assert.True(easyDue > hardDue.AddDays(3), $"{easyDue} {hardDue}");
        Assert.DoesNotContain(_store.GetDue(easyDue.AddMinutes(-1)), word => word.Id == easy);
        Assert.Contains(_store.GetDue(easyDue), word => word.Id == easy);
    }

    [Fact]
    public void Restores_a_backup()
    {
        var copy = Path.Combine(_folder, "copy.db");
        File.WriteAllText(copy, "an old file");
        var id = _store.Save(new("form", "", "форма", "form", "The form."), Start);
        var due = _store.Review(id, Answer.Easy, Start);
        _store.BackUp(copy);
        _store.Delete(id);
        _store.Save(new("other", "", "інший"));

        _store.Restore(copy);

        var word = Assert.Single(_store.Search());
        Assert.Equal(("form", 1), (word.Term, word.ReviewCount));
        Assert.Equal(due, word.Due, TimeSpan.FromMilliseconds(1));
        Assert.Single(_store.GetContexts(id));
        _store.Save(new("after", "", "після"));
    }

    [Fact]
    public void A_wrong_file_does_not_harm_the_words()
    {
        _store.Save(new("form", "", "форма"));
        var text = Path.Combine(_folder, "text.db");
        File.WriteAllText(text, new string('x', 5000));
        var empty = Path.Combine(_folder, "empty.db");
        File.WriteAllText(empty, "");

        Assert.Throws<VocabularyException>(() => _store.Restore(text));
        Assert.Throws<VocabularyException>(() => _store.Restore(empty));
        Assert.Throws<VocabularyException>(() => _store.Restore(Path.Combine(_folder, "missing.db")));
        Assert.Single(_store.Search());
    }

    [Fact]
    public void Exports_a_table()
    {
        _store.Save(new("form", "іменник", "форма", "form", "The \"form\"; round.", "Форма."));
        var path = Path.Combine(_folder, "words.csv");
        _store.Export(path);

        Assert.Equal(
            "\"form\";\"форма\";\"\";\"The \"\"form\"\"; round.\";\"Форма.\";\"іменник\"", File.ReadAllLines(path)[1]);
    }

    [Fact]
    public void Counts_answers()
    {
        var id = _store.Save(new("form", "", "форма"), Start);
        _store.Save(new("graph", "", "графік"), Start);
        _store.Review(id, Answer.Forgot, Start);
        _store.Review(id, Answer.Good, Start.AddMinutes(2));

        Assert.Equal(new(2, 1, 2, 50), _store.GetStatistics(Start.AddMinutes(3)));
    }

    [Fact]
    public void A_lesson_repeats_a_forgotten_word_and_changes_the_question()
    {
        _store.Save(new("give up", "дієслово", "здаватися", "gave up", "They gave up early."), Start);
        var lesson = new Lesson(_store, Start);

        Assert.Equal(("give up", "They gave up early."), (lesson.Current!.Prompt, lesson.Current.Hint));
        lesson.Answer(Answer.Forgot, Start);
        Assert.Equal((QuestionKind.Recall, "здаватися"), (lesson.Current!.Kind, lesson.Current.Prompt));
        lesson.Answer(Answer.Forgot, Start.AddMinutes(1));
        Assert.Equal((QuestionKind.FillGap, "They _____ early."), (lesson.Current!.Kind, lesson.Current.Prompt));
        lesson.Answer(Answer.Easy, Start.AddMinutes(2));

        Assert.Null(lesson.Current);
        Assert.Equal((3, 0), (lesson.Answered, lesson.Left));
    }

    [Fact]
    public void A_lesson_leaves_out_a_deleted_word()
    {
        _store.Save(new("first", "", "перший"), Start);
        var second = _store.Save(new("second", "", "другий"), Start);
        var lesson = new Lesson(_store, Start);
        _store.Delete(second);
        lesson.Answer(Answer.Easy, Start);

        Assert.Null(lesson.Current);
    }

    [Theory]
    [InlineData("It rained. They gave up! We left.", "gave up", "They gave up!")]
    [InlineData("A form\n\nof the\ngraph", "graph", "of the graph")]
    [InlineData("Version 2.5 of the form", "form", "Version 2.5 of the form")]
    [InlineData("He performs. The form is new.", "form", "The form is new.")]
    public void Finds_the_sentence_of_a_word(string text, string written, string sentence) =>
        Assert.Equal(sentence, Sentences.Around(text, written));
}
