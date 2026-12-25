using System.IO;

namespace EngHelper.App;

/// <summary>
/// Notes what the program did, to find out why something does not work on a certain computer.
/// It must never contain recognized or translated text.
/// </summary>
public static class Log
{
    private const long LargestSize = 200_000;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EngHelperAV", "log.txt");

    public static void Write(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            if (File.Exists(FilePath) && new FileInfo(FilePath).Length > LargestSize)
            {
                File.Move(FilePath, FilePath + ".old", overwrite: true);
            }

            File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{Environment.ProcessId}] {message}\r\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The log is only a help. The program must work without it.
        }
    }
}
