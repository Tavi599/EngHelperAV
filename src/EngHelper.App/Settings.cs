using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace EngHelper.App;

public sealed record Hotkey(ModifierKeys Modifiers, Key Key)
{
    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(Key is >= Key.D0 and <= Key.D9 ? (Key - Key.D0).ToString() : Key.ToString());
        return string.Join("+", parts);
    }
}

public sealed class Settings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EngHelperAV", "settings.json");

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Off by default: Claude spends the subscription limit.</summary>
    public bool UseClaude { get; set; }

    public Hotkey Capture { get; set; } = new(ModifierKeys.Alt, Key.B);

    public Hotkey CaptureWithClaude { get; set; } = new(ModifierKeys.Alt | ModifierKeys.Shift, Key.Q);

    /// <summary>Once a day, when there are words to repeat. Off until the user asks for it.</summary>
    public bool Remind { get; set; }

    public DateOnly LastReminder { get; set; }

    public event Action? Changed;

    public static Settings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new Settings();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new Settings();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        Changed?.Invoke();
    }
}
