using EngHelper.Core;

namespace EngHelper.Core.Tests;

public class ClaudeCodeTranslatorTests
{
    [Fact]
    public void Reads_the_translation_and_expressions()
    {
        var result = ClaudeCodeTranslator.ParseOutput(
            """
            {"is_error":false,"result":"","structured_output":{"translation":"Вона наважилася.",
            "variants":[{"translation":"Вона зціпила зуби.","note":"розмовне"}],
            "expressions":[{"phrase":"bit the bullet","baseForm":"bite the bullet","meaning":"наважилася на неприємне"}]}}
            """);

        Assert.Equal("Вона наважилася.", result.Translation);
        Assert.Equal([new Expression("bit the bullet", "наважилася на неприємне") { BaseForm = "bite the bullet" }], result.Expressions);
        Assert.Equal([new Variant("Вона зціпила зуби.", "розмовне")], result.Variants);
    }

    [Theory]
    [InlineData("You've hit your session limit · resets 3pm", TranslatorProblem.LimitReached)]
    [InlineData("You've hit your weekly limit · resets Mon", TranslatorProblem.LimitReached)]
    [InlineData("Not logged in · Please run /login", TranslatorProblem.NotSignedIn)]
    [InlineData("API Error: 500", TranslatorProblem.Failed)]
    public void Tells_problems_apart(string message, TranslatorProblem expected)
    {
        var error = Assert.Throws<TranslatorException>(
            () => ClaudeCodeTranslator.ParseOutput($$"""{"is_error":true,"result":"{{message}}"}"""));
        Assert.Equal(expected, error.Problem);
    }

    [Theory]
    [InlineData("")]
    [InlineData("error: unknown option")]
    [InlineData("""{"is_error":false,"result":"I can't help with that."}""")]
    [InlineData("""{"is_error":false,"structured_output":{"translation":"Так"}}""")]
    public void Reports_an_unusable_answer(string output)
    {
        var error = Assert.Throws<TranslatorException>(() => ClaudeCodeTranslator.ParseOutput(output));
        Assert.Equal(TranslatorProblem.Failed, error.Problem);
    }

    [Fact]
    public async Task Says_when_claude_code_is_missing()
    {
        var error = await Assert.ThrowsAsync<TranslatorException>(
            () => new ClaudeCodeTranslator(null).TranslateAsync("text"));
        Assert.Equal(TranslatorProblem.NotInstalled, error.Problem);
    }
}
