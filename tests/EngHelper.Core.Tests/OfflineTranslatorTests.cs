using EngHelper.Core;

namespace EngHelper.Core.Tests;

public class OfflineTranslatorTests
{
    /// <summary>Downloads the real model on the first run, about 25 MB.</summary>
    [Fact]
    public async Task Translates_with_the_real_model()
    {
        var folder = Path.Combine(Path.GetTempPath(), "EngHelperAV.Tests", "en-uk");
        using var http = new HttpClient();
        using var translator = new OfflineTranslator(new OfflineModel(folder, http));

        var result = await translator.TranslateAsync("The boat drifted towards the bank of the river.");

        Assert.Contains("берег", result.Translation);
    }
}
