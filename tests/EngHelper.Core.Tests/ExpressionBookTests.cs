using EngHelper.Core;

namespace EngHelper.Core.Tests;

public class ExpressionBookTests
{
    private static readonly ExpressionBook Book = ExpressionBook.Load();

    [Theory]
    [InlineData("He finally bit the bullet.", "He finally accepted the inevitable.")]
    [InlineData("Stop beating around the bush!", "Stop avoiding the main point!")]
    [InlineData("Spill the beans!", "Reveal the secret!")]
    [InlineData("They have spilled the beans.", "They have revealed the secret.")]
    [InlineData("We meet once in a blue moon.", "We meet very rarely.")]
    [InlineData("These red herrings confused us.", "These false clues confused us.")]
    [InlineData("The old man kicked the bucket.", "The old man died.")]
    public void Says_an_expression_in_plain_words_in_the_same_form(string text, string expected) =>
        Assert.Equal(expected, Book.Simplify(text));

    [Theory]
    [InlineData("She was pulling my leg.", "She was joking with me.")]
    [InlineData("He took my father for a ride.", "He deceived my father.")]
    [InlineData("John's boss gets on his nerves.", "John's boss annoys him.")]
    [InlineData("He made a fool of himself.", "He behaved foolishly.")]
    [InlineData("They swept the scandal under the carpet.", "They hid the scandal.")]
    [InlineData("I'll give your sister a hand.", "I'll help your sister.")]
    public void Keeps_the_people_of_the_sentence(string text, string expected) =>
        Assert.Equal(expected, Book.Simplify(text));

    [Theory]
    [InlineData("The company cut corners.", "The company saved effort at the expense of quality.")]
    [InlineData("Don't cut corners.", "Don't save effort at the expense of quality.")]
    [InlineData("He has put his foot down.", "He has been firm.")]
    [InlineData("She has cold feet.", "She is too afraid.")]
    [InlineData("I have cold feet.", "I am too afraid.")]
    [InlineData("They had cold feet.", "They were too afraid.")]
    [InlineData("He still has not come clean.", "He still has not come clean.")]
    public void Tells_the_form_by_the_words_before(string text, string expected) =>
        Assert.Equal(expected, Book.Simplify(text));

    [Theory]
    [InlineData("It was a close call.", "It was a narrow escape.")]
    [InlineData("It is a grey area.", "It is an unclear situation.")]
    public void Changes_the_article(string text, string expected) => Assert.Equal(expected, Book.Simplify(text));

    [Theory]
    [InlineData("Do you have cold feet?")]
    [InlineData("He broke the ice on the lake.")]
    [InlineData("I did a good job.")]
    [InlineData("Drive home before dark.")]
    [InlineData("He bit. The bullet missed.")]
    [InlineData("")]
    public void Leaves_the_rest_as_it_is(string text) => Assert.Equal(text, Book.Simplify(text));

    [Theory]
    [InlineData("bite the bullet", "зціпити зуби, змиритися з неприємним")]
    [InlineData("A piece of cake", "дуже легка справа, раз плюнути")]
    [InlineData("Out of sight, out of mind.", "з очей геть — із серця геть")]
    [InlineData("pull someone's leg", "жартувати з когось, морочити голову")]
    public void Translates_an_expression_that_stands_alone(string text, string expected) =>
        Assert.Equal(expected, Book.Translate(text));

    [Fact]
    public void Does_not_translate_a_sentence_by_its_expression() => Assert.Null(Book.Translate("He bit the bullet"));

    [Fact]
    public void Every_line_of_the_list_is_usable()
    {
        var entries = Book.Entries.ToList();

        Assert.True(entries.Count > 4000);
        Assert.Empty(entries.GroupBy(entry => entry.BaseForm.ToLowerInvariant()).Where(group => group.Count() > 1).Select(group => group.Key));
        // It must have a Ukrainian text, and "i" typed instead of "і" would break the search in the saved words.
        Assert.DoesNotContain(entries, entry => !entry.Meaning.Any(letter => letter is >= 'а' and <= 'я'));
        Assert.DoesNotContain(entries, entry => entry.Meaning.Any(letter => letter is 'ы' or 'э' or 'ъ' or 'ё'));
        Assert.All(entries, entry => Assert.NotEmpty(Book.Find(entry.BaseForm, ExpressionBook.Words(entry.BaseForm))));
    }
}

public class ExpressionTranslatorTests
{
    private readonly List<string> _asked = [];

    [Fact]
    public async Task Shows_the_meaning_first_and_the_literal_translation_as_a_variant()
    {
        var result = await Translate("He bit the bullet.");

        Assert.Equal("[He accepted the inevitable.]", result.Translation);
        Assert.Equal("[He bit the bullet.]", Assert.Single(result.Variants).Translation);
    }

    [Fact]
    public async Task Translates_plain_text_only_once()
    {
        var result = await Translate("He bought a book.");

        Assert.Equal("[He bought a book.]", result.Translation);
        Assert.Empty(result.Variants);
        Assert.Single(_asked);
    }

    [Fact]
    public async Task Takes_a_single_expression_from_the_list() =>
        Assert.Equal("лягти спати, піти на бокову", (await Translate("hit the sack")).Translation);

    private Task<TranslationResult> Translate(string text) =>
        new ExpressionTranslator(new Fake(_asked), ExpressionBook.Load()).TranslateAsync(text);

    private sealed class Fake(List<string> asked) : ITranslator
    {
        public Task<TranslationResult> TranslateAsync(string text, CancellationToken cancellationToken = default)
        {
            asked.Add(text);
            return Task.FromResult(new TranslationResult($"[{text}]", []));
        }
    }
}
