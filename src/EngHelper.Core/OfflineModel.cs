using System.IO.Compression;
using System.Security.Cryptography;

namespace EngHelper.Core;

/// <summary>
/// The English to Ukrainian model that Firefox uses. It is downloaded once and then works without the internet.
/// </summary>
public sealed class OfflineModel(string folder, HttpClient http)
{
    private const string BaseUrl =
        "https://storage.googleapis.com/moz-fx-translations-data--303e-prod-translations-data/" +
        "models/en-uk/docmt-vocab_a2OVwdI-Sg-SBZ_0Joqb0w/exported/";

    /// <summary>File names and the SHA-256 of their unpacked content.</summary>
    private static readonly (string Name, string Sha256)[] Files =
    [
        ("model.enuk.intgemm.alphas.bin", "ed8bb4a811e1c45a259e91052080d25e5c8b4e2df0e59cb1521c04a57855ef97"),
        ("lex.50.50.enuk.s2t.bin", "dbfd4f8dc95da9c575164f7fc95ef00a2fb5f7d9f51b656559f99eeebdb57c87"),
        ("vocab.enuk.spm", "4dd6a91feff71e745395dcc0d52f885848ca0d843d5f70628ca51b3be1b70b45"),
    ];

    private const string Config =
        """
        relative-paths: true
        models:
        - model.enuk.intgemm.alphas.bin
        vocabs:
        - vocab.enuk.spm
        - vocab.enuk.spm
        shortlist:
        - lex.50.50.enuk.s2t.bin
        - false
        beam-size: 1
        normalize: 1.0
        word-penalty: 0
        max-length-break: 128
        mini-batch-words: 1024
        workspace: 128
        max-length-factor: 2.0
        skip-cost: true
        cpu-threads: 0
        quiet: true
        quiet-translation: true
        gemm-precision: int8shiftAlphaAll
        """;

    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EngHelperAV", "models", "en-uk");

    public string ConfigPath => Path.Combine(folder, "config.yml");

    /// <summary>The config is written last, so its presence means that every file was downloaded and verified.</summary>
    public bool IsInstalled =>
        File.Exists(ConfigPath) && Files.All(file => File.Exists(Path.Combine(folder, file.Name)));

    public async Task InstallAsync(CancellationToken cancellationToken = default)
    {
        if (IsInstalled)
        {
            return;
        }

        Directory.CreateDirectory(folder);
        foreach (var (name, sha256) in Files)
        {
            await DownloadAsync(name, sha256, cancellationToken);
        }

        await File.WriteAllTextAsync(ConfigPath, Config, cancellationToken);
    }

    private async Task DownloadAsync(string name, string sha256, CancellationToken cancellationToken)
    {
        var path = Path.Combine(folder, name);
        var partial = path + ".partial";

        await using (var packed = await http.GetStreamAsync(BaseUrl + name + ".gz", cancellationToken))
        await using (var content = new GZipStream(packed, CompressionMode.Decompress))
        await using (var file = File.Create(partial))
        {
            await content.CopyToAsync(file, cancellationToken);
        }

        string actual;
        await using (var file = File.OpenRead(partial))
        {
            actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancellationToken));
        }

        if (actual != sha256)
        {
            File.Delete(partial);
            throw new InvalidDataException($"Файл моделі {name} завантажився пошкодженим.");
        }

        File.Move(partial, path, overwrite: true);
    }
}
