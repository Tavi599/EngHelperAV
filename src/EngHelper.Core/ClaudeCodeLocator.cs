namespace EngHelper.Core;

public static class ClaudeCodeLocator
{
    /// <summary>
    /// Finds the Claude Code program itself. The claude.cmd wrapper that npm creates is never returned:
    /// cmd.exe would reinterpret the quotes in the arguments.
    /// </summary>
    public static string? Find()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        return Find([.. path.Split(Path.PathSeparator), Path.Combine(home, ".local", "bin")]);
    }

    public static string? Find(IEnumerable<string> folders)
    {
        var name = OperatingSystem.IsWindows() ? "claude.exe" : "claude";
        return folders
            .Where(folder => folder.Length > 0)
            .Select(folder => folder.Trim('"'))
            .SelectMany(folder => new[]
            {
                Path.Combine(folder, name),
                Path.Combine(folder, "node_modules", "@anthropic-ai", "claude-code", "bin", name),
            })
            .FirstOrDefault(File.Exists);
    }
}
