using BergamotTranslatorSharp;

namespace EngHelper.Core;

/// <summary>Free translation on this computer. It does not recognize set expressions.</summary>
public sealed class OfflineTranslator(OfflineModel model) : ITranslator, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private BlockingService? _service;

    public async Task<TranslationResult> TranslateAsync(string text, CancellationToken cancellationToken = default)
    {
        // The native translator is not thread-safe, and loading it twice would double the memory.
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await model.InstallAsync(cancellationToken);
            var translation = await Task.Run(() =>
            {
                _service ??= new BlockingService(model.ConfigPath);
                return _service.Translate(text);
            }, cancellationToken);
            return new TranslationResult(translation, []);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new TranslatorException(
                TranslatorProblem.Failed, $"Безкоштовний переклад не вдався: {e.Message}", e);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _service?.Dispose();
        _gate.Dispose();
    }
}
