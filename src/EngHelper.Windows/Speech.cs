using global::Windows.Media.Core;
using global::Windows.Media.Playback;
using global::Windows.Media.SpeechSynthesis;

namespace EngHelper.Windows;

public sealed class SpeechUnavailableException() : Exception(
    "У Windows немає англійського голосу. Відкрийте Параметри, Час і мова, Мовлення, Додати голоси " +
    "та виберіть English (United States).");

/// <summary>Reads English aloud with a voice of Windows.</summary>
public sealed class Speech : IDisposable
{
    private readonly SpeechSynthesizer _synthesizer = new();
    private readonly MediaPlayer _player = new();

    /// <exception cref="SpeechUnavailableException">Windows has no English voice.</exception>
    public async Task SayAsync(string text)
    {
        // Looked up each time, because the user may have just added one.
        var voice = SpeechSynthesizer.AllVoices
            .Where(voice => voice.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(voice => voice.Language == "en-US")
            .FirstOrDefault();
        _synthesizer.Voice = voice ?? throw new SpeechUnavailableException();
        var stream = await _synthesizer.SynthesizeTextToStreamAsync(text);
        _player.Source = MediaSource.CreateFromStream(stream, stream.ContentType);
        _player.Play();
    }

    public void Stop() => _player.Source = null;

    public void Dispose()
    {
        _player.Dispose();
        _synthesizer.Dispose();
    }
}
