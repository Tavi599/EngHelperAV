using EngHelper.Core;

namespace EngHelper.Core.Tests;

public class PhraseBookTests
{
    private static readonly PhraseBook Book = PhraseBook.Load();

    [Fact]
    public void Gives_several_meanings_for_each_word()
    {
        var found = Book.Find("Graphs of the form");

        Assert.Equal(["Graphs", "form"], found.Select(entry => entry.Text));
        Assert.Equal("graph", found[0].BaseForm);
        Assert.Contains(new Meaning("іменник", "форма, бланк, анкета", "document to be filled in"), found[1].Meanings);
    }

    [Theory]
    [InlineData("They gave up yesterday", "gave up", "give up")]
    [InlineData("He was beating around the bush.", "beating around the bush", "beat around the bush")]
    [InlineData("She was looking\nfor it", "looking for", "look for")]
    public void Finds_set_expressions_in_any_form(string text, string written, string baseForm)
    {
        var entry = Assert.Single(Book.Find(text), entry => entry.IsExpression);
        Assert.Equal((written, baseForm), (entry.Text, entry.BaseForm));
    }

    [Theory]
    [InlineData("went", "go")]
    [InlineData("stopped", "stop")]
    [InlineData("solving", "solve")]
    [InlineData("studies", "study")]
    [InlineData("boxes", "box")]
    [InlineData("vertices", "vertex")]
    public void Finds_the_dictionary_form(string word, string baseForm) =>
        Assert.Equal(baseForm, Assert.Single(Book.Find(word)).BaseForm);

    [Fact]
    public void Does_not_join_words_across_punctuation() =>
        Assert.DoesNotContain(Book.Find("Whatever you give, up it goes"), entry => entry.IsExpression);

    [Fact]
    public void Explains_a_minor_word_only_when_it_is_alone()
    {
        Assert.Single(Book.Find("of"));
        Assert.Empty(Book.Find("of the"));
    }

    [Theory]
    [InlineData("until the end of March", "березень")]
    [InlineData("They march in step", "марш")]
    [InlineData("May", "травень")]
    [InlineData("It is the end of it", "кін")]
    public void Chooses_the_entry_by_the_capital_letter(string text, string expected) =>
        Assert.Contains(expected, string.Join(' ', Book.Find(text).SelectMany(e => e.Meanings).Select(m => m.Translations)));

    [Fact]
    public void Explains_an_expression_and_the_words_inside_of_it()
    {
        var found = Book.Find("She gave my brother a hand");

        Assert.Equal(["give someone a hand", "brother"], found.Select(entry => entry.BaseForm));
        Assert.Equal("допомогти комусь", found[0].Meanings[0].Translations);
    }

    [Fact]
    public void Prefers_a_longer_expression_that_starts_later() =>
        Assert.Contains(Book.Find("They were bored to tears"), entry => entry.BaseForm == "be bored to tears" || entry.BaseForm == "bored to tears");

    [Fact]
    public void Knows_expressions_of_one_word() => Assert.Single(Book.Find("a far-fetched story"), entry => entry.BaseForm == "far-fetched");

    [Fact]
    public void Gives_a_definition_when_there_is_no_translation()
    {
        var entry = Assert.Single(Book.Find("yawls"));

        Assert.True(entry is { IsExplanation: true, IsExpression: false, BaseForm: "yawl" });
        Assert.Contains("машинний переклад", entry.Meanings[0].Sense);
    }

    [Fact]
    public void Lists_a_repeated_word_once() => Assert.Single(Book.Find("graph, graphs"));

    [Theory]
    [InlineData("")]
    [InlineData("42 % = ?")]
    [InlineData("qwrtzx")]
    public void Finds_nothing_where_there_are_no_words(string text) => Assert.Empty(Book.Find(text));
}
