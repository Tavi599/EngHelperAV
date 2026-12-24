// Runs the whole chain on image files and prints what came out and how long each step took:
//   EngHelper.Check [--claude] [--model sonnet] image.png ...
// Claude is used only with --claude, because it spends the subscription limit.

using System.Diagnostics;
using System.Text;
using EngHelper.Core;
using EngHelper.Windows;

Console.OutputEncoding = Encoding.UTF8;

var images = new List<string>();
var useClaude = false;
var model = "sonnet";
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--claude":
            useClaude = true;
            break;
        case "--model" when i + 1 < args.Length:
            model = args[++i];
            break;
        default:
            images.Add(args[i]);
            break;
    }
}

if (images.Count == 0)
{
    Console.Error.WriteLine("Використання: EngHelper.Check [--claude] [--model sonnet] знімок.png ...");
    return 2;
}

try
{
    var ocr = new WindowsOcr();
    Console.WriteLine($"Мова розпізнавання: {ocr.Language}");

    using var http = new HttpClient();
    var offlineModel = new OfflineModel(OfflineModel.DefaultFolder, http);
    await Timed("Завантаження моделі", async () =>
    {
        await offlineModel.InstallAsync();
        return "";
    });
    var phraseBook = PhraseBook.Load();
    using var offline = new OfflineTranslator(offlineModel);

    foreach (var image in images)
    {
        Console.WriteLine($"\n=== {Path.GetFileName(image)}");
        await using var stream = File.OpenRead(image);
        var text = await Timed("Розпізнавання", () => ocr.RecognizeAsync(stream));
        if (text.Length == 0)
        {
            continue;
        }

        await Timed("Безкоштовний переклад", async () => (await offline.TranslateAsync(text)).Translation);

        await Timed("Словник", () => Task.FromResult(string.Join("\n", phraseBook.Find(text).Select(
            entry => $"  • {entry.Text}: {string.Join("; ", entry.Meanings.Select(m => m.Translations))}"))));

        if (useClaude)
        {
            var claude = new ClaudeCodeTranslator(ClaudeCodeLocator.Find(), model);
            await Timed($"Claude ({model})", async () =>
            {
                var result = await claude.TranslateAsync(text);
                return string.Join("\n", [
                    result.Translation,
                    .. result.Variants.Select(v => $"  або: {v.Translation} ({v.Note})"),
                    .. result.Expressions.Select(e => $"  • {e.Phrase}: {e.Meaning}")]);
            });
        }
    }

    return 0;
}
catch (Exception e) when (e is OcrUnavailableException or TranslatorException or IOException or HttpRequestException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

static async Task<string> Timed(string step, Func<Task<string>> run)
{
    var watch = Stopwatch.StartNew();
    var result = await run();
    Console.WriteLine($"[{step}: {watch.ElapsedMilliseconds} мс]\n{result}");
    return result;
}
