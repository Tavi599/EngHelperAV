using global::Windows.Media.Core;
using global::Windows.Media.Playback;
using global::Windows.Media.SpeechSynthesis;

namespace EngHelper.Windows;

/// <summary>Reads English aloud with a voice of Windows.</summary>
public sealed class Speech : IDisposable
{
    private readonly SpeechSynthesizer _synthesizer = new();
    private readonly MediaPlayer _player = new();

    public Speech()
    {
        var voice = SpeechSynthesizer.AllVoices
            .Where(voice => voice.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(voice => voice.Language == "en-US")
            .FirstOrDefault();
        IsAvailable = voice is not null;
        if (voice is not null)
        {
            _synthesizer.Voice = voice;
        }
    }

    /// <summary>False when Windows has no English voice.</summary>
    public bool IsAvailable { get; }

    public async Task SayAsync(string text)
    {
        var stream = await _synthesizer.SynthesizeTextToStreamAsync(text);
        _player.Source = MediaSource.CreateFromStream(stream, stream.ContentType);
        _player.Play();
    }

    public void Dispose()
    {
        _player.Dispose();
        _synthesizer.Dispose();
    }
}
