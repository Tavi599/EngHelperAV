using EngHelper.Core;

namespace EngHelper.Core.Tests;

public class OcrTextTests
{
    [Fact]
    public void Joins_wrapped_lines_into_one_sentence() =>
        Assert.Equal("The boat drifted away.", OcrText.ToParagraphs(
            [new("The boat", 0, 20), new("drifted away.", 28, 20)]));

    [Fact]
    public void Starts_a_paragraph_after_a_large_gap() =>
        Assert.Equal("First.\n\nSecond.", OcrText.ToParagraphs(
            [new("First.", 0, 20), new("Second.", 50, 20)]));

    [Fact]
    public void Removes_the_hyphen_of_a_split_word() =>
        Assert.Equal("translation", OcrText.ToParagraphs(
            [new("trans-", 0, 20), new("lation", 28, 20)]));

    [Fact]
    public void Keeps_a_dash_that_does_not_split_a_word() =>
        Assert.Equal("COVID- Ukraine", OcrText.ToParagraphs(
            [new("COVID-", 0, 20), new("Ukraine", 28, 20)]));

    [Fact]
    public void Returns_nothing_for_an_empty_image() => Assert.Equal("", OcrText.ToParagraphs([]));
}
