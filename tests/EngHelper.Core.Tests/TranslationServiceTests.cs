using EngHelper.Core;

namespace EngHelper.Core.Tests;

public class TranslationServiceTests
{
    private readonly FakeTranslator _offline = new(() => new("вкусила кулю", []));
    private readonly List<TranslationUpdate> _updates = [];

    [Fact]
    public async Task Free_mode_never_asks_claude()
    {
        var claude = new FakeTranslator(() => new("наважилася", []));

        await new TranslationService(_offline, claude).TranslateAsync("text", useClaude: false, _updates.Add);

        Assert.Equal(0, claude.Calls);
        var update = Assert.Single(_updates);
        Assert.Equal("вкусила кулю", update.Result!.Translation);
        Assert.False(update.Waiting);
    }

    [Fact]
    public async Task Claude_mode_shows_the_free_translation_first()
    {
        var claude = new FakeTranslator(() => new("наважилася", []));

        await new TranslationService(_offline, claude).TranslateAsync("text", useClaude: true, _updates.Add);

        Assert.Equal(["вкусила кулю", "наважилася"], _updates.Select(u => u.Result!.Translation));
        Assert.True(_updates[0].Waiting);
        Assert.True(_updates[1].FromClaude);
    }

    [Fact]
    public async Task The_free_translation_stays_when_the_limit_is_used_up()
    {
        var claude = new FakeTranslator(
            () => throw new TranslatorException(TranslatorProblem.LimitReached, "Ліміт вичерпано."));

        await new TranslationService(_offline, claude).TranslateAsync("text", useClaude: true, _updates.Add);

        Assert.Equal(new("вкусила кулю", []), _updates[^1].Result! with { Expressions = [] });
        Assert.Equal("Ліміт вичерпано.", _updates[^1].Problem);
        Assert.False(_updates[^1].FromClaude);
    }

    [Fact]
    public async Task The_same_text_spends_the_limit_once()
    {
        var claude = new FakeTranslator(() => new("наважилася", []));
        var service = new TranslationService(_offline, claude);

        await service.TranslateAsync("text", useClaude: true, _updates.Add);
        await service.TranslateAsync("text", useClaude: true, _updates.Add);

        Assert.Equal(1, claude.Calls);
        Assert.True(_updates[^1].FromClaude);
    }

    [Fact]
    public async Task Shows_nothing_after_cancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var offline = new FakeTranslator(() =>
        {
            cancellation.Cancel();
            return new("старий переклад", []);
        });

        await Assert.ThrowsAsync<OperationCanceledException>(() => new TranslationService(offline, offline)
            .TranslateAsync("text", useClaude: false, _updates.Add, cancellation.Token));

        Assert.Empty(_updates);
    }

    private sealed class FakeTranslator(Func<TranslationResult> answer) : ITranslator
    {
        public int Calls { get; private set; }

        public Task<TranslationResult> TranslateAsync(string text, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(answer());
        }
    }
}
